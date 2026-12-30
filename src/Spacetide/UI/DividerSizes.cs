using System.Windows;

namespace Spacetide.UI
{
    internal static class DividerSizes
    {
        internal static readonly (string Key, string Label)[] Sections =
        {
            ("default", Words.Get("All sections")), ("explore", Words.Get("Disk usage")), ("files", Words.Get("Largest files")),
            ("apps", Words.Get("Apps & games")), ("recover", Words.Get("Recover")), ("rename", Words.Get("Rename")),
            ("types", Words.Get("File types")), ("dupes", Words.Get("Duplicates")), ("delete", Words.Get("Delete")), ("copy", Words.Get("Copy / Move")), ("commander", Words.Get("File manager")),
            ("home", Words.Get("Overview")), ("changes", Words.Get("Disk changes")), ("clean", Words.Get("Cleanup")), ("drives", Words.Get("Drive health")),
            ("settings", Words.Get("Settings")), ("about", Words.Get("About")), ("recent-changes", Words.Get("Recently written data")),
            ("cleanup-preview", Words.Get("Cleanup preview")), ("file-picker", Words.Get("Add files or folders"))
        };

        internal static readonly (int Width, string Label)[] Sizes = { (8, Words.Get("Standard")), (16, Words.Get("Wide")), (24, Words.Get("Extra wide")) };

        /// <summary>How wide a divider is of which so much is drawn: it can be taken hold of beside its line too.</summary>
        internal static double Whole(double drawn) => drawn + 2 * Controls.Pane.Grab;

        /// <summary>What it takes from the two it divides.</summary>
        internal static double Room(double whole) => whole - 2 * Controls.Pane.Grab;

        internal static void Apply()
        {
            var resources = Application.Current?.Resources;
            if (resources == null) return;
            var widths = Settings.Current.DividerWidths;
            double standard = widths.TryGetValue("default", out int value) ? value : Sizes[0].Width;
            foreach (var section in Sections)
            {
                double size = widths.TryGetValue(section.Key, out value) ? value : standard;
                resources["Divider." + section.Key] = Whole(size <= Sizes[0].Width ? Controls.Pane.Line : size - Sizes[0].Width);
            }
        }
    }
}
