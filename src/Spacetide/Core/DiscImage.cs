using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core
{
    /// <summary>An ISO file, which Windows shows as a drive of its own until it is ejected.</summary>
    internal static class DiscImage
    {
        internal static bool Is(string path) => path.EndsWith(".iso", StringComparison.OrdinalIgnoreCase);

        /// <summary>Has Windows show it, if it does not yet, and returns the drive ("E:\").  Not for the window's own thread.</summary>
        internal static string Mount(string file)
        {
            try
            {
                var type = new StorageType { Device = 1, Vendor = new Guid("ec984aec-a0f9-47e9-901f-71415a66345b") };
                int said = OpenVirtualDisk(ref type, file, 0x000d0000, 0, IntPtr.Zero, out var image);
                if (said != 0) throw new IOException(new Win32Exception(said).Message);
                using (image)
                {
                    var at = new StringBuilder(260);
                    int size = at.Capacity * 2;
                    // (asked first: Windows would show the same file as a second drive.  Read only, and it stays after the handle is closed)
                    if (GetVirtualDiskPhysicalPath(image, ref size, at) != 0)
                    {
                        said = AttachVirtualDisk(image, IntPtr.Zero, 1 | 4, 0, IntPtr.Zero, IntPtr.Zero);
                        size = at.Capacity * 2;
                        if (said == 0) said = GetVirtualDiskPhysicalPath(image, ref size, at);
                        if (said != 0) throw new IOException(new Win32Exception(said).Message);
                    }
                    string device = @"\Device\" + at.ToString().Substring(4);
                    // (its letter comes a moment later)
                    for (int wait = 0; wait < 100; wait++, Thread.Sleep(50))
                        for (char letter = 'A'; letter <= 'Z'; letter++)
                        {
                            var name = new StringBuilder(260);
                            if (QueryDosDevice(letter + ":", name, name.Capacity) != 0 && string.Equals(name.ToString(), device, StringComparison.OrdinalIgnoreCase)) return letter + @":\";
                        }
                    return null;
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
        }

        struct StorageType { internal uint Device; internal Guid Vendor; }

        [DllImport("virtdisk.dll", CharSet = CharSet.Unicode)] static extern int OpenVirtualDisk(ref StorageType type, string path, uint access, int flags, IntPtr parameters, out SafeFileHandle image);
        [DllImport("virtdisk.dll")] static extern int AttachVirtualDisk(SafeFileHandle image, IntPtr security, int flags, int provider, IntPtr parameters, IntPtr overlapped);
        [DllImport("virtdisk.dll", CharSet = CharSet.Unicode)] static extern int GetVirtualDiskPhysicalPath(SafeFileHandle image, ref int bytes, StringBuilder path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int QueryDosDevice(string name, StringBuilder device, int chars);
    }
}
