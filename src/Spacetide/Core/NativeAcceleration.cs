#if !NATIVE_PASTE
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Spacetide.Core
{
    // One optional, build-pinned desktop library. Explorer Paste links its routines directly.
    internal static class NativeAcceleration
    {
        static readonly IntPtr Module;
        internal static readonly int Width;
        delegate int Probe();

#if TESTS
        // MFT parsing and name search also run on x64 CPUs without AVX2.
        internal static readonly bool Expected;
        internal static bool HasExport(string name) =>
            Module != IntPtr.Zero && GetProcAddress(Module, name) != IntPtr.Zero;
#endif

        static NativeAcceleration()
        {
            // Windows 7 without the DLL search update lacks LOAD_LIBRARY_SEARCH_SYSTEM32.
            // Stay on the built-in code there, without relaxing the loader's search policy.
            if (!Environment.Is64BitProcess || GetProcAddress(GetModuleHandleW("kernel32.dll"), "AddDllDirectory") == IntPtr.Zero) return;
            try
            {
                var assembly = typeof(NativeAcceleration).Assembly;
                using var expected = assembly.GetManifestResourceStream("Hash.sha256");
                if (expected == null) return;
#if TESTS
                Expected = true;
#endif
                string path = Path.Combine(Path.GetDirectoryName(assembly.Location), "SpaceTide.Hash.dll");
                // Keep the file locked against replacement through loading. Never search the current
                // directory or PATH, even for the dependencies of the optional library.
                using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var sha = SHA256.Create();
                foreach (byte b in sha.ComputeHash(input)) if (expected.ReadByte() != b) return;
                if (expected.ReadByte() != -1) return;
                Module = LoadLibraryExW(path, IntPtr.Zero, 0x800); // LOAD_LIBRARY_SEARCH_SYSTEM32
                Width = Export<Probe>("HashWidth")?.Invoke() ?? 0;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is CryptographicException || ex is ArgumentException || ex is System.Security.SecurityException)
            {
                // The desktop can also run on its own.
            }
        }

        internal static T Export<T>(string name) where T : Delegate
        {
            if (Module == IntPtr.Zero) return null;
            IntPtr entry = GetProcAddress(Module, name);
            return entry == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(entry);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr LoadLibraryExW(string path, IntPtr reserved, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);
    }
}
#endif
