using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Which copies are marked: by a rule for all sets, for the chosen ones or for one, or by hand.  And the page's menus.
    public partial class DuplicatesView
    {
        enum Scope { All, Chosen, Shown }

        static readonly (KeepRule Rule, string Name)[] Rules =
        {
            (KeepRule.Newest, "Newest"), (KeepRule.Oldest, "Oldest"), (KeepRule.ShortestPath, "Shortest path"),
            (KeepRule.FastestDrive, "On the fastest drive"), (KeepRule.Folder, "In a folder you choose…"),
        };

        internal static string Said(KeepRule rule) => Words.Get(rule switch
        {
            KeepRule.Newest => "Keep newest",
            KeepRule.Oldest => "Keep oldest",
            KeepRule.ShortestPath => "Keep shortest path",
            KeepRule.FastestDrive => "Keep on fastest drive",
            KeepRule.Folder => "Keep in a folder",
            _ => "Your choice",
        });

        internal bool MarkByHand(DuplicateGroup group, DupFile file, bool marked)
        {
            if (!Marks.Mark(group, file, marked)) return false;
            MarksChanged(group);
            return true;
        }

        void MarksChanged(DuplicateGroup group = null)
        {
            _sorted = null;   // (what a set frees may have changed)
            EachRow(row => { if (group == null || row.Group == group) row.Refresh(); });
            ShowFigures();
            ShowStrip();
        }

        // ------------------------------------------------------------------ rules

        /// <summary>Marks the copies a rule does not keep, in each of these sets.  Those decided by hand are left alone unless they were chosen for it.</summary>
        void Apply(KeepRule rule, IEnumerable<DuplicateGroup> sets, bool chosen)
        {
            string folder = null;
            if (rule == KeepRule.Folder && (folder = FolderPicker.Pick(Window.GetWindow(this), Words.Get("Keep the copies in this folder"))) == null) return;
            int own = 0, without = 0, programs = 0;
            bool linux = false;
            foreach (var group in sets)
                if (!chosen && group.Kept == KeepRule.Own) own++;
                else if (!Marks.Apply(group, rule, folder, out var kept)) without++;
                else foreach (var file in group.Files)
                {
                    if (file.Selected || file == kept) continue;
                    if (file.ReadOnly) linux = true;
                    else if (file.ProgramFile) programs++;
                }
            MarksChanged();
            var left = new List<string>();
            if (without > 0) left.Add(string.Format(Words.Get(without == 1 ? "1 set has no copy in {1} and was not changed" : "{0} sets have no copy in {1} and were not changed"), without.ToString("N0"), folder));
            if (own > 0) left.Add(own == 1 ? Words.Get("The set you chose yourself was not changed") : string.Format(Words.Get("{0} sets you chose yourself were not changed"), own.ToString("N0")));
            if (linux) left.Add(Words.Get(Wsl.ReadOnlyNote));
            if (programs > 0) left.Add(Copies(programs, "A program file was left unmarked", "{0} program files were left unmarked") + ". " + Words.Get("Apps may need their own copy. Mark it yourself if you are sure."));
            if (left.Count > 0) _main.Toast(string.Join(". ", left));
        }

        void Clear(IEnumerable<DuplicateGroup> sets)
        {
            foreach (var group in sets) Marks.Clear(group);
            MarksChanged();
        }

        void Clear_Click(object sender, RoutedEventArgs e) => Clear(_groups);

        void AddRules(PageMenu menu, Action<KeepRule> apply, KeepRule now = KeepRule.None)
        {
            foreach (var (rule, name) in Rules)
            {
                string text = Words.Get(name);
                bool enabled = true;
                if (rule == KeepRule.FastestDrive)
                {
                    var fastest = Marks.Drives.OrderBy(d => d.Rank).FirstOrDefault();
                    enabled = fastest != null && Marks.Drives.Any(d => d.Rank != fastest.Rank);   // (all as fast: nothing to choose by)
                    if (enabled) text += " (" + NameOf(fastest.Root) + ")";
                }
                menu.Add(text, () => apply(rule), on: now == rule, enabled: enabled,
                    tip: rule == KeepRule.ShortestPath ? null : Words.Get(rule is KeepRule.Newest or KeepRule.Oldest ? "Of copies with the same date, the one with the shortest path is kept." : "If there are several, the newest one is kept."));
            }
        }

        ContextMenu MarkMenu()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            if (OnFolders) { AddFolderMarks(items); return menu; }
            Settle();
            // sets chosen are most likely what is meant; one is chosen by every click, so it takes two
            var scope = _chosen.Count > 1 ? Scope.Chosen : _filter != null ? Scope.Shown : Scope.All;
            var choices = new List<(Scope Of, MenuItem Item)>();
            void Offer(Scope of, string text, bool enabled)
            {
                var item = items.Add(text, () =>
                {
                    scope = of;
                    foreach (var other in choices) other.Item.IsChecked = other.Of == of;
                }, on: scope == of, enabled: enabled);
                item.StaysOpenOnClick = true;
                choices.Add((of, item));
            }
            items.Heading(Words.Get("Mark extra copies"));
            Offer(Scope.All, string.Format(Words.Get(_groups.Count == 1 ? "In the one set" : "In all {0} sets"), _groups.Count.ToString("N0")), true);
            Offer(Scope.Chosen, _chosen.Count == 0 ? Words.Get("In the chosen sets") : _chosen.Count == 1 ? Words.Get("In the chosen set") : string.Format(Words.Get("In the {0} chosen sets"), _chosen.Count.ToString("N0")), _chosen.Count > 0);
            Offer(Scope.Shown, _filter == null ? Words.Get("In the sets shown") : ToolList.Say(_order.Length, "In the set shown", "In the {0} sets shown"), _filter != null && _order.Length > 0);
            IEnumerable<DuplicateGroup> Sets() => (scope == Scope.Chosen ? _chosen : scope == Scope.Shown ? ShownSets() : _groups).ToList();
            items.Heading(Words.Get("Keep in each set"));
            AddRules(items, rule => Apply(rule, Sets(), chosen: scope == Scope.Chosen));
            items.Line();
            items.Add(Words.Get("Clear marks"), () => Clear(Sets()), "IcClose", enabled: Marks.Marked > 0);
            return menu;
        }

        // ------------------------------------------------------------------ one set

        void SetRule_Click(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            if (button.DataContext is DupRow row) ButtonMenu.Toggle(button, () => SetMenu(row.Group));
        }

        ContextMenu SetMenu(DuplicateGroup group)
        {
            var menu = new ContextMenu();
            AddSet(new PageMenu(menu.Items), group);
            return menu;
        }

        void AddSet(PageMenu items, DuplicateGroup group)
        {
            items.Heading(Words.Get("Keep in this set"));
            AddRules(items, rule => Apply(rule, new[] { group }, chosen: true), group.Kept);
            items.Line();
            items.Add(Words.Get("Clear marks in this set"), () => Clear(new[] { group }), "IcClose", enabled: group.Kept != KeepRule.None);
        }

        void Results_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            bool byKey = e.CursorLeft < 0 && e.CursorTop < 0;
            if (!byKey && ItemsControl.ContainerFromElement(Results, (DependencyObject)e.OriginalSource) == null) return;   // (a header: its columns)
            e.Handled = true;
            if (_chosen.Count == 0) return;
            var menu = RowMenu();
            menu.PlacementTarget = Results;
            menu.Placement = byKey ? PlacementMode.Center : PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        ContextMenu RowMenu()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            var (group, file) = Picked().First();
            bool one = _chosen.Count == 1;
            if (one && Results.PickedCount == 1 && file != null) AddCopy(items, group, file);
            else if (one) AddSet(items, group);
            else
            {
                items.Heading(string.Format(Words.Get("Keep in the {0} chosen sets"), _chosen.Count.ToString("N0")));
                AddRules(items, rule => Apply(rule, _chosen.ToList(), chosen: true));
                items.Line();
                items.Add(Words.Get("Clear marks in these sets"), () => Clear(_chosen.ToList()), "IcClose", enabled: _chosen.Any(g => g.Kept != KeepRule.None));
            }
            items.Line();
            items.Add(one ? Words.Get("Remove this set from the list") : string.Format(Words.Get("Remove {0} sets from the list"), _chosen.Count.ToString("N0")), RemoveSets, "IcClose", enabled: !Searching);
            items.Line();
            int paths = PickedPaths().Count();
            PathCopy.AddFiles(items, Results, PickedPaths, keys: true);
            PathCopy.Add(menu, Results, PickedPaths, paths == 1 ? Words.Get("Copy path") : string.Format(Words.Get("Copy {0} paths"), paths.ToString("N0")));
            if (paths != 1) return menu;
            items.Line();
            items.Add(Words.Get("Properties"), () => Actions.ShowProperties(PickedPaths().First()), "IcInfo");
            return menu;
        }

        void AddCopy(PageMenu items, DuplicateGroup group, DupFile file)
        {
            items.Add(Words.Get("Keep this copy, mark the others"), () =>
            {
                Marks.KeepOnly(group, file);
                MarksChanged(group);
            }, "IcShield");
            items.Add(Words.Get(file.Selected ? "Clear the mark of this copy" : "Mark this copy"), () => MarkByHand(group, file, !file.Selected), file.Selected ? "IcClose" : "IcCheck", enabled: CopyMarks.CanMark(group, file), keys: "Space");
            AddSet(items.Sub(Words.Get("Keep in this set"), "IcShield"), group);
            items.Line();
            ItemMenu.AddWays(items, _main, file.Path, false);
        }

        // ------------------------------------------------------------------ the page's menus

        /// <summary>What the next search leaves out.</summary>
        ContextMenu SearchMenu()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            void Offer(CheckBox box, string tip, Action<bool> keep = null) => items.Add((string)box.Content, () =>
            {
                box.IsChecked = box.IsChecked != true;
                keep?.Invoke(box.IsChecked == true);
                ShowState();
            }, on: box.IsChecked == true, tip: tip);
            foreach (var choice in _size.Choices) items.Choice((string)choice.Content, choice.IsChecked == true, () => _size.Choose(choice));
            items.Line();
            Offer(WholeContents, Words.Get("Off is much faster on a hard disk: files of 1 MB and more are listed when samples of them are the same. A copy is still compared in full before it is deleted."), on =>
            {
                Settings.Current.DuplicatesSamples = !on;
                Settings.Current.Save();
            });
            Offer(SkipSystem, Words.Get("Skips the folders of Windows and your apps, which may need their copies."));
            Offer(UseExistingScan, Words.Get("Uses the scans you already have. Files that are newer than those scans can be missed."));
            return menu;
        }

        public void FillMenu(PageMenu menu)
        {
            if (!Comparing && Panes.SideUseful) Panes.Offer(menu);
            menu.Line();
            menu.Add(Words.Get("Choose locations…"), () => ChangeScope_Click(null, null), "IcFolderOpen", enabled: ScopeButton.IsEnabled);
            menu.Add(Words.Get("Clear list"), () => ClearList_Click(null, null), "IcClose", enabled: _done == null && !Searching && _groups.Count > 0);
            menu.Line();
            menu.Add(Words.Get("Undo earlier runs…"), () => _main.ShowLog("log", (int)ActionSource.Did.Recycled), "IcUndo");
        }
    }
}
