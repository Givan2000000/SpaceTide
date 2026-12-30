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
    /// The text box over a list, in one of two roles.  A filter narrows the list it stands over: a funnel, "Filter by name".  A
    /// search looks through a place and everything below it: a magnifier, and a hint that names the place (<see cref="Searches"/>).
    /// While it is empty it shows the hint (its Tag), else a cross that empties it again - as Esc does.  It looks like the
    /// segmented filters next to it (Theme.xaml).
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
        internal FrameworkElement GuideButton => GetTemplateChild("PART_Guide") as FrameworkElement;
        public bool GuideOpen { get => (bool)GetValue(GuideOpenProperty); set => SetValue(GuideOpenProperty, value); }

        /// <summary>The box looks for the words in a place at every depth, instead of narrowing the list it stands over.</summary>
        public bool Searches { get => _searches || HasGuide; set => _searches = value; }
        bool _searches;

        /// <summary>A search: it also has the guide to what can be asked.  In a list's filter part of a name is typed, and that needs no
        /// explaining.</summary>
        public bool HasGuide { get; set; }

        /// <summary>The search lists files alone: folders are not offered.</summary>
        internal bool FilesAlone { get; set; }

        /// <summary>Lists at once what is in the box, where something chosen was put there and nothing more is typed.</summary>
        internal Action Now { get; set; }

        /// <summary>The hint of a box that searches: which place.  Without its name where there is little room.</summary>
        internal static string SearchOf(string place) =>
            (string.IsNullOrEmpty(place) ? "" : string.Format(Words.Get("Search {0}"), place) + "|") + Words.Get("Search");

        /// <summary>The hint of a box over a list of files: what it goes by, and that a pattern works.  Without the example where there is little room.</summary>
        public static string OfFiles => Words.Get("Filter by name, or *.mp4") + "|" + Words.Get("Filter by name");
        public static string OfFileTypes => Words.Get("Filter by name or path") + "   ·   video:   pic:   ext:jpg;png|" + Words.Get("Filter by name or path");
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
            if (query.IsRegex && !query.LooksAtPaths && (query.Asked & NameSearch.RowFacts.Date) == 0) _expression = query;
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

        /// <summary>The box was emptied by hand, with its cross or with keys, for other words.  Escape empties it too, and is the way out.</summary>
        internal event Action Emptied;
        bool _held;     // there were words in it when a key went down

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
            if (Searches) (GetTemplateChild("Sign") as Path)?.SetResourceReference(Path.DataProperty, "IcSearch");
            if (HasGuide) _line = (GetTemplateChild("PART_ContentHost") as FrameworkElement)?.Parent as Grid;
            ShowTerms();
            _alert = GetTemplateChild("PART_PatternAlert") as Path;
            ShowNotice();
            if (GetTemplateChild("PART_Clear") is ButtonBase clear)
                clear.Click += (s, e) =>
                {
                    Clear();
                    Focus();
                    Emptied?.Invoke();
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
            _held |= Text.Length > 0;   // (a key held down goes on over an empty box)
            base.OnPreviewKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            bool emptied = _held && Text.Length == 0 && e.Key != Key.Escape;
            _held = Text.Length > 0;
            if (emptied) Emptied?.Invoke();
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
