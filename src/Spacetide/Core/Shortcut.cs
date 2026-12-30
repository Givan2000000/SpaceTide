using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;

namespace Spacetide.Core
{
    /// <summary>What a shortcut (.lnk) leads to, as it is written in it: nothing is looked for or asked.</summary>
    static class Shortcut
    {
        [ComImport, Guid("000214f9-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLink
        {
            [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, IntPtr found, int flags);
            void GetIDList();
            void SetIDList();
            void GetDescription();
            void SetDescription();
            void GetWorkingDirectory();
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
            void GetArguments();
            void SetArguments();
            void GetHotkey();
            void SetHotkey();
            void GetShowCmd();
            void SetShowCmd();
            void GetIconLocation();
            void SetIconLocation();
            void SetRelativePath();
            void Resolve();
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }

        [ComImport, Guid("00000109-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPersistStream
        {
            void GetClassID(out Guid id);
            [PreserveSig] int IsDirty();
            void Load(IStream stream);
            void Save(IStream stream, bool clear);
            void GetSizeMax(out long size);
        }

        [DllImport("shlwapi.dll", ExactSpelling = true)]
        static extern IStream SHCreateMemStream(IntPtr initial, uint size);

        [ComImport, Guid("00021401-0000-0000-c000-000000000046")]
        class ShellLink { }

        internal static bool Is(string path) => path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);

        /// <summary>Let Windows write the shortcut in memory. Saving it directly by name could replace an existing file.</summary>
        internal static unsafe long Create(string path, string target)
        {
            if (!Is(path) || !Path.IsPathRooted(target)) throw new ArgumentException();
            object link = null;
            IStream stream = null;
            try
            {
                link = new ShellLink();
                ((IShellLink)link).SetPath(target);
                ((IShellLink)link).SetWorkingDirectory(Path.GetDirectoryName(target));
                stream = SHCreateMemStream(IntPtr.Zero, 0);
                if (stream == null) throw new IOException();
                ((IPersistStream)link).Save(stream, true);
                long length = 0;
                stream.Seek(0, 2, (IntPtr)(&length));
                if (length <= 0 || length > int.MaxValue) throw new IOException();
                stream.Seek(0, 0, IntPtr.Zero);
                byte[] bytes = new byte[(int)length];
                int read = 0;
                stream.Read(bytes, bytes.Length, (IntPtr)(&read));
                if (read != bytes.Length) throw new IOException();
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                file.Write(bytes, 0, read);
                return read;
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException) { throw new IOException(ex.Message, ex); }
            finally
            {
                if (stream != null) Marshal.ReleaseComObject(stream);
                if (link != null) Marshal.ReleaseComObject(link);
            }
        }

        /// <summary>The full path of the file or folder; null for a shortcut to anything else, or one that cannot be read. Not for the UI thread.</summary>
        internal static string TargetOf(string shortcut)
        {
            string target = null;
            // (Windows' own reader of them wants a thread of this kind)
            var reader = new Thread(() =>
            {
                object link = null;
                try
                {
                    link = new ShellLink();
                    ((IPersistFile)link).Load(shortcut, 0);
                    var path = new StringBuilder(1024);
                    if (((IShellLink)link).GetPath(path, path.Capacity, IntPtr.Zero, 0) == 0 && path.Length > 2) target = path.ToString();
                }
                catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or InvalidCastException or ArgumentException) { }
                finally { if (link != null) Marshal.ReleaseComObject(link); }
            }) { IsBackground = true };
            reader.SetApartmentState(ApartmentState.STA);
            reader.Start();
            reader.Join();
            return target;
        }
    }
}
