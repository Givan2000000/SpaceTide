using System;
using System.Globalization;

namespace Spacetide.Core
{
    public static class Format
    {
        /// <summary>A sentence that names a drive: some languages have a colon after the name, and "C:" brings its own.</summary>
        internal static string Naming(string words, params object[] values) => string.Format(words, values).Replace("::", ":");

        /// <summary>What stands where a value is not known.</summary>
        public const string Unknown = "–";

        static readonly string[] Units = { " KB", " MB", " GB", " TB", " PB" };

        // Avoid allocating a format string for every row with a chosen precision.
        static string SizePattern(int digits, bool grouped) => digits switch
        {
            0 => grouped ? "N0" : "F0",
            1 => grouped ? "N1" : "F1",
            2 => grouped ? "N2" : "F2",
            3 => grouped ? "N3" : "F3",
            _ => (grouped ? "N" : "F") + digits
        };

        /// <summary>False (default): 1 GB = 1024^3 bytes, the way Windows shows sizes.  True: 1 GB = 1000^3, the way drive makers count.</summary>
        public static bool DecimalUnits;
        // 0 selects a unit per value, 1 is bytes, 2 is KB, through 6 for PB.
        public static int DisplayUnit;
        public static int DecimalPlaces = -1;
        /// <summary>Another number whenever sizes, dates or numbers are written another way: what a page keeps written it makes again.</summary>
        public static int SizeFormatKey => Region.Changes * 128 + (DecimalUnits ? 64 : 0) + DisplayUnit * 8 + DecimalPlaces + 1;

        /// <summary>Two sizes to be compared, such as before and after: with a digit more, or two, where they would read the same.</summary>
        internal static (string, string) Apart(long one, long other)
        {
            string a = Bytes(one), b = Bytes(other);
            for (int more = 1; more <= 2 && a == b && one != other; more++) (a, b) = (Bytes(one, more), Bytes(other, more));
            return (a, b);
        }

        public static string Bytes(long bytes) => Bytes(bytes, 0);

        static string Bytes(long bytes, int more)
        {
            int unit = DisplayUnit, places = DecimalPlaces;
            double step = DecimalUnits ? 1000 : 1024;
            if (unit != 0)
            {
                if (unit == 1) return bytes.ToString("N0", CultureInfo.CurrentCulture) + " B";
                string suffix = Units[unit - 2];
                // All divisors through PB are exact integers. Divide only once to keep rounding the same.
                double divisor = step;
                for (int j = 2; j < unit; j++) divisor *= step;
                int digits = (places < 0 ? 2 : places) + more;
                return (bytes / divisor).ToString(SizePattern(digits, true), CultureInfo.CurrentCulture) + suffix;
            }
            if (bytes < 0) return "-" + Bytes(bytes == long.MinValue ? long.MaxValue : -bytes, more);
            if (bytes < step) return bytes.ToString(CultureInfo.CurrentCulture) + " B";
            double v = bytes;
            int i = -1;
            do
            {
                v /= step;
                i++;
            } while (v >= (places > 0 ? 1000 : 999.5) && i < Units.Length - 1);   // (four digits would be more than there is room for: "0.98 GB", as Windows says it)
            string fmt;
            if (places < 0 && more == 0) fmt = v >= 100 ? "0" : v >= 10 ? "0.0" : "0.00";
            else
            {
                int decimals = (places >= 0 ? places : v >= 100 ? 0 : v >= 10 ? 1 : 2) + more;
                fmt = SizePattern(decimals, false);
            }
            return v.ToString(fmt, CultureInfo.CurrentCulture) + Units[i];
        }

        /// <summary>A size as a limit someone chose, "1 GB" where a measured one would be "1.00 GB".</summary>
        public static string Limit(long bytes)
        {
            double step = DecimalUnits ? 1000 : 1024, v = bytes;
            int i = -1;
            for (; v >= step && i < Units.Length - 1; i++) v /= step;
            return v.ToString("0.##", CultureInfo.CurrentCulture) + (i < 0 ? " B" : Units[i]);
        }

        /// <summary>
        /// What a scan is called on screen.  The app has two ways of reading a drive; people only need to know that
        /// one of them is the fast one, not how either works.
        /// </summary>
        public static string ScanName(string method) =>
            method != null && (method.StartsWith("NTFS MFT", StringComparison.Ordinal) || method == Scanning.FatScanner.Method) ? "Fast scan"
            : method == Scanning.WslScanner.Method ? Scanning.WslScanner.Name   // a Linux distro, listed by itself: neither of the two
            : method == Scanning.ScanEngine.MixedMethod ? "Fast and standard scan"
            : "Standard scan";

        public static string SignedBytes(long bytes) => bytes > 0 ? "+" + Bytes(bytes) : Bytes(bytes);

        public static string Count(long n) => n.ToString("N0", CultureInfo.CurrentCulture);

        public static string Percent(double fraction)
        {
            if (double.IsNaN(fraction) || double.IsInfinity(fraction)) return "";
            return fraction > 0 && fraction < 0.001 ? "<" + Percent(0.001, 1) : Percent(fraction, fraction >= 0.1 ? 0 : 1);
        }

        static readonly string[] Shares = { "P0", "P1", "P2" };

        /// <summary>A share with up to two decimal places, its sign where the region has it: 46%, 46 % or %46.</summary>
        public static string Percent(double fraction, int places) => fraction.ToString(Shares[places], CultureInfo.CurrentCulture);

        /// <summary>How much of a task is done, the same number wherever it is said: whole percents, and 100% only when it is.  None (below 0): empty.</summary>
        public static string Done(double share) => share < 0 ? "" : Percent(Math.Floor(share * 100 + 1e-6) / 100, 0);

        public static string Duration(TimeSpan t)
        {
            if (t.TotalMilliseconds < 1) return "<1 ms";
            if (t.TotalSeconds < 1) return ((int)t.TotalMilliseconds) + " ms";
            if (t.TotalSeconds < 60) return t.TotalSeconds.ToString("0.0", CultureInfo.CurrentCulture) + " s";
            if (t.TotalMinutes < 60) return $"{(int)t.TotalMinutes} min {t.Seconds} s";
            return $"{(int)t.TotalHours} h {t.Minutes} min";
        }

        public static DateTime FromFileTime(long ft)
        {
            if (!Organize.Organizer.HasFileDate(ft)) return DateTime.MinValue;
            try { return DateTime.FromFileTimeUtc(ft).ToLocalTime(); }
            catch { return DateTime.MinValue; }
        }

        public static string Date(long fileTime)
        {
            var d = FromFileTime(fileTime);
            return d == DateTime.MinValue ? "" : Moment(d);
        }

        // ------------------------------------------------------------------ dates and times as the region writes them

        /// <summary>12/21/2026</summary>
        public static string Day(DateTime d) => Written(d, "d", "yyyy-MM-dd");

        /// <summary>12/21/2026 8:42 PM</summary>
        public static string Moment(DateTime d, bool seconds = false) =>
            Written(d, seconds ? "G" : "g", seconds ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd HH:mm");

        /// <summary>8:42 PM</summary>
        public static string Clock(DateTime d, bool seconds = false) => Region.InText(d.ToString(seconds ? "T" : "t", CultureInfo.CurrentCulture));

        /// <summary>12/21/2026  8:42:07.1234567 PM, as many places as there are: two versions of a file can be less than a second apart.</summary>
        internal static string Exact(DateTime d)
        {
#if NATIVE_PASTE
            Region.PrepareDates();
#endif
            string clock = DateTimeFormatInfo.CurrentInfo.LongTimePattern;
            if (clock.IndexOf('s') < 0) clock = "HH:mm:ss";   // (left out by hand in Windows' settings: here they matter)
            return Day(d) + "  " + Region.InText(d.ToString(clock.Insert(clock.LastIndexOf('s') + 1, ".FFFFFFF"), CultureInfo.CurrentCulture));
        }

        /// <summary>Dec 21, 2026, or with its weekday Mon, Dec 21, 2026</summary>
        public static string ShortDay(DateTime d, bool weekday = false, DateTimeFormatInfo format = null)
        {
            format ??= DateTimeFormatInfo.CurrentInfo;
            return Written(d, Shorten(weekday ? LongDay(format) : format.LongDatePattern, weekday), "yyyy-MM-dd", format);
        }

        /// <summary>Monday, December 21, 2026</summary>
        public static string FullDay(DateTime d, DateTimeFormatInfo format = null) =>
            Written(d, LongDay(format ??= DateTimeFormatInfo.CurrentInfo), "yyyy-MM-dd", format);

        /// <summary>Dec 21</summary>
        public static string MonthDay(DateTime d) => Written(d, Shorten(DateTimeFormatInfo.CurrentInfo.MonthDayPattern), "MM-dd");

        /// <summary>Dec 2026</summary>
        public static string Month(DateTime d) => Written(d, Shorten(DateTimeFormatInfo.CurrentInfo.YearMonthPattern), "yyyy-MM");

        // Some regions leave the weekday out of their long date: it goes where the others have it.
        static string LongDay(DateTimeFormatInfo format)
        {
            string pattern = format.LongDatePattern;
            return pattern.Contains("ddd") ? pattern : pattern.StartsWith("y", StringComparison.Ordinal) ? pattern + " (ddd)" : "dddd, " + pattern;
        }

        // Spaces, and commas as Arabic and Ethiopic have them.
        static readonly char[] Gaps = " ,\u00A0\u202F\u060C\u1361\u1363\u1365".ToCharArray();

        /// <summary>A region's date pattern with its month in short, and its weekday in short too or left out.</summary>
        static string Shorten(string pattern, bool weekday = false)
        {
            int at = weekday ? -1 : pattern.IndexOf("ddd", StringComparison.Ordinal);
            if (at >= 0)
            {
                string after = pattern.Substring(at).TrimStart('d').TrimStart(Gaps);
                // (Mongolian says "Monday day": the word goes with the weekday it follows)
                if (after.Length > 1 && after[0] == '\'' && after.IndexOf('\'', 1) == after.Length - 1) after = "";
                pattern = pattern.Substring(0, at) + after;
            }
            return pattern.Replace("dddd", "ddd").Replace("MMMM", "MMM");
        }

        // A region's calendar can begin and end (Saudi Arabia's knows no day before 1900): other dates are written plainly.
        static string Written(DateTime d, string pattern, string plain, IFormatProvider format = null)
        {
            try { return Region.InText(d.ToString(pattern, format ?? CultureInfo.CurrentCulture).Trim(Gaps)); }
            catch (ArgumentOutOfRangeException) { return d.ToString(plain, CultureInfo.InvariantCulture); }
        }

        /// <summary>How far the clock of another PC or camera may be ahead before a date counts as one in the future.</summary>
        internal static readonly TimeSpan ClockError = TimeSpan.FromMinutes(5);

        public static string Age(long fileTime) => Age(fileTime, null);

        /// <summary>The same, with each English pattern ("{0} h ago") passed through <paramref name="say"/> to translate it.</summary>
        public static string Age(long fileTime, Func<string, string> say)
        {
            var d = FromFileTime(fileTime);
            if (d == DateTime.MinValue) return "";
            var span = DateTime.Now - d;
            if (span < -ClockError) return Day(d);   // no age: a file can have any date
            string Say(string english, int n) => string.Format(say == null ? english : say(english), n);
            if (span.TotalMinutes < 1) return Say("just now", 0);
            if (span.TotalHours < 1) return Say("{0} min ago", (int)span.TotalMinutes);
            if (span.TotalDays < 1) return Say("{0} h ago", (int)span.TotalHours);
            if (span.TotalDays < 2) return Say("yesterday", 0);
            if (span.TotalDays < 31) return Say("{0} days ago", (int)span.TotalDays);
            if (span.TotalDays < 365) { int m = Math.Max(1, (int)(span.TotalDays / 30.4)); return m == 1 ? Say("1 month ago", 1) : Say("{0} months ago", m); }
            double years = span.TotalDays / 365.25;
            return years < 2 ? Say("1 year ago", 1) : Say("{0} years ago", (int)years);
        }
    }
}
