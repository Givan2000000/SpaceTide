#if TESTS
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using Spacetide.Core;

namespace Spacetide.Cli
{
    /// <summary>
    /// --check-raised X:,Y: (administrator): what only shows with raised rights.  Drives made for tests - their label begins with
    /// TIDETEST, others are refused - get other names and their own back, and a program is started with the rights of the desktop
    /// both ways, as "Use this copy" does.  Without raised rights it checks that Windows says no and that this is told.
    /// </summary>
    static class RaisedCheck
    {
        const string Mine = "TIDETEST";

        internal static bool Run(StringBuilder sb, string drives, string folder)
        {
            bool all = true;
            void Check(bool ok, string what)
            {
                all &= ok;
                sb.AppendLine((ok ? "PASS " : "FAIL ") + what);
            }

            foreach (string drive in drives.Split(','))
            {
                string root = drive.Substring(0, 1) + @":\", was = new DriveInfo(root).VolumeLabel, system = new DriveInfo(root).DriveFormat;
                if (!was.StartsWith(Mine, StringComparison.Ordinal)) { Check(false, $"{root} is no test drive: left alone"); continue; }
                int most = DriveLabel.Most(system);
                foreach (string name in new[] { "Backup 2", "Fotos \u00FC", new string('m', most), "", "\u65E5\u672C" })
                {
                    int error = DriveLabel.Set(root, name);
                    string now = new DriveInfo(root).VolumeLabel;
                    if (!Elevation.IsAdministrator)
                        Check(error == 0 ? now == name : now == was && DriveLabel.Reason(error).Length > 0, $"{system}: \"{name}\" without raised rights: {(error == 0 ? "taken" : DriveLabel.Reason(error))}, the name is \"{now}\"");
                    else
                        // (FAT32 keeps names in capitals, in the letters of the PC's own code page)
                        Check(error == 0 && (system == "FAT32" ? string.Equals(now, name, StringComparison.OrdinalIgnoreCase) || name.Any(c => c > 127) : now == name),
                            $"{system}: \"{name}\" is the name \"{now}\"" + (error == 0 ? "" : ": " + DriveLabel.Reason(error)));
                }
                int tooLong = DriveLabel.Set(root, new string('m', most + 1));
                Check(tooLong != 0, $"{system}: {most + 1} letters are refused: {(tooLong == 0 ? "no" : DriveLabel.Reason(tooLong))}");
                DriveLabel.Set(root, was);
                Check(new DriveInfo(root).VolumeLabel == was, $"{system}: has its own name again");
            }

            string exe = Process.GetCurrentProcess().MainModule.FileName;
            foreach (string way in new[] { "StartFromDesktop", "StartWithDesktopRights" })
            {
                string report = Path.Combine(folder, way + ".txt");
                File.Delete(report);
                string problem = null;
                try { typeof(ShellOps).GetMethod(way, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { exe, $"--test-mft --out \"{report}\"", "" }); }
                catch (TargetInvocationException ex) when (ex.InnerException is Win32Exception refused) { problem = refused.Message; }
                for (int i = 0; i < 100 && problem == null && !File.Exists(report); i++) Thread.Sleep(200);
                Thread.Sleep(300);
                string told = File.Exists(report) ? File.ReadLines(report).First() : "";
                Check(told.Contains("administrator: False"), $"{way}: started without raised rights ({problem ?? told})");
            }
            sb.AppendLine(all ? "RAISED CHECK PASSED" : "RAISED CHECK FAILED");
            return all;
        }
    }
}
#endif
