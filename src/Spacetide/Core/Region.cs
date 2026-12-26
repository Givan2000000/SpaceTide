using System;
using System.Globalization;
using System.Linq;

namespace Spacetide.Core
{
    /// <summary>
    /// Whose way of writing dates, times and numbers is used: Windows' own regional format, with whatever was changed in
    /// it by hand, unless the settings name another region.  The language of the texts is a choice of its own (Words).
    /// Everything on screen goes through the current culture, so this is the one place that sets it.  Files, exports and
    /// new file names never depend on it: they are read on other PCs too.
    /// </summary>
    public static class Region
    {
        /// <summary>The region the settings name ("de-DE"); empty while Windows' own is followed.</summary>
        public static string Chosen { get; private set; } = "";

        /// <summary>How often it changed: a page that keeps finished texts makes them again (<see cref="Format.SizeFormatKey"/>).</summary>
        internal static int Changes { get; private set; }

        /// <summary>The same dates and numbers take other room from now on: another font.</summary>
        internal static void TextsChanged() => Changes++;

        /// <summary>A region as the settings keep it; empty for one that this PC does not know.</summary>
        internal static string Preference(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            try
            {
                var culture = CultureInfo.GetCultureInfo(name.Trim());
                return culture.IsNeutralCulture ? "" : culture.Name;
            }
            catch (ArgumentException) { return ""; }
        }

        /// <summary>From now on this region's way; empty (or unknown here) is Windows' own.</summary>
        public static bool Use(string name)
        {
            name = Preference(name);
            if (name == Chosen) return false;   // Windows' own is what every program starts with
            Chosen = name;
            Set(name.Length > 0 ? Named(name) : OfWindows());
            return true;
        }

        /// <summary>The regional format was changed in Windows: false when a region of the settings' own is used instead.</summary>
        internal static bool FollowWindows()
        {
            if (Chosen.Length > 0) return false;
            Set(OfWindows());
            return true;
        }

        /// <summary>The region's dates in the western calendar, which is what Windows' own date fields write and read everywhere.</summary>
        internal static DateTimeFormatInfo Western
        {
            get
            {
                var culture = CultureInfo.CurrentCulture;
                if (culture.DateTimeFormat.Calendar is GregorianCalendar) return culture.DateTimeFormat;
                var western = culture.OptionalCalendars.OfType<GregorianCalendar>().ToArray();
                var format = (DateTimeFormatInfo)(western.Length > 0 ? culture : CultureInfo.InvariantCulture).DateTimeFormat.Clone();
                format.Calendar = western.FirstOrDefault(calendar => calendar.CalendarType == GregorianCalendarTypes.Localized) ??
                    western.FirstOrDefault() ?? new GregorianCalendar();
                return format;
            }
        }

        /// <summary>The app's texts are in a language written from right to left.</summary>
        internal static bool TextsFromRight { get; set; }

        /// <summary>
        /// A date or name in one piece where the region is written from right to left.  Its letters would else take the numbers and
        /// signs beside them into their own order: "27 scans since 4 Aban 1405 (21/7 KB)" had the size before the year.
        /// Windows puts such marks into its own dates too.
        /// </summary>
        internal static string Whole(string text, CultureInfo region = null) =>
            (region ?? CultureInfo.CurrentCulture).TextInfo.IsRightToLeft ? "\u200F" + text + "\u200F\u200E" : text;

        /// <summary>The same for the app's texts; those from right to left run on around it by themselves.</summary>
        internal static string InText(string text) => TextsFromRight ? text : Whole(text);

        /// <summary>A date or time as it is typed, without the marks that came with it.</summary>
        internal static string Unmarked(string text) => text.Replace("\u200E", "").Replace("\u200F", "");

        static void Set(CultureInfo culture)
        {
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.CurrentCulture = culture;   // the window's thread has one of its own from its first message on
            Changes++;
        }

        /// <summary>A region's own formats as Windows has them, without what was changed by hand.</summary>
        static CultureInfo Named(string name)
        {
            var culture = CultureInfo.GetCultureInfo(name);
#if NATIVE_PASTE
            // .NET Framework asks Windows for them.  The paste helper's runtime brings its own, and in one region of four those
            // write a date, a time or a number another way than the app does.
            const uint Decimal = 0xE, Thousands = 0xF, PercentSign = 0x76, PercentOrder = 0x75;
            undated = culture = (CultureInfo)culture.Clone();
            var numbers = culture.NumberFormat;
            numbers.NumberDecimalSeparator = OfWindows(name, Decimal, numbers.NumberDecimalSeparator);
            numbers.NumberGroupSeparator = OfWindows(name, Thousands, numbers.NumberGroupSeparator);
            numbers.PercentSymbol = OfWindows(name, PercentSign, numbers.PercentSymbol);
            if (int.TryParse(OfWindows(name, PercentOrder, ""), out int order)) numbers.PercentPositivePattern = order;
#endif
            return culture;
        }

#if NATIVE_PASTE
        static CultureInfo undated;

        /// <summary>
        /// The same for dates and times, before the first one is written.  A paste has them only in its question about a file
        /// that is there already, and they are the slow part of a region: its window does not wait for them.
        /// </summary>
        internal static void PrepareDates()
        {
            if (undated == null) return;
            const uint CalendarKind = 0x1009, ShortDate = 5, Time = 0x1003, Morning = 0x28, Evening = 0x29;
            string name = undated.Name;
            var dates = undated.DateTimeFormat;
            undated = null;
            int.TryParse(OfWindows(name, CalendarKind, "1"), out int calendar);   // (each calendar of a region has its own short date)
            var text = new char[85];
            int length = Native.GetCalendarInfoEx(name, calendar, null, ShortDate | WithoutChanges, text, text.Length, IntPtr.Zero);
            if (length > 1) dates.ShortDatePattern = new string(text, 0, length - 1);
            dates.LongTimePattern = OfWindows(name, Time, dates.LongTimePattern);
            dates.DateSeparator = "/";   // (the patterns have each region's own signs in them)
            dates.TimeSeparator = ":";
            dates.AMDesignator = OfWindows(name, Morning, dates.AMDesignator);
            dates.PMDesignator = OfWindows(name, Evening, dates.PMDesignator);
        }

        const uint WithoutChanges = 0x80000000;   // LOCALE_NOUSEROVERRIDE

        static string OfWindows(string region, uint what, string otherwise)
        {
            var text = new char[85];
            int length = Native.GetLocaleInfoEx(region, what | WithoutChanges, text, text.Length);
            return length > 0 ? new string(text, 0, length - 1) : otherwise;
        }
#endif

        /// <summary>Windows' regional format as it is now.  .NET keeps what it read of it when the program started.</summary>
        internal static CultureInfo OfWindows()
        {
            var name = new char[85];   // LOCALE_NAME_MAX_LENGTH
            int length = Native.GetUserDefaultLocaleName(name, name.Length);
            try
            {
                CultureInfo.CurrentCulture.ClearCachedData();
                return length > 1 ? new CultureInfo(new string(name, 0, length - 1), true) : CultureInfo.CurrentCulture;
            }
            catch (ArgumentException) { return CultureInfo.CurrentCulture; }
        }
    }
}
