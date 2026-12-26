using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shapes;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The text box that filters a list: a funnel (a magnifier for the search of Explore), the hint (its Tag) while it is empty,
    /// and a cross that empties it again - as Esc does.  It looks like the segmented filters next to it (Theme.xaml).
    /// </summary>
    public sealed class SearchBox : TextBox
    {
        public static readonly DependencyProperty RegexEnabledProperty = DependencyProperty.Register(
            nameof(RegexEnabled), typeof(bool), typeof(SearchBox), new PropertyMetadata(false,
                (box, e) => ((SearchBox)box).Changed()));
        public bool RegexEnabled
        {
            get => (bool)GetValue(RegexEnabledProperty);
            set => SetValue(RegexEnabledProperty, value);
        }

        /// <summary>Whether the box offers its regular expression switch; a list searched by plain words leaves it out.</summary>
        public bool OffersRegex { get; set; } = true;

        public static readonly DependencyProperty ShowSearchToolsProperty = DependencyProperty.Register(
            nameof(ShowSearchTools), typeof(bool), typeof(SearchBox), new PropertyMetadata(true));
        public bool ShowSearchTools
        {
            get => (bool)GetValue(ShowSearchToolsProperty);
            set => SetValue(ShowSearchToolsProperty, value);
        }

        /// <summary>The guide to what can be asked is open beside the box.</summary>
        public static readonly DependencyProperty GuideOpenProperty = DependencyProperty.Register(
            nameof(GuideOpen), typeof(bool), typeof(SearchBox), new PropertyMetadata(false));
        public bool GuideOpen { get => (bool)GetValue(GuideOpenProperty); set => SetValue(GuideOpenProperty, value); }

        /// <summary>The box searches everything that was scanned, and has the guide to what can be asked.  The box over any other list
        /// only narrows that list and needs no explaining: part of a name is typed.</summary>
        public bool HasGuide { get; set; }

        /// <summary>The hint of a box over a list of files: what it goes by, and that a pattern works.  Without the example where there is little room.</summary>
        public static string OfFiles => Words.Get("Filter by name, or *.mp4") + "|" + Words.Get("Filter by name");
        public static string OfPaths => Words.Get("Filter by name, path, or *.mp4") + "|" + Words.Get("Filter by name or path");

        /// <summary>The box is a line at the top of the page's list (ListTop).</summary>
        public static readonly DependencyProperty InListProperty = DependencyProperty.Register(
            nameof(InList), typeof(bool), typeof(SearchBox), new PropertyMetadata(false));
        public bool InList { get => (bool)GetValue(InListProperty); set => SetValue(InListProperty, value); }

        public string RegexToolTip { get; set; }

        /// <summary>What the rows of the box's list can answer, and so which filters it takes; everything, unless a page says less.</summary>
        internal NameSearch.RowFacts Answers
        {
            get => _answers;
            set
            {
                if (_answers == value) return;
                _answers = value;
                if (Text.Length > 0) Changed();   // (another list: what is typed may ask for something this one does not have)
            }
        }
        NameSearch.RowFacts _answers = NameSearch.RowFacts.All;

        /// <summary>Enter belongs to the box, not to the page: it goes on into the list (IntoList).</summary>
        internal bool Leads { get; set; }

        internal enum PatternInput { Filter, List, Replacement }
        internal PatternInput Input { get; set; }
        NameSearch.Query _expression;
        internal string PatternProblem { get; private set; }
        internal string PatternNotice { get; private set; }
        Path _alert;

        // Validate before the typing delay. Keep only expressions, since a normal query can
        // contain relative dates or build a large path cache for one search.
        internal NameSearch.Query ReadQuery()
        {
            // (one that took too long, which the box did not know, is tried again)
            if (_expression != null && (_expression.Problem == null || PatternProblem != null)) return _expression;
            var query = new NameSearch.Query(Text, RegexEnabled, Words.Get, Answers);
            if (query.IsRegex && !query.LooksAtPaths) _expression = query;
            Inspect(query.Regex, query.Problem);
            return query;
        }

        internal bool InvalidQuery => (RegexEnabled || Text.TrimEnd().EndsWith("/", StringComparison.Ordinal)) &&
            ReadQuery() is { IsRegex: true, Problem: not null };

        void Inspect(Regex expression, string problem)
        {
            if (problem != null) PatternProblem = problem;
            else if (expression != null && PatternNotice == null)
            {
                try
                {
                    if (expression.IsMatch(""))
                        PatternNotice = "This expression matches empty text, so unrelated names may match.";
                }
                catch (RegexMatchTimeoutException) { PatternNotice = NameSearch.Query.TooSlow; }
            }
            if (PatternProblem != null || PatternNotice != null) ShowNotice();
        }

        void ShowNotice()
        {
            string message = Words.Get(PatternProblem ?? PatternNotice);
            AutomationProperties.SetHelpText(this, message ?? "");
            if (_alert == null) return;
            _alert.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
            _alert.ToolTip = message;
            _alert.SetResourceReference(Shape.FillProperty, PatternProblem == null ? "Warning" : "DangerBrush");
        }

        public event EventHandler FilterChanged;
        void Changed()
        {
            _expression = null;
            if (PatternProblem != null || PatternNotice != null)
            {
                PatternProblem = PatternNotice = null;
                ShowNotice();
            }
            // Explore accepts a list of patterns. Rename matches the exact text, including spaces.
            if (Input == PatternInput.List && RegexEnabled)
            {
                foreach (var pattern in ItemFilter.Split(Text))
                {
                    Inspect(Patterns.Make(pattern, false, Patterns.MatchMilliseconds, out var problem, Words.Get), problem);
                    if (problem != null) break;
                }
            }
            else if (Input == PatternInput.Replacement)
            {
                string pattern = Text;
                if (pattern.Length > 0 && (Patterns.Unwrap(ref pattern) || RegexEnabled))
                    Inspect(Patterns.Make(pattern, false, Patterns.MatchMilliseconds, out var problem, Words.Get), problem);
            }
            FilterChanged?.Invoke(this, EventArgs.Empty);
        }
        protected override void OnTextChanged(TextChangedEventArgs e)
        {
            base.OnTextChanged(e);
            // (as the Filters button: words in it leave something out of the list)
            if (ShowSearchTools && Text.Length > 0) SetResourceReference(BorderBrushProperty, "PickEdge");
            else ClearValue(BorderBrushProperty);
            ShowTerms();
            Changed();
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            if (HasGuide) (GetTemplateChild("Sign") as Path)?.SetResourceReference(Path.DataProperty, "IcSearch");
            if (HasGuide) _line = (GetTemplateChild("PART_ContentHost") as FrameworkElement)?.Parent as Grid;
            ShowTerms();
            _alert = GetTemplateChild("PART_PatternAlert") as Path;
            ShowNotice();
            if (GetTemplateChild("PART_Clear") is ButtonBase clear)
                clear.Click += (s, e) =>
                {
                    Clear();
                    Focus();
                };
            // A click on the regular expression switch changes how the text is read, not where you type: the text keeps
            // the keyboard (and its caret).  Space on the switch, reached with Tab, leaves the keyboard on the switch.
            if (GetTemplateChild("PART_Regex") is ButtonBase regex)
            {
                if (!OffersRegex) regex.Visibility = Visibility.Collapsed;
                if (RegexToolTip != null) regex.ToolTip = RegexToolTip;
                regex.Click += (s, e) =>
                {
                    if (!(InputManager.Current.MostRecentInputDevice is KeyboardDevice)) Focus();
                };
            }
            if (GetTemplateChild("PART_Guide") is ButtonBase guide)
            {
                guide.Visibility = HasGuide ? Visibility.Visible : Visibility.Collapsed;
                guide.Click += (s, e) => (Window.GetWindow(this) as MainWindow)?.ToggleSearchGuide();
            }
        }

        /// <summary>What the search understood of the text, drawn into the box; null in the box of any other list, and until
        /// something is typed.</summary>
        internal SearchTerms Terms { get; private set; }
        Grid _line;
        void ShowTerms()
        {
            if (Terms != null || _line == null || Text.Length == 0) return;
            Grid.SetColumn(Terms = new SearchTerms(this) { Take = TakeMeant }, 1);
            _line.Children.Insert(0, Terms);
        }
        /// <summary>A filter takes the place of the last word: what is left of the text without it, and the filter.</summary>
        internal System.Action<string, Views.SearchView.Offer> TakeMeant { get; set; }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && Terms?.TakeMeant() == true) e.Handled = true;
            base.OnPreviewKeyDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (GuideOpen && e.Key == Key.Escape)
            {
                (Window.GetWindow(this) as MainWindow)?.ShowGuide(null);
                e.Handled = true;
                return;
            }
            if (ShowSearchTools && e.Key == Key.Escape && Text.Length > 0)
            {
                Clear();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }
    }
}
