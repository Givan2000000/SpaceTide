using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Drives
{
    /// <summary>
    /// A SATA drive in a USB case or a DAS, or on a SAS controller.  Windows does not pass its questions about health on to such a drive:
    /// they are sent through the chip in between, as the standard has it (SCSI/ATA Translation, "ATA PASS-THROUGH").  Only questions
    /// are sent, never one that changes something in the drive, and none a maker has made up for its own chips.
    /// </summary>
    internal static class AtaBridge
    {
        /// <summary>Sends a command, and fills in what came back: the data (512 bytes, or none) and the sense data.  False: it was refused.</summary>
        internal delegate bool Send(byte[] command, byte[] data, byte[] sense);

        internal const byte Identify = 0xEC;
        const byte PowerMode = 0xE5, Smart = 0xB0;
        const byte SmartData = 0xD0, SmartThresholds = 0xD1, SmartStatus = 0xDA;

        /// <summary>Reads what the drive says of itself.  Nothing is filled in where the chip does not pass questions on.</summary>
        /// <param name="wake">Whether a hard disk that rests may be spun up.</param>
        internal static void Read(DriveHealth d, Send send, bool wake)
        {
            // (most chips take the command of 16 bytes, some only that of 12)
            bool shorter = false;
            var id = Data(send, shorter, Identify);
            if (!IsIdentity(id)) id = Data(send, shorter = true, Identify);
            if (!IsIdentity(id)) return;
            DriveParse.AtaIdentify(id, d);
            if (d.IsUsb) d.LinkGen = d.LinkMaxGen = 0;      // (that is the way from the chip to the drive, not the one to the PC)

            // a drive that rests answers this without spinning up; it would for the next one
            if (!wake && Registers(send, shorter, PowerMode) is { } mode && mode.Count <= 1)
            {
                d.Asleep = true;
                return;
            }
            var values = Data(send, shorter, Smart, SmartData);
            if (!Whole(values)) return;
            var limits = Data(send, shorter, Smart, SmartThresholds);
            if (!Whole(limits)) limits = null;
            // its own verdict; where the chip does not hand that over, what it is made of: a value at or under its limit
            var status = Registers(send, shorter, Smart, SmartStatus);
            if (status?.Middle == 0xF4 && status?.High == 0x2C) d.FailurePredicted = true;
            else if (status?.Middle == 0x4F && status?.High == 0xC2) d.FailurePredicted = false;
            else if (limits != null) d.FailurePredicted = Failing(values, limits);
            DriveParse.AtaAttributes(values, d, SectorBytes(id));
            Limit(d, limits);
        }

        /// <summary>The limits of a SATA drive whose values Windows has read: it does not hand those over.</summary>
        internal static void ReadLimits(DriveHealth d, Send send)
        {
            var limits = Data(send, false, Smart, SmartThresholds);
            if (Whole(limits)) Limit(d, limits);
        }

        static void Limit(DriveHealth d, byte[] limits)
        {
            if (limits == null || d.Attributes == null) return;
            for (int i = 0; i < d.Attributes.Length; i++)
                for (int of = 2; of < 2 + 30 * 12; of += 12)
                    if (limits[of] == d.Attributes[i].Id && limits[of + 1] is > 0 and < 254) d.Attributes[i].Limit = limits[of + 1];
        }

        /// <summary>A command as the chip takes it: 512 bytes are read, or its registers are asked back.</summary>
        internal static byte[] Command(bool shorter, bool data, byte command, byte feature)
        {
            byte protocol = (byte)((data ? 4 : 3) << 1);        // PIO data-in, or no data
            byte flags = (byte)(data ? 0x0E : 0x2C);            // from the drive, in blocks, as many as the count says; or: the registers, please
            byte count = (byte)(data ? 1 : 0), low = (byte)(feature == SmartThresholds ? 1 : 0);
            byte middle = (byte)(command == Smart ? 0x4F : 0), high = (byte)(command == Smart ? 0xC2 : 0);      // (what makes it SMART)
            return shorter
                ? new byte[] { 0xA1, protocol, flags, feature, count, low, middle, high, 0, command, 0, 0 }
                : new byte[] { 0x85, protocol, flags, 0, feature, 0, count, 0, low, 0, middle, 0, high, 0, command, 0 };
        }

        static byte[] Data(Send send, bool shorter, byte command, byte feature = 0)
        {
            var data = new byte[512];
            return send(Command(shorter, true, command, feature), data, new byte[32]) ? data : null;
        }

        /// <summary>The drive's registers after a command without data; null where the chip does not give them.</summary>
        static (byte Count, byte Middle, byte High)? Registers(Send send, bool shorter, byte command, byte feature = 0)
        {
            var sense = new byte[32];
            if (!send(Command(shorter, false, command, feature), new byte[0], sense)) return null;
            int kind = sense[0] & 0x7F;
            (byte Count, byte Middle, byte High, byte Status) r;
            if (kind == 0x72 && sense[8] == 0x09 && sense[9] >= 12) r = (sense[13], sense[17], sense[19], sense[21]);
            else if (kind == 0x70 && sense[12] == 0 && sense[13] == 0x1D) r = (sense[6], sense[10], sense[11], sense[4]);
            else return null;
            // (ready, and no error: a chip that leaves them empty says nothing with that)
            return (r.Status & 0x41) == 0x40 ? (r.Count, r.Middle, r.High) : ((byte, byte, byte)?)null;
        }

        /// <summary>Whether this is a hard disk's or SSD's identity: with a model, and with the sum right where it has one.</summary>
        static bool IsIdentity(byte[] id)
        {
            if (id == null || (id[1] & 0x80) != 0) return false;
            bool named = false;
            for (int i = 54; i < 94; i++)
            {
                if (id[i] != 0 && (id[i] < 0x20 || id[i] > 0x7E)) return false;
                named |= id[i] > 0x20;
            }
            return named && (id[510] != 0xA5 || Whole(id));
        }

        /// <summary>The bytes of a whole answer add up to 0; one that is empty has not come from the drive.</summary>
        static bool Whole(byte[] data)
        {
            if (data == null) return false;
            byte sum = 0, any = 0;
            foreach (byte b in data) { sum += b; any |= b; }
            return any != 0 && sum == 0;
        }

        /// <summary>Whether a value that warns of failure is at or under the limit its maker gives it.</summary>
        static bool Failing(byte[] values, byte[] limits)
        {
            for (int at = 2; at < 2 + 30 * 12; at += 12)
            {
                if (values[at] == 0 || (values[at + 1] & 1) == 0) continue;
                for (int of = 2; of < 2 + 30 * 12; of += 12)
                    if (limits[of] == values[at] && limits[of + 1] is > 0 and < 254 && values[at + 3] <= limits[of + 1]) return true;
            }
            return false;
        }

        /// <summary>What the drive counts in (words 106 and 117).  The chip can show Windows larger sectors than that.</summary>
        static int SectorBytes(byte[] id)
        {
            uint words = BitConverter.ToUInt32(id, 117 * 2);
            return (id[213] & 0xD0) == 0x50 && words is >= 256 and <= 1 << 15 ? (int)words * 2 : 512;
        }
    }

    public static unsafe partial class DriveReader
    {
        static readonly HashSet<string> _lost = new HashSet<string>(StringComparer.OrdinalIgnoreCase);     // chips that did not answer such a question: not asked again

        /// <summary>Asks a drive behind another chip, which takes more rights than the rest: Windows lets only an administrator send commands.</summary>
        static void ThroughBridge(DriveHealth d, string path, bool wake)
        {
            lock (_lost) if (!wake && _lost.Contains(path)) return;
            using (var h = Native.CreateFileW(path, Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
            {
                if (h.IsInvalid)
                {
                    d.NeedsAdministrator = Marshal.GetLastWin32Error() == 5;
                    return;
                }
                bool lost = false;
                AtaBridge.Read(d, (command, data, sense) =>
                {
                    if (lost) return false;
                    var time = Stopwatch.StartNew();
                    // A command that runs out of time has Windows reset the case, so a disk that spins up gets all the time it needs.
                    // Who it is, a drive says at once: a chip that does not know the question at all is not waited for that long.
                    bool answered = Scsi(h, command, data, sense, command[command.Length == 16 ? 14 : 9] == AtaBridge.Identify ? 6 : 40);
                    lost = !answered && time.ElapsedMilliseconds > 5000;
                    return answered;
                }, wake);
                lock (_lost) if (lost) _lost.Add(path); else _lost.Remove(path);
            }
        }

        /// <summary>The limits of a SATA drive's values, one more question; without administrator rights they stay unknown.</summary>
        static void Limits(DriveHealth d, string path)
        {
            if (d.Attributes == null || d.Attributes.Length == 0 || !Elevation.IsAdministrator) return;
            using (var h = Native.CreateFileW(path, Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
                if (!h.IsInvalid) AtaBridge.ReadLimits(d, (command, data, sense) => Scsi(h, command, data, sense, 6));
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ScsiPassThrough
        {
            public ushort Length;
            public byte ScsiStatus, PathId, TargetId, Lun, CommandLength, SenseLength, DataIn;
            public uint DataLength, Seconds;
            public UIntPtr DataAt;
            public uint SenseAt;
            public fixed byte Command[16];
        }

        /// <summary>One command that reads (IOCTL_SCSI_PASS_THROUGH), or that has no data.</summary>
        static bool Scsi(SafeFileHandle h, byte[] command, byte[] data, byte[] sense, int seconds)
        {
            const uint Pass = 0x0004D004;
            int senseAt = sizeof(ScsiPassThrough), dataAt = (senseAt + sense.Length + 15) & ~15, size = dataAt + data.Length;
            var buffer = new byte[size];
            fixed (byte* io = buffer)
            {
                var p = (ScsiPassThrough*)io;
                p->Length = (ushort)sizeof(ScsiPassThrough);
                p->CommandLength = (byte)command.Length;
                p->SenseLength = (byte)sense.Length;
                p->DataIn = (byte)(data.Length > 0 ? 1 : 2);        // from the drive; or none
                p->DataLength = (uint)data.Length;
                p->Seconds = (uint)seconds;
                p->DataAt = (UIntPtr)(data.Length > 0 ? dataAt : 0);
                p->SenseAt = (uint)senseAt;
                for (int i = 0; i < command.Length; i++) p->Command[i] = command[i];
                if (!Native.DeviceIoControl(h, Pass, io, (uint)size, io, (uint)size, out _, IntPtr.Zero)) return false;
                Array.Copy(buffer, senseAt, sense, 0, sense.Length);
                Array.Copy(buffer, dataAt, data, 0, data.Length);
                // (a drive whose registers were asked for hands them over as if something had gone wrong, with "recovered" as the reason)
                int key = (sense[0] & 0x7F) >= 0x72 ? sense[1] & 0xF : sense[2] & 0xF;
                return p->DataLength >= data.Length && (p->ScsiStatus == 0 || p->ScsiStatus == 2 && key <= 1);
            }
        }
    }
}
