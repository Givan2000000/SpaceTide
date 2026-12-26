using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Spacetide.Core
{
    // File Explorer with several items picked: one window for each folder they are in.
    public static partial class ShellOps
    {
        /// <summary>From this many characters on, File Explorer does not find what a path names.</summary>
        internal const int LongestShown = 259;

        /// <summary>As many windows as one click opens.</summary>
        internal const int MostWindows = 15;

        const int MostPicked = 5000;   // (in one window: File Explorer goes through its whole list for each)

#if TESTS
        /// <summary>Set by a check: told what would be picked in one window, and no window opens.</summary>
        internal static Action<string[]> Picked;
#endif

        /// <summary>The path as File Explorer can be given it: a long one by its short names, where the drive keeps them.  Null where there is no
        /// such way.</summary>
        internal static string Reachable(string path)
        {
            if (path.Length <= LongestShown) return path;
            var name = new StringBuilder(LongestShown + 5);
            int length = GetShortPathName(path.StartsWith(@"\\") ? @"\\?\UNC" + path.Substring(1) : @"\\?\" + path, name, name.Capacity);
            if (length == 0 || length >= name.Capacity) return null;
            string found = name.ToString();
            return found.StartsWith(@"\\?\UNC\") ? @"\" + found.Substring(7) : found.Substring(4);
        }

        /// <summary>The folder closest above that File Explorer can show.</summary>
        internal static string NearestShown(string path)
        {
            while (path != null && Reachable(path) == null) path = FileTree.Above(path);
            return path;
        }

        /// <summary>Opens a window for each folder with its items picked in it, at most <see cref="MostWindows"/>.  What is gone is left out.</summary>
        /// <returns>How many folders were opened, of how many, and whether something in them has a path too long to be shown: the folder
        /// closest above it is picked instead.</returns>
        internal static (int Opened, int Of, bool Above) ShowInExplorer(IReadOnlyList<string> paths)
        {
            var shown = paths.Select(path => (Path: path, As: NearestShown(path))).Where(item => item.As != null).ToList();
            var folders = shown.GroupBy(item => FileTree.Above(item.As) ?? "", StringComparer.OrdinalIgnoreCase).ToList();
            int opened = 0;
            // (Windows' own calls for this want a thread of the old kind)
            var worker = new Thread(() =>
            {
                foreach (var folder in folders.Take(MostWindows))
                    if (Pick(folder.Take(MostPicked).Where(item => There(item.Path)).Select(item => Reachable(item.As)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray())) opened++;
            }) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            worker.Join();
            return (opened, folders.Count, shown.Any(item => item.As != item.Path));
        }

        static bool Pick(string[] paths)
        {
            if (paths.Length == 0) return false;
#if TESTS
            if (Picked != null) { Picked(paths); return true; }
#endif
            var items = Items(paths, out IntPtr parent);
            try { return items.Length > 0 && SHOpenFolderAndSelectItems(parent, items.Length, Array.ConvertAll(items, ILFindLastID), 0) >= 0; }
            finally
            {
                foreach (var item in items) Marshal.FreeCoTaskMem(item);
                Marshal.FreeCoTaskMem(parent);
            }
        }

        /// <summary>The items as Windows' shell names them, and the folder they are in.  To be freed.</summary>
        internal static IntPtr[] Items(string[] paths, out IntPtr parent)
        {
            var items = new List<IntPtr>(paths.Length);
            foreach (string path in paths)
                if (SHParseDisplayName(path, IntPtr.Zero, out var item, 0, out _) >= 0 && item != IntPtr.Zero) items.Add(item);
            parent = items.Count == 0 ? IntPtr.Zero : ILClone(items[0]);
            if (parent != IntPtr.Zero) ILRemoveLastID(parent);
            return items.ToArray();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetShortPathNameW")]
        static extern int GetShortPathName(string path, StringBuilder name, int length);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHParseDisplayName(string path, IntPtr context, out IntPtr item, int wanted, out int attributes);
        [DllImport("shell32.dll")]
        static extern int SHOpenFolderAndSelectItems(IntPtr folder, int count, IntPtr[] items, int flags);
        [DllImport("shell32.dll")] static extern IntPtr ILClone(IntPtr item);
        [DllImport("shell32.dll")] static extern IntPtr ILFindLastID(IntPtr item);
        [DllImport("shell32.dll")] static extern bool ILRemoveLastID(IntPtr item);
    }
}
