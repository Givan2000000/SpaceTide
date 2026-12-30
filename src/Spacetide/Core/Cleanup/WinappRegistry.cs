using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Spacetide.Core.Cleanup
{
    /// <summary>
    /// The registry entries that the rules of a cleaning list name.  They free next to nothing, so they are a choice of their
    /// own, and each is written to a backup that Windows itself can read back before it is removed: no backup, no removal.
    ///
    /// Only what programs remember for themselves is touched, below Software of the account or of the PC.  What decides how
    /// Windows starts, which program opens a file, what is installed and who may do what is left alone, whatever a rule says.
    /// </summary>
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    internal static class WinappRegistry
    {
        /// <summary>A key with all below it, or one value of a key.</summary>
        internal sealed class Entry
        {
            internal string Key, Value;     // (Value null: the whole key)
            internal int Count;             // the keys and values in it
            internal bool Machine;          // takes an administrator
            public override string ToString() => Value == null ? Key : Key + " › " + (Value.Length == 0 ? "(Default)" : Value);
        }

        const int HKCU = unchecked((int)0x80000001), HKLM = unchecked((int)0x80000002), HKU = unchecked((int)0x80000003);
        const int Read = 0x20019, Delete = 0x10000, SetValue = 0x2, View64 = 0x100, View32 = 0x200;
        const int OpenLink = 0x8, NoMoreItems = 259, MoreData = 234;

        /// <summary>The entries of a rule that are there now; the ones SpaceTide keeps are counted instead.</summary>
        internal static List<Entry> Of(WinappRule rule, out int kept)
        {
            kept = 0;
            var found = new List<Entry>();
            var spared = rule.Except.Select(line => line.Split('|')).Where(parts => parts.Length > 1 && parts[0].Trim().Equals("REG", StringComparison.OrdinalIgnoreCase))
                .Select(parts => Plain(parts[1])).ToList();
            foreach (string line in rule.Registry)
            {
                int bar = line.IndexOf('|');
                string key = Plain(bar < 0 ? line : line.Substring(0, bar)), value = bar < 0 ? null : line.Substring(bar + 1);
                if (key == null || spared.Any(one => one == null || Under(one, key) || Under(key, one)) || Keeps(key, value == null))
                {
                    if (Exists(line)) kept++;
                    continue;
                }
                if (found.Any(entry => entry.Value == null && Under(key, entry.Key) || entry.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && string.Equals(entry.Value, value, StringComparison.OrdinalIgnoreCase))) continue;
                var one2 = new Entry { Key = key, Value = value, Machine = !key.StartsWith("HKEY_CURRENT_USER\\", StringComparison.Ordinal) };
                one2.Count = CountOf(one2);
                if (one2.Count > 0) found.Add(one2);
            }
            return found;
        }

        static bool Under(string key, string top) => key.Length >= top.Length && key.StartsWith(top, StringComparison.OrdinalIgnoreCase) && (key.Length == top.Length || key[top.Length] == '\\');

        /// <summary>A key with its hive written out; null for one that is none of the three that can be asked for.</summary>
        internal static string Plain(string key)
        {
            key = key.Trim().Trim('\\');
            int slash = key.IndexOf('\\');
            if (slash < 0 || key.IndexOf(@"\\", StringComparison.Ordinal) >= 0) return null;
            string hive = key.Substring(0, slash).ToUpperInvariant(), rest = key.Substring(slash);
            switch (hive)
            {
                case "HKCU": case "HKEY_CURRENT_USER": return "HKEY_CURRENT_USER" + rest;
                case "HKLM": case "HKEY_LOCAL_MACHINE": return "HKEY_LOCAL_MACHINE" + rest;
                case "HKU": case "HKEY_USERS": return "HKEY_USERS" + rest;
                default: return null;
            }
        }

        static bool Among(string name, string names) => ("|" + names + "|").IndexOf("|" + name + "|", StringComparison.OrdinalIgnoreCase) >= 0;

        // Of Windows' own keys only the lists of what was opened, searched and typed, and the like: by name, as anything else could matter.
        const string OfExplorer = "RecentDocs|RunMRU|TypedPaths|WordWheelQuery|ComDlg32|StreamMRU|UserAssist|FeatureUsage|SearchHistory|Map Network Drive MRU|FindComputerMRU|PrnPortsMRU";
        const string OfWindows = @"Applets|Photo Aquisition|Ext\Stats|Search\JumplistData|Search\RecentApps|WIA|PushNotifications\wpnidm";

        /// <summary>SpaceTide does not remove this key, or a value in it.</summary>
        internal static bool Keeps(string key, bool whole)
        {
            string[] parts = key.Split('\\');
            int at = 1;
            if (parts[0] == "HKEY_USERS")
            {
                // (Windows' own accounts, not those of other people on this PC)
                if (parts.Length < 2 || !Among(parts[1], ".DEFAULT|S-1-5-18|S-1-5-19|S-1-5-20")) return true;
                at = 2;
            }
            if (parts.Length <= at) return true;
            bool account = parts[0] != "HKEY_LOCAL_MACHINE";
            if (!parts[at].Equals("Software", StringComparison.OrdinalIgnoreCase))
                // a few browsers keep their keys beside Software
                return !account || Among(parts[at], "AppEvents|AppXBackupContentType|Console|Control Panel|Environment|EUDC|Identities|Keyboard Layout|Network|Printers|System|Uninstall|Volatile Environment|SessionInformation") ||
                    parts.Length - at < (whole ? 3 : 2);
            at++;
            if (at < parts.Length && parts[at].Equals("Wow6432Node", StringComparison.OrdinalIgnoreCase)) at++;
            int left = parts.Length - at;     // (what names the program and the place in its keys)
            if (left < (whole ? 2 : 1)) return true;
            string maker = parts[at];
            if (Among(maker, "Policies|Clients|RegisteredApplications|ODBC|OEM|Khronos|Intel|Licenses")) return true;
            if (maker.Equals("Classes", StringComparison.OrdinalIgnoreCase))
            {
                // which program opens a file is in there; only what Explorer remembers of folders and windows is not
                string rest = string.Join("\\", parts, at + 1, left - 1);
                if (rest.StartsWith("Wow6432Node\\", StringComparison.OrdinalIgnoreCase)) rest = rest.Substring(12);
                const string shell = @"Local Settings\Software\Microsoft\Windows\Shell\", apps = @"Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\";
                if (rest.StartsWith(shell, StringComparison.OrdinalIgnoreCase)) return !Among(rest.Substring(shell.Length), "BagMRU|Bags|MuiCache");
                if (!rest.StartsWith(apps, StringComparison.OrdinalIgnoreCase)) return true;
                string[] app = rest.Substring(apps.Length).Split('\\');
                return app.Length < 2 || !Among(app[1], "SearchHistory|PersistedStorageItemTable|PersistedPickerData");
            }
            if (!maker.Equals("Microsoft", StringComparison.OrdinalIgnoreCase)) return false;
            if (left < 2) return true;
            string product = parts[at + 1];
            if (Among(product, "Active Setup|COM3|Cryptography|EnterpriseCertificates|SystemCertificates|Ole|Rpc|Security Center|Windows Defender|Windows Defender Security Center|Windows Security Health|.NETFramework|NET Framework Setup|WindowsRuntime|AppModel|Provisioning|PolicyManager|Enrollments|IdentityCRL|IdentityStore|AuthRoot|Virtual Machine|Updates|WindowsUpdate|EdgeUpdate|InputMethod|Driver Signing|Windows Search")) return true;
            // (how careful Windows' own web view is, and which site may do what)
            if (product.Equals("Internet Explorer", StringComparison.OrdinalIgnoreCase) && left > 2 &&
                (Among(parts[at + 2], "Security|Low Rights|Feeds|SearchScopes") || parts[at + 2].Equals("Main", StringComparison.OrdinalIgnoreCase) && (whole || left > 3))) return true;
            if (product.Equals("Windows NT", StringComparison.OrdinalIgnoreCase))
                return !account || !Under(string.Join("\\", parts, at + 2, left - 2), @"CurrentVersion\AppCompatFlags\Compatibility Assistant");
            if (!product.Equals("Windows", StringComparison.OrdinalIgnoreCase)) return whole && left < 3;
            string within = string.Join("\\", parts, at + 2, left - 2);
            if (!account || !within.StartsWith(@"CurrentVersion\", StringComparison.OrdinalIgnoreCase)) return true;
            within = within.Substring(15);
            const string explorer = @"Explorer\";
            string list = within.StartsWith(explorer, StringComparison.OrdinalIgnoreCase) ? OfExplorer : OfWindows;
            if (list == OfExplorer) within = within.Substring(explorer.Length);
            foreach (string one in list.Split('|')) if (Under(within, one)) return false;
            return true;
        }

        /// <summary>A key of a list exists; for a program of 32 bits also where Windows keeps those.</summary>
        internal static bool Exists(string key)
        {
            int bar = key.IndexOf('|');
            string plain = Plain(bar < 0 ? key : key.Substring(0, bar));
            if (plain == null) return false;
            foreach (int view in new[] { View64, View32 })
                if (Open(plain, Read, view, out IntPtr handle)) { RegCloseKey(handle); return true; }
            return false;
        }

        static bool Open(string key, int access, int view, out IntPtr handle)
        {
            int slash = key.IndexOf('\\');
            string hive = key.Substring(0, slash);
            var root = new IntPtr(hive == "HKEY_CURRENT_USER" ? HKCU : hive == "HKEY_LOCAL_MACHINE" ? HKLM : HKU);
            return RegOpenKeyExW(root, key.Substring(slash + 1), 0, access | view, out handle) == 0;
        }

        // ---- what is in a key

        sealed class Content
        {
            internal string Key;
            internal readonly List<(string Name, int Kind, byte[] Data)> Values = new List<(string, int, byte[])>();
            internal readonly List<Content> Inside = new List<Content>();
            internal int Count => 1 + Values.Count + Inside.Sum(one => one.Count);
        }

        const int Most = 100_000;     // more than this is no list of what a program remembers

        /// <summary>The name Windows gave; null for one with a zero in it, which a few programs make on purpose: none of these functions can open it.</summary>
        static string Named(StringBuilder name, int chars) => name.Length == chars ? name.ToString() : null;

        /// <summary>A key with everything below it; null when a part of it cannot be read, or leads somewhere else.</summary>
        static Content All(string key)
        {
            int left = Most;
            if (!Open(key, Read, View64, out IntPtr handle)) return null;
            try { return All(handle, key, ref left, 0); }
            finally { RegCloseKey(handle); }
        }

        static Content All(IntPtr handle, string key, ref int left, int depth)
        {
            if (depth > 200) return null;
            var content = new Content { Key = key };
            var name = new StringBuilder(16400);
            for (int i = 0; ; i++)
            {
                if (--left < 0) return null;
                int chars = name.Capacity, bytes = 0;
                int error = RegEnumValueW(handle, i, name, ref chars, IntPtr.Zero, out int kind, null, ref bytes);
                if (error == NoMoreItems) break;
                if (error != 0 && error != MoreData) return null;
                byte[] data = new byte[bytes];
                chars = name.Capacity;
                error = RegEnumValueW(handle, i, name, ref chars, IntPtr.Zero, out kind, data, ref bytes);
                if (error != 0) return null;     // (it changed as it was read: another time)
                if (bytes < data.Length) Array.Resize(ref data, bytes);
                if (!(Named(name, chars) is string value)) return null;
                content.Values.Add((value, kind, data));
            }
            for (int i = 0; ; i++)
            {
                if (--left < 0) return null;
                int chars = name.Capacity;
                int error = RegEnumKeyExW(handle, i, name, ref chars, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (error == NoMoreItems) break;
                if (error != 0) return null;
                // opened as the link that it may be: what a link leads to belongs to something else
                if (!(Named(name, chars) is string inside) || RegOpenKeyExW(handle, inside, OpenLink, Read | View64, out IntPtr below) != 0) return null;
                try
                {
                    if (IsLink(below)) return null;
                    var one = All(below, key + "\\" + inside, ref left, depth + 1);
                    if (one == null) return null;
                    content.Inside.Add(one);
                }
                finally { RegCloseKey(below); }
            }
            return content;
        }

        static bool IsLink(IntPtr handle)
        {
            int bytes = 0;
            return RegQueryValueExW(handle, "SymbolicLinkValue", IntPtr.Zero, out int kind, null, ref bytes) == 0 && kind == 6;
        }

        static (int Kind, byte[] Data)? ValueOf(string key, string value)
        {
            if (!Open(key, Read, View64, out IntPtr handle)) return null;
            try
            {
                int bytes = 0;
                if (RegQueryValueExW(handle, value, IntPtr.Zero, out int kind, null, ref bytes) != 0) return null;
                var data = new byte[bytes];
                if (RegQueryValueExW(handle, value, IntPtr.Zero, out kind, data, ref bytes) != 0) return null;
                if (bytes < data.Length) Array.Resize(ref data, bytes);
                return (kind, data);
            }
            finally { RegCloseKey(handle); }
        }

        internal static int CountOf(Entry entry)
        {
            if (entry.Value != null) return ValueOf(entry.Key, entry.Value) == null ? 0 : 1;
            int left = Most;
            if (!Open(entry.Key, Read, View64, out IntPtr handle)) return 0;
            try { return Math.Max(0, CountIn(handle, new StringBuilder(260), ref left, 0)); }
            finally { RegCloseKey(handle); }
        }

        /// <summary>As many keys and values as <see cref="All(string)"/> would find, without reading them; below zero where that finds none.</summary>
        static int CountIn(IntPtr handle, StringBuilder name, ref int left, int depth)
        {
            if (depth > 200 || RegQueryInfoKeyW(handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out int keys, IntPtr.Zero, IntPtr.Zero, out int values, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != 0) return -1;
            left -= values + 1;
            int count = 1 + values;
            for (int i = 0; ; i++)
            {
                if (--left < 0) return -1;
                if (keys == 0) return count;
                int chars = name.Capacity;
                int error = RegEnumKeyExW(handle, i, name, ref chars, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (error == NoMoreItems) return count;
                if (error != 0 || !(Named(name, chars) is string one) || RegOpenKeyExW(handle, one, OpenLink, Read | View64, out IntPtr below) != 0) return -1;
                try
                {
                    int inside = IsLink(below) ? -1 : CountIn(below, name, ref left, depth + 1);
                    if (inside < 0) return -1;
                    count += inside;
                }
                finally { RegCloseKey(below); }
            }
        }

        // ---- the backup, as regedit writes and reads it

        /// <summary>Writes what is to go to a .reg file and reads it back.  False: not all of it is safe there, so nothing may be removed.</summary>
        /// <param name="gone">Those that are no longer there: nothing is left to do for them.</param>
        internal static bool Backup(IReadOnlyList<Entry> entries, string file, HashSet<Entry> gone)
        {
            var text = new StringBuilder("Windows Registry Editor Version 5.00\r\n");
            foreach (var entry in entries)
            {
                if (CountOf(entry) == 0 && !There(entry)) { gone.Add(entry); continue; }
                if (entry.Value != null)
                {
                    var value = ValueOf(entry.Key, entry.Value);
                    if (value == null) return false;
                    text.Append("\r\n[").Append(entry.Key).Append("]\r\n");
                    Write(text, entry.Value, value.Value.Kind, value.Value.Data);
                    continue;
                }
                var content = All(entry.Key);
                if (content == null) return false;
                Write(text, content);
            }
            if (gone.Count == entries.Count) return true;
            text.Append("\r\n");
            if (AppData.WritesHeld) return false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                byte[] bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(text.ToString())).ToArray();
                using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                return File.ReadAllBytes(file).SequenceEqual(bytes);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }

        /// <summary>It is there now, whether or not it can be read as a whole.</summary>
        internal static bool There(Entry entry)
        {
            if (!Open(entry.Key, Read, View64, out IntPtr handle)) return false;
            int bytes = 0;
            bool there = entry.Value == null || RegQueryValueExW(handle, entry.Value, IntPtr.Zero, out _, null, ref bytes) == 0;
            RegCloseKey(handle);
            return there;
        }

        static void Write(StringBuilder text, Content content)
        {
            text.Append("\r\n[").Append(content.Key).Append("]\r\n");
            foreach (var (name, kind, data) in content.Values) Write(text, name, kind, data);
            foreach (var one in content.Inside) Write(text, one);
        }

        static void Write(StringBuilder text, string name, int kind, byte[] data)
        {
            if (name.Length == 0) text.Append('@');
            else text.Append('"').Append(Escaped(name)).Append('"');
            text.Append('=');
            if (kind == 4 && data.Length == 4) text.Append("dword:").Append(BitConverter.ToUInt32(data, 0).ToString("x8", CultureInfo.InvariantCulture)).Append("\r\n");
            else if (kind == 1 && Text(data) is string plain) text.Append('"').Append(Escaped(plain)).Append("\"\r\n");
            else
            {
                text.Append(kind == 3 ? "hex:" : "hex(" + kind.ToString("x", CultureInfo.InvariantCulture) + "):");
                for (int i = 0; i < data.Length; i++)
                {
                    if (i > 0) text.Append(',');
                    if (i > 0 && i % 25 == 0) text.Append("\\\r\n  ");
                    text.Append(data[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                text.Append("\r\n");
            }
        }

        static string Escaped(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");

        // A text that regedit gives back byte for byte; one with a line in it, or an odd end, is written as its bytes.
        static string Text(byte[] data)
        {
            if (data.Length < 2 || data.Length % 2 != 0) return null;
            string text = Encoding.Unicode.GetString(data);
            if (text[text.Length - 1] != '\0') return null;
            text = text.Substring(0, text.Length - 1);
            foreach (char c in text) if (c < ' ' || char.IsSurrogate(c) || c == '\uFFFD') return null;
            return text;
        }

        // ---- removing

        /// <summary>Removes an entry that is in a backup.  How many of its keys and values went; <paramref name="failed"/> when something of it is still there.</summary>
        internal static int Remove(Entry entry, out bool failed)
        {
            failed = false;
            if (Keeps(entry.Key, entry.Value == null)) { failed = true; return 0; }
            if (entry.Value != null)
            {
                if (!Open(entry.Key, SetValue | Read, View64, out IntPtr handle)) { failed = true; return 0; }
                failed = RegDeleteValueW(handle, entry.Value) != 0;
                RegCloseKey(handle);
                return failed ? 0 : 1;
            }
            int slash = entry.Key.LastIndexOf('\\'), count = CountOf(entry);
            if (!Open(entry.Key.Substring(0, slash), Read, View64, out IntPtr parent)) { failed = true; return 0; }
            try { failed = !RemoveTree(parent, entry.Key.Substring(slash + 1), 0); }
            finally { RegCloseKey(parent); }
            return failed ? Math.Max(0, count - CountOf(entry)) : count;
        }

        // Key by key: Windows' own function for a whole tree goes through links.
        static bool RemoveTree(IntPtr parent, string name, int depth)
        {
            if (depth > 200 || RegOpenKeyExW(parent, name, OpenLink, Read | Delete | View64, out IntPtr handle) != 0) return false;
            try
            {
                if (IsLink(handle)) return false;
                var buffer = new StringBuilder(300);
                var inside = new List<string>();
                for (int i = 0; ; i++)
                {
                    int chars = buffer.Capacity, error = RegEnumKeyExW(handle, i, buffer, ref chars, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                    if (error == NoMoreItems) break;
                    if (error != 0 || !(Named(buffer, chars) is string one)) return false;
                    inside.Add(one);
                }
                foreach (string key in inside) if (!RemoveTree(handle, key, depth + 1)) return false;
            }
            finally { RegCloseKey(handle); }
            return RegDeleteKeyExW(parent, name, View64, 0) == 0;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegOpenKeyExW(IntPtr key, string path, int options, int access, out IntPtr handle);
        [DllImport("advapi32.dll", ExactSpelling = true)]
        static extern int RegCloseKey(IntPtr key);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegQueryInfoKeyW(IntPtr key, IntPtr kind, IntPtr kindChars, IntPtr reserved, out int keys, IntPtr longestKey, IntPtr longestKind, out int values, IntPtr longestName, IntPtr longestData, IntPtr security, IntPtr written);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegEnumKeyExW(IntPtr key, int index, StringBuilder name, ref int chars, IntPtr reserved, IntPtr type, IntPtr typeChars, IntPtr written);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegEnumValueW(IntPtr key, int index, StringBuilder name, ref int chars, IntPtr reserved, out int kind, [Out] byte[] data, ref int bytes);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegQueryValueExW(IntPtr key, string name, IntPtr reserved, out int kind, [Out] byte[] data, ref int bytes);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegDeleteKeyExW(IntPtr key, string name, int view, int reserved);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegDeleteValueW(IntPtr key, string name);
    }
}
