using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security;

namespace Spacetide.Core
{
    /// <summary>The name a person gave a drive, which Windows calls its label: what it may be, and the only place that changes one.</summary>
    [SuppressUnmanagedCodeSecurity]
    internal static class DriveLabel
    {
        internal const int AccessDenied = 5;

        const string NotOnFat = "*?.,;:/\\|+=<>[]\"";

        internal static bool IsFat(string fileSystem) => fileSystem != null && (fileSystem.StartsWith("FAT", StringComparison.OrdinalIgnoreCase) || fileSystem.Equals("exFAT", StringComparison.OrdinalIgnoreCase));

        /// <summary>The most characters a name can have on this file system.</summary>
        internal static int Most(string fileSystem) => IsFat(fileSystem) ? 11 : 32;

        /// <summary>The first character this file system does not take in a name; none: null.</summary>
        internal static char? Unfit(string label, string fileSystem)
        {
            bool fat = IsFat(fileSystem) && !fileSystem.Equals("exFAT", StringComparison.OrdinalIgnoreCase);
            foreach (char c in label)
                if (c < ' ' || fat && NotOnFat.IndexOf(c) >= 0) return c;
            return null;
        }

        /// <summary>A drive of this PC with a letter. The name of a network drive is not its own, and a disc keeps the one it was made with.</summary>
        internal static bool CanChange(string root)
        {
            if (!VolumeInfo.IsLetterRoot(root)) return false;
#if TESTS
            if (InsteadForTest != null) return true;
#endif
            return Native.GetDriveTypeW(root) is 2 or 3 or 6;   // (removable, fixed, RAM)
        }

#if TESTS
        /// <summary>Checks and pictures: is asked in place of Windows, so that no drive ever gets another name.</summary>
        internal static Func<string, string, int> InsteadForTest;
#endif

        /// <summary>Asks Windows for another name; empty takes the name away. 0, or the number of the error.</summary>
        internal static int Set(string root, string label)
        {
#if TESTS
            if (InsteadForTest != null) return InsteadForTest(root, label);
#endif
            return SetVolumeLabelW(root.Substring(0, 1) + @":\", label.Length == 0 ? null : label) ? 0 : Math.Max(1, Marshal.GetLastWin32Error());
        }

        internal static string Reason(int error) => new Win32Exception(error).Message;

        /// <summary>A drive got another name here: its letter as a root, and the name. On the thread of the window.</summary>
        /// <param name="owner">Who wants to hear of it, for as long as it lives: being told keeps no page, and no scan in it, in memory.</param>
        internal static void Follow(object owner, Action<string, string> changed)
        {
            Kept.GetOrCreateValue(owner).Add(changed);
            Told.RemoveAll(one => !one.TryGetTarget(out _));
            Told.Add(new WeakReference<Action<string, string>>(changed));
        }

        static readonly ConditionalWeakTable<object, List<Action<string, string>>> Kept = new ConditionalWeakTable<object, List<Action<string, string>>>();
        static readonly List<WeakReference<Action<string, string>>> Told = new List<WeakReference<Action<string, string>>>();

        internal static void Tell(string root, string label)
        {
            foreach (var one in Told.ToArray())
                if (one.TryGetTarget(out var changed)) changed(root, label);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool SetVolumeLabelW(string root, string label);
    }
}
