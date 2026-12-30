#if TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Cleanup;

namespace Spacetide.UI.Views
{
    // The cleaning lists in one of their states, for a picture: rules made up for it, on the made-up drive.
    internal partial class CleanupView
    {
        const string SampleList = @"; Version: 261121
[Chat Client Logs *]
LangSecRef=3022
DetectFile=%AppData%\ChatClient
FileKey1=%AppData%\ChatClient\logs|*.log;*.old|RECURSE
[Creative Suite Media Cache *]
LangSecRef=3023
FileKey1=%AppData%\Creative Suite\Common\Media Cache Files|*.*|REMOVESELF
FileKey2=%AppData%\Creative Suite\Common\Peak Files|*.pek;*.cfa
ExcludeKey1=FILE|%AppData%\Creative Suite\Common\|settings.xml
[Game Launcher Web Cache *]
LangSecRef=3021
FileKey1=%LocalAppData%\GameLauncher\Saved\webcache|*|RECURSE
[Google Chrome History *]
LangSecRef=3029
Warning=This will delete your browsing history.
FileKey1=%LocalAppData%\Google\Chrome\User Data\*|History;History-journal;Visited Links
[Remote Desktop Bitmap Cache of an Entry With Quite a Long Name to See Where It Is Cut *]
LangSecRef=3025
FileKey1=%LocalAppData%\Microsoft\Terminal Server Client\Cache|*.bmc;*.bin
[Photo Editor Recent Files *]
LangSecRef=3023
RegKey1=HKCU\Software\Example\Photo Editor\Recent File List
[Paint Recent Files *]
LangSecRef=3025
RegKey1=HKCU\Software\Microsoft\Windows\CurrentVersion\Applets\Paint\Recent File List
RegKey2=HKCU\Software\Microsoft\Windows\CurrentVersion\Applets\Paint\View|WindowPlacement
";

        static CleanupItem SampleRule(WinappStore list, WinappRule rule, long bytes, int files, params string[] folders) => new CleanupItem
        {
            Id = list.Name + "/" + rule.Name, Group = list.Name, Title = rule.Name, Risk = Risk.Review, Short = rule.Section, Bytes = bytes, Files = files, Measured = true,
            Folders = { folders[0] },
            Rule = new WinappMatch { List = list, Rule = rule, Places = folders.Select((folder, i) => new WinappPlace
                { Folder = folder, Names = i == 0 ? null : new[] { "*.pek", "*.cfa" }, Inside = i == 0, Folders = i == 0, Bytes = bytes / folders.Length, Files = files / folders.Length }).ToList() },
        };

        static CleanupItem SampleKeys(WinappStore list, WinappRule rule, params (string Key, string Value, int Count)[] entries) => new CleanupItem
        {
            Id = list.Name + "/registry/" + rule.Name, Group = WinappStore.Registry, Title = rule.Name, Risk = Risk.Review, Short = rule.Section, Action = CleanupAction.CleanRegistry, Measured = true, Bytes = 0,
            Files = entries.Sum(entry => entry.Count),
            Rule = new WinappMatch { List = list, Rule = rule, Entries = entries.Select(entry => new WinappRegistry.Entry { Key = entry.Key, Value = entry.Value, Count = entry.Count }).ToList() },
        };

        void SampleRules(int many = 0)
        {
            const string roaming = @"C:\Users\Alex\AppData\Roaming\", local = @"C:\Users\Alex\AppData\Local\";
            const long MB = 1 << 20;
            WinappStore.Two.UseForTest(SampleList);
            WinappStore.Three.UseForTest(SampleList);
            var settings = Settings.Current;
            settings.CleanWinapp2 = settings.CleanWinapp3 = settings.CleanRegistry = true;
            var rules = WinappStore.Two.Current.Rules;
            var two = new WinappStore.Outcome { Applies = 219, Kept = 34 };
            two.Items.Add(SampleRule(WinappStore.Two, rules[0], 74 * MB, 212, roaming + @"ChatClient\logs"));
            two.Items.Add(SampleRule(WinappStore.Two, rules[1], 1830 * MB, 4120, roaming + @"Creative Suite\Common\Media Cache Files", roaming + @"Creative Suite\Common\Peak Files"));
            two.Items.Add(SampleRule(WinappStore.Two, rules[2], 268 * MB, 967, local + @"GameLauncher\Saved\webcache"));
            two.Items.Add(SampleRule(WinappStore.Two, rules[3], 31 * MB, 3, local + @"Google\Chrome\User Data\Default"));
            two.Items.Add(SampleRule(WinappStore.Two, rules[4], 96 * MB, 18, local + @"Microsoft\Terminal Server Client\Cache"));
            for (int i = 0; i < many; i++) two.Items.Add(SampleRule(WinappStore.Two, new WinappRule { Name = "Program " + (i + 1) + " Logs", Section = "Applications" }, MB * 40 / (i + 1), i % 90 + 1, local + "Program " + (i + 1)));
            two.Items.Add(SampleKeys(WinappStore.Two, rules[5], (@"HKEY_CURRENT_USER\Software\Example\Photo Editor\Recent File List", null, 11)));
            two.Items.Add(SampleKeys(WinappStore.Two, rules[6], (@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Applets\Paint\Recent File List", null, 10),
                (@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Applets\Paint\View", "WindowPlacement", 1)));
            var three = new WinappStore.Outcome { Applies = 121, Kept = 41 };
            three.Items.Add(SampleRule(WinappStore.Three, rules[2], 512 * MB, 88, local + @"GameLauncher\Installers"));
            _ruled.Clear();
            _ruled.AddRange(two.Items.Concat(three.Items).Select(item => new CleanRow(item)));
            Refilter();
            Lists.Say(new[] { (WinappStore.Two, two), (WinappStore.Three, three) }, measuring: false);
        }

        static Job SampleJob(CleanRow row)
        {
            var job = new Job { Row = row, Bytes = row.Bytes, Files = row.Files };
            if (row.Keys) { job.Entries = row.Rule.Entries; job.Bytes = job.Files = 0; }
            else if (row.Rule != null)
                job.Listed = new CleanupRunner.RuleFiles(Enumerable.Range(0, (int)row.Files).Select(i => (row.Item.Folders[0] + @"\part-" + (i + 1).ToString("0000") + ".cache", row.Bytes / row.Files)));
            return job;
        }

        /// <summary>True: it was a state of the lists.</summary>
        async Task<bool> PictureOfLists(string action)
        {
            switch (action)
            {
                case "lists": case "lists-coming": case "lists-failed":
                    Settings.Current.CleanWinapp2 = Settings.Current.CleanWinapp3 = Settings.Current.CleanRegistry = false;
                    OpenLists(true);
                    await Idle();
                    if (action == "lists-coming") Lists.ShowForTest(coming: WinappStore.Two);
                    if (action == "lists-failed") Lists.ShowForTest(missed: WinappStore.Two);
                    return true;
                case "lists-on": SampleRules(); OpenLists(true); return true;
                case "rules": SampleRules(); Reveal(_ruled[1]); return true;
                case "rules-warned": SampleRules(); Reveal(_ruled[3]); return true;
                case "rules-keys": SampleRules(); Reveal(_ruled.First(row => row.Keys)); return true;
                case "rules-many": SampleRules(3000); Reveal(_ruled[900]); return true;
                case "rules-marked": SampleRules(); Mark(_ruled.Where(row => row.Keys).ToList(), true); Reveal(_ruled.First(row => row.Keys)); return true;
                case "rules-section": SampleRules(); OpenLists(true); ShowGroup(WinappStore.Two.Name); MarkSection(_headings[WinappStore.Two.Name], true); return true;
                case "rules-filtered": SampleRules(); OpenLists(true); _filter.Text = "winapp"; return true;
                case "rules-section-menu":
                    SampleRules();
                    ShowGroup(WinappStore.Three.Name);
                    await Idle();
                    DrawMenu(SectionMenu(_headings[WinappStore.Three.Name]), new System.Windows.Point(260, 190));
                    return true;
                case "rules-text": SampleRules(); await Idle(); ShowRule(_ruled[1]); return true;
                case "rules-menu": SampleRules(); Reveal(_ruled[1]); await Idle(); DrawMenu(RowMenu(Items, _ruled[1]), new System.Windows.Point(260, 190)); return true;
                case "rules-confirm":
                    SampleRules();
                    Mark(_ruled.Concat(SuggestedRows()).ToList(), true);
                    await Idle();
                    Ask(_ruled.Concat(SuggestedRows()).Where(row => row.CanMark).Select(SampleJob).ToList(), Waiting(), 0);
                    return true;
                case "rules-confirm-one": SampleRules(); await Idle(); Ask(new List<Job> { SampleJob(_ruled[1]) }, null, 0); return true;
                case "keys-confirm": SampleRules(); await Idle(); Ask(_ruled.Where(row => row.Keys).Select(SampleJob).ToList(), null, 0); return true;
                case "keys-confirm-one": SampleRules(); await Idle(); Ask(_ruled.Where(row => row.Keys).Take(1).Select(SampleJob).ToList(), null, 0); return true;
                case "rules-done": case "keys-done":
                    SampleRules();
                    var went = _ruled.Where(row => action == "rules-done" || row.Keys).ToList();
                    _result = new CleanupOutcome.Result { Took = TimeSpan.FromSeconds(3.2), Drive = @"C:\", FreeBefore = _drives.Of(@"C:\").FreeBytes,
                        Entries = (int)went.Where(row => row.Keys).Sum(row => row.Files), Backup = WinappStore.NewBackup() };
                    foreach (var row in went) _result.Lines.Add(new CleanupOutcome.Line(row, row.Bytes, 0) { Entries = row.Keys ? (int)row.Files : 0 });
                    _drives.Of(@"C:\").FreeBytes += _result.Freed;
                    _ruled.Clear();
                    Refilter();
                    Outcome.Show(_result, _drives);
                    ShowSide();
                    return true;
                default: return false;
            }

            Task Idle() => Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
            void Reveal(CleanRow row) { Choose(row); Items.ScrollIntoView(row); }
        }
    }
}
#endif
