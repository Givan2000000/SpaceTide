using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Cleanup;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// The cleaning lists that people can turn on: winapp2.ini, winapp3.ini and what both remove from the registry.  Turning one
    /// on downloads it.  It says what each came to on this PC, whose work they are, and keeps them up to date.
    /// </summary>
    internal partial class CleanupLists : UserControl
    {
        readonly HashSet<WinappStore> _coming = new HashSet<WinappStore>();      // being downloaded
        readonly HashSet<WinappStore> _missed = new HashSet<WinappStore>();      // the last download gave nothing
        readonly Dictionary<WinappStore, WinappStore.Outcome> _found = new Dictionary<WinappStore, WinappStore.Outcome>();
        bool _measuring;

        internal event Action Closed;
        /// <summary>Another choice: true, there may be more to find, with the group of the page's list where it will be; false, only less.</summary>
        internal event Action<bool, string> Changed;
        /// <summary>The page's list is to show this group.</summary>
        internal event Action<string> ShowWanted;
        /// <summary>How much is listed in a group of the page.</summary>
        internal Func<string, (int Rows, long Bytes)> Found = group => (0, 0);
        /// <summary>The page the loading sign belongs to.</summary>
        internal FrameworkElement Page;

        public CleanupLists()
        {
            InitializeComponent();
            Project.ToolTip = WinappStore.Project;
            License.ToolTip = WinappStore.License;
            IsVisibleChanged += (s, e) => { if (IsVisible) Show(); };
        }

        static Settings S => Settings.Current;
        Window Owner => Window.GetWindow(this);

        /// <summary>What a measurement came to; none while one is going on.</summary>
        internal void Say(IEnumerable<(WinappStore List, WinappStore.Outcome Found)> found, bool measuring)
        {
            _measuring = measuring;
            if (found != null)
            {
                _found.Clear();
                foreach (var (list, outcome) in found) _found[list] = outcome;
            }
            Show();
        }

        void Show()
        {
            if (!IsVisible) return;
            Say(Two, TwoSays, TwoFound, WinappStore.Two);
            Say(Three, ThreeSays, ThreeFound, WinappStore.Three);
            bool any = WinappStore.Both.Any(S.Uses);
            Keys.IsChecked = S.CleanRegistry;
            int keys = S.CleanRegistry ? Found(WinappStore.Registry).Rows : 0;
            Tell(KeysSays, !S.CleanRegistry ? null : !any ? Words.Get("Turn on a list above first.") : keys == 0 && (_measuring || _coming.Count > 0) ? null :
                ToolList.Say(keys, "1 rule finds entries here.", "{0} rules find entries here."));
            ShowKeys.Visibility = keys > 0 ? Visibility.Visible : Visibility.Collapsed;
            Backups.Visibility = S.CleanRegistry || HasBackups ? Visibility.Visible : Visibility.Collapsed;
            Backups.IsEnabled = HasBackups;
            Weekly.IsChecked = S.UpdateCleaningLists;
            Now.IsEnabled = any && _coming.Count == 0;
            var asked = WinappStore.Both.Where(S.Uses).Select(list => list.Fetched).Where(at => at != null).DefaultIfEmpty().Min();
            Asked.Text = asked is DateTime then && _coming.Count == 0 ? string.Format(Words.Get("Last updated {0}"), Words.Age(then.ToFileTime())) : "";
        }

        void Say(CheckBox box, TextBlock says, Panel found, WinappStore list)
        {
            bool coming = _coming.Contains(list), on = S.Uses(list);
            box.IsChecked = on || coming;
            box.IsEnabled = !coming;
            // what it came to here, as its group in the page's list says it; the numbers of last time stay while it is measured again
            var (rows, bytes) = on && !coming ? Found(list.Name) : (0, 0);
            bool waits = on && !coming && rows == 0 && _measuring;
            found.Visibility = rows > 0 || waits ? Visibility.Visible : Visibility.Collapsed;
            found.Children[0].Visibility = rows > 0 ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)found.Children[1]).Text = waits ? Words.Get("Measuring cleanup items") : ToolList.Count(rows, "item", "items") + ", " + Format.Bytes(bytes);
            ((TextBlock)found.Children[2]).Text = waits ? "…" : Format.Bytes(bytes);   // (where the pane is too narrow for that)
            if (coming) { Tell(says, Words.Get("Downloading…")); return; }
            var now = on ? list.Current : null;
            string missed = _missed.Contains(list) ? Words.Get("Could not download the list. Check the internet connection and try again.") : null;
            if (now == null) { Tell(says, missed ?? (on && !_measuring ? Words.Get("The list is not on this PC. Update now to download it.") : null)); return; }
            string text = string.Format(Words.Get("Version {0} with {1} rules."), now.Version, now.Rules.Count.ToString("N0"));
            if (_found.TryGetValue(list, out var came))
            {
                text += " " + ToolList.Say(rows, "1 finds something to clean here.", "{0} find something to clean here.");
                if (came.Kept > 0) text += " " + ToolList.Say(came.Kept, "SpaceTide leaves out all or part of 1 rule, to protect what it names.", "SpaceTide leaves out all or part of {0} rules, to protect what they name.");
            }
            Tell(says, missed == null ? text : text + "\n" + missed);
        }

        static void Tell(TextBlock says, string text)
        {
            says.Text = text ?? "";
            says.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        static bool HasBackups
        {
            get
            {
                try { return Directory.Exists(WinappStore.BackupFolder) && Directory.EnumerateFiles(WinappStore.BackupFolder, "*.reg").Any(); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
            }
        }

        // ---- the choices

        void Two_Click(object sender, RoutedEventArgs e) => Turn(WinappStore.Two, Two.IsChecked == true);

        void Three_Click(object sender, RoutedEventArgs e)
        {
            bool on = Three.IsChecked == true;
            if (on && !Dialogs.Confirm(Owner, Words.Get("Turn on winapp3.ini?"),
                    Words.Get("The people who make this list warn that it is dangerous for everyday use. Its rules can remove settings, saved data and files that programs need.") + "\n\n" +
                    Words.Get("SpaceTide marks none of them and leaves out what it protects. Look at what a rule removes before you clean it."), Words.Get("Turn on"), danger: true, review: true))
            { Show(); return; }
            Turn(WinappStore.Three, on);
        }

        async void Turn(WinappStore list, bool on)
        {
            if (!on)
            {
                S.Use(list, false);
                S.Save();
                _found.Remove(list);
                _missed.Remove(list);
                Changed?.Invoke(false, null);
                Show();
                return;
            }
            // (one that was on before is still there)
            if (await Task.Run(list.Load) == null)
            {
                await Fetch(list);
                if (await Task.Run(list.Load) == null) { Show(); return; }
            }
            S.Use(list, true);
            S.Save();
            Changed?.Invoke(true, list.Name);
            Show();
        }

        void Keys_Click(object sender, RoutedEventArgs e)
        {
            S.CleanRegistry = Keys.IsChecked == true;
            S.Save();
            Changed?.Invoke(S.CleanRegistry, S.CleanRegistry ? WinappStore.Registry : null);
            Show();
        }

        void Weekly_Click(object sender, RoutedEventArgs e)
        {
            S.UpdateCleaningLists = Weekly.IsChecked == true;
            S.Save();
        }

        async void Now_Click(object sender, RoutedEventArgs e)
        {
            if (await Fetch(WinappStore.Both.Where(S.Uses).ToArray())) Changed?.Invoke(true, null);
        }

        void ShowTwo_Click(object sender, RoutedEventArgs e) => ShowWanted?.Invoke(WinappStore.Two.Name);

        void ShowThree_Click(object sender, RoutedEventArgs e) => ShowWanted?.Invoke(WinappStore.Three.Name);

        void ShowKeys_Click(object sender, RoutedEventArgs e) => ShowWanted?.Invoke(WinappStore.Registry);

        /// <summary>Downloads these lists.  True: one of them is another one now.</summary>
        internal async Task<bool> Fetch(params WinappStore[] lists)
        {
            lists = lists.Where(_coming.Add).ToArray();
            if (lists.Length == 0) return false;
            foreach (var list in lists) _missed.Remove(list);
            Show();
            bool other = false;
            using (Loading.Begin(Page ?? this, Words.Get("Downloading cleaning lists")))
                await Task.WhenAll(lists.Select(async list =>
                {
                    var answer = await Task.Run(list.Update);
                    _coming.Remove(list);
                    if (answer == WinappStore.Answer.New) other = true;
                    else if (answer != WinappStore.Answer.Same) _missed.Add(list);
                }));
            Show();
            return other;
        }

        void Backups_Click(object sender, RoutedEventArgs e) => Actions.OpenFolder(WinappStore.BackupFolder);

        void Project_Click(object sender, RoutedEventArgs e) => ShellOps.OpenWithShell(WinappStore.Project);

        void License_Click(object sender, RoutedEventArgs e) => ShellOps.OpenWithShell(WinappStore.License);

        void Close_Click(object sender, RoutedEventArgs e) => Closed?.Invoke();

#if TESTS
        /// <summary>The pane in a state for a picture.</summary>
        internal void ShowForTest(WinappStore coming = null, WinappStore missed = null)
        {
            if (coming != null) _coming.Add(coming);
            if (missed != null) _missed.Add(missed);
            Show();
        }
#endif
    }
}
