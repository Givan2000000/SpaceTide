using System;
using System.Diagnostics;
using Spacetide.Core;

namespace Spacetide
{
    internal static partial class App
    {
        public static string DataDir => AppData.Dir;
        public static bool Unattended { get; private set; }
        internal static void WriteCrash(string where, Exception error) => Trace.TraceError("{0}: {1}", where, error);
    }
}

namespace Spacetide.UI
{
    public sealed partial class Settings
    {
        public static Settings Current { get; } = new Settings();
        public static bool Disabled { get; set; }
    }
}
