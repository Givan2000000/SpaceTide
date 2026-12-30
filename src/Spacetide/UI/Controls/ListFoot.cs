using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The line under a list, the same under every one: how much it holds, what else is to be said of it and how long that took at
    /// the left; what can be done with all of it at the right.  (What shapes the list stands over it: ListTop.)  With nothing to say
    /// it takes no room.
    /// </summary>
    public class ListFoot : Border
    {
        internal const double Line = 30;

        public ListFoot()
        {
            SetResourceReference(BackgroundProperty, "CardBg");
            SetResourceReference(BorderBrushProperty, "SectionLine");
            BorderThickness = new Thickness(0, Pane.Line, 0, 0);
            Padding = new Thickness(ListTop.Start, 0, 9, 1);   // (an odd height leaves the words and the commands beside them no half pixel)
            Level.SetLine(this, true);
            DockPanel.SetDock(this, Dock.Bottom);
        }

        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);
            if (Child is OneLine line) line.Gap = 14;   // (facts stand further apart than commands)
        }

        protected override void OnRender(System.Windows.Media.DrawingContext drawingContext)
        {
            // An empty line has no height. Its border would still paint over the list.
            if (RenderSize.Height > 0 && RenderSize.Width > 0) base.OnRender(drawingContext);
        }

        protected override Size MeasureOverride(Size room)
        {
            var size = base.MeasureOverride(new Size(room.Width, Line));
            return Child == null || Child.DesiredSize.Width <= 0 ? new Size() : new Size(size.Width, Line);
        }
    }

    /// <summary>That line in the two windows that choose drives, folders and files: also what is still being looked through, which
    /// can be stopped.</summary>
    public sealed class PickFoot : ListFoot, IFindStatus
    {
        readonly TextBlock _said = new TextBlock();
        readonly Button _stop = new Button { Visibility = Visibility.Collapsed };
        readonly OneLine _line = new OneLine();
        Action _stops;

        public PickFoot()
        {
            _said.Style = (Style)FindResource("ListFact");
            _said.SetBinding(ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = _said });
            _stop.Style = V.StyleOf("StatusCommand");
            _stop.Content = Words.Get("Stop");
            _stop.Click += (s, e) => _stops();
            _line.Children.Add(_said);
            _line.Children.Add(_stop);
            Child = _line;
        }

        /// <summary>Stands beside the count.</summary>
        public FrameworkElement More { set => _line.Children.Insert(1, value); }
        /// <summary>Stands at the end of the line.</summary>
        public FrameworkElement End { set { value.HorizontalAlignment = HorizontalAlignment.Right; _line.Children.Add(value); } }

        internal string Text { get => _said.Text; set => Say(value); }
        string IFindStatus.Text { set => Say(value); }
        void IFindStatus.Say(string text, Action stops) => Say(text, stops);

        /// <param name="stops">What the button beside it ends, while there is something to end.</param>
        internal void Say(string text, Action stops = null)
        {
            _said.Text = text;
            _stops = stops;
            _stop.Visibility = stops == null ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
