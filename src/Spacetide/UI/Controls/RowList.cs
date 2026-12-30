using System.Collections.Generic;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A list that is filtered while one types.  Another list in it is shown in the rows that are there: made anew from their
    /// template at every key, they took three times as long as the texts in them.
    /// </summary>
    public class RowList : ListView
    {
        readonly List<ListViewItem> _made = new List<ListViewItem>(), _spare = new List<ListViewItem>();

        public RowList()
        {
            VirtualizingPanel.SetCacheLength(this, new VirtualizationCacheLength(0));   // (no rows made for what is out of sight)
            SetResourceReference(StyleProperty, typeof(ListView));
        }

        protected virtual ListViewItem NewRow() => new ListViewItem();

        /// <summary>The rows are to look another way: those that were made are of no more use.</summary>
        protected void DropRows()
        {
            _made.Clear();
            _spare.Clear();
        }

        /// <summary>Chooses these rows and no others, told of once.</summary>
        internal void SelectRows(System.Collections.IEnumerable rows) => SetSelectedItems(rows);

        protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
        {
            base.OnItemsChanged(e);
            // (known before it is laid out: else rows that fill an empty list are laid out twice, without the bar and with it)
            if (Items.Count > 0) ScrollViewer.SetVerticalScrollBarVisibility(this, Items.Count > 500 ? ScrollBarVisibility.Visible : ScrollBarVisibility.Auto);
            if (e.Action != NotifyCollectionChangedAction.Reset || _made.Count == 0) return;
            _made.Reverse();   // (the first is taken first: a row that stays where it is has nothing to draw again)
            _spare.AddRange(_made);
            _made.Clear();
        }

        protected override DependencyObject GetContainerForItemOverride()
        {
            var row = _spare.Count == 0 ? NewRow() : _spare[_spare.Count - 1];
            if (_spare.Count > 0) _spare.RemoveAt(_spare.Count - 1);
            _made.Add(row);
            return row;
        }
    }
}
