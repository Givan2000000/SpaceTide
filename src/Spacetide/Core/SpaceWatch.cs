using System;
using System.Collections.Generic;
using Spacetide.Core.Drives;

namespace Spacetide.Core
{
    /// <summary>
    /// The free space of the drives while SpaceTide runs: when a drive is worth a word because of it, and the look at all of them.
    /// Kept apart from the window so that the tests can check it.
    /// </summary>
    internal static class SpaceWatch
    {
        internal sealed class Drive
        {
            internal char Letter;
            /// <summary>Its volume: another disk that is given the letter is another drive.</summary>
            internal string Id;
            internal bool Disk;
            /// <summary>As of now; no total where it was not asked or did not answer in time.</summary>
            internal long Free, Total;
            internal string Root => Letter + @":\";
        }

        /// <summary>The free space below which a drive is almost full: a share of it, or a size.  A size never counts for more than a
        /// fifth of a drive: a small one would always be almost full.</summary>
        internal static long Limit(long total, int percent, int gigabytes) =>
            gigabytes > 0 ? Math.Min((long)gigabytes << 30, total / 5) : total / 100 * percent + total % 100 * percent / 100;

        /// <summary>0: there is room.  1: almost full.  2: less than a quarter of the limit is left.</summary>
        static int Level(long free, long limit) => free >= limit ? 0 : free >= limit / 4 ? 1 : 2;

        /// <summary>
        /// Whether a drive is to be told of now: once when it gets almost full, and once more when nearly nothing is left.  It counts as
        /// having room again only from a fifth above the limit: one right at it would be told of again and again.
        /// </summary>
        /// <param name="told">what was last said of it, 0 for nothing; brought up to date</param>
        internal static bool Tells(long free, long limit, ref int told)
        {
            int level = Level(free, limit);
            bool tells = level > told;
            told = tells ? level : Math.Min(told, Level(free - free / 6, limit));
            return tells;
        }

        /// <summary>A disk in or at this PC: not a stick, a card or what a program shows as a drive.</summary>
        internal static bool IsDisk(char letter) => Native.GetDriveTypeW(letter + @":\") == 3 && !VolumeInfo.OfProgram(letter);

        /// <summary>The drives of this PC, those that are watched with their free space.  Windows has it in memory: nothing is read from a
        /// disk for it, and one that sleeps goes on sleeping.</summary>
        /// <param name="watched">by its volume and whether it is a disk</param>
        internal static List<Drive> Look(Func<string, bool, bool> watched)
        {
            var asked = new List<(Drive Drive, DriveQuestion<Drive> Question)>();
            foreach (char letter in VolumeInfo.LocalLetters())
            {
                // (a folder that was given a letter has no volume of its own: the drive it is on is watched itself)
                if (!(VolumeInfo.VolumeName(letter) is { Length: > 0 } id)) continue;
                var drive = new Drive { Letter = letter, Id = id, Disk = IsDisk(letter) };
                asked.Add((drive, watched(id, drive.Disk) ? DriveQuestion<Drive>.Ask(id, _ => Ask(drive)) : null));
            }
            return asked.ConvertAll(one => one.Question?.InTime() ?? one.Drive);
        }

        static Drive Ask(Drive drive) => Native.GetDiskFreeSpaceExW(drive.Root, out _, out ulong total, out ulong free)
            ? new Drive { Letter = drive.Letter, Id = drive.Id, Disk = drive.Disk, Free = (long)free, Total = (long)total } : null;
    }
}
