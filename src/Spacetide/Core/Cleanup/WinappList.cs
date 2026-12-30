using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Spacetide.Core.Cleanup
{
    /// <summary>One entry of winapp2.ini or winapp3.ini: when it applies, and which files and registry entries it names.</summary>
    internal sealed class WinappRule
    {
        internal string Name = "", Section = "", Warning = "";
        /// <summary>It applies when one of these keys, files or folders exists.</summary>
        internal readonly List<string> Keys = new List<string>(), Paths = new List<string>();
        /// <summary>"folder|names|RECURSE or REMOVESELF", "key" or "key|value", and what is left alone of both.</summary>
        internal readonly List<string> Files = new List<string>(), Registry = new List<string>(), Except = new List<string>();
        /// <summary>It says something that is not known here, so it is left out as a whole.</summary>
        internal bool Unknown;
        /// <summary>Where its text is in the list, to show it.</summary>
        internal int Start, End;
    }

    /// <summary>
    /// The rules of a list in the format of winapp2.ini, a project of its own (https://github.com/MoscaDotTo/Winapp2,
    /// CC BY-SA 4.0).  SpaceTide comes without the lists: people who want one have it downloaded (<see cref="WinappStore"/>).
    /// The text is only data: what of it is done is decided by <see cref="WinappPlaces"/> and <see cref="WinappRegistry"/>.
    /// </summary>
    internal sealed class WinappList
    {
        internal string Text = "", Version = "";
        internal readonly List<WinappRule> Rules = new List<WinappRule>();

        internal static WinappList Read(string text)
        {
            var list = new WinappList { Text = text };
            WinappRule rule = null;
            for (int at = 0; at < text.Length;)
            {
                int start = at, end = text.IndexOf('\n', at);
                if (end < 0) end = text.Length;
                at = end + 1;
                while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
                while (start < end && (char.IsWhiteSpace(text[start]) || text[start] == '\uFEFF')) start++;
                if (start == end) continue;
                char first = text[start];
                if (first == ';')
                {
                    const string version = "; Version:";
                    if (list.Version.Length == 0 && string.CompareOrdinal(text, start, version, 0, version.Length) == 0)
                        list.Version = text.Substring(start + version.Length, end - start - version.Length).Trim();
                    continue;
                }
                if (first == '[')
                {
                    if (rule != null) rule.End = start;
                    rule = null;
                    if (text[end - 1] != ']' || end - start < 3) continue;
                    // (" *" after a name means in the list that it did not come with CCleaner)
                    string name = text.Substring(start + 1, end - start - 2).TrimEnd();
                    if (name.EndsWith(" *", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 2);
                    name = name.Trim();
                    if (name.Length > 0) list.Rules.Add(rule = new WinappRule { Name = name, Start = start, End = text.Length });
                    continue;
                }
                int equals = text.IndexOf('=', start, end - start);
                if (rule == null || equals < 0) continue;
                string value = text.Substring(equals + 1, end - equals - 1).Trim();
                int word = equals;
                while (word > start && text[word - 1] == ' ') word--;
                while (word > start && text[word - 1] >= '0' && text[word - 1] <= '9') word--;
                bool Is(string key) => word - start == key.Length && string.Compare(text, start, key, 0, key.Length, StringComparison.OrdinalIgnoreCase) == 0;
                if (value.Length == 0) continue;
                if (Is("FileKey")) rule.Files.Add(value);
                else if (Is("RegKey")) rule.Registry.Add(value);
                else if (Is("DetectFile")) rule.Paths.Add(value);
                else if (Is("Detect")) rule.Keys.Add(value);
                else if (Is("ExcludeKey")) rule.Except.Add(value);
                else if (Is("Section")) rule.Section = value;
                else if (Is("LangSecRef")) rule.Section = SectionOf(value);
                else if (Is("Warning")) rule.Warning = value;
                else if (!Is("Default")) rule.Unknown = true;     // (DetectOS, SpecialDetect and whatever comes: a condition that would go unheard)
            }
            return list;
        }

        static string SectionOf(string number)
        {
            if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int section)) return "";
            switch (section)
            {
                case 3001: return "Internet Explorer";
                case 3005: case 3006: return "Microsoft Edge";
                case 3021: return "Apps";
                case 3022: return "Internet";
                case 3023: return "Multimedia";
                case 3024: return "Tools";
                case 3025: return "Windows";
                case 3026: return "Firefox";
                case 3027: return "Opera";
                case 3028: return "Safari";
                case 3029: return "Google Chrome";
                case 3030: return "Thunderbird";
                case 3031: return "Microsoft Store";
                case 3032: return "CCleaner Browser";
                case 3033: return "Vivaldi";
                case 3034: return "Brave";
                case 3035: return "Opera GX";
                case 3036: return "Spotify";
                case 3037: return "Avast Secure Browser";
                case 3038: return "AVG Secure Browser";
                case 3039: return "Arc";
                case 3040: return "iTunes";
                case 3042: return "WhatsApp";
                case 3043: return "Norton Private Browser";
                case 3044: return "Avira Secure Browser";
                default: return "";
            }
        }

        // The browsers of the lists by their section: while one runs, its files are in use.
        static readonly Dictionary<string, string[]> Browsers = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Microsoft Edge"] = new[] { "msedge" }, ["Firefox"] = new[] { "firefox" }, ["Opera"] = new[] { "opera" }, ["Opera GX"] = new[] { "opera" },
            ["Google Chrome"] = new[] { "chrome" }, ["Thunderbird"] = new[] { "thunderbird" }, ["Vivaldi"] = new[] { "vivaldi" }, ["Brave"] = new[] { "brave" },
            ["Spotify"] = new[] { "Spotify" }, ["iTunes"] = new[] { "iTunes" }, ["CCleaner Browser"] = new[] { "CCleanerBrowser" },
            ["Avast Secure Browser"] = new[] { "AvastBrowser" }, ["AVG Secure Browser"] = new[] { "AVGBrowser" }, ["Arc"] = new[] { "Arc" },
            ["Chromium Web Browser"] = new[] { "chromium", "chrome" }, ["Perplexity Comet Web Browser"] = new[] { "comet" },
        };

        internal static string[] ProgramsOf(string section) => Browsers.TryGetValue(section, out var programs) ? programs : new string[0];

        // What people miss when it is gone: said on the rule's line, as the lists take such things as they take a cache.
        static readonly string[] Dear =
        {
            "cookie", "history", "session", "login", "password", "autofill", "form data", "bookmark", "account", "sign-in", "credential",
            "preference", "setting", "saved", "save game", "extension", "backup", "website data", "local storage", "web storage", "license", "profile", "downloads", "chat", "message", "unsaved", "notes",
        };

        // The same of a folder it takes from: "Garmin Express" says nothing of the backups in it.
        static readonly HashSet<string> DearFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Backup", "Backups", "bookmarkbackups", "sessionstore-backups", "AutoSave", "AutoSaveFiles", "recovered", "UnsavedFiles", "IndexedDB", "Local Storage", "WebStorage",
        };

        /// <summary>The rule takes more than files that are made again: logins, a history, settings, backups.</summary>
        internal static bool IsPersonal(string name)
        {
            foreach (string word in Dear)
                if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        internal static bool IsPersonal(CleanupItem item) => IsPersonal(item.Title) || item.Folders.Any(folder => folder.Split('\\').Any(DearFolders.Contains));
    }
}
