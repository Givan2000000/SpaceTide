using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    // One card per operation. Late dispatcher callbacks can only update the card they started with.
    internal partial class BusyCard : UserControl, IDisposable
    {
        readonly ProgressEstimate _estimate = new ProgressEstimate();
        bool _unknown = true;
        /// <summary>The task's own title, which "Waiting for paused items" stands in for while that is all it does.</summary>
        string _title;
        bool _waiting;
        readonly Action _cancel;
        Action _closed;
        internal event Action Changed;
        internal readonly string Page;
        internal FrameworkElement Transfer;
        /// <summary>The part of its page that the task is putting together, such as a list: the card stands there, and the rest
        /// of the page stays free. Null: it lies over the page.</summary>
        internal ContentControl Place;
        internal readonly bool HoldsResults;
        /// <summary>The task's Pause (null when it cannot pause: then <see cref="NoPause"/> says why).</summary>
        internal WorkPause Pause { get; private set; }
        internal readonly string NoPause;
        /// <summary>The card can go down into the footer, its row there (<see cref="Row"/>) bringing it back; its page
        /// is then free to use, but for the parts the task <see cref="Holds"/>.</summary>
        internal readonly bool CanMinimize;
        internal bool Minimized;
        internal Action Minimize;
        internal ToolActivity Row;
        internal bool Stopping { get; private set; }
        internal Action Stop => _cancel == null ? null : (Action)RequestStop;
        /// <summary>What the card says under its bar, for its row: the figures, then what it is at now.</summary>
        internal (string Done, string Now) Detail
        {
            get
            {
                string said = _detail.Replace('\t', ' ');
                int end = said.IndexOf('\n');
                return end < 0 ? (said, "") : (said.Substring(0, end), said.Substring(end + 1).Replace('\n', ' '));
            }
        }
        readonly Stopwatch _working = Stopwatch.StartNew();
        readonly DispatcherTimer _clock = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };

        internal BusyCard(string page, string text, Action cancel, string cancelLabel, bool holdsResults, Action closed,
            WorkPause pause = null, string noPause = null, bool minimize = true, string about = null)
        {
            InitializeComponent();
            Page = page;
            HoldsResults = holdsResults;
            _cancel = cancel;
            _closed = closed;
            NoPause = noPause;
            BusyText.Text = _title = text;
            BusyCancel.Content = cancelLabel;
            BusyCancel.Visibility = cancel == null ? Visibility.Collapsed : Visibility.Visible;
            SetPause(pause);
            CanMinimize = minimize;
            BusyMinimize.Visibility = CanMinimize ? Visibility.Visible : Visibility.Collapsed;
            BusyAbout.Text = about ?? "";
            BusyAbout.Visibility = string.IsNullOrEmpty(about) ? Visibility.Collapsed : Visibility.Visible;
            BusyFoot.Visibility = cancel == null ? Visibility.Collapsed : Visibility.Visible;
            ShowPaused();
            _clock.Tick += (s, e) => ShowSpent();
            // only while it is on screen: a window behind others or a task in the status line needs no clock here
            IsVisibleChanged += (s, e) =>
            {
                _clock.IsEnabled = IsVisible && _closed != null;
                ShowSpent();
            };
        }

        void SetPause(WorkPause pause)
        {
            if (Pause != null) Pause.Changed -= PauseChanged;
            Pause = _cancel == null ? null : pause;
            BusyPause.Visibility = _cancel != null && (Pause != null || NoPause != null) ? Visibility.Visible : Visibility.Collapsed;
            BusyPause.IsEnabled = Pause != null;
            if (Pause == null) BusyPause.ToolTip = NoPause;
            else
            {
                BusyPause.ClearValue(ToolTipProperty);   // the style supplies Pause or Resume
                Pause.Changed += PauseChanged;
            }
        }

        /// <summary>Keep the same card and task row when the list is ready, even if the card was minimized.</summary>
        internal void BeginTransfer(string text, WorkPause pause)
        {
            _working.Restart();
            SetPause(pause);
            ShowSpent();
            Update(text, -1);
        }

        /// <summary>The time it has worked, pauses left out: large while nobody can know how far it is, else beside the counts.</summary>
        void ShowSpent()
        {
            string spent = TransferSpeed.Clock((long)Math.Max(0, (_working.Elapsed - (Pause?.Held ?? default)).TotalSeconds));
            BusySpentLarge.Text = _unknown ? spent : "";
            BusySpent.Text = _unknown ? "" : spent;
        }

        void BusyMinimize_Click(object sender, RoutedEventArgs e) => Minimize?.Invoke();

        /// <summary>A click on the dimmed page beside the card puts it in the footer too.</summary>
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (e.Handled || !CanMinimize || BusyBox.IsMouseOver) return;
            e.Handled = true;
            Minimize?.Invoke();
        }

        static readonly Dictionary<UIElement, int> Held = new Dictionary<UIElement, int>();
        readonly List<UIElement> _holds = new List<UIElement>();

        /// <summary>Parts of the page that stay greyed while the task runs, on screen or minimized: those that would start
        /// work on what the task is busy with.  Containers that the page does not grey itself, so that what it does
        /// with the buttons in them is kept; a part held by two tasks comes back when both are done.</summary>
        internal BusyCard Holds(params UIElement[] parts)
        {
            foreach (var part in parts)
            {
                if (part == null || _closed == null) continue;
                Held.TryGetValue(part, out int n);
                Held[part] = n + 1;
                part.IsEnabled = false;
                _holds.Add(part);
            }
            return this;
        }

        /// <summary>Whether the card shows a bar of pieces (the footer shows it again when the card is down there).</summary>
        internal bool HasBar => BusyParts.Visibility == Visibility.Visible;

        /// <param name="speed">How fast it goes, in words, and in bytes a second for the picture of it.</param>
        internal void Update(string text, double fraction, string detail = null, string speed = null, double rate = 0)
        {
            if (text != null) _title = text;
            BusyText.Text = _waiting ? Words.Get("Waiting for paused items") : _title;
            if (_unknown != fraction < 0)
            {
                _unknown = fraction < 0;
                ShowSpent();
            }
            BusyProgress.IsIndeterminate = _unknown && Pause?.Paused != true;
            if (fraction >= 0 && rate > 0) BusySpeeds.Add(fraction, rate);
            // (whoever chose a bar in Settings sees that bar)
            bool pictured = !_unknown && !BusySpeeds.Empty && Settings.Current.ProgressStyle == BarMotion.Automatic;
            BusySpeeds.Visibility = pictured ? Visibility.Visible : Visibility.Collapsed;
            BusyProgress.Visibility = pictured ? Visibility.Hidden : Visibility.Visible;
            BusySpeed.Text = Pause?.Paused == true ? "" : speed ?? "";
            string time = _estimate.Update(fraction, Stopping || Pause?.Paused == true, Transfer != null ? text : null);
            BusyTime.Text = time.Length > 0 && !ProgressEstimate.SaysTimeLeft(detail) &&
                !ProgressEstimate.SaysTimeLeft(BusyText.Text) ? time : "";
            BusyProgress.Value = Math.Max(0, Math.Min(1, fraction));
            BusyPercent.Text = fraction < 0 ? "" : Format.Done(BusyProgress.Value);
            ShowDetail(detail ?? "");
            Changed?.Invoke();
        }

        Action _start;

        /// <summary>The task is still in the queue: what it waits for in the place of its progress, and a way to start it all
        /// the same where that does no harm.</summary>
        internal void Waits(string reason, string common, Action start)
        {
            _start = start;
            BusyFigures.Visibility = BusyBar.Visibility = BusySpinner.Visibility = Visibility.Collapsed;
            BusyWaitsMark.Visibility = Visibility.Visible;
            BusyStart.Visibility = start == null ? Visibility.Collapsed : Visibility.Visible;
            BusyDetail.TextWrapping = TextWrapping.Wrap;   // (it does not change many times a second as progress does)
            ShowDetail(common == null ? reason : reason + "\n" + common);
        }

        void BusyStart_Click(object sender, RoutedEventArgs e) => _start?.Invoke();

        string _detail = "";

        /// <summary>A line of the detail that is a name and its number: such lines stand under each other as a small table.</summary>
        internal static string Line(string name, string value) => name + "\t" + value;

        void ShowDetail(string detail)
        {
            if (detail == _detail) return;
            _detail = detail;
            bool table = detail.IndexOf('\t') >= 0;
            BusyDetail.Text = table ? "" : detail;
            BusyDetail.Visibility = table ? Visibility.Collapsed : Visibility.Visible;
            BusyNames.Visibility = BusyValues.Visibility = table ? Visibility.Visible : Visibility.Collapsed;
            if (!table) return;
            var lines = detail.Split('\n');
            BusyNames.Text = string.Join("\n", Array.ConvertAll(lines, line => line.Substring(0, Math.Max(0, line.IndexOf('\t')))));
            BusyValues.Text = string.Join("\n", Array.ConvertAll(lines, line => line.Substring(line.IndexOf('\t') + 1)));
        }

        IReadOnlyList<BusyItem> _items;
        Action<BusyItem, bool> _hold;
        Action<BusyItem> _remove;

        /// <summary>Lists a task's picked items under its bar, each with a Pause and a Remove of its own.  The task
        /// keeps them up to date (<see cref="BusyItem.Show"/>, then <see cref="ItemsShown"/>).</summary>
        internal void ShowItems(IReadOnlyList<BusyItem> items, Action<BusyItem, bool> hold, Action<BusyItem> remove)
        {
            _items = items;
            _hold = hold;
            _remove = remove;
            BusyItems.ItemsSource = items;
            BusyItemsBox.Visibility = Visibility.Visible;
            // wider, so that a name and how far it got fit on one line beside its two buttons
            BusyBox.MaxWidth = 720;
            ItemsShown();
        }

        /// <summary>Counts the items above their list: how many are done, held back and removed.  With nothing left
        /// to do but what is held back, the title says the task waits for those.</summary>
        internal void ItemsShown()
        {
            if (_items == null) return;
            int done = 0, held = 0, off = 0;
            foreach (var item in _items)
                if (item.Mark == "Held") held++;
                else if (item.Mark == "Off") off++;
                else if (item.Finished) done++;
            string text = string.Format(Words.Get("{0} of {1} done"), done.ToString("N0"), _items.Count.ToString("N0"));
            if (held > 0) text += ", " + string.Format(Words.Get("{0} paused"), held.ToString("N0"));
            if (off > 0) text += ", " + string.Format(Words.Get("{0} removed"), off.ToString("N0"));
            BusyItemsText.Text = text;
            bool waiting = held > 0 && done + held + off == _items.Count && !Stopping;
            if (waiting == _waiting) return;
            _waiting = waiting;
            BusyText.Text = waiting ? Words.Get("Waiting for paused items") : _title;
            Changed?.Invoke();
        }

        void ItemPause_Click(object sender, RoutedEventArgs e)
        {
            if (Stopping || !((sender as FrameworkElement)?.DataContext is BusyItem item) || item.Finished) return;
            _hold?.Invoke(item, !item.Held);
        }

        void ItemRemove_Click(object sender, RoutedEventArgs e)
        {
            if (Stopping || !((sender as FrameworkElement)?.DataContext is BusyItem item) || item.Finished) return;
            _remove?.Invoke(item);
        }

        internal PartsBar Bar
        {
            get
            {
                if (BusyParts.Visibility != Visibility.Visible)
                {
                    BusyParts.Visibility = Visibility.Visible;
                    Changed?.Invoke();
                }
                return BusyParts;
            }
        }

        internal string BarText => BusyPartsText.Text;

        /// <summary>A picture of the work, over its figures.</summary>
        internal void Shows(FrameworkElement picture)
        {
            picture.Margin = new Thickness(20, 12, 20, 0);
            Body.Children.Insert(Body.Children.IndexOf(BusyFigures), picture);
        }

        internal void BarSays(string text)
        {
            BusyPartsText.Text = text ?? "";
            Changed?.Invoke();
        }

        void BusyCancel_Click(object sender, RoutedEventArgs e) => RequestStop();

        void BusyPause_Toggled(object sender, RoutedEventArgs e)
        {
            if (Pause == null || Pause.Paused == (BusyPause.IsChecked == true)) return;
            Pause.Set(BusyPause.IsChecked == true);
        }

        void PauseChanged()
        {
            if (Dispatcher.CheckAccess()) ShowPaused();
            else Dispatcher.BeginInvoke((Action)ShowPaused);
        }

        /// <summary>Paused, the card says so in amber, as the task's row in the footer does: a pause sign where the
        /// spinner turned, and a Paused badge at the start of its bar, which stays where the task got to.</summary>
        void ShowPaused()
        {
            bool paused = Pause?.Paused == true;
            BusyPause.IsChecked = paused;
            BusyPause.Content = paused ? Words.Get("Resume") : Words.Get("Pause");
            BusySpinner.Visibility = paused ? Visibility.Hidden : Visibility.Visible;
            BusyPausedMark.Visibility = BusyPausedBadge.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
            if (paused) BusySpeed.Text = "";
            BusyProgress.IsIndeterminate = _unknown && !paused;
            Loading.SetHeld(BusyProgress, paused || Stopping);
            _estimate.Reset();
            BusyTime.Text = "";
            Changed?.Invoke();
        }

        void RequestStop()
        {
            if (Stopping || _closed == null) return;
            Stopping = true;
            if (_waiting) { _waiting = false; BusyText.Text = _title; }
            BusyTime.Text = "";
            Loading.SetHeld(BusyProgress, true);
            BusyCancel.IsEnabled = BusyPause.IsEnabled = false;
            BusyCancel.Content = Words.Get("Stopping…");
            Changed?.Invoke();
            _cancel?.Invoke();
            // stopped, a paused task carries on only as far as its next check of the stop
            Pause?.Set(false);
        }

        public void Dispose()
        {
            var close = _closed;
            _closed = null;
            _clock.Stop();
            Changed = null;
            _hold = null;
            _remove = null;
            if (Pause != null) Pause.Changed -= PauseChanged;
            foreach (var part in _holds)
                if (Held.TryGetValue(part, out int n) && n > 1) Held[part] = n - 1;
                else
                {
                    Held.Remove(part);
                    part.IsEnabled = true;
                }
            _holds.Clear();
            close?.Invoke();
        }
    }
}
