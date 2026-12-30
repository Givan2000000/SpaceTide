using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        FrameworkElement IconChoice() => Row("Show tray icon", "The icon stays by the clock as long as SpaceTide runs.",
            Toggle(S.TrayMode || S.ShowTrayIcon, v =>
            {
                bool stopStartup = !v && S.StartInTray;
                S.ShowTrayIcon = v;
                if (!v) S.TrayMode = S.StartInTray = false;   // (without it nobody gets back to a SpaceTide that has no window)
                BackgroundTasks.Apply(startupChanged: stopStartup);
                Dispatcher.BeginInvoke(new Action(Rebuild));
            }));

        // (these two are also with the schedule, which needs them: it says there what they are for)
        FrameworkElement TrayChoice(string about = null) => Row("Keep running in the system tray",
            about ?? "When you close the window, SpaceTide stays by the clock and your tasks go on.",
            Toggle(S.TrayMode, v =>
            {
                bool stopStartup = !v && S.StartInTray;
                S.TrayMode = v;
                S.ShowTrayIcon |= v;
                S.TrayAsked = true;   // chosen here: the first close does not ask
                if (!v) S.StartInTray = false;
                BackgroundTasks.Apply(startupChanged: stopStartup);
                Dispatcher.BeginInvoke(new Action(Rebuild));   // the rows that depend on it
            }));

        FrameworkElement SignInChoice(string about = null) => Row("Start in the tray at sign-in",
            about ?? "Starts with Windows, without opening the window.",
            Toggle(S.StartInTray, v =>
            {
                S.StartInTray = v;
                if (v) S.TrayMode = S.TrayAsked = S.ShowTrayIcon = true;
                Dispatcher.BeginInvoke(new Action(Rebuild));   // what is said under it
                BackgroundTasks.Apply(startupChanged: true);
            }));

        /// <summary>General: what happens at startup, work in the background and the notification area, File
        /// Explorer's shortcut, and putting every preference back as it was at first.</summary>
        void AddGeneral(Panel page)
        {
            var languages = new (string Label, string Code)[Words.Languages.Length + 1];
            languages[0] = (Words.Get("Use Windows display language"), "");
            Array.Copy(Words.Languages, 0, languages, 1, Words.Languages.Length);
            // Another language than the one shown offers to restart into it at once.
            var restart = V.Button(Words.Get("Restart now"), (s, e) => _main.Restart());
            restart.Margin = new Thickness(0, 0, 8, 0);
            System.Windows.Automation.AutomationProperties.SetAutomationId(restart, "settings-language-restart");
            void OfferRestart()
            {
                string chosen = Words.Resolve(S.DisplayLanguage, System.Globalization.CultureInfo.CurrentUICulture,
                    System.Globalization.CultureInfo.InstalledUICulture);
                restart.Visibility = chosen == Words.Code ? Visibility.Collapsed : Visibility.Visible;
            }
            OfferRestart();
            var language = Picker.Of("", "settings-language", S.DisplayLanguage, code =>
            {
                S.DisplayLanguage = code;
                S.Save();
                OfferRestart();
                System.Threading.Tasks.Task.Run(() => Words.Prepare(code));
            }, languages);
            page.Children.Add(Section("Language and region",
                Row("Display language", "Restart SpaceTide to use the new language.",
                    new StackPanel { Orientation = Orientation.Horizontal, Children = { restart, language } }),
                RegionRow(language)));

            page.Children.Add(Section("Startup",
                Row("Start page", "The first page you see.",
                    Choice("start-page", S.StartPage, v => S.StartPage = v, _main.StartPages())),
                Row("Save and reopen scans", "Pick up where you left off next time.",
                    Toggle(S.ReopenLastScan, v =>
                    {
                        S.ReopenLastScan = v;
                        Dispatcher.BeginInvoke(new Action(Rebuild));
                    })),
                !S.ReopenLastScan ? null : Row("Suggest scans",
                    "A small card tells you when a drive has no scan yet, as searching it takes longer.",
                    Toggle(S.AskToScan, v => S.AskToScan = v)),
                !S.ReopenLastScan ? null : Row("Refresh on startup",
                    "Brings your last scan up to date when SpaceTide opens.",
                    Toggle(S.UpdateAtStart != StartUpdate.Off, v =>
                    {
                        S.UpdateAtStart = v ? StartUpdate.Background : StartUpdate.Off;
                        Dispatcher.BeginInvoke(new Action(Rebuild));
                    })),
                !S.ReopenLastScan || S.UpdateAtStart == StartUpdate.Off ? null : Row("Show startup scan progress",
                    "Turn this off to look around while it updates.",
                    Toggle(S.UpdateAtStart == StartUpdate.Visible, v => S.UpdateAtStart = v ? StartUpdate.Visible : StartUpdate.Background)),
                Row("Always start as administrator", "Scans are fastest this way. Windows asks for your OK each time.",
                    Toggle(S.AlwaysAdmin, v => { S.AlwaysAdmin = v; _main.RefreshStartupReminder(); })),
                Row("Fast scan reminder", "Tells you when your scans could be faster.",
                    Toggle(!S.HideAdminNotice, v => S.HideAdminNotice = !v))));

            page.Children.Add(Section("Background work",
                Row("Tasks at once", "Auto runs tasks side by side unless they need the same files.",
                    Choice("workmode", S.TasksAtOnce, v =>
                    {
                        S.TasksAtOnce = v;
                        _main.ApplyWorkMode();
                    }, Settings.TasksChoices)),
                IconChoice(),
                TrayChoice(),
                !S.TrayMode ? null : SignInChoice(),
                Row("Show scans on the icon", S.Animation == TaskAnimation.Still ? "SpaceTide's icon has a green dot while a scan runs."
                        : "While a scan runs, a green ring turns in the icon by the clock, and the taskbar button has a green dot.",
                    Toggle(S.ScanSign, v =>
                    {
                        S.ScanSign = v;
                        BackgroundTasks.ShowWorking();
                    }))));

            AddAlerts(page);
            AddUpdates(page);
            var reset = V.Button(Words.Get("Restore defaults"), (s, e) => RestoreDefaults());
            page.Children.Add(Section("Reset",
                Row("Restore default settings", "Your scans, history, ignore list and own colors are kept.", reset)));
        }

        static (string, int) Share(int percent) => (Format.Percent(percent / 100.0, 0), percent);

        Picker _region;

        /// <summary>The regional format: Windows' own unless another is chosen.  A choice is used at once, everywhere.</summary>
        FrameworkElement RegionRow(Picker language)
        {
            string follow = Words.Get("Use Windows regional format");
            var shown = CultureInfo.CurrentCulture;
            _region = Picker.OfMany(S.RegionalFormat, S.RegionalFormat.Length == 0 ? follow : Region.Whole(shown.NativeName),
                Words.Get("Filter by name"), () =>
                {
                    Picker.Entry Entry(string value, string label, CultureInfo culture) => new Picker.Entry(value, label,
                        () => Region.Whole(DateTime.Now.ToString("g", culture), culture), string.Join(" ", label, culture.NativeName, culture.EnglishName, culture.DisplayName, culture.Name));
                    var windows = Region.OfWindows();
                    return CultureInfo.GetCultures(CultureTypes.SpecificCultures).Where(culture => culture.Name.Length > 0)
                        .OrderBy(culture => culture.NativeName, StringComparer.InvariantCultureIgnoreCase)
                        .Select(culture => Entry(culture.Name, Region.Whole(culture.NativeName, culture), culture)).Prepend(Entry("", follow, windows)).ToArray();
                }, name =>
                {
                    S.RegionalFormat = name;
                    S.Save();
                    Region.Use(name);
                    _main.FormatsChanged();
                    // (this page was made anew)
                    Dispatcher.BeginInvoke(new Action(() => _region.FocusButton()), DispatcherPriority.Input);
                });
            language.Fits = new[] { follow };
            _region.Fits = language.Choices.Select(choice => (string)choice.Content).Append(follow);
            return Row("Regional format", "How dates, times and numbers look.", _region);
        }

        /// <summary>The commands in File Explorer's menu name another copy of SpaceTide: which one, whether it is still there, and one button
        /// that gives them to this copy.</summary>
        FrameworkElement OtherScanRow(string exe)
        {
            string folder = System.IO.Path.GetDirectoryName(exe);
            // (the drive it is on may be off: the page does not wait for that)
            string name = Core.Drives.DriveQuestion<string>.Ask("copy " + exe, _ => !System.IO.File.Exists(exe) ? "" :
                Version.TryParse(System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileVersion, out var version) ? "SpaceTide " + Short(version) : "SpaceTide")
                .InTime(Core.Drives.DriveQuestion<string>.OnScreen) ?? "SpaceTide";
            bool there = name != "";
            return Row("SpaceTide… in the right-click menu", there
                ? string.Format(Words.Get("These commands open another copy: {0} in {1}."), name, folder)
                : string.Format(Words.Get("These commands belong to a copy of SpaceTide that is no longer in {0}. They do nothing until you repair them."), folder),
                V.Button(Words.Get(there ? UseThisCopy : "Repair"), (s, e) => CommandsChanged(ShellIntegration.SetEnabled(true))));
        }

        FrameworkElement ExplorerRow(string title, string about, ShellIntegration.MenuState state, Func<bool, string> change)
        {
            var menu = Toggle(state == ShellIntegration.MenuState.On, on => CommandsChanged(change(on)));
            menu.IsEnabled = state != ShellIntegration.MenuState.Unavailable;
            return Row(title, !menu.IsEnabled ? "Could not check the File Explorer commands." :
                state == ShellIntegration.MenuState.Partial ? "Some commands are missing or disabled. Turn on to restore them." : about, menu);
        }

        void CheckExplorerCommands(object sender, EventArgs e)
        {
            if (IsVisible && (_searched || _shown == "explorer") && (_scanShortcuts != ShellIntegration.ScanStatus || !PasteCommandsCurrent)) Build();
        }

        void CommandsChanged(string problem)
        {
            if (problem != null) _main.Toast(CopyStatus.Sentence(problem), kind: NoteKind.Failure);
            Dispatcher.BeginInvoke(new Action(Rebuild));
        }

        void RestoreDefaults()
        {
            bool pasting = !Settings.Disabled && ExplorerPaste.Enabled(ExplorerPaste.Status);
            string about = Words.Get("Reset app preferences, including the theme, scan schedule and how many tasks run at once. The ignore list, saved locations, results, search history, chart presets and the File Explorer shortcut are kept.");
            foreach (string gone in new[] { pasting ? "Copy and move in File Explorer" : null, S.FollowChanges ? "Track changes while SpaceTide is closed" : null })
                if (gone != null) about += "\n" + string.Format(Words.Get("Also turned off: {0}"), Words.Get(gone));
            if (!Dialogs.Confirm(Window.GetWindow(this), Words.Get("Restore default settings?"), about, Words.Get("Restore defaults"))) return;
            if (pasting)
            {
                string problem = ExplorerPaste.SetMode(PasteMode.System);
                if (problem != null) { _main.Toast(CopyStatus.Sentence(problem), kind: NoteKind.Failure); return; }
            }
            if (S.FollowChanges)
            {
                string problem = JournalFollower.SetEnabled(false);
                if (problem != null) { _main.Toast(CopyStatus.Sentence(problem), kind: NoteKind.Failure); return; }
            }
            var explore = _main.GetView<ExploreView>("explore");
            explore.SetHideEmptyFolders(false);   // the folder list made again, with them
            bool wasClassic = S.UseClassicLayout;
            bool stopStartup = S.StartInTray, ownLetters = S.Font.Length > 0 || S.OwnChartText != 0;
            Settings.Reset();
            _main.SetKeys(S.Keys, S.KeyBar);   // the row at the bottom and the names of the keys
            IconThemes.Apply(S.Icons);
            _main.ApplySidebarColors();
            _main.RefreshStartupReminder();
            _main.ApplyTaskAnimation();
            BackgroundTasks.Apply(startupChanged: stopStartup);
            _main.ApplyWorkMode();
            Reading.SetFont(S.Font);
            if (ownLetters) Region.TextsChanged();
            bool recolor = Theme.Apply(S.Theme) | Region.Use(S.RegionalFormat) | ownLetters;
            LayoutMetrics.Apply();
            if (wasClassic) _main.ApplyLayout(redraw: !recolor);
            if (recolor) _main.Recolor();
            _main.ApplyMemoryUse();
            _main.ApplyScale();
            _main.SetPagesAtSide(S.PagesAtSide);
            _main.ApplySimple();
            AppState.I.SetMetric(SizeMetric.OnDisk);
            explore.ResetDisplay();   // the treemap's light too
            ShareBars.Repaint(explore);
            ExploreScope.I.FiltersChanged();
            AppState.I.NotifyDataChanged();
            Build();
            _main.Toast(Words.Get("Settings restored to their defaults"), kind: NoteKind.Done);
        }
    }
}
