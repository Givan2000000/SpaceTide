using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.UI.Views;
using static Spacetide.UI.FileDrop;
using Com = System.Runtime.InteropServices.ComTypes;

namespace Spacetide.UI
{
    /// <summary>
    /// Files another program gives that are on no drive: the attachments of a mail, the mail itself, a picture of a web page, files of a
    /// phone.  It gives a list of names, and for each name what is in the file.  (As File Explorer takes them.)
    /// </summary>
    static unsafe class GivenFiles
    {
        const string Names = "FileGroupDescriptorW";
        const int Record = 592, NoFormat = unchecked((int)0x80040064);

        internal static bool In(IDataObject data) => data.GetDataPresent(Names, false);

        /// <summary>Makes them in this folder.  It is done when this returns: the other program waits that long, and then may forget them.</summary>
        internal static void Take(MainWindow main, IDataObject data, string folder, Action<string> then = null)
        {
            // (where only administrators may change the folder they are received in a temporary one: the other program does not wait for the question)
            string locked = null, room = null;
            var made = new List<string>();
            string problem = null;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var pointer = main.Cursor;
            main.Cursor = System.Windows.Input.Cursors.Wait;
            try
            {
                byte[] list = null;
                if (FarFolder.FileOf(folder) == null)
                    locked = new ExplorerFolder(folder).NeedsAdministrator(() => null, false, () => FoldersOnly(list = ReadNames(data)));
                if (locked != null && (room = PasteHere.Room(main, folder, locked)) == null) return;
                problem = Receive(data, folder, made, room, list);
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or InvalidCastException or ArgumentException) { problem = ex.Message; }
            finally { main.Cursor = pointer; }
            if (problem != null) main.Toast(Words.Get(made.Count == 0 ? "Nothing was copied" : "Not everything was copied") + "\n" + problem, kind: NoteKind.Failure);
            if (room != null) _ = PasteHere.Settle(main, room, folder, locked, "Copy", names => then?.Invoke(names[0]));
            if (made.Count == 0 || room != null) return;
            Note(made, folder, main.CurrentPage == "commander" ? "commander" : "explore", problem != null, watch.Elapsed);
            then?.Invoke(made[0].Substring(FileTree.Join(folder, "").Length).Split('\\')[0]);
            main.RefreshAfterFileChanges(made);
        }

        /// <summary>Notes them as copied: from no drive, so without a source.</summary>
        static void Note(List<string> made, string folder, string page, bool failed, TimeSpan took)
        {
            var files = made.Select(path => new FileInfo(Organizer.Long(path))).Where(file => file.Exists).ToArray();
            CopyHistory.Record(new CopyResult { Files = files.Length, FoldersMade = made.Count - files.Length, Bytes = files.Sum(file => file.Length), Failed = failed ? 1 : 0 },
                made.ConvertAll(_ => ""), folder, page, 0, took);
        }

        static byte[] ReadNames(IDataObject data) => (data.GetData(Names, false) as MemoryStream)?.ToArray() ?? Array.Empty<byte>();

        static bool Folder(byte[] list, int at) => (list[at] & 4) != 0 && (list[at + 36] & 0x10) != 0;
        static string Name(byte[] list, int at) => ZipFolder.Named(Encoding.Unicode.GetString(list, at + 72, 520).Split('\0')[0]);

        internal static bool FoldersOnly(byte[] list)
        {
            int count = list.Length < 4 ? 0 : BitConverter.ToInt32(list, 0);
            if (count <= 0 || count > (list.Length - 4) / Record) return false;
            for (int at = 4; at < 4 + count * Record; at += Record)
                if (!Folder(list, at) && Name(list, at)?.Contains("\\") != true) return false;
            return true;
        }

        /// <param name="room">Where they are made for now, if not in the folder.</param>
        internal static string Receive(IDataObject data, string folder, List<string> made, string room = null, byte[] list = null)
        {
            // A virtual file has to be made on a drive first, just as when dragged.
            if (Wsl.ReadOnly(folder)) return Words.Get(Wsl.ReadOnlyNote);
            if (FarFolder.FileOf(folder) != null) return Words.Get("Choose a folder on a local drive.");
            list ??= ReadNames(data);
            int count = list.Length < 4 ? 0 : BitConverter.ToInt32(list, 0);
            if (count <= 0 || count > (list.Length - 4) / Record) return Words.Get("This file could not be read.");
            bool web = data.GetDataPresent("UniformResourceLocatorW", false) || Zone(data, "UntrustedDragDrop") > 2 || Zone(data, "ZoneIdentifier") > 2;
            bool skipped = false;
            if (room != null && NewFolderDialog.Cannot(FileTree.Join(folder, "_")) is { } kept) return kept;
            for (int i = 0; i < count; i++)
            {
                int at = 4 + i * Record, flags = BitConverter.ToInt32(list, at);
                string name = Name(list, at);
                if (name == null) { skipped = true; continue; }
                bool isFolder = Folder(list, at);
                string path = isFolder ? FileTree.Join(room ?? folder, name) : ZipOut.Free(folder, name, room);
                if (isFolder && Directory.Exists(Organizer.Long(path))) continue;
                int index = i;
                string problem = NewFolderDialog.Make(path, to =>
                {
                    if (isFolder) { Directory.CreateDirectory(to); return; }
                    string parent = Organizer.Long(FileTree.FolderOf(path));
                    Directory.CreateDirectory(parent);
                    // Another file can take the chosen name while the other program supplies
                    // the contents. Only a complete file of our own may take its place.
                    string temp = FileTree.Join(parent, Path.GetRandomFileName());
                    bool created = false;
                    try
                    {
                        long? size = (flags & 0x40) == 0 ? null :
                            ((long)BitConverter.ToInt32(list, at + 64) << 32) | BitConverter.ToUInt32(list, at + 68);
                        Write((Com.IDataObject)data, index, temp, size, ref created);
                        if (web) ZipFolder.Mark(temp, Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n"));
                        long changed = BitConverter.ToInt64(list, at + 56);
                        if ((flags & 0x20) != 0 && Organizer.HasFileDate(changed)) File.SetLastWriteTimeUtc(temp, DateTime.FromFileTimeUtc(changed));
                        File.Move(temp, to);
                        created = false;
                    }
                    finally { if (created) File.Delete(temp); }
                });
                if (problem != null) return problem;
                made.Add(path);
            }
            return skipped ? Words.Get("This file could not be read.") : null;
        }

        static int Zone(IDataObject data, string format) => data.GetDataPresent(format, false) && data.GetData(format, false) is MemoryStream { Length: >= 4 } zone ? BitConverter.ToInt32(zone.ToArray(), 0) : 0;

        static void Write(Com.IDataObject data, int index, string to, long? size, ref bool created)
        {
            var format = new Com.FORMATETC
            {
                cfFormat = (short)DataFormats.GetDataFormat("FileContents").Id, dwAspect = Com.DVASPECT.DVASPECT_CONTENT, lindex = index, tymed = Com.TYMED.TYMED_HGLOBAL | Com.TYMED.TYMED_ISTREAM | Com.TYMED.TYMED_ISTORAGE
            };
            data.GetData(ref format, out var given);
            try
            {
                if (given.unionmember == IntPtr.Zero || size < 0) Marshal.ThrowExceptionForHR(NoFormat);
                if (given.tymed == Com.TYMED.TYMED_ISTORAGE)      // (a mail of Outlook)
                {
                    Marshal.ThrowExceptionForHR(StgCreateDocfile(to, 0x12, 0, out var file));
                    created = true;
                    try
                    {
                        ((IStorage)Marshal.GetObjectForIUnknown(given.unionmember)).CopyTo(0, IntPtr.Zero, IntPtr.Zero, file);
                        file.Commit(0);
                    }
                    finally { Marshal.ReleaseComObject(file); }
                    return;
                }
                using var made = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
                created = true;
                if (given.tymed == Com.TYMED.TYMED_HGLOBAL)
                {
                    // The allocation can be rounded up beyond the file's actual size.
                    long available = (long)GlobalSize(given.unionmember);
                    if (size > available) throw new IOException(Words.Get("This file could not be read."));
                    if ((size ?? available) == 0) return;
                    IntPtr first = GlobalLock(given.unionmember);
                    if (first == IntPtr.Zero) Marshal.ThrowExceptionForHR(NoFormat);
                    try
                    {
                        using var from = new UnmanagedMemoryStream((byte*)first, size ?? available);
                        from.CopyTo(made);
                    }
                    finally { GlobalUnlock(given.unionmember); }
                    return;
                }
                if (given.tymed != Com.TYMED.TYMED_ISTREAM) Marshal.ThrowExceptionForHR(NoFormat);
                var stream = (Com.IStream)Marshal.GetObjectForIUnknown(given.unionmember);
                var bytes = new byte[1 << 17];
                int got = 0;
                do
                {
                    got = 0;
                    stream.Read(bytes, bytes.Length, (IntPtr)(&got));
                    made.Write(bytes, 0, got);
                }
                while (got > 0);
                if (size.HasValue && made.Length != size.Value) throw new IOException(Words.Get("This file could not be read."));
            }
            finally { ReleaseStgMedium(ref given); }
        }

        [ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IStorage
        {
            void CreateStream();
            void OpenStream();
            void CreateStorage();
            void OpenStorage();
            void CopyTo(int leftOut, IntPtr which, IntPtr names, IStorage to);
            void MoveElementTo();
            void Commit(int flags);
        }

        [DllImport("ole32.dll", CharSet = CharSet.Unicode)] static extern int StgCreateDocfile(string path, int mode, int reserved, out IStorage made);
    }
}
