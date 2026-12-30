using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;

namespace Spacetide.Cli
{
    // Only the private child belongs to this run. Reports and caller-owned files
    // beside it survive both a successful run and a failed assertion.
    [SuppressUnmanagedCodeSecurity]
    internal sealed class FixtureWorkspace : IDisposable
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        static extern bool CreateDirectoryW(string path, IntPtr security);

        readonly DirectoryInfo _scratch;
        internal string Folder { get; }

        // Simulated recovery must only pause writes in this test and its children. A caller can
        // still give several processes the same name to exercise a shared drive hold.
        internal static void IsolateDriveHolds()
        {
            const string name = "SPACETIDE_HOLDS";
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)))
                Environment.SetEnvironmentVariable(name, Guid.NewGuid().ToString("N") + "_");
        }

        internal FixtureWorkspace(string root, bool keep)
        {
            Folder = Path.GetFullPath(root);
            IsolateDriveHolds();
            if (keep) return;
            Folder = Path.Combine(Folder, "run-" + Guid.NewGuid().ToString("N"));
            _scratch = new DirectoryInfo(Folder);
            CheckParents(_scratch.Parent);
            if (!CreateDirectoryW(Folder, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        static void CheckParents(DirectoryInfo folder)
        {
            for (; folder != null; folder = folder.Parent)
            {
                folder.Refresh();
                if (!folder.Exists || (folder.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Expected a local test folder without links: " + folder.FullName);
            }
        }

        public void Dispose()
        {
            if (_scratch == null) return;
            CheckParents(_scratch);
            Remove(new DirectoryInfo(Core.Organize.Organizer.Long(_scratch.FullName)));   // (deeper than Windows' usual limit)
        }

        static void Remove(DirectoryInfo folder)
        {
            foreach (var item in folder.EnumerateFileSystemInfos())
            {
                // Cleanup fixtures deliberately create junctions. Unlink them without
                // visiting the target or changing its attributes.
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0) item.Delete();
                else if (item is DirectoryInfo child) Remove(child);
                else
                {
                    if ((item.Attributes & FileAttributes.ReadOnly) != 0) item.Attributes &= ~FileAttributes.ReadOnly;
                    item.Delete();
                }
            }
            folder.Delete();
        }
    }
}
