using System.Collections.Generic;
using System.Linq;

namespace Spacetide.Core.Drives
{
    /// <summary>
    /// What drives of a kind usually reach in the six steps of the speed test, in MB/s, and how long the scale of each pair is that
    /// shows it.  Taken from published results of the well-known disk speed test, which times the same six.
    /// </summary>
    internal sealed class UsualSpeed
    {
        /// <summary>One pair of steps: the scale's end, and from where to where reading and writing usually are.</summary>
        internal readonly struct Pair
        {
            internal readonly double Full, ReadFrom, ReadTo, WriteFrom, WriteTo;
            internal Pair(double full, double readFrom, double readTo, double writeFrom, double writeTo) =>
                (Full, ReadFrom, ReadTo, WriteFrom, WriteTo) = (full, readFrom, readTo, writeFrom, writeTo);
        }

        internal readonly Pair Large, Small32, Small1;
        double _fastest;    // what the connection carries, for the line with many threads

        /// <summary>The usual speed of a line of the test; null where there is none to tell.  (A hard disk reads large blocks one at a
        /// time as fast as eight.)</summary>
        internal Pair? For(int row) => row == SpeedRow.Large8 || row == SpeedRow.Large1 && this == HardDisk ? Large : row == SpeedRow.Small32 ? Small32 : row == SpeedRow.Small1 ? Small1 : (Pair?)null;

        /// <summary>From where to where drives of this kind usually are; nothing where that cannot be told.</summary>
        internal static (double From, double To) Range(UsualSpeed usual, int row, bool writes) =>
            usual?.For(row) is not Pair pair ? default : writes ? (pair.WriteFrom, pair.WriteTo) : (pair.ReadFrom, pair.ReadTo);

        internal static bool Slower(UsualSpeed usual, int row, bool writes, SpeedPoint point) => point.Mbps > 0 && point.Mbps < Range(usual, row, writes).From;
        internal static bool AnySlower(UsualSpeed usual, IEnumerable<int> rows, SpeedResult r) => rows.Any(row => Slower(usual, row, false, r.Read[row]) || Slower(usual, row, true, r.Write[row]));

        /// <summary>The end of a line's scale.</summary>
        internal double Full(int row) => Kind(row) switch { 0 => Large.Full, 1 => Small32.Full, 2 => Small1.Full, _ => _fastest };

        /// <summary>Lines of one kind have the same scale.</summary>
        internal static int Kind(int row) => row <= SpeedRow.Large1 ? 0 : row is SpeedRow.Small32 or SpeedRow.SmallMixed ? 1 : row == SpeedRow.Small1 ? 2 : 3;

        /// <summary>"usual for a hard disk", in English.</summary>
        internal readonly string Words;

        UsualSpeed(string words, Pair large, Pair small32, Pair small1) => (Words, Large, Small32, Small1) = (words, large, small32, small1);

        static readonly UsualSpeed HardDisk = new UsualSpeed("usual for a hard disk", new Pair(300, 100, 280, 100, 280), new Pair(6, 1, 3, 1, 5), new Pair(3, 0.4, 1.2, 0.5, 2.5));
        static readonly UsualSpeed SataSsd = new UsualSpeed("usual for a SATA SSD", new Pair(600, 500, 560, 300, 530), new Pair(450, 200, 410, 150, 360), new Pair(180, 20, 45, 70, 160));

        /// <summary>null where there is no usual speed to tell: a USB stick or a memory card can be anything.</summary>
        internal static UsualSpeed Of(DriveHealth d)
        {
            if (d.Ssd == false) return HardDisk;
            if (d.IsSata && d.Ssd == true) return SataSsd;
            if (!d.IsNvme) return null;
            // (large blocks go by the connection; small ones hardly do)
            double link = d.LinkMBps > 0 ? d.LinkMBps : 0;
            var large = link > 0 ? new Pair(link, 0.4 * link, 0.95 * link, 0.25 * link, 0.9 * link) : new Pair(8000, 1500, 7500, 1000, 7000);
            return new UsualSpeed("usual for an NVMe SSD", large, new Pair(1400, 350, 1200, 300, 1050), new Pair(400, 40, 105, 100, 350)) { _fastest = link > 0 ? link : 8000 };
        }
    }
}
