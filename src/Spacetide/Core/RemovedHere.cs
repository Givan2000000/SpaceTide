using System;
using System.Collections.Concurrent;

namespace Spacetide.Core
{
    /// <summary>
    /// The items SpaceTide itself deleted or moved to the Recycle Bin while it runs (from Delete, Explore, Duplicates):
    /// a list elsewhere that still holds one, such as Rename's, keeps it and says what became of it, rather than only
    /// that it is no longer there. Only the items picked are noted, not each file in a folder; an item in a folder
    /// noted here is found by its folder.
    /// </summary>
    internal static class RemovedHere
    {
        // (a bound on what is kept: a delete of more items than this is said of the first ones only)
        const int Most = 100_000;
        static readonly ConcurrentDictionary<string, bool> Paths = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        internal static void Note(string path, bool recycled)
        {
            if (!string.IsNullOrEmpty(path) && Paths.Count < Most) Paths[path] = recycled;
        }

        /// <summary>Null when SpaceTide did not remove the item (or a folder it was in); else whether it went to the
        /// Recycle Bin.</summary>
        internal static bool? Of(string path)
        {
            if (Paths.IsEmpty) return null;
            for (string at = path; !string.IsNullOrEmpty(at); at = FileTree.Above(at))
                if (Paths.TryGetValue(at, out bool recycled)) return recycled;
            return null;
        }
    }
}
