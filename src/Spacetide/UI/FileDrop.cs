using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using Com = System.Runtime.InteropServices.ComTypes;

namespace Spacetide.UI
{
    // WPF's indexed file queries repeatedly walk the same prefix of a large Explorer selection.
    // Read CF_HDROP once from the same object that supplies the preferred drop effect.
    static class FileDrop
    {
        [DllImport("kernel32.dll")]
        internal static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll")]
        internal static extern bool GlobalUnlock(IntPtr handle);
        [DllImport("kernel32.dll")]
        internal static extern UIntPtr GlobalSize(IntPtr handle);
        [DllImport("ole32.dll")]
        internal static extern void ReleaseStgMedium(ref Com.STGMEDIUM medium);

        internal static string[] Read(IDataObject data, bool convert = true)
        {
            if (!(data is Com.IDataObject raw) || !data.GetDataPresent(DataFormats.FileDrop, false))
                return data?.GetData(DataFormats.FileDrop, convert) as string[];

            var format = new Com.FORMATETC
            {
                cfFormat = 15, dwAspect = Com.DVASPECT.DVASPECT_CONTENT, lindex = -1,
                tymed = Com.TYMED.TYMED_HGLOBAL
            };
            Com.STGMEDIUM medium;
            try { raw.GetData(ref format, out medium); }
            catch (COMException) { return data.GetData(DataFormats.FileDrop, convert) as string[]; }
            try
            {
                var handle = medium.unionmember;
                return medium.tymed == Com.TYMED.TYMED_HGLOBAL ? ReadHandle(handle) : Array.Empty<string>();
            }
            finally { ReleaseStgMedium(ref medium); }
        }

        /// <summary>How many of the <paramref name="items"/> File Explorer put in <paramref name="data"/> are folders, as it
        /// says itself (<see cref="Core.PickedKinds"/>), or -1.</summary>
        internal static unsafe int Folders(IDataObject data, int items)
        {
            try
            {
                if (items <= 0 || data == null || !data.GetDataPresent(Core.PickedKinds.Format, false) ||
                    !(data.GetData(Core.PickedKinds.Format, false) is System.IO.MemoryStream list)) return -1;
                var bytes = list.ToArray();
                fixed (byte* start = bytes) return Core.PickedKinds.Folders(start, bytes.Length, items);
            }
            catch (Exception ex) when (ex is COMException || ex is OutOfMemoryException) { return -1; }
        }

        internal static string[] ReadHandle(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return Array.Empty<string>();
            var start = GlobalLock(handle);
            if (start == IntPtr.Zero) return Array.Empty<string>();
            try { return Decode(start, GlobalSize(handle).ToUInt64()); }
            finally { GlobalUnlock(handle); }
        }

        // Materialize delayed formats together. The worker can then verify the
        // clipboard generation without OLE rendering a second copy of the drop.
        internal static uint Capture(uint sequence, bool preview, out string[] paths, out bool move) =>
            Capture(sequence, preview, out paths, out move, out _);

        /// <summary>With how many of the paths are folders, as File Explorer says it (<see cref="Core.PickedKinds"/>), or -1.
        /// Without <paramref name="preview"/> the paths are read only of what was cut.</summary>
        internal static unsafe uint Capture(uint sequence, bool preview, out string[] paths, out bool move, out int folders)
        {
            // Clipboard history and sync clients can briefly hold the lock after a copy.
            // Check the generation under the lock even if we had to wait for it.
            for (int attempt = 0; !OpenClipboard(IntPtr.Zero); attempt++)
            {
                if (attempt == 10) throw new InvalidOperationException(Words.Get("The Windows clipboard is unavailable. Try copying again."));
                System.Threading.Thread.Sleep(20);
            }
            try
            {
                ExplorerPaste.Check(sequence);
                var files = GetClipboardData(15);
                if (files == IntPtr.Zero)
                    throw new InvalidOperationException(Words.Get("Copy or cut files or folders in File Explorer first."));
                uint format = RegisterClipboardFormat("Preferred DropEffect");
                var effect = format == 0 ? IntPtr.Zero : GetClipboardData(format);
                move = false;
                folders = -1;
                if (effect != IntPtr.Zero && GlobalSize(effect).ToUInt64() >= 4)
                {
                    var data = GlobalLock(effect);
                    if (data != IntPtr.Zero)
                    {
                        try { move = Marshal.ReadInt32(data) == (int)DragDropEffects.Move; }
                        finally { GlobalUnlock(effect); }
                    }
                }
                paths = preview || move ? ReadHandle(files) : null;
                uint kinds = preview && paths.Length > 0 ? RegisterClipboardFormat(Core.PickedKinds.Format) : 0;
                var list = kinds == 0 ? IntPtr.Zero : GetClipboardData(kinds);
                var entries = list == IntPtr.Zero ? IntPtr.Zero : GlobalLock(list);
                if (entries != IntPtr.Zero)
                {
                    try { folders = Core.PickedKinds.Folders((byte*)entries, (long)GlobalSize(list).ToUInt64(), paths.Length); }
                    finally { GlobalUnlock(list); }
                }
                return Core.ShellIntegration.GetClipboardSequenceNumber();
            }
            finally { CloseClipboard(); }
        }

        [DllImport("user32.dll")] internal static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] internal static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern uint RegisterClipboardFormat(string format);

        // Empty entries terminate the list. Accept zero padding, never another name after the end.
        static unsafe bool Finished(byte* tail, byte* end)
        {
            while (tail < end)
                if (*tail++ != 0) return false;
            return true;
        }

        // DROPFILES can contain padding between the header and names.
        // Never accept a partial list or silently substitute characters in an ANSI filename.
        internal static unsafe string[] Decode(IntPtr start, ulong size)
        {
            const int header = 20, limit = 32767;
            if (start == IntPtr.Zero || size < header || size > int.MaxValue) return Array.Empty<string>();
            int offset = Marshal.ReadInt32(start);
            bool wide = Marshal.ReadInt32(start, 16) != 0;
            if (offset < header || offset >= (int)size || (wide && offset % 2 != 0)) return Array.Empty<string>();
            var paths = new List<string>();
            var bytes = (byte*)start + offset;
            int length = (int)size - offset;
            if (wide)
            {
                var chars = (char*)bytes;
                length /= sizeof(char);
                for (int i = 0; i < length; i++)
                {
                    int first = i;
                    while (i < length && chars[i] != 0 && i - first < limit) i++;
                    if (i == length || chars[i] != 0) break;
                    if (i == first) return Finished((byte*)(chars + i), (byte*)start + (int)size) ? paths.ToArray() : Array.Empty<string>();
                    paths.Add(new string(chars, first, i - first));
                }
            }
            else
            {
                var ansi = Encoding.GetEncoding(0, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                for (int i = 0; i < length; i++)
                {
                    int first = i;
                    while (i < length && bytes[i] != 0 && i - first < limit * 4) i++;
                    if (i == length || bytes[i] != 0) break;
                    if (i == first) return Finished(bytes + i, bytes + length) ? paths.ToArray() : Array.Empty<string>();
                    string path;
                    try { path = ansi.GetString(bytes + first, i - first); }
                    catch (DecoderFallbackException) { break; }
                    if (path.Length == 0 || path.Length > limit || path.IndexOf('\0') >= 0) break;
                    paths.Add(path);
                }
            }
            return Array.Empty<string>();
        }
    }
}
