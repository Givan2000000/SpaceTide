using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Spacetide.UI
{
    /// <summary>The spacing and corners, all switched together.  The usual layout sets a page's parts side by side from
    /// edge to edge, with a line between them; the classic one keeps a thin margin and a box round each part.  The corners
    /// also follow the look in use (Theme.Look).  Dynamic resources reach cached pages and popups without rebuilding them
    /// or changing the user's zoom, column widths or divider sizes.</summary>
    internal static class LayoutMetrics
    {
        static ResourceDictionary _current;

        internal static void DrawBox(DrawingContext dc, Brush fill, Rect bounds, double radius, Pen outline = null)
        {
            if (Settings.Current.UseClassicLayout) dc.DrawRectangle(fill, outline, bounds);
            else dc.DrawRoundedRectangle(fill, outline, bounds, radius, radius);
        }

        internal static void Apply()
        {
            bool classic = Settings.Current.UseClassicLayout;
            var metrics = new ResourceDictionary();
            void Space(string key, Thickness normal, Thickness tight) => metrics[key] = classic ? tight : normal;
            void Corners(string key, CornerRadius normal) => metrics[key] = classic ? new CornerRadius(0) : normal;

            // small corners as they are asked for, those of controls no larger than the look allows, and the round ends
            // of windows and menus
            double most = Theme.Look.Corner;
            foreach (int radius in new[] { 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 14, 16, 18 })
                Corners("Radius" + radius, new CornerRadius(System.Math.Min(radius, radius < 10 ? most : most * 1.6)));
            double button = Theme.Look.Shape == ButtonShape.Pill ? 14 : most;
            Corners("ButtonCorners", new CornerRadius(button));
            Corners("ButtonEndCorners", new CornerRadius(0, button, button, 0));
            Corners("PaneCorners", new CornerRadius(0));
            // the box over a list has round ends where the look has round corners at all
            Corners("SearchCorners", new CornerRadius(System.Math.Min(16, most * 2.4)));
            // the band along the bottom of a card that floats (PopCard), inside its line
            double foot = System.Math.Max(0, System.Math.Min(10, most * 1.6) - 1);
            Corners("PopFootCorners", new CornerRadius(0, 0, foot, foot));
            // the head and the foot of a card with corners of 6, inside its line
            double inner = System.Math.Min(5, most);
            Corners("HeadCorners", new CornerRadius(inner, inner, 0, 0));
            Corners("FootCorners", new CornerRadius(0, 0, inner, inner));
            Corners("SwatchCorners", new CornerRadius(2.5));
            Corners("SampleCorners", new CornerRadius(3.5));
            Corners("FooterCorners", new CornerRadius(0));
            Corners("BarStartCorners", new CornerRadius(most, 0, 0, most));
            Corners("BarEndCorners", new CornerRadius(0, most, most, 0));
            Space("CardEdge", new Thickness(0, 0, 0, 1), new Thickness(1));

            Space("NavMargin", new Thickness(0), new Thickness(0));
            Space("NavPadding", new Thickness(12, 5, 12, 5), new Thickness(12, 5, 12, 5));
            Space("NavLabelMargin", new Thickness(12, 9, 12, 4), new Thickness(12, 6, 12, 3));
            Space("PageMargin", new Thickness(0), new Thickness(8));
            Space("ListMargin", new Thickness(0), new Thickness(8));
            // (the classic margin is narrower than a scroll bar: the bar lies over the edge, clear of the cards)
            Space("PageBarMargin", new Thickness(0), new Thickness(-9, 0, -3, 0));
            Space("ExploreToolsMargin", new Thickness(0), new Thickness(6, 4, 6, 5));
            Space("TreeFooterPadding", new Thickness(10, 4, 10, 4), new Thickness(5, 0, 5, 0));
            Space("ChartPadding", new Thickness(8), new Thickness(4));
            Space("ChartFooterMargin", new Thickness(4, 6, 2, 4), new Thickness(0, 4, 0, 0));

            Space("CardPadding", new Thickness(14, 10, 14, 10), new Thickness(10));
            // The last section already has bottom padding. Only Classic needs space outside its frame.
            Space("SettingsPagePadding", new Thickness(16, 0, 20, 0), new Thickness(16, 0, 20, 16));
            Space("SectionMargin", new Thickness(0), new Thickness(0, 8, 0, 0));
            Space("SectionPadding", new Thickness(0, 6, 0, 10), new Thickness(10, 6, 10, 2));
            Space("SectionEdge", new Thickness(0), new Thickness(1));
            Space("SettingMargin", new Thickness(0, 8, 0, 8), new Thickness(0, 6, 0, 6));
            Space("HeadingActionMargin", new Thickness(0), new Thickness(0, 3, 0, 0));
            // Buttons are as wide and stand as far apart in every look: another theme moves nothing.
            bool edged = Theme.Look.Edged;
            // (the letters reach further up from their line than down: a unit more under them brings the capitals to the middle)
            Space("ActionPadding", new Thickness(12, 4, 12, 5), new Thickness(9, 3, 9, 4));
            Space("GhostPadding", new Thickness(8, 4, 8, 5), new Thickness(6, 3, 6, 4));
            const double between = 4, side = between / 2;   // (the gap comes out of the choices' own room: a switch is as wide as without it, and in every button style)
            Space("SegmentPadding", new Thickness(10 - side, 4, 10 - side, 5), new Thickness(9 - side, 4, 9 - side, 5));
            // two commands of a line beside each other: enough between two edges, and close where there are none
            metrics["CommandGap"] = between;
            metrics["ButtonGap"] = new Thickness(0, 0, between, 0);
            // (what is chosen and what is pointed at never touch; the last choice's gap is taken back by its row)
            metrics["SegmentGap"] = new Thickness(0, 0, between, 0);
            // (the frame some looks draw round the choices takes no room: the row lies over it, and what marks a choice stands inside it)
            double frame = classic ? 2 : 3, framed = edged ? frame : 0;
            metrics["SegmentRowMargin"] = new Thickness(-framed, -framed, -between - framed, -framed);
            metrics["SegmentEdge"] = new Thickness(edged ? 1 : 0);
            metrics["SegmentFramePadding"] = new Thickness(edged ? frame - 1 : 0);
            metrics["SegmentInset"] = new Thickness(framed);
            metrics["SettingChoiceMargin"] = new Thickness(frame, 0, frame, 0);
            Corners("SegmentCorners", edged ? new CornerRadius(System.Math.Min(6, most)) : new CornerRadius(button));
            Space("InputPadding", new Thickness(8, 4, 8, 4), new Thickness(6, 3, 6, 3));
            // (a cell starts 6 units into its column, WPF's own margin: with these the headings start on the same line)
            Space("HeaderPadding", new Thickness(4, 5, 8, 6), new Thickness(4, 4, 8, 4));
            Space("NumberHeaderPadding", new Thickness(4, 5, 6, 6), new Thickness(4, 4, 6, 4));   // ends where the numbers under it do
            double room = Settings.Current.RowRoom switch { RowRoom.Compact => classic ? 0 : 1, RowRoom.Roomy => classic ? 3 : 6, _ => classic ? 0 : 3 };
            // (what stands in the first column, and its heading, begin where the signs over the list do)
            metrics["RowPadding"] = new Thickness(classic ? 4 : 15, room, 0, room);
            metrics["HeaderRowMargin"] = new Thickness(classic ? 6 : 17, 0, 2, 0);
            metrics["RowChipPadding"] = room < 2 ? new Thickness(6, -2, 6, 0) : new Thickness(7, 0, 7, 2);   // (a small button never touches the one in the next row)
            Space("TreeOutline", new Thickness(2), new Thickness(2, 1, 2, 1));
            metrics["FieldHeight"] = 28d;
            metrics["IconButtonSize"] = 28d;
            metrics["StripHeight"] = classic ? 42d : 46d;

            var dictionaries = Application.Current.Resources.MergedDictionaries;
            if (_current == null) dictionaries.Add(metrics);
            else dictionaries[dictionaries.IndexOf(_current)] = metrics;
            _current = metrics;
        }
    }

    /// <summary>The code-built equivalent of a Border with a dynamic corner radius in XAML.</summary>
    internal class LayoutBorder : Controls.Plate
    {
        public LayoutBorder(int radius) : this("Radius" + radius) { }
        public LayoutBorder(string key) => SetResourceReference(CornerRadiusProperty, key);
    }
}
