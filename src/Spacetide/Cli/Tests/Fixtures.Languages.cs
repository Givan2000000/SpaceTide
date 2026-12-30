using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Spacetide.UI;

namespace Spacetide.Cli
{
    static partial class Fixtures
    {
        // the language chosen for Setup, that of Windows, and what the app keeps of it
        static void ChosenInSetup(StringBuilder sb, string data)
        {
            var windows = CultureInfo.CurrentUICulture;
            var wrong = new[] { "de|et-EE|de", "en|et-EE|", "zh-Hant|et-EE|zh-Hant", "es|gl-ES|es", "de|de-AT|", "en|de-DE|en", "en|en-GB|", "fr|fr-CA|",
                    "pt|pt-PT|", "pt|pt-BR|", "zh|zh-TW|zh", "zh-Hant|zh-CN|zh-Hant", "sr|bs-Latn-BA|sr", "et|de-DE|" }
                .Select(one => one.Split('|')).Where(one => SetupLanguage.Wanted(one[0], CultureInfo.GetCultureInfo(one[1]), windows) != one[2])
                .Select(one => one[0] + " on " + one[1]).ToArray();
            Check(sb, wrong.Length == 0, "the language chosen for Setup counts where the app would show another one" + (wrong.Length > 0 ? ": not " + string.Join(", ", wrong) : ""));

            string before = Environment.GetEnvironmentVariable("SPACETIDE_DATA"), file = Path.Combine(data, "settings.ini");
            string own = Words.Resolve("", windows, CultureInfo.InstalledUICulture), other = own == "de" ? "ja" : "de";
            bool disabled = Settings.Disabled;
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", data);
            try
            {
                Settings.Disabled = false;
                SetupLanguage.Take("");
                SetupLanguage.Take(own);
                Check(sb, !File.Exists(file), "a language the app shows by itself is not saved as a choice");
                SetupLanguage.Take(other);
                bool kept = Settings.Read(file).DisplayLanguage == other;
                SetupLanguage.Take("ko");
                Check(sb, kept && SetupLanguage.Saved() == other && Settings.Read(file).DisplayLanguage == other,
                    "the app starts in the language chosen for Setup, which never replaces one chosen in Settings");
                Check(sb, File.Exists(Path.Combine(data, "language.txt")), "Setup has read the language ahead for the first start");
            }
            finally
            {
                Settings.Disabled = disabled;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", before);
                Settings.Current.Apply();
            }
        }

        static void LanguageFixture(StringBuilder sb, string dir)
        {
            var pt = CultureInfo.GetCultureInfo("pt-BR");
            var de = CultureInfo.GetCultureInfo("de-AT");
            Check(sb, Words.Resolve("", pt, de) == "pt" && Words.Resolve("en", pt, de) == "en" &&
                Words.Resolve("unknown", CultureInfo.InvariantCulture, de) == "de" &&
                Words.Resolve("", CultureInfo.GetCultureInfo("is-IS"), de) == "en",
                "language follows the Windows UI, supports overrides and falls back to English");
            var near = new[] { "fr-CA=fr-CA", "fr-CH=fr", "pt-PT=pt-PT", "pt-AO=pt-PT", "en-US=en", "en-CA=en-CA", "en-GB=en-GB", "en-AU=en-GB", "zh-CN=zh", "zh-SG=zh", "zh-TW=zh-Hant",
                    "zh-HK=zh-Hant", "nb-NO=nb", "nn-NO=nb", "sr-Latn-RS=sr", "sr-Cyrl-RS=sr", "bs-Latn-BA=hr", "hr-BA=hr", "he-IL=he", "es-MX=es", "de-CH=de" }
                .Select(one => one.Split('=')).Where(one => Words.Resolve("", CultureInfo.GetCultureInfo(one[0]), de) != one[1]).Select(one => one[0]).ToArray();
            Check(sb, near.Length == 0, "each region of Windows gets the texts that come closest" + (near.Length > 0 ? ": not " + string.Join(", ", near) : ""));
            ChosenInSetup(sb, Path.Combine(dir, "setup"));
            var (french, quebec, british) = (Words.Read("fr"), Words.Read("fr-CA"), Words.Read("en-GB"));
            Check(sb, quebec.Count == french.Count && quebec.Count(text => french[text.Key] != text.Value) is > 5 and < 2500 && british.Count == french.Count &&
                british.Count(text => text.Key != text.Value) is > 40 and < 400 && british.Values.All(text => text.IndexOf("color", StringComparison.OrdinalIgnoreCase) < 0),
                "a regional language has texts of its own and the rest from the language it belongs to");
            // words that go on after a name elsewhere, where they stand by themselves: what they begin with is seen, and a name keeps its letters
            var alone = new[] { "en|changed since then|Changed since then|Changed since then.", "en|iTunes is open|iTunes is open|iTunes is open.", "en|report.txt is open|report.txt is open|report.txt is open.",
                    "en|see C:\\a b.txt|See C:\\a b.txt|See C:\\a b.txt", "en|C:\\a\nin use, e.g. by a program|C:\\a\nin use, e.g. by a program|C:\\a\nIn use, e.g. by a program.", "en|Done!|Done!|Done!", "en|||",
                    "tr|için|\u0130çin|\u0130çin.", "de|öffnen|Öffnen|Öffnen.", "ja|変更済み|変更済み|変更済み\u3002", "zh|已更改。|已更改。|已更改。", "hi|बदला गया|बदला गया|बदला गया\u0964", "th|ใช้อยู่|ใช้อยู่|ใช้อยู่" }
                .Select(one => one.Split('|')).Where(one => Words.AloneIn(one[0], one[1]) != one[2] || Words.SentenceIn(one[0], one[1]) != one[3]).Select(one => one[0] + " " + one[1]).ToArray();
            Check(sb, alone.Length == 0, "words that stand by themselves begin with a capital and end as a sentence of their language" + (alone.Length > 0 ? ": not " + string.Join(", ", alone) : ""));
            // a number and the word behind it: the numbers that take the form of one, of two and of five
            const string east = "1 21 31 101 1001|2 3 4 22 104 1002|0 5 11 12 13 14 19 20 25 100 111 112 114 1011";
            var forms = new[] { "ru|" + east, "uk|" + east, "sr|" + east, "hr|" + east, "pl|1|2 3 4 22 104|0 5 11 12 14 20 21 25 100 101 112", "cs|1|2 3 4|0 5 12 21 22 100 102",
                    "sk|1|2 3 4|0 5 12 21 22 100 102", "ro|1|0 2 19 101 102 119 1001|20 21 99 100 120 200 1020", "en|1||0 2 21 101", "bg|1||0 2 21 101", "ar|1||0 2 21 101" }
                .Select(one => one.Split('|')).SelectMany(one => one.Skip(1).SelectMany((numbers, form) => numbers.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Where(number => Words.Form(one[0], long.Parse(number)) != form).Select(number => one[0] + " " + number))).ToArray();
            Check(sb, forms.Length == 0, "each number takes the form of a word its language has for it" + (forms.Length > 0 ? ": not " + string.Join(", ", forms) : ""));
            // 1, 3, 5, 21 and 101 files, and "of" as many
            var said = new[] { "ru|файл, файла, файлов, файл, файл|файла, файлов, файлов, файла, файла", "uk|файл, файли, файлів, файл, файл|файл, файлів, файлів, файлів, файлів",
                    "pl|plik, pliki, plików, plików, plików|plik, plików, plików, plików, plików", "cs|soubor, soubory, souborů, souborů, souborů|soubor, souborů, souborů, souborů, souborů",
                    "sr|datoteka, datoteke, datoteka, datoteka, datoteka|datoteke, datoteke, datoteka, datoteke, datoteke", "ro|fișier, fișiere, fișiere, de fișiere, fișiere|fișier, fișiere, fișiere, de fișiere, fișiere" }
                .Select(one => one.Split('|')).Where(one =>
                {
                    var words = Words.Read(one[0]);
                    string Count(bool of) => string.Join(", ", new long[] { 1, 3, 5, 21, 101 }.Select(number => Words.CountedIn(one[0], key => words[key], number, "file", "files", of)));
                    return Count(false) != one[1] || Count(true) != one[2];
                }).Select(one => one[0]).ToArray();
            Check(sb, said.Length == 0, "files are counted as each language does" + (said.Length > 0 ? ": not in " + string.Join(", ", said) : ""));
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "settings.ini");
            foreach (var choice in Words.Languages)
            {
                string code = choice.Code;
                string document = code == "zh-Hant" ? code : code.Split('-')[0];
                string version = typeof(Branding).Assembly.GetName().Version.ToString(3).Replace(".", "");
                string notes = document == "en" ? "CHANGELOG.md" : "docs/changelog/CHANGELOG." + document + ".md";
                Check(sb, Branding.NewsIn(code) == Branding.RepoUrl + "/blob/main/" + notes + "#" + version &&
                    Branding.GuideIn(code) == Branding.SiteUrl + (document == "en" ? "/guide?lang=en" : "/" + document.ToLowerInvariant() + "/guide") &&
                    Branding.SupportIn(code) == Branding.SiteUrl + (document == "en" ? "" : "/" + document.ToLowerInvariant()) + "/support",
                    "About links to the version, guide and tip page for " + code);
                var settings = new Settings { DisplayLanguage = choice.Code };
                File.WriteAllLines(file, settings.Entries().Select(kv => kv.Key + "=" + kv.Value));
                Check(sb, Settings.Read(file).DisplayLanguage == choice.Code, "language setting round trips for " + choice.Code);
                if (choice.Code.StartsWith("en")) continue;   // (its regions only spell some words in their own way)
                var labels = Words.Read(choice.Code);
                Check(sb, labels["Settings"] != "Settings" && labels["Display language"] != "Display language" &&
                    labels.Values.All(value => !string.IsNullOrWhiteSpace(value)), "read complete language pack for " + choice.Code);
                // The form for two to four stands behind the one for one, only where the language has it and only in words that are counted.
                string[] counted = { "file", "item", "folder", "subfolder", "app", "game", "action", "error", "drive", "registry entry", "file found", "entry", "path", "app or game", "whole folder",
                    "partial file", "original", "mark", "kind", "extension", "matching item" };
                bool own = choice.Code is "ru" or "uk" or "pl" or "cs" or "sk" or "sr" or "hr";
                var two = labels.Where(label => label.Value.IndexOf('|') >= 0 && label.Key.IndexOf('|') < 0).Select(label => label.Key).ToArray();
                Check(sb, two.All(key => counted.Contains(key) && labels[key].Split('|') is { Length: 2 } parts && parts.All(part => part.Trim().Length > 0)) &&
                    (own ? counted.Take(8).All(two.Contains) : two.Length == 0), "counted words have the forms they need in " + choice.Code);
                // Some Windows folder names are identical in more than one language.
                Check(sb, new[] { "Desktop", "Downloads", "Documents", "Pictures", "Music", "Videos" }.All(labels.ContainsKey) &&
                    new[] { "Move left", "Move right", "Order of the pages", "Drag a page’s name to where you want it, or right-click it.",
                        "Shallow water", "Deep water", "Wave color on Overview when a drive is nearly empty.",
                        "The waves shift toward this color as the drive fills." }.All(key => labels.TryGetValue(key, out string text) && text != key),
                    "Commander locations, page order and wave colors are available in " + choice.Code);
                Check(sb, new[] { Settings.MoveVerificationWarning, Settings.MoveFlushWarning, Settings.BackgroundWriteWarning,
                    "Keep protection", "Keep verification on", "Turn off move verification?", "Skip write confirmation",
                    "Wait until each copy is on the drive", "Some copies did not reach the drive", "Leave off",
                    "Delete originals before the copies are safely on the drive?" }
                    .All(key => labels.TryGetValue(key, out string text) && text != key),
                    "transfer safety warnings and choices are translated for " + choice.Code);
                const string drop = "Drop files or folders here, or paste with Ctrl+V.";
                const string remove = "Del removes rows from this list only. Ctrl+V adds copied files and folders.";
                Check(sb, labels[drop] != drop && labels[remove] != remove &&
                    !labels[remove].Contains("Ctrl+V adds copied files and folders."),
                    "shared file list hints are translated for " + choice.Code);
                // the words for a file's state, which are cut where their column in the list of a copy ends
                var states = new[] { "Waiting", "Copying", "Done", "Failed", "Skipped", "Verifying", "Verified" };
                var long_ = states.Append("Moving").Select(state => labels[state])
                    .Where(word => UI.Controls.TransferFiles.WidthOf(new System.Windows.Media.DrawingVisual(), word, 14) > UI.Controls.TransferFiles.WidestState).ToArray();
                Check(sb, long_.Length == 0, "the words for a file's state fit their column in " + choice.Code + (long_.Length > 0 ? ": not " + string.Join(", ", long_) : ""));
                var same = new[] { ("OK", "Verify"), ("Copy", "Cancel"), ("Move", "Cancel"), ("Delete", "Cancel"), ("Restore", "Cancel"), ("Pause", "Stop"), ("Resume", "Stop"),
                        ("Keep both", "Replace"), ("Replace", "Skip file"), ("Skip file", "Cancel"), ("Stop", "Keep going"), ("Stop all", "Keep going") }
                    .Where(pair => labels[pair.Item1] == labels[pair.Item2]).Select(pair => pair.Item1 + " and " + pair.Item2).ToArray();
                Check(sb, same.Length == 0, "buttons side by side have words of their own in " + choice.Code + (same.Length > 0 ? ": not " + string.Join(", ", same) : ""));
                // "Right" on the guide for moving a part of the page is a side, as in the Layout menu, and not a right to something
                bool Side(string side) => labels[side + " of the folders"].IndexOf(labels[side].StartsWith("\u0627\u0644") ? labels[side].Substring(2) : labels[side], StringComparison.OrdinalIgnoreCase) >= 0;
                Check(sb, Side("Left") && Side("Right"), "left and right are the two sides of the folders in " + choice.Code);
                // why a tool left something alone, as its page says it: the file's path stays, the reason after it is put
                // into words, also where one reason holds another
                string Say(string reason) => Core.SafetyReasons.Say(reason, key => labels.TryGetValue(key, out string text) ? text : key, CopyStatus.Reasons);
                const string place = @"X:\Reports\notes.txt", inUse = "This item is in use. Close the program using it and try again.",
                    started = "Overwriting started. The file may be partly or fully overwritten and still at its path. ",
                    unknown = "The drive could not identify this file.";
                Check(sb, Say(place + ": " + inUse) == place + ": " + labels[inUse] && Say(place + "\n" + inUse) == place + "\n" + labels[inUse] &&
                    Say(started + unknown) == string.Format(labels[started + "{0}"], labels[unknown]) && labels[unknown] != unknown &&
                    new[] { "This file is read-only, so it cannot be overwritten.", "This file has more than one name (hard links), so it was not overwritten.",
                        "The file changed since review. Remove it from the list and add it again.", "Linux locations use Linux permissions.",
                        "Choose a separate data folder.", Core.Copy.CopyPlan.IntoItself, Core.Copy.CopyPlan.FolderOnItself, Core.Copy.CopyPlan.FileOnItself }
                        .All(reason => Say(reason) != reason && Say(reason + "\n" + place) == labels[reason] + "\n" + place),
                    "reasons and refusals are translated for " + choice.Code);
                // what is wrong with a name is said of a file's new name and of a folder a template makes
                Check(sb, new[] { "", new string('a', 256), "a:b", "a\uD83D", "a.", "\u00A0", "NUL" }.Select(Core.Organize.Organizer.BadName)
                    .SelectMany(reason => new[] { reason, reason.Replace("new name", "folder name") }).All(reason => Say(reason) != reason),
                    "what is wrong with a new name or a folder's is translated for " + choice.Code);
                // a record of the scan history is kept in English and read in any language
                string Recorded(string detail) => UI.Views.ScanSource.Say(detail, key => labels.TryGetValue(key, out string text) ? text : key);
                Check(sb, Recorded("Fast scan. 1,234 files in 56 folders, 7.8 GB on disk. 2 folders could not be read\r\nUnavailable: F:\\\nE:\\  1.2 s") ==
                    labels["Fast scan"] + ". " + string.Format(labels["{0} files in {1} folders, {2} on disk"], "1,234", "56", "7.8 GB") + ". " +
                    string.Format(labels["{0} folders could not be read"], "2") + "\n" + labels["Unavailable"] + ": F:\\\nE:\\  1.2 s" &&
                    Recorded("12 of 34 items") == string.Format(labels["{0} of {1} items"], "12", "34") &&
                    Recorded("No duplicates found. 5 of 6 files checked") == labels["No duplicates found"] + ". " + string.Format(labels["{0} of {1} files checked"], "5", "6") &&
                    Recorded("Could not read files. Try again") == "Could not read files. Try again",
                    "scan history records are read in " + choice.Code);
                Check(sb, Recorded("Fast and standard scan. 1 of 2 items\nC:\\  1.2 s  Fast scan\nH:\\  0.3 s  Standard scan. " + Core.Scanning.ScanEngine.ProgramReason) ==
                    labels["Fast and standard scan"] + ". " + string.Format(labels["{0} of {1} items"], "1", "2") + "\nC:\\  1.2 s  " + labels["Fast scan"] +
                    "\nH:\\  0.3 s  " + labels["Standard scan"] + ". " + labels[Core.Scanning.ScanEngine.ProgramReason] &&
                    new[] { Core.Scanning.ScanEngine.FolderReason, Core.Scanning.ScanEngine.SwitchedOff, Core.Scanning.ScanEngine.NeedsAdministrator, Core.Scanning.ScanEngine.DiskReason,
                        Core.Scanning.ScanEngine.SystemReason, Core.Scanning.ScanEngine.FailedReason.TrimEnd(':', ' ') }.All(reason => labels[reason] != reason),
                    "how each drive was scanned, and why, is read in " + choice.Code);
                Check(sb, Recorded(Core.Scanning.ScanEngine.FullForMuch + "\nDetails: most folders changed") ==
                        labels[Core.Scanning.ScanEngine.FullForMuch] + "\n" + labels["Details"] + ": " + labels["most folders changed"] &&
                    Recorded("3 folders had changed.\nC:\\  Only what had changed was read.") ==
                        string.Format(labels["{0} folders had changed."], "3") + "\nC:\\  " + labels["Only what had changed was read."] &&
                    new[] { Core.Scanning.ScanEngine.FullForSpace, Core.Scanning.ScanEngine.FullForMuch, Core.Scanning.ScanEngine.FullForRecord,
                        Core.Scanning.ScanEngine.FullWhenDue, Core.Scanning.ScanEngine.FullForOther }.All(sentence => labels[sentence] != sentence),
                    "why a full scan was performed is read in " + choice.Code);
            }
        }
    }
}
