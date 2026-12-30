using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // What stands beside the list: the row that is chosen, with all there is to say about it; the folders inside it; what the
    // last run freed; else a picture of all that can be cleaned.
    internal partial class CleanupView
    {
        void Selection_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_selecting || !ReferenceEquals(e.OriginalSource, sender)) return;
            var list = (ListView)sender;
            if (list.SelectedItem != null)   // one row is chosen, whichever of the two lists it is in
            {
                _selecting = true;
                (list == Tools ? Items : Tools).UnselectAll();
                _selecting = false;
            }
            var row = list.SelectedItems.Count == 1 && list.SelectedItem is CleanRow { Heading: false } one ? one : null;
            if (row == _chosen) return;
            _chosen = row;
            if (Folders.Row != null && Folders.Row != row) Folders.Stop();
            ShowSide();
        }

        /// <summary>Selects a row in its list, as a click on it does.</summary>
        void Choose(CleanRow row)
        {
            var list = row.Group == CleanRow.Tools && !ToolsInList ? Tools : Items;
            if (list == Items && _headings[row.Section].Folded) Fold(_headings[row.Section], false);
            list.SelectedItem = row;
            V.ToTop(list, list.SelectedIndex, stay: true);
        }

        void CloseChosen_Click(object sender, RoutedEventArgs e) => Unchoose();

        void Unchoose()
        {
            Items.UnselectAll();
            Tools.UnselectAll();
        }

        void CloseFolders()
        {
            Folders.Stop();
            ShowSide();
        }

        void CloseTools_Click(object sender, RoutedEventArgs e) => Stack.LowerOpen = false;

        void PanesChanged()
        {
            Refilter();
            ShowSide();
        }

        /// <summary>The folders and the result stand beside the list; without room beside it, in its place.</summary>
        void ShowSide()
        {
            bool side = Panes.SideShown, folders = Folders.Row != null, lists = _listsOpen && !folders && (!side || _chosen == null),
                result = _result != null && !folders && !lists && (!side || _chosen == null);
            Host(Folders, folders && !side);
            Host(Outcome, result && !side);
            Host(Lists, lists && !side);
            OverList.Visibility = (folders || result || lists) && !side ? Visibility.Visible : Visibility.Collapsed;
            Listing.Visibility = OverList.IsVisible || OverList.Visibility == Visibility.Visible ? Visibility.Hidden : Visibility.Visible;
            Folders.Visibility = folders ? Visibility.Visible : Visibility.Collapsed;
            Outcome.Visibility = result ? Visibility.Visible : Visibility.Collapsed;
            Lists.Visibility = lists ? Visibility.Visible : Visibility.Collapsed;
            // a list needs more of the height than the map: where that is low, the tools below it go to the list
            Stack.LeastUpper = folders || result || lists ? 400 : 250;
            ShowPicture();
            if (folders) Folders.Show(Folders.Row, Folders.Row.NeedsRights, alone: !side);
            if (side) ShowChosen();
        }

        /// <summary>The map, unless a list has its place or only a strip of it is left.</summary>
        void ShowPicture() => Picture.Visibility = Folders.Visibility == Visibility.Visible || Outcome.Visibility == Visibility.Visible || Lists.Visibility == Visibility.Visible || Beside.ActualHeight is > 0 and < LeastPicture - 30 ?
            Visibility.Collapsed : Visibility.Visible;

        void Host(UIElement part, bool overList)
        {
            if (overList == (OverList.Child == part)) return;
            if (overList)
            {
                Beside.Children.Remove(part);
                OverList.Child = part;
                return;
            }
            OverList.Child = null;
            Beside.Children.Add(part);
        }

        void ShowChosen()
        {
            var row = _chosen;
            Chosen.Visibility = row == null ? Visibility.Collapsed : Visibility.Visible;
            Map.Choose(row);
            if (row == null) { Stack.Needs = 0; return; }
            ChosenName.Text = row.Name;
            ChosenSize.Text = row.Size == Format.Unknown ? "" : row.Size;
            ChosenFiles.Text = row.Files > 0 ? row.Keys ? ToolList.Count(row.Files, "entry", "entries") : ToolList.Count(row.Files, "file", "files") : "";
            ChosenNote.Text = row.Note ?? "";
            ChosenNote.ToolTip = row.NoteTip;
            ChosenNote.Foreground = V.Res(row.Blocked || row.Review ? "Text" : "Text2");
            ChosenText.Text = row.About;

            string path = row.Path;
            ChosenPlace.Visibility = path == null ? Visibility.Collapsed : Visibility.Visible;
            if (path != null)
            {
                // the folder's own name is what tells it from others
                string name = FileTree.NameIn(path);
                ChosenPath.Inlines.Clear();
                ChosenPath.Inlines.Add(new Run(path.Substring(0, path.Length - name.Length)));
                ChosenPath.Inlines.Add(new Run(name) { Foreground = V.Res("Text") });
                ChosenPath.ToolTip = path;
                int more = PathsOf(row).Count() - 1;
                MorePlaces.Visibility = more > 0 ? Visibility.Visible : Visibility.Collapsed;
                MorePlaces.Content = Words.Alone(string.Format(Words.Get("and {0} more"), more.ToString("N0")));
                InExplore.Visibility = InTree(row) >= 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            bool folders = Folders.Row == row;
            ChosenActs.Visibility = row.Act == null || folders ? Visibility.Collapsed : Visibility.Visible;
            ChosenAct.Content = row.Act;
            ChosenAct.IsEnabled = row.CanAct;
            ChosenAct.ToolTip = row.ActTip;
            ChosenRule.Visibility = row.Rule != null ? Visibility.Visible : Visibility.Collapsed;
            ActHint.Text = Hint(row);
            ActHint.FlowDirection = row.Item?.Command.Length > 0 ? FlowDirection.LeftToRight : Reading.Flow;
            MakeRoom();
        }

        /// <summary>The details come before the tools of Windows: in a low window they and the map have the tools' place too.</summary>
        void MakeRoom()
        {
            if (_chosen == null || Stack.ActualWidth <= 0) return;
            Chosen.Measure(new Size(Stack.ActualWidth, double.PositiveInfinity));
            Stack.Needs = Chosen.DesiredSize.Height + LeastPicture;
        }

        const double LeastPicture = 170;   // the map with its heading and its key, large enough to be of use

        static string Hint(CleanRow row) =>
            row.Folder != null ? Words.Get("Your build tools make it again the next time you build.") :
            row.Item.PreviewTempFiles ? Words.Get("Look inside first, and keep the folders you still need.") :
            row.Item.Command.Length > 0 ? row.Item.Command :
            row.Blocked && row.Cleans ? string.Format(Words.Get("{0} is running. Close it to clean this."), row.Item.BlockingName) :
            row.NeedsRights && row.Cleans ? Words.Get("Needs administrator rights.") :
            row.Item.CommandElevated ? Words.Get("Windows asks for permission first.") : "";

        void MorePlaces_Click(object sender, RoutedEventArgs e)
        {
            if (Dialogs.Confirm(_main, _chosen.Name, _chosen.About, Words.Get("Copy paths"), cancelText: "Close", items: PlacesOf(_chosen))) CopyPlaces();
        }

        void CopyPlaces() => Actions.CopyPath(PathCopy.Format(PathsOf(_chosen), PathCopy.Form.Full), _main);

        void CopyPlace_Click(object sender, RoutedEventArgs e) => CopyPlaces();

        void OpenPlace_Click(object sender, RoutedEventArgs e) => Actions.OpenFolder(_chosen.Path);

        void InExplore_Click(object sender, RoutedEventArgs e) => ShowInExplore(_chosen);

        void ChosenAct_Click(object sender, RoutedEventArgs e) => Act(_chosen);
    }
}
