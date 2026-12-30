using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Drives;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>Asks what a speed test is to do: which part of it, how often, how large its file is and on which volume.  As it
    /// opens it is the usual test, or the one that was run last.</summary>
    internal sealed class SpeedDialog
    {
        const int Everything = -1, WholeDisk = -2;
        const double Menus = 200;   // all as wide

        readonly DriveHealth _drive;
        readonly SpeedResult _known;
        readonly List<DriveVolume> _volumes;
        readonly Window _window;
        readonly TextBlock _takes = V.Text(""), _loses = V.Text("");
        readonly Button _start;
        readonly Grid _form = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(16) }, new ColumnDefinition() } };
        readonly ContentControl _size = new ContentControl { Focusable = false };
        readonly TextBlock _sizeName;
        DriveVolume _volume;
        int _what = Everything, _runs = Settings.Current.SpeedRuns;
        long _bytes = Settings.Current.SpeedBytes;

        /// <param name="known">An earlier test, which tells how much a new one writes.</param>
        internal SpeedDialog(Window owner, DriveHealth drive, List<DriveVolume> volumes, SpeedResult known, Action<DriveVolume, SpeedPlan> start)
        {
            (_drive, _volumes, _known, _volume) = (drive, volumes, known, volumes[0]);
            _window = Dialogs.NewWindow(owner, _volumes.Count == 1 ? string.Format(Words.Get("Test the speed of {0}:?"), _volume.Info.Letter) : Words.Get("Test speed"));
            _start = V.Button(Words.Get("Test speed"), (s, e) =>
            {
                (Settings.Current.SpeedRuns, Settings.Current.SpeedBytes) = (_runs, _bytes);
                Settings.Current.Save();
                _window.Close();
                start(_volume, Plan());
            }, "Primary");
            _start.IsDefault = true;
            var cancel = V.Button(Words.Get("Cancel"), (s, e) => _window.Close());
            cancel.IsCancel = true;

            var body = new List<UIElement>();
            if (drive.Verdict == HealthVerdict.Bad) body.Add(Said(V.Text(Words.Get("This drive reports that it may fail soon. Copy your files first.")), bottom: 12, ink: "DangerText"));
            if (_volumes.Count > 1)
                Ask(Words.Get("Drive"), Picker.Of("", "speed-volume", _volume, volume => { _volume = volume; ShowSizes(); Tell(); },
                    _volumes.Select(volume => (volume.Info.DisplayNameIn(Words.Get), volume)).ToArray()));
            var parts = SpeedPlan.RowsFor(drive);
            Ask(Words.Get("What to test"), Picker.Of("", "speed-what", _what, what => { _what = what; ShowSizes(); Tell(); },
                new[] { (Words.Get("Everything"), Everything) }.Concat(parts.Select(row => (Words.Get(SpeedRow.All[row].Name), row)))
                    .Concat(SpeedPlan.CanCurve(drive) ? new[] { (Words.Get("Across the whole disk"), WholeDisk) } : Array.Empty<(string, int)>()).ToArray()));
            Ask(Words.Get("Runs"), Picker.Of("", "speed-runs", _runs, runs => { _runs = runs; Tell(); },
                SpeedPlan.RunCounts.Select(runs => (runs == 1 ? Words.Get("Once") : string.Format(Words.Get("{0} times, the best counts"), runs), runs)).ToArray()));
            _sizeName = Ask(Words.Get("Test file"), _size);
            ShowSizes();
            body.Add(_form);
            body.Add(Said(_takes, top: 8));
            body.Add(Said(_loses, top: 8, ink: "Text2"));
            Tell();
            Dialogs.Fill(_window, 420, body.ToArray(), new[] { cancel, _start });
        }

        internal void Show() => Dialogs.ShowModal(_window);

        TextBlock Ask(string name, FrameworkElement choice)
        {
            int row = _form.RowDefinitions.Count;
            _form.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(bottom: 8), Foreground = V.Res("Text2") };
            choice.HorizontalAlignment = HorizontalAlignment.Right;
            choice.Margin = V.Space(bottom: 8);
            if (choice is Picker picker) Name(picker, name);
            Grid.SetRow(label, row);
            Grid.SetRow(choice, row);
            Grid.SetColumn(choice, 2);
            _form.Children.Add(label);
            _form.Children.Add(choice);
            return label;
        }

        static void Name(Picker picker, string name)
        {
            picker.KeepValueWidth(Menus);
            System.Windows.Automation.AutomationProperties.SetName(picker, name);
        }

        static TextBlock Said(TextBlock text, int top = 0, int bottom = 0, string ink = "Text")
        {
            text.TextWrapping = TextWrapping.Wrap;
            text.LineHeight = 20;
            text.Margin = V.Space(top: top, bottom: bottom);
            text.SetResourceReference(TextBlock.ForegroundProperty, ink);
            return text;
        }

        /// <summary>The sizes a tenth of the volume's free space holds.</summary>
        void ShowSizes()
        {
            long most = SpeedTest.SizeFor(_volume.Info, long.MaxValue);
            var sizes = SpeedPlan.Sizes.Where(size => size <= most).ToArray();
            long shown = sizes.Contains(_bytes) ? _bytes : sizes.Last(size => size <= Math.Max(_bytes, sizes[0]));
            var picker = Picker.Of("", "speed-size", shown, size => { _bytes = size; Tell(); }, sizes.Select(size => (Format.Bytes(size), size)).ToArray());
            Name(picker, _sizeName.Text);
            _size.Content = picker;
            _size.Visibility = _sizeName.Visibility = _what == WholeDisk ? Visibility.Collapsed : Visibility.Visible;
        }

        internal SpeedPlan Plan()
        {
            var plan = new SpeedPlan { Runs = _runs, Bytes = SpeedTest.SizeFor(_volume.Info, _bytes) };
            if (_what != Everything) plan.Rows = _what == WholeDisk ? Array.Empty<int>() : new[] { _what };
            else plan.Rows = SpeedPlan.RowsFor(_drive);
            if (_what is Everything or WholeDisk && SpeedPlan.CanCurve(_drive)) (plan.Places, plan.Disk) = (SpeedPlan.CurvePlaces, _drive.Number);
            return plan;
        }

        void Tell()
        {
            var plan = Plan();
            var (seconds, writes) = plan.Costs(_drive, _known);
            string time = seconds < 90 ? string.Format(Words.Get("{0} s"), (Math.Ceiling(seconds / 5) * 5).ToString("N0")) : string.Format(Words.Get("{0} min"), Math.Round(seconds / 60).ToString("N0"));
            _takes.Text = plan.Rows.Length == 0 ? string.Format(Words.Get("Takes about {0} and only reads."), time)
                : string.Format(Words.Get("Takes about {0} and writes about {1} to the drive. The test file is removed at the end."), time, Format.Bytes(Rounded(writes)));
            _loses.Text = string.Format(Words.Get("The test file can overwrite deleted files on {0}: for good. If you want to recover anything from this drive, do that first."), _volume.Info.Letter);
            _loses.Visibility = plan.Rows.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>One or two digits of an estimate: more would only look exact.</summary>
        static long Rounded(long bytes)
        {
            long unit = bytes >= 10L << 30 ? 1L << 30 : bytes >= 1L << 30 ? 1L << 29 : 1L << 26;
            return Math.Max(unit, (bytes + unit / 2) / unit * unit);
        }
    }
}
