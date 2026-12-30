#if TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Spacetide.Core;

namespace Spacetide.Cli
{
    /// <summary>Unpacking an archive timed: SpaceTide, File Explorer (without its window) and the tar of Windows, in turn.</summary>
    static class UnpackBench
    {
        static List<(string Name, Action<string, string> Run)> Ways => new List<(string, Action<string, string>)>
        {
            ("SpaceTide", (from, to) =>
            {
                var far = FarFolder.Open(from, default);
                var top = far.Contents(from, new List<long>()).Select(item => from + "\\" + item.Name).ToArray();
                var failed = far.Unpack(top, to, _ => { }, default);
                if (failed.Count > 0) throw new IOException(failed[0].Name + ": " + failed[0].Why);
            }),
            ("Explorer", Explorer),
            ("tar", (from, to) => Program(Path.Combine(Environment.SystemDirectory, "tar.exe"), "-xf \"" + from + "\" -C \"" + to + "\"")),
        };

        static void Program(string program, string arguments)
        {
            using var run = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false, CreateNoWindow = true });
            run.WaitForExit();
            if (run.ExitCode != 0) throw new IOException(Path.GetFileName(program) + " exit code " + run.ExitCode);
        }

        internal static bool Run(StringBuilder report, string dir, string archives, string only, string also, int repeat, int settle, bool keep)
        {
            Directory.CreateDirectory(dir);
            var ways = Ways;
            // (name | program | arguments with {from} and {to})
            if (also != null) ways.AddRange(File.ReadAllLines(also).Select(line => line.Split('|')).Where(parts => parts.Length == 3).Select(parts =>
                (parts[0].Trim(), (Action<string, string>)((from, to) => Program(parts[1].Trim(), parts[2].Trim().Replace("{from}", from).Replace("{to}", to))))));
            if (only != null) ways = ways.Where(way => only.Split(',').Contains(way.Name, StringComparer.OrdinalIgnoreCase)).ToList();
            foreach (string from in archives.Split('|'))
            {
                var took = ways.ToDictionary(way => way.Name, way => new List<double>());
                var made = new List<string>();
                string all = null;
                for (int i = 0; i <= repeat; i++)       // (the first round is not counted: it finds everything cold)
                    foreach (var (name, run) in i % 2 == 0 ? ways : Enumerable.Reverse(ways))
                    {
                        string to = Path.Combine(dir, "out-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                        Directory.CreateDirectory(to);
                        made.Add(to);
                        Thread.Sleep(settle * 1000);
                        var watch = Stopwatch.StartNew();
                        try { run(from, to); }
                        catch (IOException ex) { report.AppendLine($"{name}: {ex.Message}"); continue; }
                        double ms = watch.Elapsed.TotalMilliseconds;
                        var files = new DirectoryInfo(to).GetFiles("*", SearchOption.AllDirectories);
                        string said = files.Length + " files, " + files.Sum(file => file.Length) + " bytes";
                        if ((all ??= said) != said) report.AppendLine($"{name} made {said}, not {all}");
                        if (i > 0) took[name].Add(ms);
                    }
                if (keep) continue;
                // (only now: a drive is slow for some seconds after much was deleted from it)
                foreach (string to in made) Directory.Delete(to, true);
                Thread.Sleep(settle * 5000);
                report.AppendLine($"{Path.GetFileName(from)}: {all}, {new FileInfo(from).Length} packed");
                foreach (var way in ways)
                {
                    var ms = took[way.Name].OrderBy(one => one).ToList();
                    if (ms.Count > 0) report.AppendLine($"  {way.Name,-12} {ms[ms.Count / 2],10:N1} ms   ({string.Join("  ", ms.Select(one => one.ToString("N1")))})");
                }
            }
            return true;
        }

        // ------------------------------------------------------------------ File Explorer

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr bind, ref Guid handler, ref Guid iid, out IntPtr made);
        }

        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            void Advise(IntPtr sink, out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage(IntPtr text);
            void SetProgressDialog(IntPtr dialog);
            void SetProperties(IntPtr properties);
            void SetOwnerWindow(IntPtr owner);
            void ApplyPropertiesToItem(IntPtr item);
            void ApplyPropertiesToItems(IntPtr items);
            void RenameItem(IntPtr item, IntPtr name, IntPtr sink);
            void RenameItems(IntPtr items, IntPtr name);
            void MoveItem(IntPtr item, IntPtr dest, IntPtr name, IntPtr sink);
            void MoveItems(IntPtr items, IntPtr dest);
            void CopyItem(IntPtr item, IntPtr dest, IntPtr name, IntPtr sink);
            void CopyItems(IntPtr items, IShellItem dest);
            void DeleteItem(IntPtr item, IntPtr sink);
            void DeleteItems(IntPtr items);
            void NewItem(IntPtr dest, uint attr, IntPtr name, IntPtr template, IntPtr sink);
            void PerformOperations();
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr bind, ref Guid iid, out IShellItem item);

        /// <summary>What dragging everything out of the ZIP file in File Explorer does.</summary>
        static void Explorer(string from, string to)
        {
            Exception failed = null;
            var thread = new Thread(() =>
            {
                try
                {
                    Guid item = typeof(IShellItem).GUID, all = new Guid("94f60519-2850-4924-aa5a-d15e84868039"), many = new Guid("70629033-e363-4a28-a567-0db78006e6d7");
                    SHCreateItemFromParsingName(from, IntPtr.Zero, ref item, out var zip);
                    SHCreateItemFromParsingName(to, IntPtr.Zero, ref item, out var folder);
                    zip.BindToHandler(IntPtr.Zero, ref all, ref many, out var items);
                    var work = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
                    work.SetOperationFlags(0x4 | 0x10 | 0x200 | 0x400);
                    work.CopyItems(items, folder);
                    work.PerformOperations();
                    Marshal.Release(items);
                    Marshal.ReleaseComObject(work);
                }
                catch (COMException ex) { failed = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failed != null) throw new IOException("File Explorer: " + failed.Message);
        }
    }
}
#endif
