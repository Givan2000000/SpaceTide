using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    /// <summary>What did not work, for the Error log: what was said about it, where, and the files it was about, each with its reason.</summary>
    internal static class ErrorLog
    {
        // the oldest records go: it never holds more than this
        internal const int Kept = 1000;
        const long MostBytes = 5 << 20;
        const int MostFiles = 500;          // named in one record; how many there were is said
        const int Version = 1;
        const string Stamp = "yyyyMMddHHmmssfffffff";

        internal sealed class Entry
        {
            internal string Id = "", Page = "", Text = "";
            internal DateTime When;
            internal (string Path, string Reason)[] Files = Array.Empty<(string, string)>();
            internal long Count;
        }

        static string Folder => AppData.Sub("ErrorLog");
        static readonly object Turn = new object();
        static Task _writing = Task.CompletedTask;
        static (string Page, string Text, DateTime When) _last;

        /// <summary>Keeps a record of it.  It is written on a thread of its own, one after the other.</summary>
        /// <param name="page">The page it happened on.</param>
        /// <param name="files">Those it is about, each with the reason.</param>
        /// <param name="count">How many there are, where not all of them are named.</param>
        internal static void Add(string page, string text, IEnumerable<(string Path, string Reason)> files = null, long count = 0)
        {
            if (App.Unattended && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SPACETIDE_DATA"))) return;
            // nothing of SpaceTide's own goes on a drive while its deleted files are looked for (AppData.HoldWrites)
            if (AppData.WritesHeld) return;
            var named = new List<(string, string)>();
            int all = 0;
            foreach (var one in files ?? Array.Empty<(string, string)>())
                if (++all <= MostFiles) named.Add(one);
            var entry = new Entry { When = DateTime.UtcNow, Page = page ?? "", Text = text ?? "", Files = named.ToArray(), Count = Math.Max(count, all) };
            lock (Turn)
            {
                // (the same once more, such as settings that cannot be saved, is one error)
                bool again = all == 0 && _last.Page == entry.Page && _last.Text == entry.Text && entry.When - _last.When < TimeSpan.FromMinutes(1);
                if (entry.When <= _last.When) entry.When = _last.When.AddTicks(1);   // (they are listed by it)
                _last = (entry.Page, entry.Text, entry.When);
                if (again) return;
                _writing = _writing.ContinueWith(before => Write(entry), TaskScheduler.Default);
                Unseen++;
            }
            Added?.Invoke();
        }

        /// <summary>How many came since the error log was open last.</summary>
        internal static int Unseen { get; private set; }

        /// <summary>One more, said on the thread it was found on.</summary>
        internal static event Action Added;

        internal static void Seen()
        {
            lock (Turn) Unseen = 0;
        }

        /// <summary>"D:\Photos\a.jpg: this file no longer exists" taken apart (no name holds a colon); what names no path is the reason alone.</summary>
        internal static (string Path, string Reason) Apart(string problem)
        {
            int colon = problem.IndexOf(": ", StringComparison.Ordinal);
            return colon > 3 && (problem[1] == ':' || problem[0] == '\\') ? (problem.Substring(0, colon), problem.Substring(colon + 2)) : ("", problem);
        }

        static void Write(Entry entry)
        {
            string file = null;
            try
            {
                string folder = Folder;
                Directory.CreateDirectory(folder);
                file = Path.Combine(folder, entry.When.ToString(Stamp, CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N"));
                // (under its own name only once all of it is there)
                using (var to = new BinaryWriter(new FileStream(file + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None), Organize.UndoLog.Utf8))   // (a name can end in half an emoji)
                {
                    to.Write(Version);
                    to.Write(entry.Page);
                    to.Write(entry.Text);
                    to.Write(entry.Count);
                    to.Write(entry.Files.Length);
                    foreach (var (path, reason) in entry.Files)
                    {
                        to.Write(path ?? "");
                        to.Write(reason ?? "");
                    }
                }
                File.Move(file + ".tmp", file + ".error");
                long bytes = 0;
                int count = 0;
                foreach (var record in new DirectoryInfo(folder).GetFiles("*.error").OrderByDescending(record => record.Name, StringComparer.Ordinal))
                    if (((bytes += record.Length) > MostBytes || count >= Kept) & count++ > 0) record.Delete();   // (the newest stays)
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                App.WriteCrash("write the error log", ex);
                try { if (file != null) File.Delete(file + ".tmp"); }
                catch (Exception left) when (left is IOException || left is UnauthorizedAccessException) { }
            }
        }

        /// <summary>The newest first: the names begin with the time.</summary>
        static string[] Records(string folder)
        {
            var records = Directory.GetFiles(folder, "*.error");
            Array.Sort(records, (a, b) => string.CompareOrdinal(b, a));
            return records;
        }

        /// <summary>Every record, the newest first, with those that are being written.</summary>
        internal static List<Entry> All()
        {
            Task writing;
            lock (Turn) writing = _writing;
            writing.Wait();
            string folder = Folder;
            if (!Directory.Exists(folder)) return new List<Entry>();
            var files = Records(folder);
            var entries = new Entry[files.Length];
            Parallel.For(0, files.Length, i => entries[i] = Read(files[i]));
            return entries.Where(entry => entry != null).ToList();
        }

        /// <summary>One record; null for one that is gone or damaged: the others are listed all the same.</summary>
        static Entry Read(string file)
        {
            try
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (name.Length <= Stamp.Length || !DateTime.TryParseExact(name.Substring(0, Stamp.Length), Stamp, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out var when)) return null;
                using var from = new BinaryReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete));
                if (from.ReadInt32() != Version) return null;
                var entry = new Entry { Id = name, When = when, Page = from.ReadString(), Text = from.ReadString(), Count = from.ReadInt64() };
                int count = from.ReadInt32();
                if (count < 0 || count > MostFiles) return null;
                entry.Files = new (string, string)[count];
                for (int i = 0; i < count; i++) entry.Files[i] = (from.ReadString(), from.ReadString());
                return entry;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException) { return null; }
        }
    }
}
