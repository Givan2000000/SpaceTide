using System;
using System.Collections.Generic;

namespace Spacetide.UI
{
    /// <summary>Whether SpaceTide tells of a newer version, and the one the person chose to skip (UpdateNotice).</summary>
    public sealed partial class Settings
    {
        /// <summary>"Check for new versions": on unless switched off (in Settings or on the notice itself).</summary>
        internal bool CheckForUpdates = true;
        /// <summary>"Skip this version": that version and older ones are not offered; empty when none was skipped.</summary>
        internal string UpdateSkip = "";

        void ReadUpdates(Dictionary<string, string> map)
        {
            CheckForUpdates = Bool(map, "CheckForUpdates", true);
            UpdateSkip = map.TryGetValue("UpdateSkip", out var skip) && skip.Length <= 32 ? skip : "";
        }

        void WriteUpdates(Action<string, object> w)
        {
            w("CheckForUpdates", CheckForUpdates);
            if (UpdateSkip.Length > 0) w("UpdateSkip", UpdateSkip);
        }
    }
}
