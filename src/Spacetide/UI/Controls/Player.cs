using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>A sound or a film in the details: its picture, and what plays it in place.  The file is opened by Play, and closed again
    /// at its end or once something is to be done with it.</summary>
    internal sealed class Player : DockPanel
    {
        readonly string _path;
        readonly UIElement _still;
        readonly Grid _screen = new Grid();
        readonly Button _play;
        readonly System.Windows.Shapes.Path _sign;
        readonly Slider _at = new Slider { Maximum = 1, IsEnabled = false, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(8, 0, 10, 0) };
        readonly TextBlock _time = V.Text("");
        readonly DispatcherTimer _clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        MediaElement _media;
        bool _telling;

        /// <summary>Opened, and not at its end yet.</summary>
        internal bool Busy => _media != null;
        internal bool Playing { get; private set; }

        internal Player(string path, UIElement still)
        {
            (_path, _still) = (path, still);
            FlowDirection = FlowDirection.LeftToRight;
            _sign = V.Icon("IcPlay", 13, V.Res("Text"));
            _play = new Button { Style = V.StyleOf("IconButton"), Content = _sign, Width = 30, Height = 28 };
            _play.SetResourceReference(BackgroundProperty, "Elevated");
            _play.Click += (s, e) => Turn();
            _time.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(_at, Words.Get("Position"));
            _at.ValueChanged += (s, e) =>
            {
                if (_telling || _media == null) return;
                _media.Position = TimeSpan.FromSeconds(_at.Value);
                Tell();
            };
            _clock.Tick += (s, e) => Tell();
            var bar = new DockPanel { Margin = V.Space(top: 10) };
            SetDock(_play, Dock.Left);
            SetDock(_time, Dock.Right);
            bar.Children.Add(_play);
            bar.Children.Add(_time);
            bar.Children.Add(_at);
            SetDock(bar, Dock.Bottom);
            _screen.Children.Add(still);
            Children.Add(bar);
            Children.Add(_screen);
            Say();
            Unloaded += (s, e) => LetGo();
        }

        internal void Turn()
        {
            if (_media == null)
            {
                _media = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true, Volume = App.Unattended ? 0 : 1, StretchDirection = StretchDirection.DownOnly };
                _media.MediaOpened += (s, e) =>
                {
                    if (_media == null) return;
                    _still.Visibility = _media.HasVideo ? Visibility.Hidden : Visibility.Visible;
                    if (_media.NaturalDuration.HasTimeSpan) _at.Maximum = Math.Max(.1, _media.NaturalDuration.TimeSpan.TotalSeconds);
                    _at.IsEnabled = _media.NaturalDuration.HasTimeSpan;
                    Tell();
                };
                _media.MediaEnded += (s, e) => LetGo();
                _media.MediaFailed += (s, e) => Failed();
                _screen.Children.Add(_media);
                try { _media.Source = new Uri(_path); }
                catch (Exception ex) when (ex is UriFormatException or InvalidWmpVersionException or System.Runtime.InteropServices.COMException) { Failed(); return; }
            }
            Playing = !Playing;
            if (Playing) _media.Play();
            else _media.Pause();
            _clock.IsEnabled = Playing;
            Say();
        }

        void Failed()
        {
            LetGo();
            _play.IsEnabled = false;
            _time.Text = Words.Get("Windows cannot play this file here.");
        }

        /// <summary>The file is free again, and its picture back.</summary>
        internal void LetGo()
        {
            if (_media == null) return;
            var media = _media;
            _media = null;
            Playing = false;
            _clock.Stop();
            media.Close();
            _screen.Children.Remove(media);
            _still.Visibility = Visibility.Visible;
            _time.Text = "";
            _at.Value = 0;
            _at.IsEnabled = false;
            Say();
        }

        void Say()
        {
            _sign.SetResourceReference(System.Windows.Shapes.Path.DataProperty, Playing ? "IcTaskPause" : "IcPlay");
            string does = Words.Get(Playing ? "Pause" : "Play");
            _play.ToolTip = does;
            AutomationProperties.SetName(_play, does);
        }

        void Tell()
        {
            if (_media == null) return;
            _telling = true;
            if (!_at.IsMouseCaptureWithin) _at.Value = _media.Position.TotalSeconds;
            _telling = false;
            _time.Text = Clock(_at.Value) + (_at.IsEnabled ? " / " + Clock(_at.Maximum) : "");
        }

        static string Clock(double seconds) => TimeSpan.FromSeconds(Math.Floor(seconds)).ToString(seconds < 3600 ? @"m\:ss" : @"h\:mm\:ss");
    }
}
