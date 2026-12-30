using System;
using System.Collections.Generic;
using Spacetide.Core.Cleanup;

namespace Spacetide.UI
{
    /// <summary>The cleaning lists of the Cleanup page: all of it is off until someone turns it on there.</summary>
    public sealed partial class Settings
    {
        internal bool CleanWinapp2, CleanWinapp3;
        /// <summary>What the lists that are on remove from the registry is listed too.</summary>
        internal bool CleanRegistry;
        /// <summary>The lists that are on are brought up to date once a week, when the page is opened.</summary>
        internal bool UpdateCleaningLists = true;

        internal bool Uses(WinappStore list) => list == WinappStore.Three ? CleanWinapp3 : CleanWinapp2;

        internal void Use(WinappStore list, bool on)
        {
            if (list == WinappStore.Three) CleanWinapp3 = on;
            else CleanWinapp2 = on;
        }

        void ReadCleanup(Dictionary<string, string> map)
        {
            CleanWinapp2 = Bool(map, "CleanWinapp2", false);
            CleanWinapp3 = Bool(map, "CleanWinapp3", false);
            CleanRegistry = Bool(map, "CleanRegistry", false);
            UpdateCleaningLists = Bool(map, "UpdateCleaningLists", true);
        }

        void WriteCleanup(Action<string, object> w)
        {
            w("CleanWinapp2", CleanWinapp2);
            w("CleanWinapp3", CleanWinapp3);
            w("CleanRegistry", CleanRegistry);
            w("UpdateCleaningLists", UpdateCleaningLists);
        }
    }
}
