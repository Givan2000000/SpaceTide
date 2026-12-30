using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>What became of the items a page worked on: groups of them, what was not done first, each with its result in words.</summary>
    internal sealed class Outcome
    {
        // (more rows than anyone reads would only hold memory; the headings count all of them)
        internal const int Most = 65536;

        internal sealed class Group
        {
            readonly IReadOnlyList<IPickedItem> _items;
            readonly Func<IPickedItem, string> _why, _place;
            // what fills the folders, asked before the scan is read again: by then one that was moved or deleted is not in it
            readonly FileCategory[] _filled;
            internal readonly string Title, Count, Word, Icon, Ink;
            /// <summary>The one reason all of them have, said once under the heading; null where each has its own.</summary>
            internal readonly string Reason;
            internal readonly bool Trouble;
            internal readonly long Bytes, More;
            internal bool Open = true;

            /// <param name="title">"Still in the list".</param>
            /// <param name="many">How many that is: "2 files".</param>
            /// <param name="word">What it says for each: "Not moved".</param>
            /// <param name="trouble">Not what was asked for: these are what the filter in the head leaves.</param>
            /// <param name="why">The reason for one item, on a line of its own; null for none.</param>
            /// <param name="place">The folder shown for one item.</param>
            /// <param name="count">How many there are, where not every one is among the items.</param>
            /// <param name="bytes">Their size then; without it none is said.</param>
            internal Group(string title, string many, string word, string icon, string ink, bool trouble, IReadOnlyList<IPickedItem> items,
                Func<IPickedItem, string> why, Func<IPickedItem, string> place, long count = -1, long bytes = 0)
            {
                (Title, Count, Word, Icon, Ink, Trouble, _why, _place) = (title, many, word, icon, ink, trouble, why, place);
                if (count > items.Count) Bytes = bytes;
                else foreach (var item in items) Bytes += Math.Max(0, item.Bytes);
                _items = items.Count > Most ? items.Take(Most).ToArray() : items;
                More = Math.Max(count, items.Count) - _items.Count;
                if (AppState.I.Tree is FileTree tree && _items.Any(item => item.IsFolder))
                    _filled = _items.Select(item => item.IsFolder ? QueueRow.KindOf(item, tree, out _) : FileCategory.Folder).ToArray();
                if (why == null || _items.Count < 2) return;
                string first = why(_items[0]);
                if (string.IsNullOrEmpty(first) || !_items.All(item => why(item) == first)) return;
                (Reason, _why) = (first, null);
            }

            /// <summary>It says why, of all of them or of each.</summary>
            internal bool Gives => Reason != null || _why != null;
            internal IEnumerable<(string Path, string Reason)> Reasons() => _items.Select(item => (item.Path, Reason ?? _why(item)));
            internal long Largest => _items.Count == 0 ? 0 : _items.Max(item => item.Bytes);
            internal IReadOnlyList<IPickedItem> Items => _items;
            internal bool LacksRights => !Elevation.IsAdministrator && (Elevation.Lacks(Reason) || _why != null && _items.Any(item => Elevation.Lacks(_why(item))));
            internal int Rows => !Open ? 1 : 1 + _items.Count + (More > 0 ? 1 : 0);

            internal OutcomeRow Row(int place, int index, long most) => index == 0 ? new OutcomeRow(place, this, null) :
                index > _items.Count ? new OutcomeRow(place, null, string.Format(Words.Get("… and {0} more."), More.ToString("N0"))) :
                new OutcomeRow(place, _items[index - 1], this, _why?.Invoke(_items[index - 1]), _place(_items[index - 1]), most, _filled?[index - 1] ?? FileCategory.Folder);
        }

        /// <summary>"Moved 8 items to the Recycle Bin, 13.8 GB", and what was not done as asked; null when all was.</summary>
        internal string Title, Problem;
        internal TimeSpan Took;
        /// <summary>How much of it was done.</summary>
        internal long Bytes;
        /// <summary>Something was done at all.</summary>
        internal bool Did = true;
        /// <summary>How much that is in words ("30 files"), and the items of which nothing was done, as it was chosen.</summary>
        internal string Amount = "";
        internal HashSet<string> Left = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>What else there is to say about all of it; null for nothing.</summary>
        internal string Note;
        /// <summary>Said of what was done where it cannot be undone.</summary>
        internal string Lasting;
        /// <summary>What the folders are: where the items were, or where they are now.</summary>
        internal string Places = Words.Get("Folder");
        internal readonly List<Group> Groups = new List<Group>();
        /// <summary>Only what was not done as asked is listed.</summary>
        internal bool OnlyTrouble;

        /// <summary>What was not done, with the reasons, goes into the error log.</summary>
        internal void Record(string page)
        {
            if (Problem == null) return;
            var failed = Groups.Where(group => group.Trouble && group.Gives).ToArray();
            ErrorLog.Add(page, Title + ". " + Problem, failed.SelectMany(group => group.Reasons()), failed.Sum(group => group.Items.Count + group.More));
        }

        /// <summary>Windows refused some of it for lack of rights.</summary>
        internal bool LacksRights => Groups.Any(group => group.LacksRights);

        internal LazyRows<OutcomeRow> Rows()
        {
            var shown = Groups.Where(group => group.Trouble || !OnlyTrouble).ToArray();
            var starts = new int[shown.Length + 1];
            for (int i = 0; i < shown.Length; i++) starts[i + 1] = starts[i] + shown[i].Rows;
            long most = Groups.Count == 0 ? 0 : Groups.Max(group => group.Largest);
            return new LazyRows<OutcomeRow>(starts[shown.Length], place =>
            {
                int group = 0;
                while (starts[group + 1] <= place) group++;
                return shown[group].Row(place, place - starts[group], most);
            }, row => row.Place);
        }
    }

    /// <summary>One line of an <see cref="Outcome"/>: the heading of a group, or an item of it.</summary>
    internal sealed class OutcomeRow : FixedRow
    {
        internal readonly int Place;
        internal readonly Outcome.Group Group;

        /// <summary>Where the item is, or was.</summary>
        public string Path { get; }
        public string Name { get; }
        public override string ToString() => Name;
        public string Size { get; }
        public string Word { get; }
        public string Why { get; }
        public string Folder { get; }
        public bool Heading => Group != null;
        public ItemSymbol Icon { get; }
        public Geometry Sign { get; }
        public string Ink { get; } = "Text";
        public double BarShare { get; }
        /// <summary>None behind what was not done: its reason stands there in the color of trouble.</summary>
        public Brush BarInk => Heading || _trouble || !ShareBars.BehindRows ? null : ShareBars.Row(0, _kind);
        readonly FileCategory _kind;
        readonly bool _trouble;
        /// <summary>A heading's own color: that of its trouble, if what follows is any.</summary>
        public string TitleInk => Group?.Trouble == true ? Group.Ink : "Text";

        internal OutcomeRow(int place, Outcome.Group group, string more)
        {
            Place = place;
            Group = group;
            Name = group?.Title ?? more;
            if (group == null) return;
            Size = group.Bytes > 0 ? Format.Bytes(group.Bytes) : "";
            Word = group.Count;
            Why = group.Reason;
            Sign = Visuals.Icon(group.Open ? "IcChevronDown" : "IcChevronRight");
            if (group.Trouble) Ink = group.Ink;
        }

        internal OutcomeRow(int place, IPickedItem item, Outcome.Group group, string why, string folder, long most, FileCategory filled)
        {
            Place = place;
            Path = System.IO.Path.Combine(folder ?? "", item.Name);
            Name = item.Name;
            Size = item.Bytes < 0 ? "" : Format.Bytes(item.Bytes);
            Word = group.Word;
            Why = why;
            Folder = folder;
            Sign = Visuals.Icon(group.Icon);
            Ink = group.Ink;
            _trouble = group.Trouble;
            BarShare = QueueRow.Share(item.Bytes, most);
            _kind = item.IsFolder ? filled : FileTypes.OfName(item.Name);
            Icon = filled != FileCategory.Folder ? ItemSymbol.FolderFilledWith(filled) : ItemSymbol.ForPath(item.Path, item.IsFolder);
        }
    }
}
