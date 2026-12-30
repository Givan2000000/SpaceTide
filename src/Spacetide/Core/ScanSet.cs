using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Spacetide.Core
{
    /// <summary>
    /// A scan of several drives and folders at once.  It is written as one string - the folders, each in its usual
    /// form ("C:\", "D:\Projects"), sorted and joined with '|' (a character no path can contain) - and that string is
    /// what the scan is: two scans are of the same thing, and so comparable in the growth history, only when their
    /// strings are equal.  A single folder is never a set; its string is just its path, as before.
    /// </summary>
    public static class ScanSet
    {
        public const char Separator = '|';

        public static bool IsSet(string target) => !string.IsNullOrEmpty(target) && target.IndexOf(Separator) >= 0;

        /// <summary>The folders of a target (one for a plain path).</summary>
        public static string[] Parts(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return Array.Empty<string>();
            if (!IsSet(target)) return new[] { target.Trim() };
            var parts = target.Split(Separator);
            int count = 0;
            foreach (string path in parts)
            {
                string part = path.Trim();
                if (part.Length > 0) parts[count++] = part;
            }
            if (count != parts.Length) Array.Resize(ref parts, count);
            return parts;
        }

        /// <summary>
        /// Paths as people type or paste them: separated by ; | or new lines, in quotes or not, %VARIABLES% expanded, a
        /// drive written "D:" made "D:\".  Whether they exist is the caller's to check.
        /// </summary>
        public static List<string> ParsePaths(string text)
        {
            var paths = new List<string>();
            if (string.IsNullOrEmpty(text)) return paths;
            int start = 0;
            bool quoted = false;
            for (int i = 0; i <= text.Length; i++)
            {
                char c = i == text.Length ? Separator : text[i];
                if (c == '"') quoted = !quoted;
                // A semicolon can be part of a file name copied with Explorer's Copy as path.
                if (c != Separator && c != '\n' && c != '\r' && (c != ';' || quoted)) continue;
                string p = text.Substring(start, i - start).Trim().Trim('"').Trim();
                start = i + 1;
                quoted = false;
                if (p.IndexOf('%') >= 0) p = Environment.ExpandEnvironmentVariables(p);
                if (p.Length == 0) continue;
                if (p.Length == 2 && p[1] == ':') p += "\\";
                paths.Add(p);
            }
            return paths;
        }

        /// <summary>
        /// The full paths in a copied text: one in each line, or several with quotes or semicolons between them, also as the address of a
        /// file (file:///C:/...). Null when it has none.
        /// </summary>
        /// <param name="whole">Only of a text that is nothing but paths; else lines with anything else are left out.</param>
        internal static string[] PathsIn(string text, bool whole = false)
        {
            var paths = new List<string>();
            foreach (string line in (text ?? "").Split('\r', '\n'))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                int before = paths.Count;
                string[] spans = line.Split('"');
                for (int i = 0; i < spans.Length; i++)
                {
                    bool quoted = (i & 1) == 1;
                    string span = quoted || spans.Length == 1 ? spans[i].Trim() : spans[i].Trim(Between);
                    if (span.Length == 0) continue;
                    // A semicolon can be part of a name: it is one between paths only where nothing but paths are on its sides.
                    var parts = quoted ? null : span.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
                    var full = parts?.Length > 1 ? Array.ConvertAll(parts, FullPath) : null;
                    if (full == null || Array.IndexOf(full, null) >= 0) full = new[] { FullPath(span) };
                    if (full[0] != null)
                    {
                        paths.AddRange(full);
                        continue;
                    }
                    if (whole) return null;
                    paths.RemoveRange(before, paths.Count - before);
                    break;
                }
            }
            return paths.Count == 0 ? null : paths.ToArray();
        }

        static readonly char[] Separators = { ';', '|' }, Between = { ' ', '\t', ';', '|', ',' };
        static readonly char[] NoName = { '"', '<', '>', '|', '?', '*' };

        /// <summary>A path as it is written in a text, from its drive or server on; null for anything else.</summary>
        static string FullPath(string said)
        {
            said = said.Trim();
            if (said.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                if (!Uri.TryCreate(said, UriKind.Absolute, out var address) || !address.IsFile) return null;
                said = address.LocalPath;
            }
            if (said.IndexOf('%') >= 0) said = Environment.ExpandEnvironmentVariables(said);
            if (said.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) said = @"\\" + said.Substring(8);
            else if (said.StartsWith(@"\\?\", StringComparison.Ordinal)) said = said.Substring(4);
            bool drive = said.Length >= 2 && said[1] == ':' && (said[0] | 32) is >= 'a' and <= 'z';
            if (drive) said = said.Length == 2 ? said + "\\" : said.Replace('/', '\\');
            bool full = drive ? said[2] == '\\' : said.Length > 2 && said.StartsWith(@"\\", StringComparison.Ordinal) && char.IsLetterOrDigit(said[2]);
            return full && said.IndexOfAny(NoName) < 0 && said.IndexOf(':', 2) < 0 ? said : null;
        }

        public static string Canonical(IEnumerable<string> folders)
        {
            var list = new List<string>();
            foreach (string f in folders)
            {
                if (string.IsNullOrWhiteSpace(f)) continue;
                try { list.Add(Scanning.ScanEngine.NormalizePath(f)); }
                catch { continue; }
            }
            SortRoots(list);
            return string.Join(Separator.ToString(), list);
        }

        /// <summary>Collapse normalized paths to the sorted scan roots. Check just the actual ancestors,
        /// even when names like "Photos-old" sort between "Photos" and "Photos\Trips".</summary>
        internal static void SortRoots(List<string> paths, Dictionary<string, string> included = null)
        {
            if (paths.Count < 2) return;
            var byPath = new Dictionary<string, string>(paths.Count, StringComparer.OrdinalIgnoreCase);
            int count = 0;
            for (int i = 0; i < paths.Count; i++)
            {
                string path = paths[i], key = path.EndsWith("\\", StringComparison.Ordinal) ? path.TrimEnd('\\') : path;
                if (byPath.ContainsKey(key)) continue;
                byPath.Add(key, path);
                paths[count++] = path;
            }
            int roots = 0;
            for (int i = 0; i < count; i++)
            {
                string path = paths[i];
                string parent = null;
                for (int slash = path.IndexOf('\\', 2); slash >= 0 && slash < path.Length - 1; slash = path.IndexOf('\\', slash + 1))
                    if (byPath.TryGetValue(path.Substring(0, slash), out parent)) break;
                if (parent == null) paths[roots++] = path;
                else if (included != null) included[path] = parent;
            }
            paths.RemoveRange(roots, paths.Count - roots);
            paths.Sort(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>The target with its folders in their one written form (see <see cref="Canonical"/>).</summary>
        public static string Canonical(string target) => Canonical(Parts(target));

        /// <summary>Whether two scans have a drive or folder in common.</summary>
        internal static bool Overlaps(string one, string other) =>
            Parts(one).Any(a => Parts(other).Any(b => Contains(a, b) || Contains(b, a)));

        /// <summary>True when <paramref name="inner"/> is <paramref name="outer"/> or inside it.</summary>
        public static bool Contains(string outer, string inner)
        {
            static int Length(string path)
            {
                int length = path.Length;
                while (length > 0 && path[length - 1] == '\\') length--;
                return length;
            }
            // (asked for every file of a long list: without a string of its own)
            int o = Length(outer), i = Length(inner);
            return i >= o && string.Compare(outer, 0, inner, 0, o, StringComparison.OrdinalIgnoreCase) == 0 && (i == o || inner[o] == '\\');
        }

        /// <summary>Every local drive that is ready (fixed and removable; not network or optical drives).</summary>
        public static List<VolumeInfo> LocalDrives() => LocalDrives(null);

        /// <param name="late">for a list on screen, which a slow drive does not hold up: gets the roots of those that are still to answer</param>
        internal static List<VolumeInfo> LocalDrives(List<string> late) =>
            VolumeInfo.GetAll(localOnly: true, late: late).Where(v => v.IsReady && v.Letter != '\0' && v.IsLocal).OrderBy(v => v.Letter).ToList();

        internal static bool IsDriveRoot(string p) => (p.Length == 2 || p.Length == 3 && p[2] == '\\') && p[1] == ':';

        /// <summary>A folder's short name: "C:" for a drive, else its own name.</summary>
        public static string ShortName(string path)
        {
            string t = (path ?? "").TrimEnd('\\');
            if (IsDriveRoot(t)) return t;
            int cut = t.LastIndexOf('\\');
            return cut < 0 ? t : t.Substring(cut + 1);
        }

        /// <summary>
        /// A name for the scan: the folder itself for one folder; "C:, D: and E:" or "Projects and Photos" for up to three;
        /// "5 drives", "8 folders" or "4 drives and folders" beyond that.  In English: the name the scan's tree keeps;
        /// screens show it in the reader's language through <see cref="Label(string, Func{string, string})"/>.
        /// </summary>
        public static string Label(string target) => Label(target, null);

        public static string Label(string target, Func<string, string> say)
        {
            say ??= text => text;
            var parts = Parts(target);
            if (parts.Length <= 1) return parts.Length == 1 ? parts[0] : "";
            if (parts.Length <= 3)
            {
                var names = parts.Select(ShortName).ToList();
                // two folders of the same name ("D:\Work\src", "E:\src"): their whole paths say which is which
                if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() < names.Count) names = parts.Select(p => p.TrimEnd('\\')).ToList();
                return names.Count == 2 ? string.Format(say("{0} and {1}"), names[0], names[1])
                                        : string.Format(say("{0}, {1} and {2}"), names[0], names[1], names[2]);
            }
            int drives = parts.Count(IsDriveRoot);
            return string.Format(say(drives == parts.Length ? "{0} drives" : drives == 0 ? "{0} folders" : "{0} drives and folders"), parts.Length);
        }

        /// <summary>Every folder of the set on one line ("C:\, D:\Projects").</summary>
        public static string Describe(string target) => string.Join(", ", Parts(target));

        /// <summary>
        /// A file or folder name for the target's saved scan and history.  A plain path keeps its readable form
        /// ("C__Users_me"); a set - which may name ten long paths - gets a short name from a hash of its string.
        /// </summary>
        public static string FileKey(string target)
        {
            if (IsSet(target)) return "set_" + Hash(target);
            var sb = new StringBuilder();
            foreach (char c in (target ?? "").TrimEnd('\\')) sb.Append(char.IsLetterOrDigit(c) ? c : '_');
            return sb.ToString();
        }

        /// <summary>
        /// The name for a folder that cannot have its readable one: another folder has it already ("Backup 1" and
        /// "Backup_1" read the same), or it is <see cref="TooLong"/>.
        /// </summary>
        public static string ShortKey(string target) => "path_" + Hash((target ?? "").TrimEnd('\\'));

        /// <summary>With the folder it goes in and its ending, a name this long can be more than Windows allows.</summary>
        public static bool TooLong(string key) => key.Length > 150;

        static string Hash(string target)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(target.ToUpperInvariant());
            return Duplicates.XxHash64.Hash(bytes, 0, bytes.Length).ToString("x16");
        }
    }
}
