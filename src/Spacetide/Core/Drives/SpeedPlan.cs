using System;
using System.Collections.Generic;
using System.Linq;

namespace Spacetide.Core.Drives
{
    /// <summary>What a pass of the speed test measured.</summary>
    public struct SpeedPoint
    {
        /// <summary>MB/s (10^6 bytes, as drive makers and other speed tests count); 0: not measured.</summary>
        public double Mbps;
        /// <summary>Microseconds from a request to its answer: the average, and what 99 of 100 stay within; 0: not noted.</summary>
        public double Micros, Slowest;
    }

    /// <summary>One line of the speed test: how large the blocks are, how many wait at the drive at once, and where they lie.</summary>
    internal sealed class SpeedRow
    {
        /// <summary>What it is, what its two passes are called while they run, and what it is like, in English.</summary>
        internal readonly string Name, Reading, Writing, About;
        /// <summary>As the well-known disk speed tests write it.</summary>
        internal readonly string Code;
        internal readonly int Block, Depth, Threads;
        internal readonly bool Random;
        /// <summary>Reads and writes at the same time, in one pass: 70 of 100 requests read.</summary>
        internal readonly bool Mixed;

        SpeedRow(string name, string code, string reading, string writing, string about, int block, int depth, int threads = 1, bool random = false, bool mixed = false) =>
            (Name, Code, Reading, Writing, About, Block, Depth, Threads, Random, Mixed) = (name, code, reading, writing, about, block, depth, threads, random, mixed);

        const int Large = 1 << 20, Small = 4096;

        /// <summary>In the order they are shown and run.  A saved test names them by their place here: new ones go at the end.</summary>
        internal static readonly SpeedRow[] All =
        {
            new SpeedRow("Large blocks", "SEQ1M Q8T1", "Reading large blocks", "Writing large blocks",
                "1 MB at a time, 8 waiting, one after another: copying big files (SEQ1M Q8T1)", Large, 8),
            new SpeedRow("Large blocks, one at a time", "SEQ1M Q1T1", "Reading large blocks, one at a time", "Writing large blocks, one at a time",
                "1 MB at a time, each after the one before it: a program that reads or saves one big file (SEQ1M Q1T1)", Large, 1),
            new SpeedRow("Small blocks, 32 at a time", "RND4K Q32T1", "Reading small blocks, 32 at a time", "Writing small blocks, 32 at a time",
                "4 KB anywhere in the file, 32 waiting: many small files at once (RND4K Q32T1)", Small, 32, random: true),
            new SpeedRow("Small blocks, 16 threads", "RND4K Q32T16", "Reading small blocks, 16 threads", "Writing small blocks, 16 threads",
                "4 KB anywhere in the file, 32 waiting in each of 16 threads: the most a fast SSD can do (RND4K Q32T16)", Small, 32, threads: 16, random: true),
            new SpeedRow("Small blocks, one at a time", "RND4K Q1T1", "Reading small blocks, one at a time", "Writing small blocks, one at a time",
                "4 KB anywhere in the file, one after another: starting a program, opening small files (RND4K Q1T1)", Small, 1, random: true),
            new SpeedRow("Small blocks, mixed", "RND4K Q32T1", "Reading and writing small blocks at once", null,
                "4 KB anywhere in the file, 32 waiting, 70% of them read and 30% written at the same time: a busy PC (RND4K Q32T1)", Small, 32, random: true, mixed: true),
        };

        internal const int Large8 = 0, Large1 = 1, Small32 = 2, SmallThreads = 3, Small1 = 4, SmallMixed = 5;

        /// <summary>The time from a request to its answer that belongs to a speed: with so many always waiting, each one waits for all of them.</summary>
        internal double MicrosAt(double mbps) => mbps > 0 ? Depth * Threads * (double)Block / mbps : 0;

        internal double PerSecond(double mbps) => mbps * 1e6 / Block;
    }

    /// <summary>What a speed test is to do: how often, how large its file is, and which lines.</summary>
    internal sealed class SpeedPlan
    {
        internal const int MostRuns = 9;
        /// <summary>The sizes to choose from; each only where a tenth of the free space holds it (<see cref="SpeedTest.SizeFor"/>).</summary>
        internal static readonly long[] Sizes = { 64L << 20, 256L << 20, 1L << 30, 4L << 30, 16L << 30, 32L << 30 };
        internal static readonly int[] RunCounts = { 1, 3, 5, MostRuns };

        internal int Runs = 1;
        internal long Bytes = SpeedTest.DefaultBytes;
        /// <summary>How long each pass takes.</summary>
        internal double Seconds = 2;
        internal int[] Rows = Default;
        /// <summary>Also reads at places over the whole disk, from its start to its end: this many (0: not).</summary>
        internal int Places;
        /// <summary>The number of the disk those are read from.</summary>
        internal int Disk = -1;

        internal const int CurvePlaces = 100;

        /// <summary>The lines that tell something on any drive.</summary>
        static readonly int[] Default = { SpeedRow.Large8, SpeedRow.Large1, SpeedRow.Small32, SpeedRow.Small1, SpeedRow.SmallMixed };

        /// <summary>The lines for a drive: many threads only show more on an NVMe SSD, the others answer 32 requests at most.</summary>
        internal static int[] RowsFor(DriveHealth d) => d?.IsNvme == true ? Enumerable.Range(0, SpeedRow.All.Length).ToArray() : Default;

        /// <summary>Whether the speed over the whole disk can be read: it tells something on a hard disk, and Windows lets only an administrator.</summary>
        internal static bool CanCurve(DriveHealth d) => d != null && d.Ssd == false && d.Number >= 0 && d.Bytes > 16L << 30 && Elevation.IsAdministrator;

        internal static int Passes(int row) => SpeedRow.All[row].Mixed ? 1 : 2;

        /// <summary>The steps it is shown in: the file, each pass, and the whole disk.</summary>
        internal int Steps => (Rows.Length > 0 ? 1 : 0) + Rows.Sum(Passes) * Runs + (Places > 0 ? 1 : 0);

        /// <summary>What step <paramref name="step"/> is: a line of the test and whether it writes; -1: the file, -2: the whole disk.</summary>
        internal (int Row, bool Writes) At(int step)
        {
            if (step < 0 || Rows.Length > 0 && step-- == 0) return (-1, false);
            foreach (int row in Rows)
                for (int way = 0; way < Passes(row); way++, step -= Runs)
                    if (step < Runs) return (row, way == 1);
            return (-2, false);
        }

        /// <summary>About how many seconds it takes, and how much it writes: by an earlier test of the drive, else by its kind.</summary>
        internal (double Seconds, long Writes) Costs(DriveHealth d, SpeedResult known)
        {
            double Usually(int row) => row <= SpeedRow.Large1 ? d.Ssd == false ? 180 : d.IsNvme ? Math.Min(5000, d.LinkMBps > 0 ? d.LinkMBps * 0.8 : 5000) : d.IsSata ? 500 : 100
                : d.Ssd == false ? 2 : row == SpeedRow.SmallThreads ? 3000 : row == SpeedRow.Small1 ? 200 : d.IsNvme ? 600 : 250;
            double Speed(int row, bool write) => known == null ? Usually(row) : write
                ? known.Write[row].Mbps > 0 ? known.Write[row].Mbps : Usually(row) : known.Read[row].Mbps > 0 ? known.Read[row].Mbps : Usually(row);
            double seconds = Places * 0.05, written = 0;
            if (Rows.Length > 0) (seconds, written) = (seconds + Bytes / 1e6 / Speed(SpeedRow.Large8, true), Bytes / 1e6);
            foreach (int row in Rows)
                for (int way = 0; way < Passes(row); way++)
                {
                    bool write = way == 1 || SpeedRow.All[row].Mixed;
                    double most = SpeedRow.All[row].Random ? double.MaxValue : 4 * Bytes / 1e6, speed = Speed(row, write), took = Math.Min(Seconds, most / speed);
                    seconds += took * Runs;
                    if (write) written += took * speed * Runs;
                }
            return (seconds, (long)(written * 1e6));
        }
    }
}
