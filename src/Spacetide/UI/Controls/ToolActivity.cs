using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    internal sealed class ToolActivity : Border
    {
        internal readonly string Key;
        internal readonly string Page;
        /// <summary>Opens the page of the task, with its card.</summary>
        internal readonly Action Open;
        internal bool Paused => _pause?.Paused == true;
        internal event Action PauseStateChanged;
        internal int? RecoveryDrives { get; set; }
        internal ProgressBar Meter => _meter;
        readonly ProgressBar _meter;
        readonly ProgressEstimate _estimate = new ProgressEstimate();
        string _time = "";
        readonly Grid _row;
        readonly string _title;
        readonly bool _own;
        readonly TextBlock _percent, _left;
        // what is being done, with what it is at now under it; how far, with how fast under it
        readonly TextBlock _what = V.Text(""), _now = Below(), _done = V.Text(""), _speed = Below();
        readonly Button _stop;
        readonly ToggleButton _pauseButton;
        readonly Control _indicator;
        readonly Path _pausedMark;
        readonly ContentControl _pausedBadge;
        Action _requestStop;
        WorkPause _pause;
        readonly Stopwatch _working = Stopwatch.StartNew();   // without its pauses
        readonly TextBlock _spent = V.Text("");

        /// <param name="own">The title is what the task does, not the name of its page: only that is said then.</param>
        internal ToolActivity(string key, string page, string title, Action open, bool own = false)
        {
            _own = own;
            Key = key;
            Page = page;
            Open = open;
            _title = title;
            Style = V.StyleOf("TaskRow");
            // sign, name, percent, what it does, how far, time left or its state, time spent, Pause, Stop: the same columns in every
            // row, so that the names, the figures and the buttons of all work stand under each other.  What a row says stands on its
            // first line; the line under it, in small, has the file it is at and how fast it goes.
            var row = _row = new Grid { MinHeight = 34 };
            foreach (double width in new[] { 44, 0, 46, -5, -4, double.NaN, 56, 28, 45 })
                row.ColumnDefinitions.Add(double.IsNaN(width) ? new ColumnDefinition { Width = GridLength.Auto, MaxWidth = 200 } : width == 0 ? new ColumnDefinition { Width = new GridLength(2.6, GridUnitType.Star), MaxWidth = 210 }
                    : new ColumnDefinition { Width = width > 0 ? new GridLength(width) : new GridLength(-width, GridUnitType.Star) });
            row.RowDefinitions.Add(new RowDefinition());
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            void Put(FrameworkElement part, int column, int span = 1, int top = 0)
            {
                Grid.SetColumn(part, column);
                Grid.SetColumnSpan(part, span);
                if (top > 0)
                {
                    part.VerticalAlignment = VerticalAlignment.Top;
                    part.Margin = new Thickness(part.Margin.Left, V.Space(top: top).Top, part.Margin.Right, part.Margin.Bottom);
                }
                else Grid.SetRowSpan(part, 2);
                row.Children.Add(part);
            }
            const int line = 8;   // (where the first line begins)
            _meter = new ProgressBar { Maximum = 1, Style = V.StyleOf("RowMeter"), Visibility = Visibility.Collapsed };
            AutomationProperties.SetName(_meter, title);
            Put(_meter, 0, 3);
            var status = new Grid { Width = 16, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, Margin = V.Space(left: 20) };   // (its ring begins where every list does)
            _indicator = new Control { Style = V.StyleOf("TaskIndicator"), Width = 14, Height = 14 };
            status.Children.Add(_indicator);
            _pausedMark = new Path { Style = V.StyleOf("TaskPausedMark"), Visibility = Visibility.Collapsed };
            status.Children.Add(_pausedMark);
            Put(status, 0, top: line - 1);
            var link = V.Button(title, (s, e) => open(), "LinkButton");
            link.HorizontalAlignment = HorizontalAlignment.Left;
            link.ToolTip = string.Format(Words.Get("Open {0}"), title);
            Put(link, 1, top: line);
            _percent = V.Text("");
            _percent.HorizontalAlignment = HorizontalAlignment.Right;
            Put(_percent, 2, top: line);
            foreach (var said in new[] { _what, _done }) said.TextWrapping = TextWrapping.Wrap;   // (never cut: in a small window it takes a line more)
            var does = new StackPanel { Margin = V.Space(left: 14, bottom: 7), Children = { _what, _now } };
            Put(does, 3, top: line);
            var far = new StackPanel { Margin = V.Space(left: 16, bottom: 7), Children = { _done, _speed } };
            Put(far, 4, top: line);
            // its column has room for the longest a row says of its state, in every row: nothing moves when that changes
            foreach (var most in new[] { V.Text(string.Format(Words.Get("about {0} left"), "59 min")), V.Text(Words.Get("Stopping…")) })
            {
                most.Visibility = Visibility.Hidden;
                most.Margin = V.Space(left: 16);
                Put(most, 5, top: line);
            }
            _pausedBadge = new ContentControl { Style = V.StyleOf("PausedBadge"), Visibility = Visibility.Hidden, HorizontalAlignment = HorizontalAlignment.Left, Margin = V.Space(left: 16) };
            Put(_pausedBadge, 5, top: line - 1);
            _left = V.Text("");
            _left.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            _left.TextTrimming = TextTrimming.CharacterEllipsis;
            _left.Margin = V.Space(left: 16);
            Put(_left, 5, top: line);
            _spent.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            _spent.HorizontalAlignment = HorizontalAlignment.Right;
            _spent.Margin = V.Space(right: 12);
            _spent.ToolTip = Words.Get("Time spent so far");
            Put(_spent, 6, top: line);
            ShowSpent();
            _pauseButton = new ToggleButton { Content = Named("Pause {0}", "Pause"), Style = V.StyleOf("TaskPauseToggle") };
            _pauseButton.Checked += PauseToggled;
            _pauseButton.Unchecked += PauseToggled;
            Put(_pauseButton, 7);
            _stop = new Button { Content = Words.Get("Stop"), Style = V.StyleOf("TaskStopButton") };
            AutomationProperties.SetName(_stop, Named("Stop {0}", "Stop"));
            _stop.Click += (s, e) => RequestStop();
            _stop.Margin = V.Space(left: 8, right: 9);   // (under the sign that folds the tasks away)
            Put(_stop, 8);
            Child = row;
            // the whole row is the task: a click on it, beside its buttons, opens it (a task's card comes back up)
            Cursor = System.Windows.Input.Cursors.Hand;
            V.OnClick(this, open);
        }

        string Named(string withName, string plain) => _own ? Words.Get(plain) : string.Format(Words.Get(withName), _title);

        static TextBlock Below()
        {
            var text = V.Text("", "Caption");
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Visibility = Visibility.Collapsed;
            text.Margin = V.Space(top: 1);
            return text;
        }

        internal PartsBar AddDriveMap(out TextBlock latest) => AddBar(Words.Get("Search progress and locations of files found"), out latest);

        PartsBar _cardBar;
        TextBlock _cardBarText;

        /// <summary>The pieces bar of the task's card, again under its line here, and what the card says under it.</summary>
        internal void MirrorBar(PartsBar source, string text)
        {
            if (_cardBar == null)
            {
                _cardBar = AddBar(null, out _cardBarText);
                source.Twin = _cardBar;
            }
            _cardBarText.Text = text ?? "";
        }

        /// <summary>A bar under what the task says - a drive with marks where something was found, or a file by its
        /// pieces - with a short caption beside it.</summary>
        PartsBar AddBar(string tip, out TextBlock latest)
        {
            var map = new DockPanel { Margin = V.Space(left: 14, right: 12, bottom: 8) };
            var bar = new PartsBar { Width = 240, Height = 7, Margin = V.Space(right: 10), ToolTip = tip };
            map.Children.Add(bar);
            latest = V.Text("", "Caption");
            latest.TextTrimming = TextTrimming.CharacterEllipsis;
            map.Children.Add(latest);
            Grid.SetRow(map, 1);
            Grid.SetColumn(map, 3);
            Grid.SetColumnSpan(map, 3);
            _row.Children.Add(map);
            return bar;
        }

        /// <param name="text">What is being done.</param>
        /// <param name="done">How far it is, in figures.</param>
        /// <param name="now">What it is at: a file, a folder, a step.</param>
        /// <param name="time">How long it still takes, where the task says so itself; null, it is estimated here.</param>
        internal void Report(string text, double fraction, string stopLabel = null, string done = null, string now = null, string speed = null, string time = null)
        {
            _meter.Visibility = Visibility.Visible;
            _meter.IsIndeterminate = fraction < 0;
            _time = time ?? _estimate.Update(fraction, Paused || _stopping || ProgressEstimate.SaysTimeLeft(text) || ProgressEstimate.SaysTimeLeft(done));
            _meter.Value = Math.Max(0, Math.Min(1, fraction));
            _percent.Text = fraction < 0 ? "" : Format.Done(_meter.Value);
            Say(_what, text == _title ? "" : text);
            Say(_done, done);
            Say(_now, now, below: true);
            Say(_speed, speed, below: true);
            // without figures of its own the row has room for a longer sentence
            Grid.SetColumnSpan((UIElement)_what.Parent, string.IsNullOrEmpty(done) && string.IsNullOrEmpty(speed) ? 2 : 1);
            AutomationProperties.SetName(_stop, (stopLabel ?? Named("Stop {0}", "Stop")) + ", " + (_own ? _title + ", " : "") + Now);
            ShowState();
        }

        /// <summary>A line under the first keeps its room once it was there: the rows below do not move up and down.</summary>
        static void Say(TextBlock line, string text, bool below = false)
        {
            text ??= "";
            if (line.Text != text)
            {
                line.Text = text;
                line.ToolTip = text.Length == 0 ? null : text;
            }
            if (below && (text.Length > 0 || line.Visibility == Visibility.Visible)) line.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        }

        /// <summary>Once a second while the row is on screen (MainWindow.Activities.cs).</summary>
        /// <summary>How long it was at work before it got this row.</summary>
        internal long SpentBefore;
        internal void ShowSpent() => _spent.Text = TransferSpeed.Clock((SpentBefore + _working.ElapsedMilliseconds) / 1000);

        bool _stopping, _stopAsked;

        // a round Stop has no words to turn into "Stopping…": they stand where the time left was
        void ShowState()
        {
            _pausedBadge.Visibility = Paused && !_stopping ? Visibility.Visible : Visibility.Hidden;
            _left.Text = _stopping ? Words.Get("Stopping…") : Paused ? "" : _time;
            _left.ToolTip = _left.Text.Length == 0 ? null : _left.Text;
            Changed?.Invoke();
        }

        /// <summary>The task in a few words for the status line: its name, how far it is and how long it still takes.</summary>
        internal string Brief => Shortly(_title);
        /// <summary>The same on the task's own page, whose name is no news there: what it does instead.</summary>
        internal string Doing => Shortly(_what.Text.Length > 0 ? _what.Text : _title);
        string Shortly(string name) => name + (_percent.Text.Length > 0 ? " " + _percent.Text : "") + (_left.Text.Length > 0 ? ", " + _left.Text : "");

        internal string Title => _title;
        internal string Percent => _percent.Text;
        internal string Now => _what.Text + (_what.Text.Length > 0 && _done.Text.Length > 0 ? ", " : "") + _done.Text;
        internal string Left => _left.Text;
        internal double Fraction => _meter.Value;
        internal bool Stopping => _stopping || _stopAsked;

#if TESTS
        /// <summary>What stands beside each other in a row, from its near side: name, percent (it ends in its column), what, how far, Pause, Stop.</summary>
        internal FrameworkElement[] Parts => new[] { (FrameworkElement)_row.Children[2], _percent, _what, _done, _pauseButton, _stop };
#endif

        internal event Action Changed;
        internal ToggleButton PauseToggle => _pauseButton;
        internal Button StopButton => _stop;

        internal void SetStopping(bool stopping, string stopLabel = null)
        {
            _stop.IsEnabled = !stopping;
            _stop.Content = stopping ? Words.Get("Stopping…") : stopLabel ?? Words.Get("Stop");
            _stop.ToolTip = stopping ? Words.Get("Stopping…") : stopLabel ?? Named("Stop {0}", "Stop");
            _stopping = stopping;
            Loading.SetHeld(_meter, stopping || Paused);
            if (stopping) _pauseButton.IsEnabled = false;
            ShowState();
        }

        /// <summary>
        /// The job's text, its Stop (null: it cannot be stopped) and its Pause: <paramref name="pause"/> for a job that
        /// can be paused; otherwise <paramref name="noPause"/>, why it cannot, which the greyed button says.
        /// </summary>
        internal void Update(string text, Action stop, bool stopping, double fraction = -1, string stopLabel = null,
            WorkPause pause = null, string noPause = null, string done = null, string now = null, string speed = null, string time = null)
        {
            Report(text, fraction, stopLabel, done, now, speed, time);
            _requestStop = stop;
            _stop.Visibility = stop != null ? Visibility.Visible : Visibility.Hidden;
            Watch(stop != null ? pause : null);
            _pauseButton.Visibility = stop != null && (pause != null || noPause != null) ? Visibility.Visible : Visibility.Hidden;
            // with a pause, its words (Content, through the style) are the tooltip; without, why not
            if (pause == null) _pauseButton.ToolTip = noPause;
            else _pauseButton.ClearValue(ToolTipProperty);
            SetStopping(stopping, stopLabel);
            _pauseButton.IsEnabled = _pause != null && !stopping;
            ShowPaused();
        }

        internal void RequestStop()
        {
            _stopAsked = true;
            _requestStop?.Invoke();
            // stopped, a paused job carries on only as far as its next check of the stop
            _pause?.Set(false);
        }

        /// <summary>Lit for a moment: this is the one that has just started.</summary>
        internal void Light()
        {
            SetResourceReference(BackgroundProperty, "AccentSoft");
            var dark = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
            dark.Tick += (s, e) =>
            {
                dark.Stop();
                ClearValue(BackgroundProperty);
            };
            dark.Start();
        }

        /// <summary>Lets the job carry on if it is paused: nothing would be left on screen to resume it.</summary>
        internal void Release() => _pause?.Set(false);

        internal void DetachPause() => Watch(null);

        void Watch(WorkPause pause)
        {
            if (pause == _pause) return;
            if (_pause != null) _pause.Changed -= PauseChanged;
            _pause = pause;
            if (_pause != null) _pause.Changed += PauseChanged;
        }

        void PauseChanged()
        {
            if (Dispatcher.CheckAccess()) ShowPaused();
            else Dispatcher.BeginInvoke((Action)ShowPaused);
        }

        void PauseToggled(object sender, RoutedEventArgs e)
        {
            if (_pause == null || _pause.Paused == (_pauseButton.IsChecked == true)) return;
            _pause.Set(_pauseButton.IsChecked == true);
        }

        /// <summary>Paused, the row says so in amber: a pause sign where its spinner turned, and a Paused badge where
        /// the time left was; its Pause button shows Play.</summary>
        void ShowPaused()
        {
            bool paused = Paused;
            bool changed = paused != (_pausedMark.Visibility == Visibility.Visible);
            _pauseButton.IsChecked = paused;
            _pauseButton.Content = paused ? Named("Resume {0}", "Resume") : Named("Pause {0}", "Pause");
            AutomationProperties.SetName(_pauseButton, (string)_pauseButton.Content);
            _indicator.Visibility = paused ? Visibility.Hidden : Visibility.Visible;
            _pausedMark.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
            if (changed)
            {
                if (paused) _working.Stop(); else _working.Start();
                Loading.SetHeld(_meter, paused || _stopping);
                _estimate.Reset();
                _time = "";
                ShowState();
                PauseStateChanged?.Invoke();
            }
        }
    }
}
