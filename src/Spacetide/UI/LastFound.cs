using System;
using System.Globalization;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>What the last measurement on Cleanup and the last search on Duplicates came to: Overview says it, also after a restart.</summary>
    internal static class LastFound
    {
        internal const string Cleanup = "cleanup", Copies = "copies";

        internal static void Note(string what, long bytes)
        {
            Settings.Current.LastFound[what] = bytes.ToString(CultureInfo.InvariantCulture) + "," + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
            Settings.Current.Save();
        }

        internal static (long Bytes, DateTime When)? Of(string what)
        {
            if (!Settings.Current.LastFound.TryGetValue(what, out string text)) return null;
            string[] parts = text.Split(',');
            return parts.Length == 2 && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out long bytes) &&
                long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks) && ticks <= DateTime.MaxValue.Ticks
                ? (bytes, new DateTime(ticks, DateTimeKind.Utc)) : ((long, DateTime)?)null;
        }
    }
}
