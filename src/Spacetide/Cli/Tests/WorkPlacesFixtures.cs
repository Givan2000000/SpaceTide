using System;
using System.IO;
using System.Linq;
using Spacetide.Core;
using Spacetide.Core.Organize;

namespace Spacetide.Cli
{
    /// <summary>Which jobs that change files may work side by side.</summary>
    internal static class WorkPlacesFixtures
    {
        internal static void Run(string folder, Action<bool, string> check)
        {
            string a = Directory.CreateDirectory(Path.Combine(folder, "a")).FullName, b = Directory.CreateDirectory(Path.Combine(folder, "b")).FullName;
            string link = Path.Combine(folder, "link");
            Fixtures.Junction(link, a);
            WorkPlaces Writes(string path, bool through = false)
            {
                var places = new WorkPlaces();
                places.Writes(path, through);
                return places;
            }
            WorkPlaces Reads(string path)
            {
                var places = new WorkPlaces();
                places.Reads(path);
                return places;
            }
            // (on a hard disk two jobs still meet at the drive: only what is not that counts here)
            string At(WorkPlaces ahead, WorkPlaces next) => WorkPlaces.Meet(ahead, next) is WorkPlaces.Meeting { DriveOnly: false } meeting ? meeting.At ?? "?" : null;
            string one = Path.Combine(a, "one.txt"), two = Path.Combine(a, "two.txt");
            check(At(Writes(a), Writes(b)) == null && At(Writes(one), Writes(two)) == null && At(Reads(a), Reads(a)) == null && At(Writes(a), Writes(a + "2")) == null,
                "jobs in other folders, on other files of one folder, or that only read the same go side by side");
            check(At(Writes(a), Writes(one)) == one && At(Writes(one), Reads(a)) == one && At(Reads(one), Writes(a.ToUpperInvariant())) == one && At(Writes(Path.Combine(b, "new", "x.txt")), Writes(b)) != null,
                "a job inside a folder that another works on waits for it, whichever comes first");
            check(At(Writes(a), Writes(Path.Combine(link, "one.txt"))) == one && At(Reads(one), Writes(link, through: true)) != null && At(Writes(a), Writes(link)) == null,
                "a link to a folder is that folder for what goes through it, and only a link for what takes it away");
            check(At(null, Writes(a)) == "?" && At(Writes(a), null) == "?", "a job that does not say where it works waits, and is waited for");
            WorkPlaces freeing = new WorkPlaces(frees: true), filling = Writes(Path.Combine(b, "x.txt"));
            freeing.Writes(one);
            filling.Fills(b);
            check(WorkPlaces.Meet(freeing, filling) is WorkPlaces.Meeting { DriveOnly: true } drive && drive.At == Path.GetPathRoot(a) && drive.At.Length == 3,
                "what fills a drive lets a deletion there make room first");
            string journal = Path.Combine(folder, "run.log");
            File.WriteAllLines(journal, new[] { "# Moved 3 files", "folder\t" + b + "\t1\t2\t3", $"move\t{one}\t{Path.Combine(b, "one.txt")}\t1\t2\t3\t4", $"move\t{Path.Combine(folder, "c", "old")}\t{Path.Combine(folder, "c", "new")}\t1\t2\t3\t4" });
            var undo = OrganizeRun.Places(journal);
            check(At(undo, Reads(one)) != null && At(undo, Writes(Path.Combine(b, "one.txt"))) != null && At(undo, Writes(Path.Combine(folder, "c", "new", "in it"))) != null && At(undo, Writes(two)) == null,
                "taking a move back works at both ends of it, and in the folders whose items were renamed");
            string original = Path.Combine(folder, "empty"), moved = Path.Combine(b, "empty");
            string unusual = Path.Combine(a, "half\uD83D"), now = Path.Combine(b, "half\uDE03");
            File.WriteAllLines(journal, new[] { "# Moved folders", $"folder\t{moved}\t1\t2\t3\t{original}\t4\t5\t6",
                $"move\t{unusual}\t{now}\t0\t1\t2\t3\tdirectory" }, UndoLog.Utf8);
            undo = OrganizeRun.Places(journal);
            check(At(undo, Reads(original)) != null && At(undo, Reads(moved)) != null && At(undo, Writes(two)) == null,
                "undoing a move covers both the empty folder it removes and the folder it recreates");
            check(At(undo, Reads(unusual)) != null && At(undo, Reads(now)) != null && OrganizeRun.FoldersNow(journal).SequenceEqual(new[] { now }),
                "the folders reserved for Undo and released by the watcher keep unpaired characters in their names");
            Directory.Delete(link);
        }
    }
}
