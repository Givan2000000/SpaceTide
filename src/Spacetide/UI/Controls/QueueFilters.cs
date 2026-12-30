using System;
using System.Collections.Generic;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>The name and size filters of a list of picked items (Copy / Move, Delete), and its order.</summary>
    internal sealed class QueueFilters
    {
        internal readonly SearchBox Names = new SearchBox { Style = V.StyleOf("ListedNames") };
        internal readonly SizePicker Sizes = new SizePicker();
        internal event Action Changed;

        internal QueueFilters()
        {
            Names.Answers = NameSearch.RowFacts.File;
            Sizes.MakeQuiet();
            Names.FilterChanged += (s, e) => Changed?.Invoke();
            Sizes.Changed += (s, e) => Changed?.Invoke();
        }

        internal bool ByName => !string.IsNullOrWhiteSpace(Names.Text);
        internal bool Any => ByName || Sizes.FilterLabel != null;

        /// <summary>What is chosen here and at the list's headers, taken once: a long list is gone through off the window's thread.</summary>
        internal sealed class Choice
        {
            internal NameSearch.Query Filter;
            internal bool ByName, BySize, Descending;
            internal long Min, Max;
            internal string Key, Problem;
        }

        internal Choice Read(HeaderSort sort)
        {
            var filter = Names.ReadQuery();
            string problem = Sizes.TryRange(out long min, out long max) ? filter.Problem : Words.Get(SizePicker.InvalidSize);
            return new Choice { Filter = filter, ByName = ByName, BySize = Sizes.FilterLabel != null, Min = min, Max = max, Key = sort.Key, Descending = sort.Descending, Problem = problem };
        }

        /// <summary>The numbers of the items the filters let through, in the list's order.</summary>
        /// <param name="order">All items in that order where it is known already: nothing is sorted then.  Without a filter it is what is returned.</param>
        internal static int[] Apply(PickedItems items, Choice choice, int[] order = null, CancellationToken stop = default)
        {
            if (choice.Problem != null) return Array.Empty<int>();
            var (filter, bySize, min, max) = (choice.Filter, choice.BySize, choice.Min, choice.Max);
            bool readSize = bySize || filter.ReadsSize;
            bool all = !choice.ByName && !bySize;
            var plain = choice.ByName && !filter.IsRegex && filter.EveryForm.Extra == null ? filter.EveryForm : null;
            int[] shown = all ? order ?? ParallelSort.Positions(items.Count) : NameSearch.Matching(filter, items.Count, (i, regex) =>
            {
                if (order != null) i = order[i];
                // A folder without a measured size (-1) stays listed until a size is requested.
                long length = readSize ? items.Bytes(i) : -1;
                if (bySize && (length < min || length > max)) return false;
                if (!choice.ByName) return true;
                if (plain != null) return items.NameMatches(i, plain);
                var row = new NameSearch.Row { Name = filter.ReadsName ? items.Name(i) : "", Size = length };
                if (filter.ReadsDate) row.Modified = items.Modified(i);
                if (filter.ReadsKind) row.IsFolder = items.IsFolder(i);
                if (filter.LooksAtPaths) row.Folder = items.Folder(i);
                return NameSearch.Matches(row, filter, regex);
            }, stop);
            if ((choice.Problem = filter.Problem) != null) return Array.Empty<int>();
            if (order != null)
            {
                if (!all) for (int i = 0; i < shown.Length; i++) shown[i] = order[shown[i]];
                return shown;
            }
            return choice.Key != null && shown.Length > 1 ? Sort(items, shown, choice.Key, choice.Descending, stop) : shown;
        }

        static int[] Sort(PickedItems items, int[] shown, string key, bool descending, CancellationToken stop)
        {
            // Read each item's key once. Comparisons then use the arrays alone, on all cores.
            if (key == "name" || key == "folder")
            {
                var texts = Array.ConvertAll(shown, i => key == "name" ? items.Name(i) : items.Folder(i));
                return ParallelSort.SortBy(shown, texts, Organizer.LogicalComparer.Instance, descending, stop);
            }
            var numbers = Array.ConvertAll(shown, i => key == "size" ? items.Bytes(i) : key == "files" ? items.Files(i) : items.Modified(i));
            return ParallelSort.SortBy(shown, numbers, Comparer<long>.Default, descending, stop);
        }
    }
}
