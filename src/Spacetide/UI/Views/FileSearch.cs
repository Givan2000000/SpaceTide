using System;
using System.Linq;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// The search of a page that lists only files (Largest files, File types): the one of Disk usage, with its guide, its last
    /// searches and its filters, which are words in the box.  Everything asked stands over the list, each part with a cross.
    /// </summary>
    sealed class FileSearch
    {
        readonly SearchBox _box;
        readonly FilterMenu _filters;
        readonly ActiveFilterBar _asked;
        readonly Took _time;
        internal TimeSpan? Elapsed { get; set; }
        readonly DispatcherTimer _settle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        bool _sent;    // the words are from another page, not a search made here

        /// <param name="now">Lists what is in the box without waiting for more.</param>
        internal FileSearch(MainWindow main, SearchBox box, FilterMenu filters, ActiveFilterBar asked, Took time, Action now)
        {
            (_box, _filters, _asked, _time) = (box, filters, asked, time);
            box.HasGuide = box.FilesAlone = true;
            box.ToolTip = null;
            box.Now = now;
            main.Leads(box);
            filters.Own = items => SearchView.FillFilters(items, box, offer => SearchView.Choose(box, offer));
            box.FilterChanged += (s, e) =>
            {
                _sent = false;
                _settle.Stop();
            };
            _settle.Tick += (s, e) =>
            {
                _settle.Stop();
                RecentSearches.Add(SearchView.Asked(box));
            };
        }

        internal void Detach() => _settle.Stop();

        /// <summary>Lists what another page asks for.</summary>
        internal void Send(string words, bool regex = false)
        {
            _box.RegexEnabled = regex;
            Write(words);
            _sent = true;
        }

        void Write(string words)
        {
            _box.Text = words;
            _box.CaretIndex = words.Length;
            _box.Now();
        }

        /// <summary>The list shows what was asked: says how much that is, and by what.</summary>
        internal void Show(int found, int all)
        {
            _filters.On = ShowQuery(_box, _asked, Write, _time, Elapsed);
            _asked.Say(found, all, _box.PatternNotice, _asked.IsSearch ? "{0} of {1} files" : "{0} of {1} files shown");
            _settle.Stop();
            if (found > 0 && !_sent && _box.Text.Trim().Length > 0) _settle.Start();
        }

        // A search can contain several filters as well as a name. Each chip removes just its own part.
        internal static int ShowQuery(SearchBox box, ActiveFilterBar bar, Action<string> write, Took time, TimeSpan? elapsed, bool keepWords = false)
        {
            var filters = SearchView.Written(box);
            string Names()
            {
                string text = box.Text;
                for (int i = filters.Count - 1; i >= 0; i--) text = SearchView.Without(text, filters[i]);
                return text.Trim();
            }
            string words = Names();
            // A scope query can consist entirely of operators, for example video: or size:>1gb.
            bool searching = !string.IsNullOrWhiteSpace(box.Text);
            bool clearFiltersOnly = keepWords && words.Length > 0 && filters.Count > 0;
            time.Search(searching ? elapsed : null);
            bar.Describe(searching, clearFiltersOnly);
            // Look the positions up again on click. The box may have changed while a new search is running.
            void Remove(NameSearch.Written filter)
            {
                if (SearchView.Written(box).Find(now => now.Text == filter.Text) is { } found)
                    write(SearchView.Without(box.Text, found).TrimStart());
            }
            void Clear()
            {
                string text = "";
                if (clearFiltersOnly)
                {
                    text = box.Text;
                    foreach (var filter in Enumerable.Reverse(SearchView.Written(box))) text = SearchView.Without(text, filter);
                }
                write(text.TrimEnd());
            }
            bar.Show(Clear, filters.Select(filter => (SearchView.InWords(filter), (Action)(() => Remove(filter)), filter.Text, (Picker)null))
                .Append((words.Length != 0 ? ActiveFilterBar.Typed(words) : null, () => write(string.Join(" ", SearchView.Written(box).Select(filter => filter.Text))), null, null)).ToArray());
            return filters.Count;
        }
    }
}
