using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Spacetide.Core;
using Spacetide.Core.Copy;

namespace Spacetide;

// A file manager that lets its user pick the program that copies hands over what to copy and where to:
//
//     SpaceTideHelper.exe copy <item or *list>... <folder> [/OverwriteOlder]          (move likewise)
//
// the form other copy programs take, so one line serves in such a list:  copy *{list} {target}
// An item is the full path of a file or folder. A list is a text file with one full path on each line.
// It is a paste with the items and the folder given: the same copy, settings, window and report.
// /OverwriteOlder replaces files that are already there and older without asking, as PasteReplaceOlder does.
internal static unsafe partial class App
{
    internal static bool IsHanded(string[] args) => args.Length > 0 &&
        (args[0].Equals("copy", StringComparison.OrdinalIgnoreCase) || args[0].Equals("move", StringComparison.OrdinalIgnoreCase));

    // The destination precedes any trailing options. The early volume probe and the
    // request itself must agree on which argument it is.
    static int HandedTarget(string[] args)
    {
        int i = args.Length - 1;
        while (i >= 2 && args[i].StartsWith("/", StringComparison.Ordinal))
        {
            if (!args[i].Equals("/OverwriteOlder", StringComparison.OrdinalIgnoreCase) && !args[i].StartsWith(HandedFiles.RestOption, StringComparison.Ordinal) &&
                !args[i].StartsWith(HandedFiles.LeftOption, StringComparison.Ordinal)) return -1;
            i--;
        }
        return i >= 2 ? i : -1;
    }

    /// <summary>What another run did before this one, which takes the rest; null for a run of its own. (Only SpaceTide says so.)</summary>
    static CopyPlan.Earlier HandedRest(string[] args) =>
        Array.Find(args, arg => arg.StartsWith(HandedFiles.RestOption, StringComparison.Ordinal)) is string rest ? CopyPlan.Earlier.Load(rest.Substring(HandedFiles.RestOption.Length)) : null;

    // (open until this program ends: what is found later is told as well)
    static FileStream telling;

    /// <summary>Says what was done and what is left, where the SpaceTide that handed it over listens for that.</summary>
    static void TellLeft(string[] args, Func<CopyPlan.Report> report)
    {
        const uint write = 0x40000000, anonymous = 0x00100000;   // GENERIC_WRITE, SECURITY_SQOS_PRESENT | SECURITY_ANONYMOUS
        string pipe = Array.Find(args, arg => arg.StartsWith(HandedFiles.LeftOption + HandedFiles.Pipe, StringComparison.Ordinal))?.Substring(HandedFiles.LeftOption.Length);
        if (pipe == null || pipe.IndexOf('\\', HandedFiles.Pipe.Length) >= 0) return;
        try
        {
            telling ??= new FileStream(Native.CreateFileW(pipe, write, 0, IntPtr.Zero, Native.OPEN_EXISTING, anonymous, IntPtr.Zero), FileAccess.Write);
            telling.Write(report().Saved());
            telling.Flush();
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) { }   // (it is no longer there)
    }

    /// <summary>
    /// What was handed over, when all of it is understood: every item a full path, the folder a full path,
    /// and no option but the one that is known. A request with anything else in it copies nothing.
    /// An unreadable list is the caller's to tell (<see cref="IOException"/>).
    /// </summary>
    internal static bool Handed(string[] args, out bool cut, out string[] items, out string folder, out bool older)
    {
        cut = args[0].Equals("move", StringComparison.OrdinalIgnoreCase);
        items = null;
        folder = null;
        older = false;
        int target = HandedTarget(args);
        if (target < 0) return false;
        older = Array.Exists(args, arg => arg.Equals("/OverwriteOlder", StringComparison.OrdinalIgnoreCase));
        var found = new List<string>();
        for (int i = 1; i < target; i++)
        {
            string item = args[i];
            if (item.Length > 1 && item[0] == '*')
            {
                string list = ShellIntegration.TransferPath(Unquote(item.Substring(1)));
                if (list == null) return false;
                // Allow separators and whitespace around quoted paths. A bad item fails the whole request.
                using var lines = new StringReader(ListText(File.ReadAllBytes(list)));
                int before = found.Count;
                while (lines.ReadLine() is string line)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string path = Unquote(line.Trim());
                    if (ShellIntegration.TransferPath(path) == null) return false;
                    found.Add(CopyPlan.Full(path));   // (a name can end in a space or a dot)
                }
                if (found.Count == before) return false;
            }
            else if (ShellIntegration.TransferPath(item) == null) return false;
            else found.Add(CopyPlan.Full(item));
        }
        if (found.Count == 0 || (folder = ShellIntegration.TransferPath(args[target], destination: true)) == null) return false;
        items = found.ToArray();
        return true;
    }

    static string Unquote(string text) =>
        text.Length >= 2 && text[0] == '"' && text[text.Length - 1] == '"' ? text.Substring(1, text.Length - 2) : text;

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern int MultiByteToWideChar(uint page, uint flags, byte* bytes, int count, char* text, int capacity);

    /// <summary>
    /// A list's text, however the program that wrote it stores text: with a mark at its start, UTF-16 without
    /// one (a path's first letter then has a zero after it), UTF-8, or else this PC's own character set.
    /// </summary>
    internal static string ListText(byte[] bytes)
    {
        int n = bytes.Length;
        // A BOM specifies the encoding. Replacement characters could resolve to valid, unrelated names.
        // (this one is read as it is: a name can have half a character in it)
        if (n >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return n % 2 == 0 ? new string(MemoryMarshal.Cast<byte, char>(bytes.AsSpan(2))) : throw new IOException("The list could not be read.");
        if (n >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return new UnicodeEncoding(true, false, true).GetString(bytes, 2, n - 2);
        var utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
        if (n >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return utf8.GetString(bytes, 3, n - 3);
        if (n >= 2 && bytes[0] != 0 && bytes[1] == 0) return new UnicodeEncoding(false, false, true).GetString(bytes);
        try { return utf8.GetString(bytes); }
        catch (DecoderFallbackException) { }
        fixed (byte* b = bytes)
        {
            const uint RejectInvalid = 8; // MB_ERR_INVALID_CHARS
            int length = MultiByteToWideChar(0, RejectInvalid, b, n, null, 0);
            if (length <= 0) throw new IOException("The list could not be read.");
            var text = new string('\0', length);
            fixed (char* t = text)
                if (MultiByteToWideChar(0, RejectInvalid, b, n, t, length) != length) throw new InvalidDataException();
            return text;
        }
    }
}
