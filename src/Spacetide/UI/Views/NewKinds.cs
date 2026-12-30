using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Spacetide.UI.Views
{
    /// <summary>The kinds of files that File Explorer offers under New, as the programs on this PC registered them.</summary>
    internal static class NewKinds
    {
        // (more than an empty file, or none for a person: a shortcut asks where to, a library is a folder)
        static readonly string[] Others = { ".txt", ".lnk", ".library-ms", ".contact", ".reg", ".url" };

        /// <summary>What each is called, and what its name ends in, beside the text file that New file makes.</summary>
        internal static List<(string Name, string Ending)> All()
        {
            // (the list File Explorer keeps: looking for them itself takes it a while)
            using var kept = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Discardable\PostSetup\ShellNew");
            var endings = kept?.GetValue("Classes") as string[] ?? new[] { ".txt", ".rtf", ".docx", ".xlsx", ".pptx", ".bmp", ".zip" };
            var all = new List<(string Name, string Ending)>();
            foreach (string ending in endings.Where(one => one.Length > 1 && one[0] == '.' && !Others.Contains(one, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                using var made = Find(ending);
                if (made != null && TypeName(ending) is { Length: > 0 } name && name.IndexOf('.') < 0 && all.All(one => one.Name != name)) all.Add((name, ending));
            }
            all.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return all;
        }

        /// <summary>Makes a new file: an empty document of its kind where one is registered, else with nothing in it.</summary>
        internal static void Write(string path)
        {
            using var made = Path.GetExtension(path) is { Length: > 1 } ending ? Find(ending) : null;
            if (made?.GetValue("FileName") is string { Length: > 0 } named && Template(named) is { } template)
            {
                File.Copy(template, path, overwrite: false);
                File.SetAttributes(path, FileAttributes.Normal);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
                return;
            }
            using var file = new FileStream(path, FileMode.CreateNew);
            if (made?.GetValue("Data") is byte[] { Length: > 0 } data) file.Write(data, 0, data.Length);
        }

        // ".docx\ShellNew", or below the name of the program that has it: ".docx\Word.Document.12\ShellNew".  One that starts a program is left out.
        static RegistryKey Find(string ending)
        {
            using var kind = Registry.ClassesRoot.OpenSubKey(ending);
            if (kind == null) return null;
            foreach (string name in new[] { "ShellNew", kind.GetValue(null) as string + @"\ShellNew" }.Concat(kind.GetSubKeyNames().Select(one => one + @"\ShellNew")))
            {
                var found = kind.OpenSubKey(name);
                if (found != null && found.GetValueNames().Any(one => one.Equals("NullFile", StringComparison.OrdinalIgnoreCase) || one.Equals("Data", StringComparison.OrdinalIgnoreCase) || one.Equals("FileName", StringComparison.OrdinalIgnoreCase))) return found;
                found?.Dispose();
            }
            return null;
        }

        static string Template(string name) => new[] { "", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "ShellNew"), Environment.GetFolderPath(Environment.SpecialFolder.Templates),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonTemplates) }.Select(folder => Path.Combine(folder, Environment.ExpandEnvironmentVariables(name))).FirstOrDefault(path => Path.IsPathRooted(path) && File.Exists(path));

        // (as File Explorer calls it, in the language of Windows)
        static string TypeName(string ending) =>
            SHGetFileInfoW("a" + ending, 0x80 /* a file */, out var info, Marshal.SizeOf<Info>(), 0x400 | 0x10 /* its type, by the name alone */) == IntPtr.Zero ? null : info.Type;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Info
        {
            public IntPtr Icon;
            public int Index;
            public uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Type;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfoW(string path, uint attributes, out Info info, int size, uint flags);
    }
}
