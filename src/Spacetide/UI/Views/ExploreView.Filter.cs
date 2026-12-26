using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Explore's filters: how many are set stands on the button over the list, and what each of them leaves out in a line of its
    // own, where a click takes it off again.
    public partial class ExploreView
    {
        static ItemFilter Filters => Settings.Current.ExploreFilter;

        /// <summary>What the page says of the filters, or null while none is set (checks).</summary>
        internal string FilterChipText => TreeFilters.Visibility != Visibility.Visible ? null : TreeFilters.Title + " " + TreeFilters.Summary;

        void ListenToFilters()
        {
            FiltersButton.Own = items => AddFilterChoices(new PageMenu(items));
            void Update() => UpdateFilterBars();
            // while the page is shown: the scan or the filters changed
            Loaded += (s, e) =>
            {
                S.TreeChanged += Update;
                S.DataChanged += Update;
                UpdateFilterBars();
            };
            Unloaded += (s, e) =>
            {
                S.TreeChanged -= Update;
                S.DataChanged -= Update;
            };
            UpdateFilterBars();
        }

        void UpdateFilterBars()
        {
            var f = Filters;
            var tree = S.Tree;
            var chips = FilterChips(f).ToArray();
            FiltersButton.On = f.Paused ? 0 : chips.Length;
            string problem = f.Paused ? null : S.Problem ?? f.Problem(Words.Get);
            string title = Words.Get("Filtered:"), summary;
            if (f.Paused) { title = Words.Get("Filters paused:"); summary = Words.Get("every file is shown"); }
            else if (problem != null) { title = Words.Get("Filters need fixing:"); summary = problem; }
            else if (tree?.FilteredFrom == null) { title = Words.Get("Filters wait:"); summary = Words.Get("they apply when the scan finishes"); }
            else if (tree.FilteredFiles == 0) summary = Words.Get("nothing is hidden here");
            else summary = MainWindow.HiddenFiles(tree.FilteredFiles, tree.FilteredBytes);
            bool list = ListCard.Visibility == Visibility.Visible && !Searching;   // (a search finds what they leave out: they are the charts' then)
            Tell(TreeFilters, list);
            Tell(ChartFilters, !list);

            void Tell(ActiveFilterBar bar, bool here)
            {
                bar.Title = title;
                bar.Summary = summary;
                bar.Show(() => SetFilters(f.Clear), here && tree != null ? chips : Array.Empty<(string, Action, string)>());
            }
        }

        static string SizeText(ItemFilter f) => f.SizeBytes <= 0 ? Words.Get("Any size")
            : string.Format(Words.Get(f.SizeLarger ? "At most {0}" : "{0} or more"), f.SizeValue.ToString("0.###") + " " + ItemFilter.SizeUnits[f.SizeUnit]);

        /// <summary>The times to choose from, as Largest files has them; the Settings take any number of days.</summary>
        static (int Days, bool Older, string Text)[] Ages() => new[]
        {
            (0, false, Words.Get("Any time")), (7, false, Words.Get("Last 7 days")), (30, false, Words.Get("Last 30 days")), (90, false, Words.Get("Last 90 days")),
            (365, false, Words.Get("Last 12 months")), (182, true, Words.Get("Older than 6 months")), (365, true, Words.Get("Older than 1 year")), (1095, true, Words.Get("Older than 3 years")),
        };

        static string AgeText(ItemFilter f) => Ages().FirstOrDefault(a => a.Days == f.AgeDays && (a.Days == 0 || a.Older == f.AgeNewer)).Text
            ?? string.Format(Words.Get(f.AgeNewer ? "Older than {0} days" : "Last {0} days"), f.AgeDays);

        /// <summary>A chip for every name, size, time and kind of item that decides what is shown.</summary>
        IEnumerable<(string Text, Action Remove, string Details)> FilterChips(ItemFilter f)
        {
            (string, Action, string) Chip(string words, Action off) => (words, () => SetFilters(off), words);
            foreach (string name in ItemFilter.Split(f.HideFolders))
                yield return Chip(string.Format(Words.Get("Without {0}"), name), () => f.HideFolders = Without(f.HideFolders, name));
            foreach (string name in ItemFilter.Split(f.HideFiles))
                yield return Chip(string.Format(Words.Get("Without {0}"), name), () => f.HideFiles = Without(f.HideFiles, name));
            foreach (string name in ItemFilter.Split(f.OnlyFiles))
                yield return Chip(string.Format(Words.Get("Only {0}"), name), () => f.OnlyFiles = Without(f.OnlyFiles, name));
            if (f.SizeBytes > 0) yield return Chip(SizeText(f), () => f.SizeValue = 0);
            if (f.AgeDays > 0) yield return Chip(AgeText(f), () => f.AgeDays = 0);
            if (f.HideHidden) yield return Chip(Words.Get("Without hidden items"), () => f.HideHidden = false);
            if (f.HideSystem) yield return Chip(Words.Get("Without system items"), () => f.HideSystem = false);
        }

        static string Without(string patterns, string gone) => string.Join("; ", ItemFilter.Split(patterns).Where(p => p != gone));

        static string With(string patterns, string more) => string.Join("; ", ItemFilter.Split(patterns).Where(p => p != more).Concat(new[] { more }));

        /// <summary>The filters as every page has them, each entry saying what is shown.  Names are typed on the Settings page; the menu of
        /// a file or folder leaves out what is called like it (<see cref="AddHiding"/>).</summary>
        void AddFilterChoices(PageMenu menu)
        {
            var f = Filters;
            string Titled(string caption, string chosen, bool any) => any ? Words.Get(caption) : Words.Get(caption) + " (" + chosen + ")";
            var size = menu.Sub(Titled("Size", SizeText(f), f.SizeBytes <= 0));
            foreach (var (value, unit) in new[] { (0, 2), (100, 1), (1, 2), (10, 2), (100, 2), (1, 3) })
                size.Choice(value == 0 ? Words.Get("Any size") : string.Format(Words.Get("{0} or more"), value + " " + ItemFilter.SizeUnits[unit]),
                    value == 0 ? f.SizeBytes <= 0 : !f.SizeLarger && f.SizeValue == value && f.SizeUnit == unit,
                    () => SetFilters(() => (f.SizeLarger, f.SizeValue, f.SizeUnit) = (false, value, unit)));
            var age = menu.Sub(Titled("Last change", AgeText(f), f.AgeDays <= 0));
            foreach (var (days, older, text) in Ages())
                age.Choice(text, f.AgeDays == days && (days == 0 || f.AgeNewer == older), () => SetFilters(() => (f.AgeDays, f.AgeNewer) = (days, older)));
            menu.Add(Words.Get("Name") + "…", () =>
            {
                if (!(Owner is MainWindow main)) return;
                main.ShowView("settings");
                main.GetView<SettingsView>("settings").ShowExploreFilters();
            }, tip: Words.Get("Type the names of files and folders to leave out, or the only ones to show"));
            menu.Line();
            menu.Add(Words.Get("Show hidden items"), () => SetFilters(() => f.HideHidden = !f.HideHidden), on: !f.HideHidden);
            menu.Add(Words.Get("Show system items"), () => SetFilters(() => f.HideSystem = !f.HideSystem), on: !f.HideSystem);
            AddListed(menu.Sub(Words.Get("Show in the list")));
            if (f.RuleCount > 0) menu.AddLineThen(Words.Get("Pause filters"), () => SetFilters(() => f.Paused = !f.Paused), on: f.Paused);
            if (!(MainWindow.Ignored is string ignored)) return;
            menu.Line();
            menu.Add(ignored, () => (Owner as MainWindow)?.OpenSettings("ignore"), tip: Words.Get("SpaceTide leaves these out everywhere. Nothing is deleted."));
        }

        /// <summary>What the list of folders has besides files and folders with something in them.</summary>
        void AddListed(PageMenu list)
        {
            var settings = Settings.Current;
            list.Add(Words.Get("Empty folders"), () => SetHideEmptyFolders(!settings.HideEmptyFolders), on: !settings.HideEmptyFolders);
            list.Add(Words.Get("Free space"), () => SetTreeDetails(free: !settings.TreeFreeSpace), on: settings.TreeFreeSpace,
                tip: Words.Get("Lists the free space of a drive along with its folders."));
            list.Add(Words.Get("Unaccounted space"), () => SetTreeDetails(unaccounted: !settings.TreeUnaccounted), on: settings.TreeUnaccounted,
                tip: Words.Get("Space Windows uses outside your files, such as restore points."));
            list.Add(Words.Get("Hard links"), () => SetTreeDetails(links: !settings.TreeHardLinks), on: settings.TreeHardLinks,
                tip: Words.Get("Files that show up in several places but take their space only once."));
        }

        /// <summary>In the menu of a file or folder: the filters that leave out what is called like it.</summary>
        void AddHiding(ContextMenu menu, FileTree tree, int node)
        {
            var f = Filters;
            if (f.Regex || node == tree.Root || tree.Has(node, NodeFlags.Virtual | NodeFlags.Metadata) || tree.IsSet && tree.Parent[node] == tree.Root) return;
            string name = tree.GetName(node), shown = NameText.Shorter(name, 40).Replace("_", "__"), ending = System.IO.Path.GetExtension(name);
            if (tree.GetPath(node).IndexOf(';') >= 0) return;   // (which stands between two patterns)
            var item = new MenuItem { Header = Words.Get("Hide in Explore") };
            int ignore = menu.Items.IndexOf(menu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Header, Words.Get("Add to ignore list"))));
            menu.Items.Insert(ignore < 0 ? menu.Items.Count : ignore + 1, item);
            var hide = new PageMenu(item.Items);
            void Folders(string text, string pattern) => hide.Add(string.Format(Words.Get(text), shown), () => SetFilters(() => f.HideFolders = With(f.HideFolders, pattern)));
            void Files(string text, string which, string pattern) => hide.Add(string.Format(Words.Get(text), which), () => SetFilters(() => f.HideFiles = With(f.HideFiles, pattern)));
            if (tree.IsDir(node))
            {
                Folders("The folder {0}", tree.GetPath(node));
                Folders("Every folder named {0}", name);
            }
            else
            {
                Files("Every file named {0}", shown, name);
                if (ending.Length > 1) Files("Every {0} file", ending.Replace("_", "__"), "*" + ending);
            }
        }

        void SetFilters(Action change)
        {
            change();
            Settings.Current.Save();
            ExploreScope.I.FiltersChanged();
            UpdateFilterBars();
        }
    }
}
