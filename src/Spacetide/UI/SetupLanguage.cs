using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>The language someone chose for Setup at a first install: SpaceTide starts in it too.</summary>
    internal static class SetupLanguage
    {
        /// <summary>Setup of a program without the x64 launcher hands it over with this. The launcher's has it after
        /// --repair-explorer-paste, which it runs anyway.</summary>
        internal const string Switch = "--setup-language";

        /// <summary>Makes it the display language where Settings has none, and reads the app's language ahead for the next
        /// start. Runs as the user who started Setup.</summary>
        internal static void Take(string chosen)
        {
            try
            {
                string language = Saved();
                if (language == "" && chosen != "")
                {
                    language = Wanted(chosen, CultureInfo.CurrentUICulture, CultureInfo.InstalledUICulture);
                    if (language != "" && !Keep(language)) language = "";
                }
                Words.Prepare(language);
            }
            catch (Exception) { }   // (then the app goes by Windows, and reads its language at its start)
        }

        /// <summary>What to keep of it: nothing where the app shows that language by itself, also as the region of Windows has
        /// it, which Setup has no name for (en-GB, pt-PT).</summary>
        internal static string Wanted(string chosen, CultureInfo display, CultureInfo installed)
        {
            string code = Words.Preference(chosen), own = Words.Resolve("", display, installed);
            return own == code || own.Length == 5 && own.StartsWith(code + "-", StringComparison.Ordinal) ? "" : code;
        }

        /// <summary>The display language chosen in Settings, or "". Read without the settings themselves, which load WPF.</summary>
        internal static string Saved() =>
            TransferSettingsFile.ForTransfer(AppData.Sub("settings.ini"), AppData.PortablePreferences)
                .TryGetValue("DisplayLanguage", out var language) ? Words.Preference(language) : "";

        // As the choice in Settings saves it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool Keep(string language)
        {
            var settings = Settings.ReadProfile(AppData.Sub("settings.ini"), AppData.PortablePreferences);
            settings.DisplayLanguage = language;
            return settings.TrySave();
        }
    }
}
