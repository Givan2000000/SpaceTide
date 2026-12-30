using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// What the search understood, shown in its box while it is typed: a quiet plate behind every word that is a filter
    /// (size:&gt;1gb), and at the end the filter that the last word may stand for (video), which Tab or a click takes.
    /// </summary>
    sealed class SearchTerms : Grid
    {
        static readonly DependencyProperty PlateProperty = DependencyProperty.Register("Plate", typeof(Brush), typeof(SearchTerms), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        readonly SearchBox _box;
        readonly TextBlock _name = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        readonly Button _offer;
        readonly List<Rect> _plates = new List<Rect>();
        List<NameSearch.Written> _filters = new List<NameSearch.Written>();
        SearchView.Offer? _meant;
        bool _waits;

        /// <summary>The filter takes the place of the word: what is left of the text without it, and the filter.</summary>
        internal Action<string, SearchView.Offer> Take;

        internal SearchTerms(SearchBox box)
        {
            _box = box;
            ClipToBounds = true;
            SetResourceReference(PlateProperty, "SelectionBg");
            var sign = V.Icon("IcFilter", 11, V.Res("Text2"));
            sign.Margin = V.Space(right: 6);
            var key = V.Text("Tab", size: 11.5, brush: V.Res("Text2"));
            key.Margin = V.Space(left: 8);
            key.VerticalAlignment = VerticalAlignment.Center;
            _offer = new Button
            {
                Style = V.StyleOf("Chip"), FontSize = 12, MinHeight = 22, Height = 22, Padding = new Thickness(8, 0, 8, 1), Margin = V.Space(right: 6), Focusable = false,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden, Cursor = Cursors.Arrow,
                ToolTip = Words.Get("Use this filter instead of searching names for the word"),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { sign, _name, key } },
            };
            _offer.Click += (s, e) => TakeMeant();
            Children.Add(_offer);
            box.FilterChanged += (s, e) => Read();
            box.SelectionChanged += (s, e) => { if (_meant != null) Follow(); };
            box.SizeChanged += (s, e) => Follow();
            box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => Follow()));
            Read();
        }

        string LastWord => _box.Text.Substring(_box.Text.LastIndexOf(' ') + 1);

        void Read()
        {
            _filters = _box.Text.IndexOf(':') < 0 ? new List<NameSearch.Written>() : SearchView.Written(_box);
            // (inside "words in quotes" and in an expression a word stands for itself)
            _meant = _box.Text.Length > 200 || _box.Text.Count(letter => letter == '"') % 2 == 1 || _box.ReadQuery().IsRegex ? null : SearchView.Meant(LastWord);
            if (_box.FilesAlone && _meant?.Of == NameSearch.TermKind.Folders) _meant = null;
            if (_meant is { } known && _filters.Exists(filter => filter.Text.Equals(known.Token, StringComparison.OrdinalIgnoreCase))) _meant = null;
            if (_meant is { } offer)
            {
                _name.Text = offer.Name;
                AutomationProperties.SetName(_offer, offer.Name);
            }
            if (_filters.Count > 0 || _plates.Count > 0 || _meant != null || _offer.IsVisible) Follow();
        }

        // The words have their places once the box is laid out: with the text just typed that is before it is drawn.
        void Follow()
        {
            if (_waits) return;
            _waits = true;
            _box.LayoutUpdated += Place;
            InvalidateArrange();
        }

        void Place(object sender, EventArgs e)
        {
            _box.LayoutUpdated -= Place;
            _waits = false;
            if (!_box.IsVisible) return;
            var toHere = _box.TransformToVisual(this);
            Rect At(int letter) => _box.GetRectFromCharacterIndex(letter) is { IsEmpty: false } at ? toHere.TransformBounds(at) : Rect.Empty;
            _plates.Clear();
            foreach (var filter in _filters)
            {
                if (filter.Start + filter.Length > _box.Text.Length) continue;
                Rect from = At(filter.Start), to = At(filter.Start + filter.Length);
                if (!from.IsEmpty && !to.IsEmpty) _plates.Add(new Rect(new Point(Math.Round(Math.Min(from.X, to.X)) - 1, from.Y - 1), new Point(Math.Round(Math.Max(from.X, to.X)) + 1, from.Bottom + 1)));
            }
            InvalidateVisual();
            bool room = false;
            if (_meant != null && _box.CaretIndex == _box.Text.Length && _box.SelectionLength == 0)
            {
                _offer.Measure(new Size(double.PositiveInfinity, ActualHeight));
                room = At(_box.Text.Length) is { IsEmpty: false } end && end.Right + 12 + _offer.DesiredSize.Width <= ActualWidth;
            }
            _offer.Visibility = room ? Visibility.Visible : Visibility.Hidden;
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            foreach (var plate in _plates) dc.DrawRoundedRectangle((Brush)GetValue(PlateProperty), null, plate, 3, 3);
        }

        /// <summary>Takes the filter that is offered; false when there is none.</summary>
        internal bool TakeMeant()
        {
            if (_offer.Visibility != Visibility.Visible || _meant is not { } offer) return false;
            Take?.Invoke(_box.Text.Substring(0, _box.Text.Length - LastWord.Length).TrimEnd(), offer);
            _box.Focus();
            return true;
        }

#if TESTS
        internal int PlatesForTest => _plates.Count;
        internal string MeantForTest => _offer.Visibility == Visibility.Visible ? _name.Text : null;
#endif
    }
}
