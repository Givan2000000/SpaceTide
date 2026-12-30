#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Views
{
    public partial class LogView : IRenderPrep
    {
        /// <summary>Screenshots: parts joined by "+": "days" (a range of the chart), "size" (by size), "kind4" (kinds 4, by their bits), "state1", "pick3"
        /// (the fourth entry), or words to filter by.</summary>
        public void PrepareForRender(string action) => Prepared = Prepare(action);
        internal Task Prepared = Task.CompletedTask;

        async Task Prepare(string action)
        {
            await Settled();
            if (action == "log-check") return;   // it asks for what it checks itself
            foreach (string part in (action ?? "").Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int Number(int from) => int.Parse(part.Substring(from));
                if (part == "days") Days.AskForTest(20, 8);
                else if (part == "size") { _sort.Set("size", true); Filter(); }
                else if (part.StartsWith("kind", StringComparison.Ordinal)) Change(() => SetKinds(Number(4)));
                else if (part.StartsWith("state", StringComparison.Ordinal)) StatePicker.Choices[Number(5)].IsChecked = true;
                else if (part.StartsWith("pick", StringComparison.Ordinal)) PickForTest(Number(4));
                else Search.Text = part;
                await Settled();
            }
            for (int i = 0; i < 100 && _items == null && ItemArea.IsVisible; i++) await Task.Delay(20);
        }

        internal async Task Settled()
        {
            for (int i = 0; i < 1500 && (_reading != null || !_complete || _pace.IsEnabled || _filtering != null); i++) await Task.Delay(20);
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        internal IReadOnlyList<LogEntry> ShownForTest => _shown;
        internal LogEntry PickForTest(int nth)
        {
            for (int place = 0; place < _rows.Count; place++)
                if (!_rows[place].IsDay && nth-- == 0) { Choose(place); return _rows[place].Entry; }
            return null;
        }
        internal void FilterForTest(string words, int kinds, int state) => Change(() => { ClearFilters(); SetKinds(kinds); StatePicker.Choices[state].IsChecked = true; Search.Text = words; });
        internal async Task<List<LogItemRow>> FilesForTest(LogEntry entry)
        {
            for (int i = 0; i < 250 && (_detailed?.Id != entry.Id || _itemRows == null); i++) await Task.Delay(20);
            return Enumerable.Range(0, _itemRows?.Count ?? 0).Select(place => _itemRows[place]).ToList();
        }
        internal IEnumerable<string> FactsForTest => Facts.Children.OfType<TextBlock>().Select(text => text.Text);

        internal bool HasItemMenuForTest(int place)
        {
            Items.Pick(place, place);
            Items_ContextMenuOpening(Items, null);
            return Items.ContextMenu.Items.Count != 0;
        }

        internal async Task<string> ItemMenuForTest()
        {
            await Settled();
            for (int nth = 0; nth < Math.Min(60, _shown.Count); nth++)
            {
                var entry = PickForTest(nth);
                if (entry is not ActionSource.Entry { Action: { Record: not null, Copy: null } } action) continue;
                var row = (await FilesForTest(entry)).FirstOrDefault(r => r.Other.Length > 0);
                if (row == null) continue;
                Items.SelectedIndex = row.Place;
                Items_ContextMenuOpening(Items, null);
                await _placesAsked;
                bool Here(string path) => File.Exists(path) || Directory.Exists(path) || Directory.Exists(Path.GetDirectoryName(path) ?? "");
                string Says(object item) => item is MenuItem m ? m.Header + (m.IsEnabled ? "" : " (off)") : "-";
                var items = Items.ContextMenu.Items.Cast<object>().Select(Says).ToArray();
                string other = action.Action.Removal != null ? "Open kept file folder" : "Open destination folder", said = string.Join(", ", items.Take(4));
                return items.Length < 4 || items[0] != "Open original folder" + (Here(row.Path) ? "" : " (off)") || items[1] != other + (Here(row.Other) ? "" : " (off)") ||
                    items[2] != "-" || !items[3].StartsWith("Copy ", StringComparison.Ordinal) ? "wrong: " + said : said;
            }
            return "wrong: no entry with two paths among " + _shown.Count;
        }
    }
}
#endif
