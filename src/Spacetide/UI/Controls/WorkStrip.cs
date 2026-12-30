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
    /// <summary>
    /// What a tool does right now, over the whole width at the foot of its page, as a running scan has it: how far it is, what it
    /// does, for how long already, and Pause and Stop at the end.
    /// </summary>
    public sealed class WorkStrip : Border
    {
        readonly ProgressBar _meter = new ProgressBar { Maximum = 1 };
        readonly Control _turning = new Control { Width = 14, Height = 14 };
        readonly Path _still = new Path { Visibility = Visibility.Collapsed };
        readonly ContentControl _paused = new ContentControl { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 8, 0) };
        readonly TextBlock _share = Words12(true), _title = Words12(true), _what = Words12(false), _facts = Words12(true), _note = Words12(false), _left;
        readonly Took _time = new Took { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        readonly ToggleButton _pauseButton = new ToggleButton();
        readonly Button _stopButton = new Button { Margin = new Thickness(6, 0, 0, 0) };
        readonly OneLine _details;
        readonly DockPanel _row;
        readonly DispatcherTimer _tick;
        readonly ProgressEstimate _estimate = new ProgressEstimate();
        readonly Stopwatch _clock = new Stopwatch();
        Action _stop;
        WorkPause _pause;
        bool _stopping;

        static TextBlock Words12(bool strong)
        {
            var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 14, 0) };
            text.SetResourceReference(TextBlock.ForegroundProperty, strong ? "Text" : "Text2");
            return text;
        }

        public WorkStrip()
        {
            Visibility = Visibility.Collapsed;
            SetResourceReference(StyleProperty, "ScanStrip");
            SetResourceReference(BorderBrushProperty, "SectionLine");
            BorderThickness = new Thickness(0, Pane.Line, 0, 0);
            _turning.SetResourceReference(StyleProperty, "TaskIndicator");
            _still.SetResourceReference(StyleProperty, "TaskPausedMark");
            _paused.SetResourceReference(StyleProperty, "PausedBadge");
            _pauseButton.SetResourceReference(StyleProperty, "TaskPauseToggle");
            _stopButton.SetResourceReference(StyleProperty, "TaskStopButton");
            _share.FontWeight = _title.FontWeight = FontWeights.SemiBold;
            _left = V.Text("", "Caption");
            _left.VerticalAlignment = VerticalAlignment.Center;
            _left.Margin = V.Space(right: 14);
            foreach (var (part, drop) in new (UIElement, int)[] { (_what, 1), (_note, 2), (_time, 1) }) OneLine.SetDrop(part, drop);
            var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(left: 16), Children = { _left, _pauseButton, _stopButton } };
            var sign = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(right: 10), Children = { _turning, _still } };
            DockPanel.SetDock(end, Dock.Right);
            _details = new OneLine { MinHeight = 18, Children = { _facts, _time, _note } };
            var lines = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children = { new OneLine { MinHeight = 21, Children = { _title, _share, _paused, _what } }, _details },
            };
            _row = new DockPanel { Margin = V.Space(12, 7, 8, 7), Children = { end, sign, lines } };
            Child = new StackPanel { Children = { _meter, _row } };
            _pauseButton.Click += (s, e) => _pause?.Set(_pauseButton.IsChecked == true);
            _stopButton.Click += (s, e) =>
            {
                _stop?.Invoke();
                _pause?.Set(false);   // (a paused job carries on only as far as its next check of the stop)
            };
            _tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _tick.Tick += (s, e) => ShowTime();
            Unloaded += (s, e) => _tick.Stop();
            Loaded += (s, e) => { if (Running) _tick.Start(); };
        }

        internal bool Running { get; private set; }

        bool _words;

        /// <summary>Page-wide controls have room for words. Compact file panels use icons.</summary>
        internal void UseWords()
        {
            _words = true;
            SetResourceReference(HeightProperty, "StripHeight");
            _row.Margin = V.Space(21, 0, 9, 0);
            _pauseButton.SetResourceReference(StyleProperty, "TaskPauseWord");
            _stopButton.SetResourceReference(StyleProperty, "TaskStopWord");
            _stopButton.Content = Words.Get("Stop");
        }

        // In a small file panel keep the name and both controls. The sign shows Pause even without its badge.
        internal void Fit(Size room)
        {
            _title.ToolTip = _title.Text;
            _left.Visibility = room.Width < 440 ? Visibility.Collapsed : Visibility.Visible;
            OneLine.SetDrop(_paused, room.Width < 350 ? 3 : 0);
            OneLine.SetDrop(_share, room.Width < 290 ? 2 : 0);
            bool low = room.Height < 110;
            _details.Visibility = low ? Visibility.Collapsed : Visibility.Visible;
            _row.Margin = low ? V.Space(6, 2, 6, 2) : V.Space(12, 7, 8, 7);
        }

        /// <param name="title">What runs, in two or three words.</param>
        /// <param name="noPause">Why it cannot pause, where it cannot.</param>
        internal void Begin(string title, Action stop, WorkPause pause = null, string noPause = null)
        {
            Watch(pause);
            (_stop, _stopping, Running) = (stop, false, true);
            _title.Text = title;
            _pauseButton.IsEnabled = pause != null;
            _pauseButton.Visibility = pause == null && noPause == null ? Visibility.Collapsed : Visibility.Visible;
            ToolTipService.SetShowOnDisabled(_pauseButton, true);
            if (pause == null) _pauseButton.ToolTip = noPause;
            else _pauseButton.ClearValue(ToolTipProperty);
            _stopButton.IsEnabled = true;
            _stopButton.ToolTip = string.Format(Words.Get("Stop {0}"), title);
            AutomationProperties.SetName(_stopButton, (string)_stopButton.ToolTip);
            AutomationProperties.SetName(_meter, title);
            _estimate.Reset();
            _clock.Restart();
            Report(null, -1);
            ShowPaused();
            Visibility = Visibility.Visible;
            _tick.Start();
        }

        /// <param name="share">How much of it is done, 0 to 1; less than 0 while nobody knows.</param>
        /// <param name="facts">Under it: what came of it so far.</param>
        internal void Report(string what, double share, string facts = null, string note = null)
        {
            _what.Text = _stopping ? Words.Get("Stopping…") : what ?? "";
            _facts.Text = facts ?? "";
            _note.Text = note ?? "";
            _facts.Visibility = _facts.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            _meter.IsIndeterminate = share < 0;
            _meter.Value = Math.Max(0, Math.Min(1, share));
            _share.Text = share < 0 ? "" : Format.Done(_meter.Value);
            _share.Visibility = share < 0 ? Visibility.Collapsed : Visibility.Visible;
            _left.Text = _estimate.Update(share, _stopping || _pause?.Paused == true);
            ShowTime();
        }

        internal void Stopping()
        {
            _stopping = true;
            _stopButton.IsEnabled = _pauseButton.IsEnabled = false;
            _what.Text = Words.Get("Stopping…");
            _left.Text = "";
            Loading.SetHeld(_meter, true);
        }

        /// <summary>All of it is done: it says so for as long as it stays.</summary>
        internal void Finished()
        {
            Running = false;
            Watch(null);
            _tick.Stop();
            _clock.Stop();
            _pauseButton.Visibility = _stopButton.Visibility = Visibility.Hidden;   // (nothing beside them moves)
            _turning.Visibility = _paused.Visibility = Visibility.Collapsed;
            (_still.Data, _still.Stretch, _still.Visibility) = (Visuals.Icon("IcCheck"), System.Windows.Media.Stretch.Uniform, Visibility.Visible);
            _still.SetResourceReference(Shape.FillProperty, "Success");
            Loading.SetHeld(_meter, true);
            Report(Words.Get("Done"), 1, _facts.Text);
        }

        internal void End()
        {
            Running = false;
            Watch(null);
            _tick.Stop();
            _clock.Reset();
            Loading.SetHeld(_meter, false);
            Visibility = Visibility.Collapsed;
        }

        void ShowTime()
        {
            var time = _clock.Elapsed - (_pause?.Held ?? TimeSpan.Zero);
            _time.Text = time.TotalSeconds < 60 ? string.Format(Words.Get("{0} s"), (int)time.TotalSeconds) : Format.Duration(time);
        }

        void Watch(WorkPause pause)
        {
            if (_pause != null) _pause.Changed -= PauseChanged;
            _pause = pause;
            if (_pause != null) _pause.Changed += PauseChanged;
        }

        void PauseChanged() => Dispatcher.BeginInvoke(new Action(ShowPaused));

        void ShowPaused()
        {
            if (!Running) return;
            bool paused = _pause?.Paused == true;
            _pauseButton.IsChecked = paused;
            string label = string.Format(Words.Get(paused ? "Resume {0}" : "Pause {0}"), _title.Text);
            _pauseButton.Content = _words ? Words.Get(paused ? "Resume" : "Pause") : label;
            AutomationProperties.SetName(_pauseButton, label);
            _turning.Visibility = paused ? Visibility.Hidden : Visibility.Visible;
            _still.Visibility = _paused.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
            Loading.SetHeld(_meter, paused || _stopping);
            _estimate.Reset();
            _left.Text = "";
        }

#if TESTS
        internal void PauseForRender() => _pause.Set(true);
#endif
    }
}
