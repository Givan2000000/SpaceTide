using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// "2 items were left out": a word at the foot of the list about what could not be added to it, which opens to say why for
    /// each, and what can be done instead.  It stays until it is closed, so that nobody misses that the list is short of something.
    /// </summary>
    internal sealed class LeftOut : StackPanel
    {
        readonly TextBlock _title = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly Button _why, _offer;
        readonly StackPanel _reasons = new StackPanel();
        readonly Border _card;
        Action _act;

        /// <summary>Someone wants to choose from what is inside a folder that cannot be taken whole.</summary>
        internal event Action<string> InsideWanted;
        internal event Action CleanupWanted;

        public LeftOut()
        {
            VerticalAlignment = VerticalAlignment.Bottom;
            HorizontalAlignment = HorizontalAlignment.Left;
            Margin = new Thickness(12);
            MaxWidth = 640;
            Visibility = Visibility.Collapsed;
            _card = Card(new ScrollViewer { Content = _reasons, MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }, new Thickness(16, 12, 8, 4));
            _card.Margin = V.Space(bottom: 8);
            _title.Margin = V.Space(bottom: 1);   // (on the line of the words on the buttons)
            _why = V.Button(null, (s, e) => ShowWhy(_card.Visibility != Visibility.Visible), "Chip");
            _why.Margin = V.Space(left: 14);
            _offer = V.Button(null, (s, e) => _act(), "Chip");
            _offer.Margin = V.Space(left: 14);
            var close = V.Button(null, (s, e) => Visibility = Visibility.Collapsed, "CloseButton");
            close.Margin = V.Space(left: 14);
            var bar = Card(new OneLine { Children = { _title, _why, _offer, close } }, new Thickness(14, 4, 6, 4));
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            Children.Add(_card);
            Children.Add(bar);
        }

        static Border Card(UIElement content, Thickness padding) => new Plate { Style = V.StyleOf("PopCard"), Child = content, Padding = padding };

        void ShowWhy(bool open)
        {
            _card.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            _why.Content = Words.Get(open ? "Hide why" : "Show why");
        }

        /// <param name="title">"2 items were left out".</param>
        /// <param name="items">The first of them, with the reason for each; a folder can be offered to choose from.  None where the
        /// title says it all.</param>
        /// <param name="count">How many there are in all.</param>
        /// <param name="gone">They are no longer there: nothing inside them can be chosen.</param>
        internal void Show(string title, List<(string Path, bool Folder, string Why)> items, int count, string offer = null, Action act = null, bool gone = false)
        {
            _title.Text = title;
            _act = act;
            _offer.Content = offer;
            _offer.Visibility = offer == null ? Visibility.Collapsed : Visibility.Visible;
            _reasons.Children.Clear();
            foreach (var (path, folder, why) in items) _reasons.Children.Add(Reason(path, folder, why, gone));
            if (count > items.Count) _reasons.Children.Add(V.Text(string.Format(Words.Get("… and {0} more."), (count - items.Count).ToString("N0")), "Sub"));
            // (one reason is said at once, more of them on request)
            ShowWhy(count == 1);
            _why.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Visibility = Visibility.Visible;
        }

        // (its icon and the gap after it)
        const int UnderName = 24;

        FrameworkElement Reason(string path, bool folder, string why, bool gone)
        {
            string name = string.IsNullOrEmpty(path) ? "" : path.Length <= 3 ? path : FileTree.NameIn(path);
            var item = V.Text(name, weight: FontWeights.SemiBold);
            var place = V.Text(name.Length == (path?.Length ?? 0) ? "" : FileTree.FolderOf(path), "Sub");
            place.FlowDirection = FlowDirection.LeftToRight;
            place.Margin = V.Space(left: 8);
            item.TextTrimming = place.TextTrimming = TextTrimming.CharacterEllipsis;
            var head = new DockPanel { ToolTip = path, Margin = V.Space(right: 8),
                Children = { new ItemIcon { Symbol = ItemSymbol.ForPath(path ?? "", folder), Margin = V.Space(right: 6) }, item, place } };
            var lines = new StackPanel { Margin = V.Space(bottom: 12), Children = { head } };
            var words = V.Text(Words.Sentence(why), "Sub");
            words.TextWrapping = TextWrapping.Wrap;
            words.Margin = V.Space(top: 3, left: UnderName, right: 8);
            lines.Children.Add(words);
            if (path != null && Safety.IsUnder(path, Safety.WindowsDir)) lines.Children.Add(Link(Words.Get("Open Cleanup"), () => CleanupWanted?.Invoke()));
            else if (folder && !gone) lines.Children.Add(Link(Words.Get("Choose items inside…"), () => InsideWanted?.Invoke(path)));
            return lines;
        }

        static Button Link(string text, Action act)
        {
            var link = V.Button(text, (s, e) => act(), "Chip");
            link.HorizontalAlignment = HorizontalAlignment.Left;
            link.Margin = V.Space(top: 3, left: UnderName);
            return link;
        }
    }
}
