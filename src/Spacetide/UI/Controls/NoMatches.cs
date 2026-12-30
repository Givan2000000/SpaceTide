using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>What a list says in its middle while no row passes its filter, in the same words on every page: that nothing
    /// matches, or what is wrong with the filter.  The page may have another reason for an empty list to give (<see cref="Say"/>).</summary>
    public sealed class NoMatches : EmptyState
    {
        internal const string Title = "Nothing matches", Help = "Try changing or clearing the filters above.", Faulty = "This filter cannot be used";
        readonly ContentControl _sign = new ContentControl { Style = V.StyleOf("EmptySign") };
        readonly TextBlock _title = new TextBlock { Style = V.StyleOf("EmptyTitle") }, _text = new TextBlock { Style = V.StyleOf("EmptyText") };

        /// <summary>The sign of the page, beside what only that page says; a filter has its own.</summary>
        public Geometry Sign { get => (Geometry)GetValue(SignProperty); set => SetValue(SignProperty, value); }
        public static readonly DependencyProperty SignProperty = DependencyProperty.Register(nameof(Sign), typeof(Geometry), typeof(NoMatches));

        /// <summary>What it says besides the title.</summary>
        internal string Text => _text.Text;
        internal string Heading => _title.Text;

        public NoMatches()
        {
            Visibility = Visibility.Collapsed;
            Margin = new Thickness(12, 36, 12, 8);
            IsHitTestVisible = false;
            foreach (UIElement part in new UIElement[] { _sign, _title, _text }) Children.Add(part);
        }

        /// <param name="none">Whether the filter leaves nothing.</param>
        /// <param name="problem">What is wrong with it, if anything.</param>
        internal void Show(bool none, string problem = null) =>
            Put(Visuals.Icon("IcFilter"), !none ? null : Words.Get(problem == null ? Title : Faulty), Words.Get(problem ?? Help));

        /// <summary>The same where the box searches a place, as on Disk usage.</summary>
        internal void ShowSearch(bool none, NameSearch.Query asked, string problem = null) =>
            Put(Visuals.Icon("IcSearch"), !none ? null : Words.Get(problem == null ? NoneFound : Faulty), Words.Get(problem ?? WhyNone(asked)));

        internal const string NoneFound = "Nothing found";
        internal static string WhyNone(NameSearch.Query asked) =>
            asked.HasFilters ? "No file or folder in this location matches these filters." : asked.IsRegex ? "No file or folder in this location matches this pattern."
            : "No file or folder in this location matches your search.";

        /// <summary>Something else than a filter leaves the list empty; without a title nothing does.</summary>
        /// <param name="way">What the button under it says, and what it does.</param>
        internal void Say(string title, string text = null, string way = null, System.Action does = null)
        {
            Put(Sign, title, text);
            if (_way != null) Children.Remove(_way);
            IsHitTestVisible = way != null;
            if (way == null) return;
            _way = V.Button(way, (s, e) => does());
            _way.HorizontalAlignment = HorizontalAlignment.Center;
            _way.Margin = V.Space(top: 14);
            Children.Add(_way);
        }
        Button _way;

        void Put(Geometry sign, string title, string text)
        {
            if (_way != null) _way.Visibility = Visibility.Collapsed;
            Visibility = string.IsNullOrEmpty(title) ? Visibility.Collapsed : Visibility.Visible;
            if (Visibility != Visibility.Visible) return;
            (_sign.Tag, _title.Text, _text.Text) = (sign ?? Visuals.Icon("IcFilter"), title, text ?? "");
            _text.Visibility = _text.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
