using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    // What a run did, in the place of the list until the person goes on: every item with its result, what was not done and
    // why first.  What was not done is still in the list behind it.
    internal partial class QueueList
    {
        Outcome _outcome;
        HashSet<string> _left;

        /// <summary>The result on show; null while the list itself is.</summary>
        internal Outcome Outcome => _outcome;

        /// <summary>What Retry takes, such as "3 files": what the run was given, did not do and is still in the list; null for nothing.</summary>
        internal string Left { get; private set; }

        /// <param name="left">What the run was given and did not do, by path; null for all that is still listed.</param>
        internal void ShowOutcome(Outcome outcome, HashSet<string> left = null)
        {
            if (outcome != null)
            {
                Refresh();   // (the list behind it without what is done)
                _left = left;
                var sum = new PickedSum();
                foreach (int place in LeftPlaces()) sum.Add(_items, _shown[place]);
                Left = sum.Count == 0 ? null : ToolList.Items(sum.Count, sum.Folders);
            }
            DisplayResult(outcome);
        }

        // History shows the same grouped rows without binding an editor or any file actions.
        internal void ShowHistory(string page, Outcome outcome)
        {
            ResultColumns(page);
            DisplayResult(outcome);
        }

        void DisplayResult(Outcome outcome)
        {
            _outcome = outcome;
            bool shown = outcome != null;
            if (shown) _counting?.Cancel();
            Listed.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
            Top.Box = shown ? null : Filters.Names;   // the filter changes the working list
            HeadTools.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
            DoneTitle.Visibility = BackToList.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            Say(outcome?.Note);
            Trouble.Visibility = outcome?.Problem != null ? Visibility.Visible : Visibility.Collapsed;
            // (Undo and Open come first now; a new list is begun with an ordinary button)
            Add.Style = V.StyleOf(shown || Total > 0 ? "AddMore" : "AddItems");
            if (!shown)
            {
                Done.Visibility = Visibility.Collapsed;
                Done.ItemsSource = null;
                return;
            }
            SelectNone.Visibility = ClearList.Visibility = ColumnsButton.Visibility = Filtered.Visibility = Visibility.Collapsed;
            DoneTitle.Text = outcome.Title;
            Status.Text = SizeNow.Text = "";
            Spent.Show(outcome.Took);
            PlaceColumn.Header = outcome.Places;
            Done.Visibility = Visibility.Visible;
        }

        IEnumerable<int> LeftPlaces() => Enumerable.Range(0, _shown.Length).Where(place => _left == null || _left.Contains(_items.Path(_shown[place])));

        /// <summary>Goes back to the list with what is left of the run chosen; false when none of it is listed any more.</summary>
        internal bool ChooseLeft()
        {
            Refresh();
            var places = LeftPlaces().ToArray();
            if (places.Length < _shown.Length) Files.Pick(places);
            return places.Length > 0;
        }

        // Its rows are made once it is seen, and its width known: made for wider columns they would keep the list scrolling sideways.
        void Done_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!Done.IsVisible || _outcome == null) return;
            Done.UpdateLayout();
            ShowOutcomeRows();
        }

        /// <summary>A line under the head of the list: what holds for all that is listed.</summary>
        internal void Say(string note)
        {
            Said.Visibility = note != null ? Visibility.Visible : Visibility.Collapsed;
            Said.Text = note ?? "";
        }

        void ShowOutcomeRows()
        {
            if (!Done.IsVisible) return;
            Trouble.Content = _outcome.OnlyTrouble ? Words.Get("Show all") : _outcome.Problem;
            var rows = _outcome.Rows();
            LazyRows.ScrollBy(Done, rows.Count);
            Done.ItemsSource = rows;
            _doneWidths.ContentChanged();
        }

        void Trouble_Click(object sender, RoutedEventArgs e)
        {
            _outcome.OnlyTrouble = !_outcome.OnlyTrouble;
            ShowOutcomeRows();
        }

        void BackToList_Click(object sender, RoutedEventArgs e) => Refresh();

        void Done_Click(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject hit && ItemsControl.ContainerFromElement(Done, hit) is ListViewItem row) Fold(row.Content as OutcomeRow);
        }

        void Done_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space || !(e.OriginalSource is ListViewItem { Content: OutcomeRow row })) return;
            Fold(row);
            e.Handled = true;
        }

        /// <summary>Enter: opens or closes the group whose heading the keyboard is on.</summary>
        internal void FoldChosen()
        {
            if (Done.IsKeyboardFocusWithin) Fold(Done.SelectedItem as OutcomeRow);
        }

        void Fold(OutcomeRow row)
        {
            if (row == null || !row.Heading) return;
            row.Group.Open = !row.Group.Open;
            ShowOutcomeRows();
            V.GoTo(Done, row.Place);   // (the rows are made anew: the keyboard carries on where it was)
        }
    }
}
