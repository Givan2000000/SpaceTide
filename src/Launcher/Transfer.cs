using System;
using System.Runtime.InteropServices;

namespace Spacetide
{
    internal static unsafe partial class App
    {
        [UnmanagedCallersOnly(EntryPoint = "TransferMain")]
        static int TransferMain()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                if (args.Length < 2) return 2;
                // Slicing the array directly pulls dynamic array creation into the native library.
                return Main(args.AsSpan(1).ToArray());
            }
            catch { return 1; } // Do not let managed exceptions cross the native entry point.
        }
    }
}
