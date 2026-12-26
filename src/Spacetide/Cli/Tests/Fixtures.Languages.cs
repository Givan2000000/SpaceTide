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
        static void LanguageFixture(StringBuilder sb, string dir)
        {
            var pt = CultureInfo.GetCultureInfo("pt-PT");
            var de = CultureInfo.GetCultureInfo("de-AT");
            Check(sb, Words.Resolve("", pt, de) == "pt" && Words.Resolve("en", pt, de) == "en" &&
                Words.Resolve("unknown", CultureInfo.InvariantCulture, de) == "de" &&
                Words.Resolve("", CultureInfo.GetCultureInfo("fi-FI"), de) == "en",
                "language follows the Windows UI, supports overrides and falls back to English");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "settings.ini");
            foreach (var choice in Words.Languages)
            {
                var settings = new Settings { DisplayLanguage = choice.Code };
                File.WriteAllLines(file, settings.Entries().Select(kv => kv.Key + "=" + kv.Value));
                Check(sb, Settings.Read(file).DisplayLanguage == choice.Code, "language setting round trips for " + choice.Code);
                if (choice.Code == "en") continue;
                var labels = Words.Read(choice.Code);
                Check(sb, labels["Settings"] != "Settings" && labels["Display language"] != "Display language" &&
                    labels.Values.All(value => !string.IsNullOrWhiteSpace(value)), "read complete language pack for " + choice.Code);
                Check(sb, new[] { Settings.MoveVerificationWarning, Settings.MoveFlushWarning, Settings.BackgroundWriteWarning,
                    "Keep protection", "Keep verification on", "Turn off move verification?", "Skip write confirmation",
                    "Wait until each copy is on the drive", "Some copies did not reach the drive", "Leave off",
                    "Delete originals before writes are confirmed?" }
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
                    new[] { "This file is read-only, so it cannot be overwritten.", "Another hard link shares this file's contents.",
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
            }
        }
    }
}
