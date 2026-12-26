using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Programs;
using Spacetide.Core.Rename;

namespace Spacetide.Cli
{
    /// <summary>
    /// Dates, times and numbers in every region Windows knows: how they are written, that what is written can be typed
    /// again (a scan time, a date in a search), the setting for it, and what must not depend on a region at all.
    /// </summary>
    static class RegionFixtures
    {
        /// <summary>What a function gives in another region.</summary>
        internal static T In<T>(string region, Func<T> read)
        {
            var was = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(region);
            try { return read(); }
            finally { CultureInfo.CurrentCulture = was; }
        }

        internal static void Run(string dir, Action<bool, string> check)
        {
            var regions = CultureInfo.GetCultures(CultureTypes.SpecificCultures).Select(culture => culture.Name).Where(name => name.Length > 0).ToArray();
            string Among(List<string> odd) => odd.Count == 0 ? "" : ": not in " + string.Join("; ", odd.Take(6)) + (odd.Count > 6 ? " and " + (odd.Count - 6) + " more" : "");
            List<string> Odd(Func<string, string> problem)
            {
                var odd = new List<string>();
                foreach (string region in regions)
                {
                    string what;
                    try { what = In(region, () => problem(region)); }
                    catch (Exception ex) { what = ex.GetType().Name; }
                    if (what != null) odd.Add(region + " (" + what + ")");
                }
                return odd;
            }

            // ---- how they are written
            var evening = new DateTime(2026, 12, 21, 20, 42, 7);
            string Written(string region) => In(region, () => string.Join(" | ", Format.Day(evening), Format.Moment(evening, seconds: true), Format.Clock(evening),
                Format.ShortDay(evening, weekday: true), Format.MonthDay(evening), Format.Month(evening), Format.Count(1234567), Format.Percent(0.456), Format.Percent(0.0004)));
            var samples = new (string Region, string Text)[]
            {
                ("en-US", "12/21/2026 | 12/21/2026 8:42:07 PM | 8:42 PM | Mon, Dec 21, 2026 | Dec 21 | Dec 2026 | 1,234,567 | 46% | <0.1%"),
                ("de-DE", "21.12.2026 | 21.12.2026 20:42:07 | 20:42 | Mo, 21. Dez 2026 | 21. Dez | Dez 2026 | 1.234.567 | 46 % | <0,1 %"),
                ("ja-JP", "2026/12/21 | 2026/12/21 20:42:07 | 20:42 | 2026年12月21日 (月) | 12月21日 | 2026年12月 | 1,234,567 | 46% | <0.1%"),
            };
            foreach (var (region, text) in samples)
            {
                string got = Written(region);
                check(got == text, region + " writes " + got + (got == text ? "" : ", expected " + text));
            }
            var forms = new Func<DateTime, string>[] { Format.Day, d => Format.Moment(d), d => Format.Moment(d, true), d => Format.Clock(d), d => Format.Clock(d, true), Format.Exact,
                d => Format.ShortDay(d), d => Format.ShortDay(d, true), d => Format.FullDay(d), d => Format.FullDay(d, Region.Western), Format.MonthDay, Format.Month };
            const string marks = ",،፡፣፥";
            var odd = Odd(region =>
            {
                foreach (var form in forms)
                    foreach (var day in new[] { evening, DateTime.MinValue, new DateTime(1601, 1, 1), new DateTime(1899, 5, 5), new DateTime(2107, 12, 31), DateTime.MaxValue })
                    {
                        string text = Region.Unmarked(form(day));
                        if (text.Length == 0 || text != text.Trim() || marks.IndexOf(text[0]) >= 0 || marks.IndexOf(text[text.Length - 1]) >= 0 || text.Contains("()") || text.Contains(", ,")) return "[" + text + "]";
                    }
                return Format.Percent(0.5, 2).Contains("50") && Format.Exact(evening.AddTicks(1234567)).Contains("7.1234567") ? null : "no share or no fraction of a second";
            });
            check(odd.Count == 0, "dates and times are written in all " + regions.Length + " regions, also those outside a region's calendar" + Among(odd));

            string since = In("fa-IR", () => Format.ShortDay(evening)), moment = In("ar-SA", () => Format.Moment(evening));
            Region.TextsFromRight = true;
            string within = In("fa-IR", () => Format.ShortDay(evening));
            Region.TextsFromRight = false;
            check(since == "\u200F" + within + "\u200F\u200E" && moment.StartsWith("\u200F") && moment.EndsWith("\u200E") && Odd(region => CultureInfo.CurrentCulture.TextInfo.IsRightToLeft ||
                    forms.All(form => form(evening) == Region.Unmarked(form(evening))) ? null : "marks").Count == 0,
                "a date written from right to left stays in one piece in a text from left to right, and no other date has marks in it");

            // ---- what is written can be typed
            var minutes = new[] { 0, 1, 30, 59, 60, 61, 9 * 60 + 5, 11 * 60 + 59, 12 * 60, 12 * 60 + 1, 12 * 60 + 59, 13 * 60, 14 * 60 + 30, 23 * 60 + 59 };
            odd = Odd(region => minutes.Select(minute => new ScanSchedule { Minute = minute }).Where(s => ScanSchedule.ParseTime(s.Clock) != s.Minute || ScanSchedule.ParseTime(s.Time) != s.Minute)
                .Select(s => s.Clock).FirstOrDefault());
            check(odd.Count == 0, "a scan time is read as the region writes it, and as 14:30 everywhere" + Among(odd));
            check(In("en-US", () => ScanSchedule.ParseTime("2:30 PM") == 870 && ScanSchedule.ParseTime("2:30pm") == 870 && ScanSchedule.ParseTime("2 pm") == 840 && ScanSchedule.ParseTime("12 a.m.") == 0 &&
                    ScanSchedule.ParseTime("12:15 PM") == 735 && ScanSchedule.ParseTime("13 PM") < 0 && ScanSchedule.ParseTime("PM") < 0) &&
                  In("fr-FR", () => ScanSchedule.ParseTime("14h30") == 870 && ScanSchedule.ParseTime("14 h 30") == 870 && ScanSchedule.ParseTime("14h") == 840 && ScanSchedule.ParseTime("h") < 0 && ScanSchedule.ParseTime("25h") < 0),
                "2:30 PM, 2 pm, 12 a.m., 14h30 and 14h are times too; 13 PM and 25h are not");
            var days = new[] { new DateTime(2026, 12, 21), new DateTime(2026, 2, 3), new DateTime(1999, 11, 30) };
            bool Finds(string text, DateTime from, DateTime to) => NameSearch.DateRange(text, evening, out long a, out long b) && a == from.ToFileTime() && b == to.ToFileTime() - 1;
            odd = Odd(region => days.Where(d => !Finds(Format.Day(d), d, d.AddDays(1)) || !Finds(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), d, d.AddDays(1)) ||
                    new NameSearch.Query("date:\"" + Format.Day(d) + "\"").Problem != null || !Finds("2024-02", new DateTime(2024, 2, 1), new DateTime(2024, 3, 1)) || !Finds("2024", new DateTime(2024, 1, 1), new DateTime(2025, 1, 1)))
                .Select(Format.Day).FirstOrDefault());
            check(odd.Count == 0, "date: finds the day as the region writes it, and 2026-12-21, 2024-02 and 2024 everywhere" + Among(odd));
            DateTime third = new DateTime(2026, 2, 3), february = new DateTime(2026, 2, 1);
            check(In("en-US", () => Finds("2/3/2026", third, third.AddDays(1)) && Finds("2/3/26", third, third.AddDays(1)) && Finds("2/2026", february, february.AddMonths(1))) &&
                  In("en-GB", () => Finds("3/2/2026", third, third.AddDays(1)) && Finds("3-2-26", third, third.AddDays(1)) && Finds("2.2026", february, february.AddMonths(1))) &&
                  In("sv-SE", () => Finds("26-02-03", third, third.AddDays(1)) && Finds("3/2/2026", third, third.AddDays(1))) &&
                  In("sk-SK", () => Finds("3. 2. 2026..4. 2. 2026", third, third.AddDays(2)) && Finds("3.2.2026", third, third.AddDays(1))),
                "a typed date has its day and month in the region's order, whichever signs stand between them");
            check(In("fa-IR", () => Finds("1405", new DateTime(2026, 3, 21), new DateTime(2027, 3, 21)) && Finds("2026", new DateTime(2026, 1, 1), new DateTime(2027, 1, 1)) &&
                    Finds("thisyear", new DateTime(2026, 3, 21), new DateTime(2027, 3, 21)) && Finds("lastmonth", new DateTime(2026, 10, 23), new DateTime(2026, 11, 22))) &&
                  In("th-TH", () => Finds("2569", new DateTime(2026, 1, 1), new DateTime(2027, 1, 1)) && Finds("21/12/2026", days[0], days[0].AddDays(1))),
                "a year of the region's own calendar (1405, 2569) is told from a western one, and this year and last month are that calendar's");
            check(In("de-DE", () => new[] { "31.02.2026", "21.12", "21.2026.12", "1.2.3.4", "21,12,2026", "21.12.2026x", "32", "." }.All(text => !NameSearch.DateRange(text, evening, out _, out _))),
                "what is no date is refused in another region's form too (31.02.2026, 21.12, 21.2026.12)");
            string Week() => string.Concat(ScanSchedule.Week);
            check(In("en-US", Week) == "6012345" && In("de-DE", Week) == "0123456" && In("ar-EG", Week) == "5601234", "the days of a weekly scan begin with the region's first day of the week");

            // ---- the setting
            check(Region.Preference("de-de") == "de-DE" && Region.Preference(" pt-BR ") == "pt-BR" && new[] { null, "", " ", "de", "no region", "a b?", "../x", new string('x', 300) }.All(name => Region.Preference(name) == ""),
                "a region is kept by its name; one that this PC does not know, or that is only a language, is Windows' own");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "settings.ini");
            var settings = new UI.Settings { RegionalFormat = "de-DE" };
            File.WriteAllLines(file, settings.Entries().Select(entry => entry.Key + "=" + entry.Value));
            string kept = UI.Settings.Read(file).RegionalFormat;
            File.WriteAllText(file, "RegionalFormat=nowhere at all\r\n");
            string unknown = UI.Settings.Read(file).RegionalFormat;
            File.WriteAllText(file, "Chart=Treemap\r\n");
            check(kept == "de-DE" && unknown == "" && UI.Settings.Read(file).RegionalFormat == "", "the regional format is kept in the settings; without one, or with a damaged one, Windows' own is followed");
            string was = Region.Chosen;
            int key = Format.SizeFormatKey;
            try
            {
                bool changed = Region.Use("fr-CH") | was == "fr-CH";
                string elsewhere = Task.Run(() => CultureInfo.CurrentCulture.Name).Result;
                check(changed && CultureInfo.CurrentCulture.Name == "fr-CH" && elsewhere == "fr-CH" && !Region.Use("fr-CH") && !Region.FollowWindows() && Format.SizeFormatKey != key && Region.Use("") &&
                    CultureInfo.CurrentCulture.Name == Region.OfWindows().Name && Region.FollowWindows(),
                    "another region is used at once and by all threads, stays when Windows' own changes, and gives way to it when it is chosen again");
            }
            finally { Region.Use(was); }

            // ---- what is the same everywhere
            var uninstall = In("tr-TR", () => InstalledApps.UninstallCommand("MsiExec.exe /I{12345678-ABCD}"));
            check(uninstall.Arguments == "/X{12345678-ABCD}", "an app is uninstalled, not repaired, where i and I are different letters: " + uninstall.Arguments);
            check(In("ja-JP", () => new RenameFolder { Path = @"C:\価格\100¥" }.PathOf("a.txt")) == @"C:\価格\100¥\a.txt" && In("ko-KR", () => new RenameFolder { Path = @"C:\100₩" }.PathOf("a.txt")) == @"C:\100₩\a.txt",
                "a folder whose name ends in a currency sign keeps its backslash");
            check(regions.All(region => In(region, () => new ScanSchedule { Kind = ScheduleKind.Weekly, Days = 68, Minute = 870 }.ToString() == "weekly 68 14:30" &&
                    ScanSchedule.Parse("weekly 68 14:30").Minute == 870 && Core.Recover.DeletedFiles.Day(new DateTime(2026, 12, 21, 20, 42, 0).ToFileTime(), true) == "2026-12-21 20:42")),
                "a schedule in the settings file and the dates in reports are the same in every region");
        }
    }
}
