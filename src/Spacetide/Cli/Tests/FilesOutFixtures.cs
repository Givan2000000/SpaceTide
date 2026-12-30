using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Copy;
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

            string left;
            using (var files = new HandedFiles(paths))
            {
                var bytes = File.ReadAllBytes(left = files.List);   // (as the program that pastes reads it, while it is held)
                check(bytes[0] == 0xFF && bytes[1] == 0xFE && Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2) == string.Concat(paths.Select(path => "\"" + path + "\"\r\n")),
                    "files handed to the program that pastes: a list of their paths, each in quotes");
                bool held;
                try { File.WriteAllText(left, ""); held = false; }
                catch (IOException) { held = true; }
                check(held, "files handed over: nothing changes the list while it is used");
                string drive = files.Order(@"D:\", true);
                check(drive == "move *" + left + @" D:\" || drive == "move \"*" + left + "\" D:\\" || drive == "move \"*" + left + "\" \"D:\\\\\"",
                    "files handed over: a drive's last slash does not swallow the quote (" + drive.Replace(left, "…") + ")");
            }
            check(!File.Exists(left), "files handed over: the list goes once it was used");

            Directory.CreateDirectory(root);
            Attachments(Path.Combine(root, "attachments"), check);
            string there = Path.Combine(root, "there.txt"), gone = Path.Combine(root, "gone.txt"), away = @"\\?\Volume{00000000-0000-0000-0000-000000000000}\x.txt";
            File.WriteAllText(there, "");
            check(MovedAway.Gone(new[] { there, gone, away }.ToList()).SequenceEqual(new[] { gone }), "moved away: only what is gone from a drive that is there");
            string longPath = @"Q:\" + string.Join("\\", Enumerable.Repeat(new string('d', 60), 6));
            check(ShellOps.NearestShown(longPath) is string near && near.Length <= ShellOps.LongestShown && longPath.StartsWith(near + "\\") && ShellOps.NearestShown(there) == there,
                "shown in File Explorer: a path it cannot take, by the nearest folder above");
        }

        static void Attachments(string folder, Action<bool, string> check)
        {
            Directory.CreateDirectory(folder);
            var made = new List<string>();
            string Drop(int count, bool directory, string into = null, string room = null)
            {
                var entry = new byte[4 + 592];
                BitConverter.GetBytes(count).CopyTo(entry, 0);
                entry[4] = (byte)(directory ? 4 : 0x20 | 0x40);
                entry[40] = (byte)(directory ? 16 : 0);
                BitConverter.GetBytes(long.MaxValue).CopyTo(entry, 60);
                entry[72] = 4;
                Encoding.Unicode.GetBytes(directory ? "empty" : "mail.txt").CopyTo(entry, 76);
                check(GivenFiles.FoldersOnly(entry) == (count == 1 && directory),
                    "an attachment needs file rights unless its list is complete and only folders arrive at the top");
                var data = new DataObject();
                data.SetData("FileGroupDescriptorW", new MemoryStream(entry), false);
                data.SetData("FileContents", new MemoryStream(Encoding.ASCII.GetBytes("four")), false);
                made.Clear();
                return GivenFiles.Receive(data, into ?? folder, made, room);
            }
            check(Drop(2, false) != null && made.Count == 0 && !Directory.EnumerateFileSystemEntries(folder).Any(),
                "an incomplete list of attachments is reported before any file is made");
            string kept = Path.Combine(folder, "mail.txt");
            File.WriteAllText(kept, "original");
            check(Drop(1, false) == null && made.Count == 1 && File.ReadAllText(made[0]) == "four" && File.ReadAllText(kept) == "original",
                "an attachment with an invalid time keeps its own bytes and leaves the original file alone");
            var ignored = IgnoredPaths.Current;
            try
            {
                IgnoredPaths.Current = new IgnoredPaths(new[] { folder });
                check(Drop(1, true) != null && made.Count == 0 && !Directory.Exists(Path.Combine(folder, "empty")) && Drop(1, false) != null && made.Count == 0,
                    "an empty folder offered by another program respects the same destination checks as a file");
            }
            finally { IgnoredPaths.Current = ignored; }
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            check(NewFolderDialog.Cannot(Path.Combine(programs, "picture.png")) == null && NewFolderDialog.Cannot(Path.Combine(programs, "App", "picture.png")) == null &&
                NewFolderDialog.Cannot(Path.Combine(Safety.WindowsDir, "picture.png")) != null,
                "something new may come into Program Files, as a copied file may, and not into the Windows folder");
            string room = Path.Combine(folder, "for now"), place = Path.Combine(folder, "place");
            Directory.CreateDirectory(room);
            Directory.CreateDirectory(place);
            File.WriteAllText(Path.Combine(place, "mail.txt"), "original");
            check(Drop(1, false, place, room) == null && Drop(1, false, place, room) == null && Drop(1, true, place, room) == null &&
                new[] { "mail (2).txt", "mail (3).txt" }.All(name => File.ReadAllText(Path.Combine(room, name)) == "four") && Directory.Exists(Path.Combine(room, "empty")) &&
                Directory.GetFileSystemEntries(place).Length == 1 && Directory.GetFileSystemEntries(room).Length == 3,
                "attachments that are made in a temporary folder first get names that are free in both");
            check(Drop(1, true) == null && made.Count == 1 && Directory.Exists(made[0]),
                "an empty folder is reported as made, so the list can show it");
        }
    }
}
