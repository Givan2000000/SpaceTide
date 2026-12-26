using System;

namespace Spacetide.Core
{
    /// <summary>
    /// The rules of the background checks, kept apart from the window so the tests can check them: when a change is
    /// worth telling the user about.  (When the next check is due is <see cref="ScanSchedule.NextDue"/>.)
    /// </summary>
    public static class BackgroundSchedule
    {
        /// <summary>
        /// What to tell the user after a check, or null: the used space grew by at least
        /// <paramref name="alertBytes"/> (0 = never), or the drive crossed its free space threshold.  Shrinking never alerts.
        /// </summary>
        public static string Alert(string drive, long usedBefore, long usedNow, long totalBytes, long alertBytes, TimeSpan since, int lowSpacePercent = 10,
            Func<string, string> say = null)
        {
            string Say(string english) => say == null ? english : say(english);
            if (totalBytes <= 0 || usedBefore <= 0 || usedNow <= 0) return null;
            long grew = usedNow - usedBefore;
            long freeNow = totalBytes - usedNow, freeBefore = totalBytes - usedBefore;
            long threshold = totalBytes / 100 * lowSpacePercent + totalBytes % 100 * lowSpacePercent / 100;
            if (alertBytes > 0 && grew >= alertBytes)
                return string.Format(Say("{0} grew by {1} in {2}. {3} is free."), drive, Format.Bytes(grew), Span(since, say), Format.Bytes(Math.Max(0, freeNow)));
            if (freeNow < threshold && freeBefore >= threshold && grew > 0)
                return string.Format(Say("{0} is almost full: {1} is free."), drive, Format.Bytes(Math.Max(0, freeNow)));
            return null;
        }

        /// <summary>
        /// The same for drives and folders scanned together (a set), which have no one drive to be full: a notification
        /// only when what was scanned grew by the alert size or more.
        /// </summary>
        public static string AlertScanned(string name, long before, long now, long alertBytes, TimeSpan since, Func<string, string> say = null)
        {
            if (before <= 0 || now <= 0 || alertBytes <= 0 || now - before < alertBytes) return null;
            const string grew = "{0} grew by {1} in {2}.";
            return string.Format(say == null ? grew : say(grew), name, Format.Bytes(now - before), Span(since, say));
        }

        static string Span(TimeSpan s, Func<string, string> say)
        {
            string unit = s.TotalHours < 1.5 ? "{0} minutes" : s.TotalDays < 2 ? "{0} hours" : "{0} days";
            int count = s.TotalHours < 1.5 ? Math.Max(1, (int)Math.Round(s.TotalMinutes)) : s.TotalDays < 2 ? (int)Math.Round(s.TotalHours) : (int)Math.Round(s.TotalDays);
            return string.Format(say == null ? unit : say(unit), count);
        }
    }
}
