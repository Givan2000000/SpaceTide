using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    /// <summary>
    /// The texts of a language, in the order of the English ones.  Reading a pack takes a fifth of a second, so what was read is
    /// kept as plain text beside the settings, one language at a time.  Each pack begins with the mark of its text: what is kept is
    /// used only if it is that text to the letter.  After an update, with another language or with a changed file it is made again.
    /// </summary>
    internal static class Translation
    {
        /// <summary>How much of the SHA-256 of a text its pack begins with.</summary>
        internal const int MarkBytes = 16;

        static string KeptFile => AppData.Sub("language.txt");

        /// <param name="whole">The language a regional one belongs to, or null.  Only what differs from it is in the pack.</param>
        /// <param name="english">The texts the program is written in; asked for only if the pack has to be read.</param>
        internal static string[] Rows(string code, string whole, Func<string[]> english)
        {
            var pack = Pack(code);
            string kept = Kept(pack);
            if (kept != null) return kept.Split('\n');
            var rows = Unpacked(pack, whole, english);
            Task.Run(() => Keep(rows));
            return rows;
        }

        /// <summary>Reads a language ahead, for the next start: in Setup, and when another one is chosen in Settings.</summary>
        internal static void Prepare(string code, string whole, Func<string[]> english)
        {
            var pack = Pack(code);
            if (Kept(pack) == null) Keep(Unpacked(pack, whole, english));
        }

        /// <summary>From the pack in any case, and without keeping it.</summary>
        internal static string[] Fresh(string code, string whole, Func<string[]> english) => Unpacked(Pack(code), whole, english);

        static byte[] Pack(string code)
        {
            using var pack = typeof(Translation).Assembly.GetManifestResourceStream("Languages." + code);
            var data = new byte[pack.Length];
            for (int read = 0; read < data.Length;)
            {
                int more = pack.Read(data, read, data.Length - read);
                if (more == 0) throw new EndOfStreamException();
                read += more;
            }
            return data;
        }

        static string[] Unpacked(byte[] pack, string whole, Func<string[]> english) =>
            Unpacked(pack, whole == null ? english() : Unpacked(Pack(whole), english()));

        // (an empty row stands for the text it translates)
        static string[] Unpacked(byte[] pack, string[] from)
        {
            var rows = TranslationPack.Read(from, pack, MarkBytes);
            for (int i = 0; i < rows.Length; i++)
                if (rows[i].Length == 0) rows[i] = from[i];
            return rows;
        }

        static string Kept(byte[] pack)
        {
            try
            {
                var file = new FileInfo(KeptFile);
                if (!file.Exists || file.Length > 1 << 22) return null;
                var text = File.ReadAllBytes(file.FullName);
                return Marked(pack, text) ? Encoding.UTF8.GetString(text) : null;
            }
            catch { return null; }
        }

        static bool Marked(byte[] pack, byte[] text)
        {
            var mark = Sha256(text);
            for (int i = 0; i < MarkBytes; i++)
                if (pack[i] != mark[i]) return false;
            return true;
        }

        [DllImport("bcrypt.dll", ExactSpelling = true)]
        static extern int BCryptHash(IntPtr algorithm, IntPtr secret, int secretBytes, byte[] input, int inputBytes, byte[] output, int outputBytes);

        // This runs at every start: Windows 10 and later have it in a millisecond, .NET takes five.
        static byte[] Sha256(byte[] text)
        {
            const int BCRYPT_SHA256_ALG_HANDLE = 0x41;
            var hash = new byte[32];
            try
            {
                if (BCryptHash(new IntPtr(BCRYPT_SHA256_ALG_HANDLE), IntPtr.Zero, 0, text, text.Length, hash, hash.Length) == 0) return hash;
            }
            catch (EntryPointNotFoundException) { }
            using var sha = new SHA256Managed();
            return sha.ComputeHash(text);
        }

        // Without a place to keep it, the pack is read again at the next start.
        static void Keep(string[] rows)
        {
            try
            {
                if (AppData.WritesHeld) return;   // (Recover looks for deleted files on that drive)
                string file = KeptFile, made = file + ".new";
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(made, Encoding.UTF8.GetBytes(string.Join("\n", rows)));
                Snapshots.ReplaceWith(made, file);
            }
            catch { }
        }
    }
}
