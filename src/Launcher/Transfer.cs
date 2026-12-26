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
                return Main(args[1..]);
            }
            catch { return 1; } // Do not let managed exceptions cross the native entry point.
        }
    }
}
