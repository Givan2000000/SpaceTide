using System;
using System.IO;

namespace Spacetide.Core.Recover
{
    // Film: Matroska and WebM, Windows Media, the two MPEG streams (.ts and .mpg), Flash video.
    // (MP4, MOV and AVI are in FileChecks.cs.)
    public static partial class FileChecks
    {
        // ------------------------------------------------------------------ Matroska, WebM

        /// <summary>One of the numbers Matroska is written in: its first bits say how many bytes it has.  An id keeps
        /// those bits; a length of all ones (-1) means "not known" (a film that was written as it was recorded).</summary>
        internal static long EbmlNumber(Reader r, bool id)
        {
            int first = r.Next(), bytes = 1;
            for (int mask = 0x80; bytes <= 8 && (first & mask) == 0; mask >>= 1) bytes++;
            if (bytes > (id ? 4 : 8)) throw new Malformed();
            int rest = 0xFF >> bytes;
            long v = id ? first : first & rest;
            bool ones = (first & rest) == rest;
            for (int i = 1; i < bytes; i++)
            {
                int x = r.Next();
                v = v << 8 | (uint)x;
                ones &= x == 0xFF;
            }
            return !id && ones ? -1 : v;
        }

        internal const long MkvCluster = 0x1F43B675, MkvVoid = 0xEC, MkvCrc = 0xBF;

        /// <summary>What a Matroska film is made of at its top: the list of where things are, the description, the
        /// tracks, the clusters of film, the index, attachments, chapters, tags, and empty space kept free.</summary>
        internal static bool MkvTop(long id) =>
            id == MkvCluster || id == 0x114D9B74 || id == 0x1549A966 || id == 0x1654AE6B || id == 0x1C53BB6B || id == 0x1941A469 ||
            id == 0x1043A770 || id == 0x1254C367 || id == MkvVoid || id == MkvCrc;

        /// <summary>
        /// Matroska and WebM (.mkv, .webm, .mka): parts nested in each other, each beginning with what it is and how
        /// long.  The parts at the top must add up to the film's length, and inside every cluster of film each block
        /// must begin where the one before ends.
        /// </summary>
        static Result Matroska(Stream s, long len, Blanks blank, out string what)
        {
            const string Name = "video or audio (Matroska, WebM)";
            var r = new Reader(s, 0);
            EbmlNumber(r, true);
            long size = EbmlNumber(r, false);
            if (size < 0 || r.Position + size > len) { what = Name + ": its header extends past the end of the file"; return Result.Broken; }
            r.Skip(size);
            if (EbmlNumber(r, true) != 0x18538067) { what = Name + ": the video data does not start where it should"; return Result.Broken; }
            size = EbmlNumber(r, false);
            long end = size < 0 ? len : r.Position + size;
            if (end > len) { what = Name + ": the file is shorter than its header says"; return Result.Broken; }
            long clusters = 0, blocks = 0, holes = 0;
            while (r.Position < end)
            {
                long id = EbmlNumber(r, true);
                size = EbmlNumber(r, false);
                if (!MkvTop(id)) { what = Name + ": invalid data where a part should begin"; return Result.Broken; }
                if (id != MkvCluster)
                {
                    if (size < 0 || r.Position + size > end) { what = Name + ": a part extends past the end of the file"; return Result.Broken; }
                    r.Skip(size);
                    continue;
                }
                clusters++;
                long from = r.Position, until = size < 0 ? end : from + size;
                if (until > end) { what = Name + ": a part extends past the end of the file"; return Result.Broken; }
                while (r.Position < until)
                {
                    long at = r.Position, inner = EbmlNumber(r, true);
                    // a cluster that does not say its length ends where the next part of the film begins
                    if (size < 0 && inner != MkvVoid && inner != MkvCrc && MkvTop(inner)) { r.Seek(at); break; }
                    long innerSize = EbmlNumber(r, false);
                    bool known = inner == 0xE7 || inner == 0xA7 || inner == 0xAB || inner == 0xA3 || inner == 0xA0 || inner == 0xAF || inner == 0x5854 || inner == MkvVoid || inner == MkvCrc;
                    if (!known || innerSize < 0 || r.Position + innerSize > until) { what = $"{Name}: a block in part {clusters:N0} has the wrong size"; return Result.Broken; }
                    if (inner == 0xA3 || inner == 0xA0) blocks++;
                    r.Skip(innerSize);
                }
                if (blank != null) holes += blank.In(from, r.Position);
            }
            what = $"{Name}: all {clusters:N0} video parts and their {blocks:N0} blocks match the file size";
            if (holes == 0) return Result.Structure;
            what = $"{Name}: the structure is intact, but {holes:N0} clusters of the video data are blank: either erased or originally blank";
            return Result.Unsure;
        }

        // ------------------------------------------------------------------ Windows Media (.wmv, .wma, .asf)

        static readonly byte[] AsfHeader = { 0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C };
        static readonly byte[] AsfData = { 0x36, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C };
        static readonly byte[] AsfProperties = { 0xA1, 0xDC, 0xAB, 0x8C, 0x47, 0xA9, 0xCF, 0x11, 0x8E, 0xE4, 0x00, 0xC0, 0x0C, 0x20, 0x53, 0x65 };

        /// <summary>
        /// Windows Media: a header, the film as packets of one size, then indexes - each part beginning with what it
        /// is and how long.  The parts must add up to the file's length, the packets to the film's, and every packet
        /// must begin as the first does.
        /// </summary>
        static Result Asf(Stream s, long len, out string what)
        {
            const string Name = "video or audio (Windows Media)";
            var r = new Reader(s, 0);
            var b = new byte[104];
            r.Take(b, 0, 30);
            long header = LE64(b, 16), packet = 0;
            if (header < 30 || header > len) { what = Name + ": its header extends past the end of the file"; return Result.Broken; }
            for (long p = 30; p + 24 <= header;)
            {
                r.Seek(p);
                r.Take(b, 0, 24);
                long size = LE64(b, 16);
                if (size < 24 || p + size > header) { what = Name + ": the header is damaged"; return Result.Broken; }
                if (Begins(b, 16, AsfProperties) && size >= 104)
                {
                    r.Take(b, 24, 80);
                    if (LE32(b, 92) == LE32(b, 96)) packet = LE32(b, 92);
                }
                p += size;
            }
            r.Seek(header);
            r.Take(b, 0, 50);
            long data = LE64(b, 16), packets = LE64(b, 40);
            if (!Begins(b, 16, AsfData)) { what = Name + ": the video data does not follow the header"; return Result.Broken; }
            if (data == 0) data = len - header;         // written as it was broadcast: the rest of the file
            if (data < 50 || header + data > len) { what = Name + ": the file is shorter than its header says"; return Result.Broken; }
            long looked = 0;
            if (packet > 0 && packets > 0 && 50 + packets * packet <= data)
            {
                r.Seek(header + 50);
                int first = r.Next();
                // (0x82: "error correction data follows" - what every packet of nearly every file begins with)
                for (long i = 1; first == 0x82 && i < packets; i++, looked = i)
                {
                    r.Seek(header + 50 + i * packet);
                    if (r.Next() != first) { what = $"{Name}: invalid data where packet {i + 1:N0} should begin"; return Result.Broken; }
                }
            }
            for (long p = header + data; p < len;)
            {
                if (p + 24 > len) { what = Name + ": the total size of its parts does not match the file size"; return Result.Broken; }
                r.Seek(p);
                r.Take(b, 0, 24);
                long size = LE64(b, 16);
                if (size < 24 || p + size > len) { what = Name + ": the total size of its parts does not match the file size"; return Result.Broken; }
                p += size;
            }
            what = looked > 0 ? $"{Name}: the parts match the file size, and all {looked:N0} packets start correctly" : Name + ": the parts match the file size";
            return Result.Structure;
        }

        // ------------------------------------------------------------------ MPEG streams

        /// <summary>How long the packets of a transport stream are that begins with these bytes (0: it is none), and
        /// where the first begins: 188 bytes, 192 with a time in front of each (cameras, Blu-ray), 204 with check bytes.</summary>
        internal static int TsPacket(byte[] h, int n, out int first)
        {
            first = 0;
            if (n >= 409 && h[0] == 0x47 && h[188] == 0x47 && h[376] == 0x47) return 188;
            if (n >= 409 && h[0] == 0x47 && h[204] == 0x47 && h[408] == 0x47) return 204;
            first = 4;
            return n >= 389 && h[4] == 0x47 && h[196] == 0x47 && h[388] == 0x47 ? 192 : 0;
        }

        /// <summary>MPEG transport stream (.ts, .m2ts, .mts): packets of one size, each beginning with the same mark.</summary>
        static Result Ts(Stream s, long len, byte[] h, int n, out string what)
        {
            int size = TsPacket(h, n, out int first);
            var r = new Reader(s, 0);
            long packets = 0;
            for (long p = first; p < len; p += size, packets++)
            {
                r.Seek(p);
                if (r.Next() != 0x47) { what = $"video (MPEG transport stream): invalid data where packet {packets + 1:N0} should begin"; return Result.Broken; }
            }
            what = $"video (MPEG transport stream): all {packets:N0} packets start correctly";
            return Result.Structure;
        }

        /// <summary>MPEG program stream (.mpg, .mpeg, .vob): packs and the packets in them, each beginning with a
        /// mark; the packets say their length, a pack's header has a fixed one.</summary>
        static Result Ps(Stream s, long len, out string what)
        {
            var r = new Reader(s, 0);
            var b = new byte[4];
            long parts = 0;
            while (len - r.Position >= 4)
            {
                r.Take(b, 0, 4);
                if (b[0] != 0 || b[1] != 0 || b[2] != 1 || b[3] < 0xB9) { what = $"video (MPEG): invalid data where part {parts + 1:N0} should begin"; return Result.Broken; }
                parts++;
                if (b[3] == 0xB9) continue;                     // the end mark (another film may follow)
                if (b[3] == 0xBA)
                {
                    int c = r.Next();
                    if ((c & 0xC0) == 0x40) { r.Skip(8); r.Skip(r.Next() & 7); }    // MPEG-2: fourteen bytes and some stuffing
                    else if ((c & 0xF0) == 0x20) r.Skip(7);                        // MPEG-1: twelve bytes
                    else { what = $"video (MPEG): part {parts:N0} is damaged"; return Result.Broken; }
                    continue;
                }
                int size = r.Next() << 8 | r.Next();
                if (r.Position + size > len) break;             // the recording stopped in the middle of its last packet
                r.Skip(size);
            }
            what = $"video (MPEG): all {parts:N0} parts are in sequence to the end";
            return Result.Structure;
        }

        // ------------------------------------------------------------------ Flash video

        /// <summary>Flash video (.flv): a short header, then tags (sound, picture, notes) that each say their length.</summary>
        static Result Flv(Stream s, byte[] h, int n, long len, out string what)
        {
            what = "Flash video: its header is damaged";
            if (n < 9) return Result.Broken;
            var r = new Reader(s, BE32(h, 5));
            var b = new byte[11];
            long tags = 0;
            while (len - r.Position >= 15)
            {
                r.Skip(4);                                      // the length of the tag before, once more
                r.Take(b, 0, 11);
                int type = b[0] & 0x1F;
                if ((type != 8 && type != 9 && type != 18) || b[8] != 0 || b[9] != 0 || b[10] != 0) { what = $"Flash video: invalid data where tag {tags + 1:N0} should begin"; return Result.Broken; }
                long size = b[1] << 16 | b[2] << 8 | b[3];
                if (r.Position + size > len) break;             // the recording stopped in the middle of its last tag
                r.Skip(size);
                tags++;
            }
            if (tags == 0) return Result.Broken;
            what = $"Flash video: all {tags:N0} tags are in sequence to the end";
            return Result.Structure;
        }
    }
}
