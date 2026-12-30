using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Spacetide.Core
{
    /// <summary>What this PC is made of, in one line, for a speed that is shown to somebody else.</summary>
    internal static class ThisPc
    {
        /// <param name="say">translates "{0} memory" (null: English)</param>
        internal static string Text(Func<string, string> say = null)
        {
            string memory = GetPhysicallyInstalledSystemMemory(out long kilobytes) && kilobytes > 0
                ? string.Format(say == null ? "{0} memory" : say("{0} memory"), Math.Round(kilobytes / 1048576.0).ToString("N0") + " GB") : null;
            string windows = OsVersion.FriendlyName;      // "Windows 11 (build 26100)", with 24H2 between them
            if (Value(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion") is { Length: > 0 } version)
                windows = windows.Insert(windows.IndexOf(" (", StringComparison.Ordinal) is int at && at > 0 ? at : windows.Length, " " + version);
            return string.Join(", ", Array.FindAll(new[] { Processor, memory, windows }, part => !string.IsNullOrEmpty(part)));
        }

        static string Processor => Value(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString") is string name
            ? string.Join(" ", name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) : null;

        static string Value(string path, string name)
        {
            try
            {
                using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                using var key = machine.OpenSubKey(path);
                return key?.GetValue(name) as string;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is System.IO.IOException) { return null; }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetPhysicallyInstalledSystemMemory(out long kilobytes);
    }
}
