using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using Spacetide.Core;
using static Spacetide.UI.FileDrop;
using Com = System.Runtime.InteropServices.ComTypes;

namespace Spacetide.UI
{
    /// <summary>
    /// Files and folders given to other programs, on the clipboard or under the pointer, in the formats File Explorer gives
    /// them: the list of files, and whether they are to be copied or moved.  (<see cref="FileDrop"/> reads the same formats.)
    /// </summary>
    static unsafe class FilesOut
    {
        internal const string Effect = "Preferred DropEffect";
        const uint FileList = 15, UnicodeText = 13;   // CF_HDROP, CF_UNICODETEXT

        /// <summary>What Windows can open as a file: a whole path on a drive or a share.</summary>
        internal static bool Whole(string path) => ShellIntegration.AbsolutePath(path);

        /// <summary>The list of files other programs read (DROPFILES): a header, then every path with its end, and one end more.</summary>
        internal static IntPtr List(string[] paths)
        {
            const int header = 20;
            return Memory(header, paths, end: "\0", last: 1, start: at =>
            {
                *(int*)at = header;
                *(int*)(at + 16) = 1;   // (the names are Unicode)
            });
        }

        /// <summary>The paths as text, one on each line.</summary>
        internal static IntPtr Lines(string[] paths) => Memory(0, paths, end: "\r\n", last: 0, start: null);

        internal static IntPtr Number(int value)
        {
            var memory = Alloc(sizeof(int), out var address);
            Marshal.WriteInt32(address, value);
            GlobalUnlock(memory);
            return memory;
        }

        delegate void Start(byte* at);

        // (written where it stays: a list of a million files is not made three times over)
        static IntPtr Memory(int header, string[] paths, string end, int last, Start start)
        {
            long letters = last;
            foreach (string path in paths) letters += path.Length + end.Length;
            bool lines = last == 0;
            if (lines && paths.Length > 0) letters -= end.Length - 1;   // (no line after the last one, but the end of the text)
            var memory = Alloc(header + letters * sizeof(char), out var address);
            byte* at = (byte*)address;
            start?.Invoke(at);
            char* to = (char*)(at + header);
            for (int i = 0; i < paths.Length; i++)
            {
                string path = paths[i];
                fixed (char* from = path) Buffer.MemoryCopy(from, to, path.Length * sizeof(char), path.Length * sizeof(char));
                to += path.Length;
                if (lines && i == paths.Length - 1) break;
                foreach (char c in end) *to++ = c;
            }
            GlobalUnlock(memory);   // (what is not written is zero: the end)
            return memory;
        }

        static IntPtr Alloc(long bytes, out IntPtr address)
        {
            var memory = GlobalAlloc(0x42, (UIntPtr)(ulong)Math.Max(bytes, 2));   // GMEM_MOVEABLE | GMEM_ZEROINIT
            if (memory == IntPtr.Zero) throw new OutOfMemoryException();
            address = GlobalLock(memory);
            if (address != IntPtr.Zero) return memory;
            GlobalFree(memory);
            throw new OutOfMemoryException();
        }

        /// <summary>What goes on the clipboard for these: the files with what is to be done with them, and their paths for where text is written.</summary>
        internal static List<(uint Format, IntPtr Memory)> Formats(string[] paths, bool cut)
        {
            var formats = new List<(uint, IntPtr)>();
            try
            {
                var files = Array.TrueForAll(paths, Whole) ? paths : paths.Where(Whole).ToArray();
                if (files.Length > 0)
                {
                    formats.Add((FileList, List(files)));
                    formats.Add((RegisterClipboardFormat(Effect), Number((int)(cut ? DragDropEffects.Move : DragDropEffects.Copy | DragDropEffects.Link))));
                }
                if (!cut) formats.Add((UnicodeText, Lines(paths)));
                return formats;
            }
            catch
            {
                foreach (var (_, memory) in formats) GlobalFree(memory);
                throw;
            }
        }

        /// <summary>Puts files and folders on the clipboard, to be pasted in File Explorer or another program; without
        /// <paramref name="cut"/> their paths as text too.  Throws an ExternalException when another program does not let go of it.</summary>
        internal static void OnClipboard(IntPtr owner, string[] paths, bool cut)
        {
            var formats = Formats(paths, cut);
#if TESTS
            if (Given != null)
            {
                Given(paths, cut);
                foreach (var (_, memory) in formats) GlobalFree(memory);
                return;
            }
#endif
            int given = 0;
            try
            {
                // (the clipboard's history and remote desktops hold it for a moment after each copy)
                for (int attempt = 0; !OpenClipboard(owner); attempt++)
                {
                    if (attempt == 20) throw new ExternalException();
                    System.Threading.Thread.Sleep(25);
                }
                try
                {
                    if (!EmptyClipboard()) throw new ExternalException();
                    for (; given < formats.Count; given++)
                        if (SetClipboardData(formats[given].Format, formats[given].Memory) == IntPtr.Zero) throw new ExternalException();
                }
                finally { CloseClipboard(); }
            }
            finally { for (; given < formats.Count; given++) GlobalFree(formats[given].Memory); }   // (what was taken belongs to Windows now)
        }

        /// <summary>What was cut has been moved: it leaves the clipboard, as with File Explorer.  Pasted once more, it would take away whatever has its
        /// name by then.  What was copied since stays.</summary>
        internal static void Moved(uint sequence)
        {
#if TESTS
            if (Given != null) return;
#endif
            for (int attempt = 0; !OpenClipboard(IntPtr.Zero); attempt++)
            {
                if (attempt == 10) return;
                System.Threading.Thread.Sleep(20);
            }
            try { if (ShellIntegration.GetClipboardSequenceNumber() == sequence) EmptyClipboard(); }
            finally { CloseClipboard(); }
        }

        /// <summary>Whether the clipboard holds files or folders.</summary>
        internal static bool Offered =>
#if TESTS
            Given != null || Views.V.Copied?.GetDataPresent(DataFormats.FileDrop) == true || Views.V.Copied == null &&
#endif
            IsClipboardFormatAvailable(FileList);

        /// <summary>Whether it holds a picture or a text instead, which can become a file.</summary>
        internal static bool OffersContent => !Offered && (IsClipboardFormatAvailable(8 /* CF_DIB */) || IsClipboardFormatAvailable(13 /* CF_UNICODETEXT */));

        /// <summary>Whether Paste has something for a folder: files, or a picture that becomes one.</summary>
        internal static bool OffersPaste => Offered || IsClipboardFormatAvailable(8);

#if TESTS
        /// <summary>For the checks, which leave the person's clipboard alone: what would be put on it, and whether it is cut.</summary>
        internal static Action<string[], bool> Given;
#endif

        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll")] internal static extern IntPtr GlobalFree(IntPtr memory);
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format, IntPtr memory);
        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
    }

    /// <summary>
    /// What is under the pointer while files are dragged out of SpaceTide.  Their list is made when a program asks for it, and
    /// Windows keeps the drag's picture with it.
    /// </summary>
    sealed class FilesData : Com.IDataObject, IDisposable
    {
        static readonly short FileList = 15, Wanted = (short)DataFormats.GetDataFormat(FilesOut.Effect).Id;
        const int NoFormat = unchecked((int)0x80040064), NotTaken = unchecked((int)0x80004001);
        readonly List<(Com.FORMATETC Format, Com.STGMEDIUM Data)> _kept = new List<(Com.FORMATETC, Com.STGMEDIUM)>();
        readonly Lazy<string[]> _paths;
        readonly DragDropEffects _wanted;

        internal FilesData(Func<IEnumerable<string>> paths, DragDropEffects wanted = DragDropEffects.None)
        {
            _paths = new Lazy<string[]>(() => paths().Where(FilesOut.Whole).ToArray());
            _wanted = wanted;
        }

        internal string[] Paths => _there ?? _paths.Value;

        string[] _there;            // of those that were unpacked, the ones that are whole

        /// <summary>The files are still in a ZIP file, under these paths: they are unpacked when the program they are dropped on asks for them.</summary>
        internal string[] Zipped;

        internal void Unpack()
        {
            if (Zipped == null) return;
            _there = Views.ZipOut.UnpackNow(Zipped, Paths);
            Zipped = null;
        }

        public void GetData(ref Com.FORMATETC format, out Com.STGMEDIUM data)
        {
            data = new Com.STGMEDIUM();
            if ((format.tymed & Com.TYMED.TYMED_HGLOBAL) != 0 && (format.cfFormat == FileList || Prefers(format.cfFormat)))
            {
                if (format.cfFormat == FileList && !FileDrag.Held) Unpack();
                data.tymed = Com.TYMED.TYMED_HGLOBAL;
                data.unionmember = format.cfFormat == FileList ? FilesOut.List(Paths) : FilesOut.Number((int)_wanted);
                return;
            }
            int kept = Kept(ref format);
            if (kept < 0) Marshal.ThrowExceptionForHR(NoFormat);
            var from = _kept[kept].Data;
            Marshal.ThrowExceptionForHR(CopyStgMedium(ref from, out data));
        }

        public void GetDataHere(ref Com.FORMATETC format, ref Com.STGMEDIUM data) => Marshal.ThrowExceptionForHR(NotTaken);

        bool Prefers(short format) => format == Wanted && _wanted != DragDropEffects.None;

        int Kept(ref Com.FORMATETC format)
        {
            for (int i = 0; i < _kept.Count; i++)
                if (_kept[i].Format.cfFormat == format.cfFormat && _kept[i].Format.lindex == format.lindex && (_kept[i].Format.tymed & format.tymed) != 0) return i;
            return -1;
        }

        public int QueryGetData(ref Com.FORMATETC format) =>
            (format.tymed & Com.TYMED.TYMED_HGLOBAL) != 0 && (format.cfFormat == FileList || Prefers(format.cfFormat)) || Kept(ref format) >= 0 ? 0 : NoFormat;

        /// <summary>The drag's picture, and what a window says it would do, are left here by Windows and by that window.</summary>
        public void SetData(ref Com.FORMATETC format, ref Com.STGMEDIUM data, bool release)
        {
            var own = data;
            if (!release) Marshal.ThrowExceptionForHR(CopyStgMedium(ref data, out own));
            int kept = Kept(ref format);
            if (kept < 0) _kept.Add((format, own));
            else
            {
                var before = _kept[kept].Data;
                _kept[kept] = (format, own);
                ReleaseStgMedium(ref before);
            }
        }

        public Com.IEnumFORMATETC EnumFormatEtc(Com.DATADIR direction)
        {
            if (direction != Com.DATADIR.DATADIR_GET) throw new NotImplementedException();
            Com.FORMATETC Memory(short format) => new Com.FORMATETC { cfFormat = format, dwAspect = Com.DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = Com.TYMED.TYMED_HGLOBAL };
            var formats = new List<Com.FORMATETC> { Memory(FileList) };
            if (_wanted != DragDropEffects.None) formats.Add(Memory(Wanted));
            formats.AddRange(_kept.Select(kept => kept.Format));
            Marshal.ThrowExceptionForHR(SHCreateStdEnumFmtEtc(formats.Count, formats.ToArray(), out var list));
            return list;
        }

        public int GetCanonicalFormatEtc(ref Com.FORMATETC format, out Com.FORMATETC same)
        {
            same = format;
            same.ptd = IntPtr.Zero;
            return 0x00040130;   // DATA_S_SAMEFORMATETC
        }

        public int DAdvise(ref Com.FORMATETC format, Com.ADVF how, Com.IAdviseSink to, out int connection)
        {
            connection = 0;
            return NotTaken;
        }
        public void DUnadvise(int connection) => Marshal.ThrowExceptionForHR(NotTaken);
        public int EnumDAdvise(out Com.IEnumSTATDATA list)
        {
            list = null;
            return NotTaken;
        }

        public void Dispose()
        {
            foreach (var (_, data) in _kept)
            {
                var kept = data;
                ReleaseStgMedium(ref kept);
            }
            _kept.Clear();
        }

        [DllImport("urlmon.dll")] static extern int CopyStgMedium(ref Com.STGMEDIUM from, out Com.STGMEDIUM to);
        [DllImport("shell32.dll")] static extern int SHCreateStdEnumFmtEtc(int count, [In] Com.FORMATETC[] formats, out Com.IEnumFORMATETC list);
    }
}
