using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;

namespace Spacetide.Core
{
    /// <summary>
    /// Writes the files of an archive into a folder that is its own.  Each file is made in its folder, which stays open, with its size
    /// and attributes; its time is set on the open file.  So a small one takes four calls to Windows.  One of these for each thread.
    /// </summary>
    internal sealed unsafe class OutFiles : IDisposable
    {
        readonly string _to;
        readonly byte[] _mark;
        string _folder;
        IntPtr _open;
        bool _markByPath;

        /// <param name="mark">What Windows keeps beside each file about where it came from; null for nothing.</param>
        internal OutFiles(string to, byte[] mark) => (_to, _mark) = (Organizer.Long(to), mark);

        /// <summary>Makes these folders and those they are in.  Returns the ones Windows refuses.</summary>
        internal static List<(string Name, string Why)> Folders(string to, IEnumerable<string> names)
        {
            var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in names)
                for (string one = name; one.Length > 0 && all.Add(one); one = Above(one)) { }
            var failed = new List<(string, string)>();
            to = CopyNative.NtPath(Organizer.Long(to));
            IOException full = null;
            // (those above come first)
            foreach (var level in all.GroupBy(name => name.Count(c => c == '\\')).OrderBy(level => level.Key))
            {
                Parallel.ForEach(level, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount) }, (name, others) =>
                {
                    int status = CopyNative.CreateFolder(IntPtr.Zero, FileTree.Join(to, name), 0, out var folder, out _);
                    CopyNative.Close(ref folder);
                    if (status == 0) return;
                    var why = Refused(status);
                    if (ZipFolder.Full(why))
                    {
                        full = why;
                        others.Stop();
                        return;
                    }
                    lock (failed) failed.Add((FileTree.NameIn(name), why.Message));
                });
                if (full != null) throw full;
            }
            return failed;
        }

        static string Above(string name) => name.LastIndexOf('\\') is var at && at > 0 ? name.Substring(0, at) : "";

        internal static IOException Refused(int status) => new IOException(CopyNative.Message(status), unchecked((int)0x80070000) | CopyNative.ErrorOf(status) & 0xFFFF);

        static void Check(int status)
        {
            if (status != 0) throw Refused(status);
        }

        /// <summary>Makes a file, which must not be there yet.</summary>
        /// <param name="name">With the folders it is in, below the one all of it goes to.</param>
        internal IntPtr Create(string name, long size, uint attributes)
        {
            int at = name.LastIndexOf('\\');
            if (_folder == null || _folder.Length != Math.Max(at, 0) || string.CompareOrdinal(_folder, 0, name, 0, _folder.Length) != 0)
            {
                CopyNative.Close(ref _open);
                _folder = null;
                string folder = at < 0 ? "" : name.Substring(0, at);
                Check(CopyNative.OpenFolder(folder.Length == 0 ? _to : FileTree.Join(_to, folder), out _open));
                _folder = folder;
            }
            IntPtr file;
            fixed (char* text = name)
                Check(CopyNative.Create(_open, text + at + 1, name.Length - at - 1, CopyNative.FILE_WRITE_DATA | CopyNative.FILE_WRITE_ATTRIBUTES | CopyNative.FILE_READ_ATTRIBUTES | CopyNative.DELETE | CopyNative.SYNCHRONIZE,
                    0, CopyNative.FILE_CREATE, CopyNative.FILE_NON_DIRECTORY_FILE | CopyNative.FILE_SYNCHRONOUS_IO_NONALERT | CopyNative.FILE_SEQUENTIAL_ONLY, attributes, size, out file));
            return file;
        }

        internal static int Write(IntPtr file, byte* bytes, int count) =>
            count == 0 ? 0 : CopyNative.NtWriteFile(file, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _, bytes, (uint)count, null, IntPtr.Zero);

        /// <summary>Closes a file that is whole, with its time.</summary>
        internal void Finish(ref IntPtr file, string name, long modified)
        {
            bool byPath = _mark != null && _markByPath;
            if (_mark != null && !byPath)
            {
                int status = CopyNative.Create(file, ":Zone.Identifier", CopyNative.FILE_WRITE_DATA | CopyNative.SYNCHRONIZE, Native.FILE_SHARE_ALL, CopyNative.FILE_OPEN_IF,
                    CopyNative.FILE_NON_DIRECTORY_FILE | CopyNative.FILE_SYNCHRONOUS_IO_NONALERT, 0, 0, out var mark);
                if (status == 0) fixed (byte* bytes = _mark) status = Write(mark, bytes, _mark.Length);
                CopyNative.Close(ref mark);
                byPath = _markByPath = status != 0;      // (a server may only know it by its whole path, and some drives do not have it at all)
            }
            if (modified > 0) CopyNative.SetBasic(file, 0, modified, 0);
            CopyNative.Close(ref file);
            if (!byPath) return;
            string place = FileTree.Join(_to, name);
            ZipFolder.Mark(place, _mark);
            if (modified > 0) File.SetLastWriteTimeUtc(place, DateTime.FromFileTimeUtc(modified));
        }

        /// <summary>Takes away one that is not whole.</summary>
        internal static void Drop(ref IntPtr file)
        {
            if (file != IntPtr.Zero) CopyNative.Unlink(file, 0);
            CopyNative.Close(ref file);
        }

        /// <summary>Makes, writes and closes a file.</summary>
        internal void Put(string name, byte* bytes, int count, long modified, uint attributes)
        {
            var file = Create(name, count, attributes);
            try
            {
                Check(Write(file, bytes, count));
                Finish(ref file, name, modified);
            }
            finally { Drop(ref file); }
        }

        public void Dispose() => CopyNative.Close(ref _open);
    }
}
