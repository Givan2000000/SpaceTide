using System;

namespace Spacetide.Core
{
    /// <summary>
    /// What a scheduled scan has to say of growth, kept apart from the window so the tests can check it.  (When the next one is
    /// due is <see cref="ScanSchedule.NextDue"/>; a drive that gets full is <see cref="SpaceWatch"/>.)
    /// </summary>
    public static class BackgroundSchedule
    {
        /// <summary>
        /// The sentence for it, or null: the used space of a drive, or what was scanned of drives and folders together, grew by
        /// at least <paramref name="alertBytes"/> (0 = never).  Shrinking never alerts, nor does a scan without earlier figures.
        /// </summary>
        public static string Grew(string name, long before, long now, long alertBytes, TimeSpan since, Func<string, string> say = null)
        {
            if (before <= 0 || now <= 0 || alertBytes <= 0 || now - before < alertBytes) return null;
            const string grew = "{0} grew by {1} in {2}.";
            return Format.Naming(say == null ? grew : say(grew), name, Format.Bytes(now - before), Span(since, say));
        }

        static string Span(TimeSpan s, Func<string, string> say)
        {
            string unit = s.TotalHours < 1.5 ? "{0} minutes" : s.TotalDays < 2 ? "{0} hours" : "{0} days";
            int count = s.TotalHours < 1.5 ? Math.Max(1, (int)Math.Round(s.TotalMinutes)) : s.TotalDays < 2 ? (int)Math.Round(s.TotalHours) : (int)Math.Round(s.TotalDays);
            return string.Format(say == null ? unit : say(unit), count);
        }
    }
}
