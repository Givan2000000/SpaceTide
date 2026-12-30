using System;
using System.Collections.Generic;
using System.Linq;
using Spacetide.Core;
using Spacetide.Core.Duplicates;

namespace Spacetide.Cli
{
    static class CopyMarkFixtures
    {
        static DuplicateGroup Set(long size, params (string Path, long Modified)[] files)
        {
            var set = new DuplicateGroup { Size = size };
            foreach (var (path, modified) in files) set.Files.Add(new DupFile { Path = path, Size = size, Modified = modified, Node = -1 });
            return set;
        }

        static string Marked(DuplicateGroup set) => string.Concat(set.Files.Select(file => file.Selected ? 'x' : '-'));

        public static void Run(Action<bool, string> check)
        {
            var photo = Set(10, (@"C:\Pictures\a.jpg", 3), (@"D:\Backup\Pictures\a.jpg", 1), (@"D:\a.jpg", 2));
            var film = Set(100, (@"D:\film.mov", 5), (@"\\server\share\film.mov", 9));
            var marks = new CopyMarks(null, new List<DuplicateGroup> { photo, film });
            CopyMarks.Drive On(string path) => marks.DriveOf(path);
            (On(@"C:\").Rank, On(@"D:\").Rank, On(@"\\server\share\x").Rank) = (0, 2, 3);
            check(marks.Sets == 2 && marks.Files == 5 && marks.Copies == 3 && marks.Bytes == 120 && marks.Marked == 0, "a set counts all its copies but one");

            string Rule(KeepRule rule, string folder = null) { marks.Apply(photo, rule, folder); return Marked(photo); }
            check(Rule(KeepRule.Newest) == "-xx" && Rule(KeepRule.Oldest) == "x-x" && Rule(KeepRule.ShortestPath) == "xx-" && Rule(KeepRule.FastestDrive) == "-xx" && Rule(KeepRule.Folder, @"D:\Backup") == "x-x",
                "each rule keeps its copy of one set and marks the others");
            check(!marks.Apply(film, KeepRule.Folder, @"D:\Backup") && Marked(film) == "--" && marks.MarkedSets == 1, "a set without a copy in the chosen folder stays as it is, and other sets are not touched");
            check(marks.MarkedBytes == 20 && On(@"C:\").MarkedBytes == 10 && On(@"D:\").MarkedBytes == 10, "each drive says what the marked copies on it give back");

            marks.KeepOnly(film, film.Files[1]);
            check(marks.MarkedBytes == 120 && On(@"D:\").MarkedBytes == 110 && On(@"\\server\share\").MarkedBytes == 0 && marks.MarkedSets == 2, "keeping one copy of a set marks its others");
            check(!marks.Mark(film, film.Files[1], true) && Marked(film) == "x-", "the last copy of a set cannot be marked");
            marks.Clear(photo);
            marks.Clear(film);
            check(marks.Marked == 0 && marks.MarkedBytes == 0 && marks.Bytes == 120 && marks.Drives.Sum(drive => drive.Bytes) == 120 && marks.Drives.All(drive => drive.Marked == 0),
                "clearing the marks brings every sum back");

            film.Files[0].Selected = film.Files[1].Selected = true;
            marks = new CopyMarks(null, new List<DuplicateGroup> { photo, film });
            marks.LeaveOne(film);
            marks.LeaveOne(photo);
            check(Marked(film) == "-x" && Marked(photo) == "---" && marks.Marked == 1 && marks.MarkedBytes == 100, "of a set that was marked as a part of a larger one, one copy stays");
            marks.Clear(film);
            film.Files[1].Selected = false;
            marks = new CopyMarks(null, new List<DuplicateGroup> { photo, film });

            film.Files[0].ProgramFile = true;
            marks.Apply(film, KeepRule.Newest);
            check(Marked(film) == "--" && film.Kept == KeepRule.None && marks.Marked == 0, "a rule never marks a program's own file");

            var song = Set(7, (@"D:\Backup\Music\song.mp3", 4), (@"D:\Music\song.mp3", 4), (@"C:\Users\Alex\Music\song.mp3", 4), (@"D:\Backup\Music\old.mp3", 1));
            marks = new CopyMarks(null, new List<DuplicateGroup> { song });
            foreach (string root in new[] { @"C:\", @"D:\" }) On(root).Rank = 2;
            marks.Apply(song, KeepRule.Newest);
            string newest = Marked(song);
            marks.Apply(song, KeepRule.FastestDrive);
            string fastest = Marked(song);
            marks.Apply(song, KeepRule.Folder, @"D:\Backup");
            string folder = Marked(song);
            song.Files.Reverse();
            foreach (var file in song.Files) file.Modified = 4;
            marks.Apply(song, KeepRule.Oldest);
            check(newest == "x-xx" && fastest == "x-xx" && folder == "-xxx" && Marked(song) == "xx-x", "of copies with the same date the one with the shortest path stays, in whatever order they were found");

            const long gigabyte = 1L << 30, megabyte = 1L << 20;
            var (free, after) = Format.Apart(838 * gigabyte, 838 * gigabyte + 57 * megabyte);
            check(free != after && Format.Apart(5, 5) == ("5 B", "5 B") && Format.Apart(100 * megabyte, 200 * megabyte) == (Format.Bytes(100 * megabyte), Format.Bytes(200 * megabyte)),
                "what a drive has before and after can be told apart (" + free + ", " + after + "), and is written as usual where it can anyway");

            var saved = (Format.DecimalUnits, Format.DisplayUnit, Format.DecimalPlaces);
            try
            {
                (Format.DecimalUnits, Format.DisplayUnit, Format.DecimalPlaces) = (false, 0, -1);
                check(Format.Bytes(1002L << 20) == 0.98.ToString("N2") + " GB" && Format.Bytes(999L << 20) == "999 MB" && Format.Bytes(1023L << 30) == 1.0.ToString("N2") + " TB",
                    "a size has at most three digits before the next unit, as in Windows: " + Format.Bytes(1002L << 20));
                Format.DisplayUnit = 6;
                Format.DecimalPlaces = 3;
                foreach (bool dec in new[] { false, true })
                {
                    Format.DecimalUnits = dec;
                    long pb = dec ? 1_000_000_000_000_000 : 1L << 50;
                    long near = pb + pb / 100000;
                    check(Format.Bytes(long.MaxValue) == (long.MaxValue / (double)pb).ToString("N3") + " PB" &&
                        Format.Apart(pb, near) == (1.0.ToString("N5") + " PB", (near / (double)pb).ToString("N5") + " PB"),
                        (dec ? "decimal" : "binary") + " PB keep grouping and the two extra places when sizes are close");
                }
            }
            finally { (Format.DecimalUnits, Format.DisplayUnit, Format.DecimalPlaces) = saved; }
        }
    }
}
