using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    /// <summary>What can be asked in the search, with examples that a click puts into it.</summary>
    static class SearchGuide
    {
        static readonly string[] Sorts = { "size", "date", "ext", "file|folder", "video|audio|pic|doc|zip|exe|code|data|system|other" };

        /// <summary>What is typed, with this filter.  One of the same sort in it, another size or another kind, gives way to it: a file
        /// cannot be both.</summary>
        internal static string Joined(string typed, string filter)
        {
            if ((" " + typed + " ").Contains(" " + filter + " ")) return typed;
            foreach (string sort in Sorts)
            {
                var one = new Regex(@"(?<!\S)(" + sort + @"):(""[^""]*""|\S)*");
                if (one.IsMatch(filter) && one.IsMatch(typed)) return one.Replace(typed, m => filter, 1);
            }
            return (typed + " " + filter).Trim();
        }

        /// <param name="use">Puts an example into the box.</param>
        /// <param name="add">Adds one more condition to what is typed there.</param>
        /// <param name="folders">The search finds folders too.</param>
        internal static GuidePane Make(Action<string> use, Action<string> add, bool folders = true)
        {
            var guide = new GuidePane(Words.Get("Search guide"));
            void Section(string title, string line = null, string note = null)
            {
                guide.Section(title, note);
                if (line != null) guide.Line(line);
            }
            void Example(string code, string description) => Row(code, description, below: true);
            void Filter(string code, string description, bool below = false) => Row(code, description, below, true);
            void Row(string code, string description, bool below = false, bool joins = false) =>
                guide.Row(code, description, null, joins ? "Add" : "Use", () => (joins ? add : use)(code), below: below);

            Section("Examples", "Type part of a name. To be more precise, add a size, a date or a kind of file, such as size:>1gb. Each result matches everything you type.");
            Example("video: size:>1gb date:7days", "Videos over 1 GB changed in the last 7 days");
            Example(@"downloads\ zip: date:<1year", "Archives in Downloads older than a year");
            Example("file: is:hidden size:>100mb", "Hidden files over 100 MB");
            Example("file: ext:jpg;png !path:cache", "JPG or PNG files with no “cache” in the path");

            Section("Name");
            Row("annual report", "Both words in any order");
            Row("\"annual report\"", "These words together in this order");
            Row("report|invoice", "Either word");
            Row("report !draft", "Include “report” and exclude “draft”");
            Row("*.mp4", "* matches any number of characters");
            Row("IMG_????.jpg", "Each ? matches one character");

            Section("Files and folders");
            Filter("file:", "Files only");
            if (folders) Filter("folder:", "Folders only");
            Filter("is:noext", "Files without an extension");
            Filter("ext:jpg;png", "JPG or PNG extensions");
            Filter("video:|audio:|pic:", "Videos, audio or images");
            Filter("doc:|zip:|exe:|code:", "Documents, archives, apps or source code");
            Filter("data:", "Data");
            Filter("system:", "System");
            Filter("other:", "Other");
            Filter("path:projects", "Full path contains “projects”");
            Row(@"file: downloads\*.zip", "ZIP files directly inside Downloads");

            string measure = AppState.I.Tree?.Metric == SizeMetric.Logical ? "Logical" : "On disk";
            Section("Size", "Use B, KB, MB, GB or TB. A number alone means bytes. Folder sizes include their contents.", Words.Get(measure));
            Filter("size:=1gb", "Exactly 1 GB");
            Filter("size:1gb", "At least 1 GB");
            Filter("size:>1gb", "More than 1 GB");
            Filter("size:<500kb", "Less than 500 KB");
            Filter("size:<=500kb", "At most 500 KB");
            Filter("size:10mb..50mb", "10 to 50 MB, including both limits");
            Filter("size:empty", "0 B");
            guide.Line($"1 KB = {1024:N0} B     1 GB = {1L << 30:N0} B");

            Section("Last change");
            Filter("date:today", "Today");
            Filter("date:yesterday", "Yesterday");
            Filter("date:7days", "Last 7 days");
            Filter("date:<1year", "Older than 1 year");
            Filter("date:2024-01..2024-06", "January through June 2024", below: true);
            Filter("date:>=2024-06-01", "On or after June 1, 2024");

            Section("File attributes");
            Filter("is:hidden", "Hidden");
            Filter("is:readonly", "Read-only");
            Filter("is:system", "System files and folders");
            Filter("is:compressed", "Compressed by the file system");
            Filter("is:encrypted", "Encrypted by the file system");
            Filter("is:offline", "Offline or cloud-only items");
            Filter("is:sparse", "Sparse files");

            Section("Regular expression", "Turn on .* or put the expression between slashes. Between slashes it can follow a size, a date or a kind.");
            Example("/^IMG_/", "Names starting with IMG_");
            Example(@"/\.mp4$/", "Names ending in .mp4");
            Example("size:>1mb /^IMG_/", "Names starting with IMG_ and over 1 MB");
            return guide;
        }
    }
}
