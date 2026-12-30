using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The icon in the notification area: its menu and its tip.
    public static partial class BackgroundTasks
    {
        /// <summary>One thing the icon tells of: a drive and how full it is, or work and how far it is.</summary>
        internal sealed class Fact
        {
            internal string Icon, Name, Figure = "", Detail;
            /// <summary>How full or how far, from 0 to 1; null for no bar, below 0 while it is not known.</summary>
            internal double? Share;
            internal bool Working, Low;
        }

        static ContextMenu _menu;
        static DateTime _tipAt;

        static void ShowMenu(Point at)
        {
            if (_menu != null) _menu.IsOpen = false;   // one at a time, where the pointer is now
            var menu = _menu = new ContextMenu
            {
                Placement = PlacementMode.AbsolutePoint,
                PlacementRectangle = new Rect(at, new Size()),   // in the screen's pixels, as the icon gives it, whatever the scale of that screen
            };
            var facts = Facts();
            Fill(menu, facts);
            // What runs is followed while the menu is open; once something else runs, the menu offers what can be done with that.
            string Which(List<Fact> of) => string.Join("\n", of.Select(fact => fact.Name)) + AllPaused;
            var follow = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
            string shown = Which(facts);
            follow.Tick += (s, e) =>
            {
                bool worked = facts[0].Working;
                var running = Running();
                if (running.Count == 0 && !worked) return;
                facts = running.Count > 0 ? running : Facts();
                if (shown != (shown = Which(facts))) Fill(menu, facts);
                else
                    for (int i = 0; i < facts.Count; i++) ((FactLine)((Panel)((MenuItem)menu.Items[0]).Header).Children[i]).Show(facts[i]);
            };
            menu.Closed += (s, e) => follow.Stop();
            follow.Start();
            // (the icon belongs to the taskbar, which has the keys until this program is in front: only then does the menu have them, and
            // is told of a click elsewhere)
            _tray?.ComeToFront();
            menu.IsOpen = true;
        }

        /// <summary>
        /// What the menu tells of and offers: the drive kept an eye on, or what runs now; the window and the pages people
        /// come for; the checks; then Settings and Exit.
        /// </summary>
        internal static void Fill(ContextMenu menu, List<Fact> facts)
        {
            menu.Items.Clear();
            var head = new StackPanel { Width = 268 };   // (one width, whatever it says next)
            foreach (var fact in facts)
            {
                var line = new FactLine { Margin = V.Space(top: head.Children.Count > 0 ? 10 : 0) };
                line.Show(fact);
                head.Children.Add(line);
            }
            menu.Items.Add(new MenuItem { Header = head, Style = V.StyleOf("MenuHead") });
            var entries = new PageMenu(menu.Items);
            entries.Line();
            entries.Add(Words.Get("Open SpaceTide"), () => ShowMain(), "IcLogo").FontWeight = FontWeights.SemiBold;
            entries.Add(Words.Get("Search"), () => ShowMain("search"), "IcSearch");
            entries.Add(Words.Get("Disk changes"), () => ShowMain("changes"), "IcHistory");
            entries.Add(Words.Get("Cleanup"), () => ShowMain("clean"), "IcBroom");
            entries.Line();
            if (Checks().Count > 0)
            {
                bool paused = AllPaused;
                // (these signs fill their square, the others of a menu do not)
                void Sign(MenuItem entry, string icon) => entry.Icon = new Border { Child = V.Icon(icon, 11, V.Res("Text2")), Width = 14 };
                Sign(entries.Add(Words.Get(paused ? "Resume" : "Pause"), () => { foreach (var check in Checks()) check.Progress.Pause.Set(!paused); }), paused ? "IcTaskPlay" : "IcTaskPause");
                Sign(entries.Add(Words.Get("Stop"), StopChecks), "IcTaskStop");
            }
            // (it waits for nothing: while something runs or is scanned it could not begin)
            else entries.Add(Words.Get("Check now"), CheckNow, "IcRefresh", enabled: !_checking && !facts[0].Working && facts[0].Detail != null && Main?.Works != true);
            entries.Add(Words.Get("Scheduled scans…"), () => ShowMain("settings", settingsCategory: "schedule"), "IcClock");
            entries.Line();
            entries.Add(Words.Get("Settings"), () => ShowMain("settings"), "IcCog");
            entries.Add(Words.Get("Exit"), Quit, "IcClose");
        }

        static MainWindow Main => Application.Current?.MainWindow is MainWindow window && !window.IsClosed ? window : null;

        // (the whole path of a folder has no room, and its end is what tells it from others)
        static string Short(string target) => ScanSet.IsSet(target) ? Words.Label(target) : ScanSet.ShortName(target);

        static List<Fact> Facts()
        {
            var facts = Running();
            if (facts.Count > 0) return facts;
            // asked away from the window and waited for a moment only: a network drive whose server is off held the menu up
            // until Windows gave up on it (only its name is said then)
            var ask = Task.Run(Kept);
            try { if (ask.Wait(300)) return new List<Fact> { ask.Result }; } catch (AggregateException) { }
            return new List<Fact> { new Fact { Icon = "IcDrive", Name = Short(Settings.Current.LastScan), Detail = "" } };
        }

        static bool AllPaused => Checks() is { Count: > 0 } checks && checks.All(check => check.Progress.Pause.Paused);

        /// <summary>What runs now: a check, and the tasks a closed window left running.</summary>
        static List<Fact> Running()
        {
            var facts = new List<Fact>();
            foreach (var (target, progress) in Checks())
                facts.Add(new Fact
                {
                    Icon = "IcRefresh", Name = string.Format(Words.Get("Checking {0}"), Short(target)), Figure = progress.Pause.Paused ? Words.Get("Paused") : progress.Fraction < 0 ? "" : Format.Percent(progress.Fraction, 0),
                    Share = progress.Fraction, Detail = ScanProgress.Said(progress.Phase, Words.Get), Working = true,
                });
            foreach (var task in Main?.Tasks ?? Enumerable.Empty<Controls.ToolActivity>())
                facts.Add(new Fact { Icon = "IcCog", Name = task.Title, Figure = task.Paused ? Words.Get("Paused") : task.Percent, Share = task.Meter.IsIndeterminate ? -1 : task.Fraction, Detail = task.Now, Working = true });
            return facts;
        }

        /// <summary>The last scan: how full its drive is, when it was checked and when it will be again.</summary>
        static Fact Kept()
        {
            var info = LastSaved();
            if (info == null) return new Fact { Icon = "IcDrive", Name = Words.Get("Nothing scanned yet") };
            var fact = new Fact { Icon = info.IsSet ? "IcDrive" : "IcFolder", Name = Short(info.Target), Detail = string.Format(Words.Get("Last checked {0}"), Words.Age(info.CheckedAt.ToUniversalTime().ToFileTimeUtc())) };
            var schedule = Settings.Current.Schedule;
            var now = DateTime.Now;
            var next = schedule.IsOff ? null : Watched().Min(watched => NextCheck(watched, now));
            if (schedule.IsOff) fact.Detail += "\n" + Words.Get("No scheduled scans");
            else if (next > now) fact.Detail += "\n" + string.Format(Words.Get("Next check: {0}"), When(next.Value, now));
            if (info.IsSet || Wsl.Touches(info.Target)) return fact;   // (a Linux distro is not asked how full it is: asking would start it)
            var drive = VolumeInfo.ForPath(info.VolumeRoot.Length > 0 ? info.VolumeRoot : info.RootPath);
            if (drive == null || drive.TotalBytes <= 0) return fact;
            bool whole = SameTarget(info.Target, drive.Root);
            if (!whole)
            {
                fact.Detail = string.Format(Words.Get("{0} free on {1}"), Format.Bytes(drive.FreeBytes), drive.Root.TrimEnd('\\')) + "\n" + fact.Detail;
                return fact;
            }
            fact.Figure = string.Format(Words.Get("{0} free"), Format.Bytes(drive.FreeBytes));
            (fact.Icon, fact.Name) = ("IcDrive", drive.DisplayNameIn(Words.Get));
            fact.Share = drive.UsedBytes / (double)drive.TotalBytes;
            fact.Low = drive.AlmostFull;
            return fact;
        }

        internal static string When(DateTime at, DateTime now) =>
            at.Date == now.Date ? Format.Clock(at) : at - now < TimeSpan.FromDays(6) ? at.ToString("ddd", CultureInfo.CurrentCulture) + ", " + Format.Clock(at) : Format.Moment(at);

        sealed class FactLine : StackPanel
        {
            readonly System.Windows.Shapes.Path _icon = V.Icon("IcDrive", 14, V.Res("Text2"));
            readonly TextBlock _name = V.Text("", weight: FontWeights.SemiBold), _figure = V.Text("", brush: V.Res("Text2"));
            readonly ProgressBar _bar = new ProgressBar { Maximum = 1, Margin = V.Space(top: 8), Focusable = false };
            readonly StackPanel _details = new StackPanel { Margin = V.Space(top: 6) };

            internal FactLine()
            {
                _icon.Margin = V.Space(1, 1, 11, -1);   // over the signs of the entries
                _figure.Margin = V.Space(left: 14);
                DockPanel.SetDock(_figure, Dock.Right);
                _bar.SetResourceReference(Control.BackgroundProperty, "BorderBrush");
                Children.Add(new DockPanel { Children = { _figure, _icon, _name } });
                Children.Add(_bar);
                Children.Add(_details);
            }

            internal void Show(Fact fact)
            {
                _icon.Data = Visuals.Icon(fact.Icon);
                _name.Text = fact.Name;
                _figure.Text = fact.Figure;
                _figure.Foreground = V.Res(fact.Low ? "Text" : "Text2");
                _bar.Visibility = fact.Share == null ? Visibility.Collapsed : Visibility.Visible;
                if (!fact.Working)
                {
                    // (how full a drive is does not move, whatever sign was chosen for work)
                    _bar.Template = (ControlTemplate)Application.Current.FindResource("StillProgress");
                    _bar.Foreground = V.Res(fact.Low ? "Warning" : "Muted");
                }
                _bar.IsIndeterminate = fact.Share < 0;
                _bar.Value = Math.Max(0, fact.Share ?? 0);
                string[] details = string.IsNullOrEmpty(fact.Detail) ? Array.Empty<string>() : fact.Detail.Split('\n');
                while (_details.Children.Count < details.Length) _details.Children.Add(V.Text("", "Caption"));
                for (int i = 0; i < _details.Children.Count; i++) ((TextBlock)_details.Children[i]).Text = i < details.Length ? details[i] : "";
                _details.Visibility = details.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                AutomationProperties.SetName(this, fact.Name + ", " + fact.Figure);
            }
        }

#if TESTS
        internal static bool HasIcon => _tray != null;
        internal static IntPtr TrayWindow => _tray.Handle;
        internal static string Tip => _tray.Tip;
        internal static ContextMenu OpenMenu => _menu?.IsOpen == true ? _menu : null;

        /// <summary>What the head says in a picture: "checking", "paused", "tasks", "low", "folder", "none", or a drive.</summary>
        internal static List<Fact> FactsForPicture(string state)
        {
            string kept = string.Format(Words.Get("Last checked {0}"), Words.Age(DateTime.UtcNow.AddMinutes(-22).ToFileTimeUtc())), drive = "Windows (C:)";
            kept += "\n" + (state == "low" ? Words.Get("No scheduled scans") : string.Format(Words.Get("Next check: {0}"), When(new DateTime(2026, 12, 24, 2, 0, 0), new DateTime(2026, 12, 23, 22, 0, 0))));
            if (state == "checking" || state == "paused")
            {
                var progress = new ScanProgress { Pause = new WorkPause(), Phase = "Reading folders", BytesRead = 42, BytesToRead = 100 };
                progress.Pause.Set(state == "paused");
                _runs.Clear();
                _runs.Add(new Run { Info = new ScanCache.Info { RootPath = @"C:\" }, Progress = progress });
                return Running();
            }
            Fact Task(string name, double share, string now) => new Fact { Icon = "IcCog", Name = name, Figure = Format.Done(share), Share = share, Detail = now, Working = true };
            return state == "tasks" ? new List<Fact> { Task(string.Format(Words.Get("Copy {0}"), "Photos 2024"), 0.63, "18.2 GB / 28.9 GB"), Task(Words.Get("Duplicates"), -1, Words.Get("Checking files")) }
                : new List<Fact> { state == "none" ? new Fact { Icon = "IcDrive", Name = Words.Get("Nothing scanned yet") }
                    : state == "folder" ? new Fact { Icon = "IcFolder", Name = "A folder with quite a long name of its own", Detail = string.Format(Words.Get("{0} free on {1}"), "461 GB", "D:") + "\n" + kept }
                    : new Fact { Icon = "IcDrive", Name = drive, Figure = string.Format(Words.Get("{0} free"), state == "low" ? "31.4 GB" : "461 GB"), Share = state == "low" ? 0.95 : 0.51, Low = state == "low", Detail = kept } };
        }
#endif

        // ------------------------------------------------------------------ the tip

        /// <summary>The icon's tip.  Worked out away from the window: a network drive whose server is off held up the window (at
        /// start, too) until Windows gave up on it.</summary>
        public static async void UpdateTip()
        {
            if (_tray == null) return;
            _tipAt = DateTime.Now;
            var facts = Running();
            try { if (facts.Count == 0) facts.Add(await Task.Run(Kept)); } catch { return; }
            _tray?.SetTip(string.Join("\n", new[] { "SpaceTide" }.Concat(facts.Select(fact =>
                fact.Name + (fact.Figure.Length > 0 ? ": " + fact.Figure : "") + (fact.Working || fact.Detail == null ? "" : "\n" + fact.Detail)))));
        }

        /// <summary>The pointer is on the icon: "Last checked 5 min ago" is only true for so long.</summary>
        static void Hovered()
        {
            if ((DateTime.Now - _tipAt).Duration() > TimeSpan.FromSeconds(_checking ? 2 : 20)) UpdateTip();
        }
    }
}
