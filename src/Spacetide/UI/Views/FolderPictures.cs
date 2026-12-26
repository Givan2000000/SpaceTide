using System;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>Beside the list of folders that hold the same files: the two that are chosen, one over the other, with their files by size.</summary>
    sealed class FolderPictures : DockPanel
    {
        readonly MapKey _key = new MapKey { ToolTip = Words.Get("Each box is a file. The larger the box, the larger the file.") };
        readonly TextBlock _none = V.Text(Words.Get("Choose two folders in the list to see their files here."), "EmptyText");
        readonly Grid _both = new Grid { Margin = new Thickness(14, 0, 12, 0) };
        readonly (PathText Path, TextBlock About, MatchPicture Picture)[] _sides = new (PathText, TextBlock, MatchPicture)[2];
        string[] _sizes = { "", "" };

        internal FolderPictures(Action close)
        {
            var cross = V.Button(null, (s, e) => close(), "PaneClose");
            SetDock(cross, Dock.Right);
            var title = V.Text(Words.Get("The chosen folders"), "PaneTitle");
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var head = new Border { Style = V.StyleOf("PaneHead"), Child = new DockPanel { Children = { cross, title } } };
            SetDock(head, Dock.Top);
            Children.Add(head);
            SetDock(_key, Dock.Bottom);
            Children.Add(_key);
            for (int side = 0; side < 2; side++) AddSide(side);
            _none.HorizontalAlignment = HorizontalAlignment.Center;
            _none.Margin = new Thickness(24, 60, 24, 0);
            Children.Add(new Grid { Children = { _both, _none } });
            Show(null, null);
        }

        void AddSide(int side)
        {
            var path = new PathText { NameWeight = FontWeights.SemiBold };
            var about = V.Text("", brush: V.Res("Text2"));
            about.Margin = new Thickness(10, 0, 0, 0);
            var picture = new MatchPicture(side == 0 ? MatchPicture.Shape.Left : MatchPicture.Shape.Right);
            picture.Pointed += said => about.Text = said ?? _sizes[side];
            SetDock(about, Dock.Right);
            var caption = new DockPanel { Margin = new Thickness(0, side == 0 ? 6 : 12, 0, 6), HorizontalAlignment = HorizontalAlignment.Left, Children = { about, path } };
            _both.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _both.RowDefinitions.Add(new RowDefinition());
            Grid.SetRow(caption, 2 * side);
            Grid.SetRow(picture, 2 * side + 1);
            _both.Children.Add(caption);
            _both.Children.Add(picture);
            _sides[side] = (path, about, picture);
        }

        /// <param name="match">Two folders with their lines; null for none.</param>
        internal void Show(FileTree tree, FolderMatch match)
        {
            _both.Visibility = match == null ? Visibility.Collapsed : Visibility.Visible;
            _none.Visibility = match == null ? Visibility.Visible : Visibility.Collapsed;
            _key.Say(match == null ? "" : Words.Get("Each box is a file"), drop: 1);
            if (match != null) foreach (var (color, name) in MatchPicture.Colors(match.Kind)) _key.Add(color, name, 0);
            for (int side = 0; side < 2; side++)
            {
                var (path, about, picture) = _sides[side];
                picture.Show(match);
                if (match == null) continue;
                int folder = side == 0 ? match.Left : match.Right;
                path.Path = tree.GetPath(folder);
                about.Text = _sizes[side] = Format.Bytes(side == 0 ? match.LeftOnDisk : match.RightOnDisk);
            }
        }
    }
}
