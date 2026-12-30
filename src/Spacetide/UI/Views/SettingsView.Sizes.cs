using System.Windows.Controls;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        internal static readonly (string Label, int Value)[] SizeUnits =
        {
            (Words.Get("Automatic"), 0), (Words.Get("Bytes"), 1), ("KB", 2), ("MB", 3), ("GB", 4), ("TB", 5), ("PB", 6),
        };

        /// <summary>Sizes and dates: how they are counted and written on every page.</summary>
        void AddSizes(Panel page)
        {
            void FormatChanged()
            {
                S.Apply();
                AppState.I.NotifyDataChanged();
            }

            page.Children.Add(Section("File sizes",
                Row("Sizes", "On disk is the space a file takes up. Logical is how big the file is.",
                    Choice("metric", S.LogicalSize, v =>
                    {
                        S.LogicalSize = v;
                        AppState.I.SetMetric(v ? SizeMetric.Logical : SizeMetric.OnDisk);
                    }, (Words.Get("On disk"), false), (Words.Get("Logical"), true))),
                Row("Units", "Windows counts 1,024 MB as 1 GB. The label on a drive counts 1,000.",
                    Choice("units", S.DecimalUnits, v =>
                    {
                        S.DecimalUnits = v;
                        FormatChanged();
                    }, ("Windows", false), (Words.Get("Drive label"), true))),
                Row("Size unit", "The same unit everywhere makes rows easier to compare.",
                    Choice("size-unit", S.DisplayUnit, v =>
                    {
                        S.DisplayUnit = v;
                        FormatChanged();
                    }, SizeUnits)),
                Row("Decimal places", null,
                    Choice("decimals", S.DecimalPlaces, v =>
                    {
                        S.DecimalPlaces = v;
                        FormatChanged();
                    }, (Words.Get("Automatic"), -1), ("0", 0), ("1", 1), ("2", 2), ("3", 3)))));
            page.Children.Add(Section("File dates",
                Row("Last change", "How lists show when a file last changed.",
                    Choice("file-dates", S.FileDates, v =>
                    {
                        S.FileDates = v;
                        FormatChanged();
                    }, (Words.Get("Age"), FileDateStyle.Relative), (Words.Get("Date"), FileDateStyle.Date), (Words.Get("Date and time"), FileDateStyle.Time), (Words.Get("With seconds"), FileDateStyle.Seconds)))));
            page.Children.Add(Section("Paths",
                Row("Paths on hover", "Shown when the pointer rests on a file or folder.",
                    Choice("hover-paths", S.PathsOnHover, v =>
                    {
                        S.PathsOnHover = v;
                        S.Save();
                    }, (Words.Get("Full path"), PathsOnHover.Full), (Words.Get("From the open folder"), PathsOnHover.FromFolder)))));
        }
    }
}
