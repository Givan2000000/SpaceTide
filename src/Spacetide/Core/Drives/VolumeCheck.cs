using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Spacetide.Core.Drives
{
    /// <summary>How Windows' check of a volume (chkdsk) ended.</summary>
    internal enum CheckResult { Unknown, Fine, Repaired, Problems, NotRepaired }

    /// <summary>
    /// A check of a volume, as Windows keeps its reports on the volume itself (System Volume Information\Chkdsk): some small
    /// files, which only an administrator can read.  Their sentences are in the language Windows has, so the ones that tell
    /// how a check ended are asked of Windows by their numbers, not searched for in English.
    /// </summary>
    internal sealed class VolumeCheck
    {
        internal DateTime When;
        internal CheckResult Result;
        /// <summary>The report as Windows wrote it, without its empty ends of lines.</summary>
        internal string Text;

        const int Longest = 1 << 20;

        /// <summary>The latest checks, the newest first; none where Windows keeps no reports or does not let them be read.</summary>
        internal static List<VolumeCheck> Read(string root, int most = 8)
        {
            var checks = new List<VolumeCheck>();
            if (!Elevation.IsAdministrator) return checks;
            Elevation.TryEnablePrivilege("SeBackupPrivilege");
            try
            {
                foreach (var file in new DirectoryInfo(Path.Combine(root, @"System Volume Information\Chkdsk")).EnumerateFiles("*.log").OrderByDescending(file => file.LastWriteTimeUtc).Take(most))
                {
                    using var h = Native.CreateFileW(file.FullName, Native.GENERIC_READ, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                    if (h.IsInvalid) continue;
                    using var stream = new FileStream(h, FileAccess.Read);
                    var bytes = new byte[Math.Min(Longest, stream.Length)];
                    int got = 0;
                    for (int n; got < bytes.Length && (n = stream.Read(bytes, got, bytes.Length - got)) > 0;) got += n;
                    string text = Decode(bytes, got);
                    checks.Add(new VolumeCheck { When = file.LastWriteTime, Text = Tidy(text), Result = ResultOf(text, Endings.Value) });
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { }
            return checks;
        }

        internal static string Decode(byte[] bytes, int count)
        {
            if (count >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, count - 2);
            int empty = 0;
            for (int i = 1; i < Math.Min(count, 400); i += 2) if (bytes[i] == 0) empty++;
            return empty > Math.Min(count, 400) / 8 ? Encoding.Unicode.GetString(bytes, 0, count) : Encoding.Default.GetString(bytes, 0, count);
        }

        /// <summary>Lines without the spaces that once wiped out a count, and never two empty ones after each other.</summary>
        internal static string Tidy(string text) => Regex.Replace(string.Join("\n", text.Split('\n').Select(line => line.TrimEnd())), "\n{3,}", "\n\n").Trim('\n');

        /// <summary>The last of these sentences in the report says how it ended.</summary>
        internal static CheckResult ResultOf(string text, IEnumerable<(CheckResult Result, string Said)> endings)
        {
            string plain = Plain(text);
            int last = -1;
            var result = CheckResult.Unknown;
            foreach (var (ending, said) in endings)
                if (plain.LastIndexOf(said, StringComparison.Ordinal) is int at && at > last) (last, result) = (at, ending);
            return result;
        }

        internal static string Plain(string text) => Regex.Replace(text, @"\s+", " ").Trim();

        // ulib.dll: "Windows has scanned the file system and found no problems." and so on
        static readonly (CheckResult Result, int[] Numbers)[] Ends =
        {
            (CheckResult.Fine, new[] { 1125, 31801, 31802, 31803, 31804 }),
            (CheckResult.Repaired, new[] { 1126, 1139, 31600 }),
            (CheckResult.Problems, new[] { 1127, 1141, 31601, 31602, 31603, 31805 }),
            (CheckResult.NotRepaired, new[] { 1128 }),
        };

        internal static readonly Lazy<List<(CheckResult Result, string Said)>> Endings = new Lazy<List<(CheckResult, string)>>(() =>
        {
            var all = new List<(CheckResult, string)>();
            IntPtr library = LoadLibraryExW(Path.Combine(Environment.SystemDirectory, "ulib.dll"), IntPtr.Zero, 0x22);     // (as data only)
            if (library == IntPtr.Zero) return all;
            try
            {
                var said = new StringBuilder(4096);
                foreach (var (result, numbers) in Ends)
                    foreach (int number in numbers)
                    {
                        if (FormatMessageW(0x0A00, library, (uint)number, 0, said, (uint)said.Capacity, IntPtr.Zero) == 0) continue;
                        // (the longest part between what is filled in)
                        string part = Regex.Split(said.ToString(), @"%\d+(?:![^!]*!)?").Select(Plain).OrderByDescending(one => one.Length).First();
                        if (part.Length >= 12) all.Add((result, part));
                    }
            }
            finally { FreeLibrary(library); }
            return all;
        });

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryExW(string file, IntPtr none, uint flags);

        [DllImport("kernel32.dll")]
        static extern bool FreeLibrary(IntPtr library);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint FormatMessageW(uint flags, IntPtr source, uint number, uint language, StringBuilder text, uint size, IntPtr values);
    }
}
