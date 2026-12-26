using System;
using System.Collections.Generic;
using Spacetide.Core;

namespace Spacetide.Cli
{
    /// <summary>What a drive can be called. No drive gets another name here: the call to Windows is answered by the test.</summary>
    static class DriveLabelFixtures
    {
        public static void Run(Action<bool, string> check)
        {
            check(DriveLabel.Most("NTFS") == 32 && DriveLabel.Most("ReFS") == 32 && DriveLabel.Most("FAT") == 11 && DriveLabel.Most("FAT32") == 11 && DriveLabel.Most("exFAT") == 11,
                "drive names: 32 characters on NTFS, 11 on FAT and exFAT");
            bool fat = true, others = true;
            foreach (char c in "*?.,;:/\\|+=<>[]\"")
            {
                fat &= DriveLabel.Unfit("A" + c + "B", "FAT32") == c && DriveLabel.Unfit("" + c, "FAT") == c;
                others &= DriveLabel.Unfit("A" + c + "B", "NTFS") == null && DriveLabel.Unfit("A" + c + "B", "exFAT") == null;
            }
            check(fat, "drive names: the characters FAT forbids are named");
            check(others, "drive names: NTFS and exFAT take them");
            check(DriveLabel.Unfit("My drive (2), Ünïcode", "NTFS") == null && DriveLabel.Unfit("My disk-1_a", "FAT32") == null && DriveLabel.Unfit("", "FAT32") == null,
                "drive names: ordinary names and no name at all are fine");
            check(DriveLabel.Unfit("a\tb", "NTFS") == '\t' && DriveLabel.Unfit("a\nb", "FAT32") == '\n', "drive names: a control character is never taken");
            var before = DriveLabel.InsteadForTest;
            var asked = new List<string>();
            try
            {
                DriveLabel.InsteadForTest = (root, label) => { asked.Add(root + label); return label == "no" ? DriveLabel.AccessDenied : 0; };
                check(DriveLabel.Set(@"Q:\", "Photos") == 0 && DriveLabel.Set(@"Q:\", "no") == DriveLabel.AccessDenied && asked.Count == 2 && asked[0] == @"Q:\Photos",
                    "drive names: the answer of Windows comes back as it is");
                check(DriveLabel.CanChange(@"Q:\") && !DriveLabel.CanChange(@"\\server\share\") && !DriveLabel.CanChange(@"Q:\Folder\"),
                    "drive names: only a drive with a letter has a name to change");
            }
            finally { DriveLabel.InsteadForTest = before; }
        }
    }
}
