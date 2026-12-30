using System;
using System.Collections.Generic;
using System.Linq;

namespace Spacetide.Core.Cleanup
{
    /// <summary>Files that several of the measured items name: of one that two rules come to, only one can free the space.</summary>
    internal static class SharedFiles
    {
        /// <summary>One file that a rule came to.</summary>
        internal struct Named
        {
            /// <summary>Stands for its path, whichever way that is written.</summary>
            internal long File;
            internal long Bytes;
            /// <summary>An item of SpaceTide that has it in its size too, but does not clean it itself.</summary>
            internal CleanupItem Own;
        }

        internal static Named[] Of(CleanupRunner.RuleFiles files, CleanupItem[] own)
        {
            var named = new Named[files.Count];
            for (int i = 0; i < named.Length; i++)
            {
                var (path, bytes) = files[i];
                named[i].File = ((long)StringComparer.OrdinalIgnoreCase.GetHashCode(path) << 32) ^ bytes;
                named[i].Bytes = bytes;
                foreach (var item in own) if (Holds(item, path)) named[i].Own = item;
            }
            return named;
        }

        static bool Holds(CleanupItem item, string path)
        {
            foreach (string folder in item.Folders) if (Safety.IsUnder(path, folder)) return true;
            return false;
        }

        /// <summary>Those of SpaceTide's items that only measure, and have a folder in common with a rule.</summary>
        internal static CleanupItem[] Beside(IEnumerable<WinappPlace> places, IEnumerable<CleanupItem> own) =>
            own.Where(item => item.Folders.Any(folder => places.Any(place => Safety.IsUnder(place.Folder, folder) || Safety.IsUnder(folder, place.Folder)))).ToArray();

        /// <summary>Which of these items have files in common, and how much those hold together.  What was kept of the measurement for it is let go.</summary>
        internal static List<(CleanupItem[] Items, long Bytes)> Among(IEnumerable<CleanupItem> measured)
        {
            var items = measured.Where(item => item.Rule?.Named != null).ToArray();
            var files = new long[items.Sum(item => item.Rule.Named.Length)];
            var from = new (int Item, int At)[files.Length];
            int count = 0;
            for (int i = 0; i < items.Length; i++)
                for (int at = 0; at < items[i].Rule.Named.Length; at++, count++) (files[count], from[count]) = (items[i].Rule.Named[at].File, (i, at));
            Array.Sort(files, from);
            var same = new Dictionary<string, (CleanupItem[] Items, long Bytes)>();
            var these = new List<int>();
            for (int i = 0, end; i < count; i = end)
            {
                for (end = i + 1; end < count && files[end] == files[i]; end++) { }
                var file = items[from[i].Item].Rule.Named[from[i].At];
                if (end == i + 1 && file.Own == null) continue;
                these.Clear();
                for (int one = i; one < end; one++) these.Add(from[one].Item);
                these.Sort();
                string key = string.Join(" ", these) + (file.Own == null ? "" : " " + file.Own.Id);
                if (!same.TryGetValue(key, out var sum)) sum.Items = these.Distinct().Select(item => items[item]).Concat(file.Own == null ? new CleanupItem[0] : new[] { file.Own }).ToArray();
                sum.Bytes += file.Bytes;
                same[key] = sum;
            }
            foreach (var item in items) item.Rule.Named = null;
            return same.Values.Where(one => one.Items.Length > 1).ToList();
        }
    }
}
