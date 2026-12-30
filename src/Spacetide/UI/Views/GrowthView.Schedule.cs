using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // How often SpaceTide scans by itself, and when it does next: over the chart these scans fill.
    public partial class GrowthView
    {
        BackgroundTasks.Planned _next;
        int _planAsked;

        async void ShowPlan()
        {
            if (!IsVisible || _tree == null) return;
            int asked = ++_planAsked;
            var schedule = Settings.Current.Schedule;
            string target = _tree.FullIndex.Target;
            var next = schedule.IsOff ? null : BackgroundTasks.Covering(await BackgroundTasks.Plan(), target);
            if (asked != _planAsked) return;
            _next = next;
            string said = schedule.IsOff ? Words.Get("Scan automatically") : next?.Said ?? Words.Get("Not scheduled");
            NextScan.Content = said;
            string tip = Words.Get("How often SpaceTide scans automatically.");
            NextScan.ToolTip = next?.Why is { } why ? why + "\n" + tip : tip;
            NextScanSmall.ToolTip = said + "\n" + (string)NextScan.ToolTip;
        }

        /// <summary>How often scans are made, in a word or two.</summary>
        internal static string Often(ScanSchedule schedule) => schedule.IsOff ? Words.Get("Off") : schedule.Kind != ScheduleKind.Every ? Words.Get(schedule.Kind.ToString()) + ", " + schedule.Clock :
            schedule.Hours == 1 ? Words.Get("Every hour") : string.Format(Words.Get("Every {0} hours"), schedule.Hours);

        ContextMenu ScheduleMenu()
        {
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            var schedule = Settings.Current.Schedule;
            m.Heading(Words.Get("Scheduled scans"));
            m.Choice(Words.Get("Off"), schedule.IsOff, () => SetSchedule(0));
            foreach (int hours in new[] { 1, 6, 12, 24 })
                m.Choice(Often(new ScanSchedule { Kind = ScheduleKind.Every, Hours = hours }), schedule.Kind == ScheduleKind.Every && schedule.Hours == hours, () => SetSchedule(hours));
            // (chosen in Settings: it stays among the choices)
            if (!schedule.IsOff && schedule.Kind != ScheduleKind.Every) m.Choice(Often(schedule), true, null);
            string target = _tree?.FullIndex.Target;
            if (!schedule.IsOff && Settings.Current.ScheduleSelected && target != null && !Wsl.Touches(target))
            {
                bool on = _next != null, own = !on || ScanSet.Parts(_next.Target).Length == ScanSet.Parts(target).Length;
                m.Line();
                m.Add(string.Format(Words.Get("Include {0}"), LocationButton.Label(target)).Replace("_", "__"), async () =>
                {
                    if (on) Settings.Current.TakeOffSchedule(target);
                    else await Settings.PutOnSchedule(target);
                    BackgroundTasks.ScheduleChanged();
                }, on: on, enabled: own);   // (part of a group: that is changed in Settings)
            }
            m.Line();
            m.Add(Words.Get("Keep running in the system tray"), () =>
            {
                var s = Settings.Current;
                bool stops = s.TrayMode && s.StartInTray;
                s.TrayMode = !s.TrayMode;
                s.TrayAsked = true;
                if (!s.TrayMode) s.StartInTray = false;
                s.Save();
                BackgroundTasks.Apply(startupChanged: stops);
            }, on: Settings.Current.TrayMode, tip: Words.Get("When you close the window, SpaceTide stays by the clock and your tasks go on."));
            m.Add(Words.Get("Times and locations…"), () => _main.OpenSettings("schedule"), "IcClock");
            return menu;
        }

        /// <summary>What the chart in its form of now can be set to; its colors are chosen in Settings.</summary>
        ContextMenu ChartMenu()
        {
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            var kind = PageCharts.Of(Chart.Shape);
            var colorings = Settings.ColoringsOf(kind).ToArray();
            if (colorings.Length > 1)
            {
                var by = m.Sub(Words.Get("Color by"));
                foreach (var (name, coloring) in colorings)
                    by.Choice(name, Settings.Current.ChartColoringFor(kind) == coloring, () =>
                    {
                        Settings.Current.SetChartColoring(kind, coloring);
                        Settings.Current.Save();
                        TideLook.Tell();
                    });
            }
            foreach (var option in Settings.Current.Tide(Chart.Shape).Options(Chart.Shape))
            {
                if (option.Values == null) { m.Add(Words.Get(option.Name), () => option.Choose(option.On ? 0 : 1), on: option.On, tip: option.About == null ? null : Words.Get(option.About)); continue; }
                var values = m.Sub(Words.Get(option.Name));
                foreach (var (label, value) in option.Values) values.Choice(Words.Get(label), option.Get() == value, () => option.Choose(value));
            }
            m.Line();
            m.Add(Words.Get("Colors and theme\u2026"), () => _main.OpenChartSettings(kind), "IcSparkle");
            return menu;
        }

        async void SetSchedule(int hours)
        {
            var settings = Settings.Current;
            var was = settings.Schedule;
            settings.Schedule = new ScanSchedule { Kind = hours == 0 ? ScheduleKind.Off : ScheduleKind.Every, Hours = hours == 0 ? was.Hours : hours, Minute = was.Minute, Days = was.Days, Day = was.Day };
            if (hours > 0)
            {
                // (asked for over this chart: it is to be filled, with the location it shows)
                settings.KeepHistory = true;
                settings.Apply();
                if (settings.ScheduleSelected && _tree?.FullIndex.Target is { } target && !Wsl.Touches(target) && BackgroundTasks.Covering(await BackgroundTasks.Plan(), target) == null)
                    await Settings.PutOnSchedule(target);
            }
            BackgroundTasks.ScheduleChanged();
        }
    }
}
