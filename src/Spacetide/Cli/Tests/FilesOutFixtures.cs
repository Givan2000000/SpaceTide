using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Spacetide.Core;
using Spacetide.UI;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>Files given to other programs and put into folders: what is handed over, and where it goes.  Neither the clipboard nor another
    /// program has a part in it.</summary>
    static class FilesOutFixtures
    {
        internal static void Run(string root, Action<bool, string> check)
        {
            string[] paths = { @"C:\a & b, 50% 'c'\日本.txt", @"\\server\share\one.bin", @"C:\far\" + new string('x', 240) + "\\" + new string('y', 200) + ".bin" };
            foreach (bool cut in new[] { false, true })
            {
                var formats = FilesOut.Formats(paths, cut);
                try
                {
                    check(formats[0].Format == 15 && FileDrop.ReadHandle(formats[0].Memory).SequenceEqual(paths), "files given to File Explorer: every path comes back as it was, cut=" + cut);
                    check(formats.Count == (cut ? 2 : 3), "files given: their paths as text too, but not of what is cut, cut=" + cut);
                }
                finally { foreach (var (_, memory) in formats) FilesOut.GlobalFree(memory); }
            }

            const DragDropEffects both = DragDropEffects.Copy | DragDropEffects.Move;
            DragDropEffects Fate(string path, string folder, bool ctrl = false, bool shift = false, DragDropEffects allowed = both) =>
                ExploreView.Fate(new[] { path }, folder, allowed, ctrl, shift);
            check(Fate(@"C:\a\x.txt", @"C:\b") == DragDropEffects.Move && Fate(@"c:\a\x.txt", @"C:\") == DragDropEffects.Move, "dropped on the same drive: moved");
            check(Fate(@"C:\a\x.txt", @"D:\b") == DragDropEffects.Copy && Fate(@"\\server\one\x.txt", @"\\server\two") == DragDropEffects.Copy, "dropped on another drive or share: copied");
            check(Fate(@"C:\a\x.txt", @"C:\b", ctrl: true) == DragDropEffects.Copy && Fate(@"C:\a\x.txt", @"D:\b", shift: true) == DragDropEffects.Move, "dropped with Ctrl: copied, with Shift: moved");
            check(Fate(@"C:\a", @"C:\a\b") == DragDropEffects.None && Fate(@"C:\a", @"C:\a", ctrl: true) == DragDropEffects.None && Fate(@"C:\a", @"C:\ab") == DragDropEffects.Move,
                "dropped: a folder never into itself, but beside a name that begins like it");
            check(Fate(@"C:\a\x.txt", @"C:\a") == DragDropEffects.None && Fate(@"C:\a\x.txt", @"C:\a", ctrl: true) == DragDropEffects.Copy, "dropped where it is: not moved, but copied with Ctrl");
            check(Fate(@"C:\a\x.txt", @"C:\b", allowed: DragDropEffects.Copy) == DragDropEffects.Copy && Fate(@"C:\a\x.txt", @"C:\b", shift: true, allowed: DragDropEffects.Copy) == DragDropEffects.None,
                "dropped: what may only be copied is not moved");

            using (var list = PasteHere.Written(paths))
            {
                var bytes = File.ReadAllBytes(list.Name);   // (as the program that pastes reads it, while it is held)
                check(bytes[0] == 0xFF && bytes[1] == 0xFE && Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2) == string.Concat(paths.Select(path => "\"" + path + "\"\r\n")),
                    "files handed to the program that pastes: a list of their paths, each in quotes");
                bool held;
                try { File.WriteAllText(list.Name, ""); held = false; }
                catch (IOException) { held = true; }
                check(held, "files handed over: nothing changes the list while it is used");
                check(PasteHere.Order(@"C:\t p\list.txt", @"D:\", true) == @"move ""*C:\t p\list.txt"" D:\" || PasteHere.Order(@"C:\t p\list.txt", @"D:\", true) == @"move ""*C:\t p\list.txt"" ""D:\\""",
                    "files handed over: a drive's last slash does not swallow the quote");
                list.Dispose();
                File.Delete(list.Name);
            }

            Directory.CreateDirectory(root);
            string there = Path.Combine(root, "there.txt"), gone = Path.Combine(root, "gone.txt"), away = @"\\?\Volume{00000000-0000-0000-0000-000000000000}\x.txt";
            File.WriteAllText(there, "");
            check(MovedAway.Gone(new[] { there, gone, away }.ToList()).SequenceEqual(new[] { gone }), "moved away: only what is gone from a drive that is there");
            string longPath = @"Q:\" + string.Join("\\", Enumerable.Repeat(new string('d', 60), 6));
            check(ShellOps.NearestShown(longPath) is string near && near.Length <= ShellOps.LongestShown && longPath.StartsWith(near + "\\") && ShellOps.NearestShown(there) == there,
                "shown in File Explorer: a path it cannot take, by the nearest folder above");
        }
    }
}
