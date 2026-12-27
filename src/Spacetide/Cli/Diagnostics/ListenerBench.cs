using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Spacetide.UI;

namespace Spacetide.Cli
{
    /// <summary>
    /// What the File Explorer paste listener holds while it waits. Each start runs the listener's own start up to the
    /// point where it would watch Explorer (<see cref="ExplorerPaste"/> with its probe variable set), under a name of
    /// its own, so the user's own listener, Ctrl+V and File Explorer's registration are left alone. Its memory is read
    /// from outside once it has waited for the settle time; then it is asked to end as Settings asks a listener.
    /// With --before, an earlier build is started in turn with this one, on the same PC at the same time. With --ask,
    /// each start then asks Ask each time's question that many times, about a file of its own, on a desktop of the
    /// bench's own that is never shown: how long until the question is drawn, and the memory after each. With --warm,
    /// the question is prepared first, as files copied prepare it: how long that takes, and the memory after it.  With
    /// --wake, it is started as a paste starts it.  A listener that opened a window beside its question fails either way.
    /// </summary>
    static class ListenerBench
    {
        sealed class Sample
        {
            internal string Build;
            internal long Ready, Private, WorkingSet, Peak, Prepared = -1, Accepted, PreparedPrivate, PreparedWorkingSet;
            internal int Threads;
            internal bool Clr, Wpf, PreparedWpf, PreparedDirect3D;
            internal readonly List<Question> Questions = new List<Question>();
        }

        sealed class Question
        {
            internal long Drawn, Closed, Private, WorkingSet;
            internal bool Wpf, Direct3D;
        }

        internal static bool Run(StringBuilder sb, string exe, string before, int repeat, int settle, int ask, bool warm, bool wake)
        {
            exe = Path.GetFullPath(exe ?? ThisCopy());
            var builds = new List<(string Name, string Path)>();
            if (before != null) builds.Add(("before", Path.GetFullPath(before)));
            builds.Add((before != null ? "after" : "this", exe));
            foreach (var build in builds)
                if (!File.Exists(build.Path)) throw new FileNotFoundException("No program at " + build.Path);

            // A question is a window: it is asked on a desktop that nobody sees, never on the one in use.
            string desktopName = null;
            IntPtr desktop = IntPtr.Zero;
            if (ask > 0 || warm)
            {
                desktopName = "SpaceTideListenerBench-" + Guid.NewGuid().ToString("N");
                desktop = CreateDesktopW(desktopName, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero); // GENERIC_ALL
                if (desktop == IntPtr.Zero)
                    throw new IOException("Cannot make a desktop for the questions.", new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
            }
            try
            {
                sb.AppendLine($"The paste listener's memory once it waits: {repeat} starts of each build, read {settle} s after its window is there" +
                              (warm ? ", then once the question is prepared" : "") +
                              (ask > 0 ? $", then after each of {ask} questions" : "") + (warm || ask > 0 ? ", on a desktop of the bench's own" : ""));
                foreach (var build in builds) sb.AppendLine($"  {build.Name}: {build.Path}");
                sb.AppendLine("  run  build    ready ms  private MB  working set MB  peak private MB  threads  .NET  WPF");
                var samples = new List<Sample>();
                bool ok = true;
                for (int run = 1; run <= repeat; run++)
                    foreach (var build in builds)
                    {
                        Sample sample = null;
                        string problem = null;
                        // A thread of its own on the bench's desktop finds the listener's window there.
                        var worker = new Thread(() =>
                        {
                            try
                            {
                                if (desktop != IntPtr.Zero && !SetThreadDesktop(desktop)) throw new System.ComponentModel.Win32Exception();
                                sample = Start(build.Name, build.Path, settle, ask, warm, wake, desktopName, out problem);
                            }
                            catch (Exception ex) { problem = ex.GetBaseException().Message; }
                        });
                        worker.Start();
                        worker.Join();
                        if (sample == null)
                        {
                            sb.AppendLine($"  {run,3}  {build.Name,-7}  FAILED: {problem}");
                            ok = false;
                            continue;
                        }
                        samples.Add(sample);
                        sb.AppendLine($"  {run,3}  {build.Name,-7}  {sample.Ready,8}  {MB(sample.Private),10}  {MB(sample.WorkingSet),14}  {MB(sample.Peak),15}  {sample.Threads,7}  {Yes(sample.Clr),4}  {Yes(sample.Wpf),3}");
                        if (sample.Prepared >= 0)
                            sb.AppendLine($"       listener answered in {sample.Accepted} ms; prepared in {sample.Prepared} ms; then private {MB(sample.PreparedPrivate)} MB, working set {MB(sample.PreparedWorkingSet)} MB, " +
                                          $"WPF {Yes(sample.PreparedWpf)}, Direct3D {Yes(sample.PreparedDirect3D)}");
                        foreach (var q in sample.Questions)
                            sb.AppendLine($"       question {sample.Questions.IndexOf(q) + 1}: drawn in {q.Drawn} ms, closed in {q.Closed} ms; then private {MB(q.Private)} MB, " +
                                          $"working set {MB(q.WorkingSet)} MB, WPF {Yes(q.Wpf)}, Direct3D {Yes(q.Direct3D)}");
                        Thread.Sleep(500);
                    }
                foreach (var build in builds)
                {
                    var mine = samples.Where(s => s.Build == build.Name).ToList();
                    if (mine.Count == 0) continue;
                    sb.AppendLine($"  median {build.Name}: private {MB(Median(mine, s => s.Private))} MB, working set {MB(Median(mine, s => s.WorkingSet))} MB, " +
                                  $"peak private {MB(Median(mine, s => s.Peak))} MB, ready in {Median(mine, s => s.Ready)} ms ({mine.Count} starts)");
                    var prepared = mine.Where(s => s.Prepared >= 0).ToList();
                    if (prepared.Count > 0)
                        sb.AppendLine($"    listener answered in {Median(prepared, s => s.Accepted)} ms; prepared in {Median(prepared, s => s.Prepared)} ms, then private {MB(Median(prepared, s => s.PreparedPrivate))} MB, " +
                                      $"working set {MB(Median(prepared, s => s.PreparedWorkingSet))} MB ({prepared.Count} starts)");
                    for (int i = 0; i < ask; i++)
                    {
                        var asked = mine.Where(s => s.Questions.Count > i).Select(s => s.Questions[i]).ToList();
                        if (asked.Count == 0) continue;
                        sb.AppendLine($"    question {i + 1}: drawn in {Median(asked, q => q.Drawn)} ms, then private {MB(Median(asked, q => q.Private))} MB, " +
                                      $"working set {MB(Median(asked, q => q.WorkingSet))} MB ({asked.Count} starts)");
                    }
                }
                return ok;
            }
            finally
            {
                if (desktop != IntPtr.Zero) CloseDesktop(desktop);
            }
        }

        static string ThisCopy()
        {
            using var self = Process.GetCurrentProcess();
            return self.MainModule.FileName;
        }

        static Sample Start(string name, string exe, int settle, int ask, bool warm, bool wake, string desktop, out string problem)
        {
            problem = null;
            string folder = Path.Combine(Path.GetTempPath(), "SpaceTide-listener-probe-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(Path.Combine(folder, ExplorerPaste.ProbeFile), "The file the listener's question names.");
                string report = Path.Combine(folder, ExplorerPaste.ProbeReport);
                // The listener takes this process's environment, with the probe variable naming its folder.
                Environment.SetEnvironmentVariable(ExplorerPaste.ProbeVariable, folder);
                var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = desktop };
                var line = new StringBuilder("\"" + exe + "\" " + (wake ? ExplorerPaste.Wake : ExplorerPaste.Switch));
                string title = ExplorerPaste.WindowTitle(exe, true);
                var watch = Stopwatch.StartNew();
                if (!CreateProcessW(exe, line, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, null, ref startup, out var started))
                    throw new System.ComponentModel.Win32Exception();
                Environment.SetEnvironmentVariable(ExplorerPaste.ProbeVariable, null);
                CloseHandle(started.Thread);
                try
                {
                    using var listener = Process.GetProcessById(started.ProcessId);
                    IntPtr window = IntPtr.Zero;
                    while (watch.ElapsedMilliseconds < 30000 && !Ended(started.Process) &&
                           (window = FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, title)) == IntPtr.Zero)
                        Thread.Sleep(5);
                    long ready = watch.ElapsedMilliseconds;
                    if (window == IntPtr.Zero)
                    {
                        problem = Ended(started.Process) ? "ended with code " + ExitCode(started.Process) + " before it listened" : "no listener window after 30 s";
                        return null;
                    }
                    if (ExplorerPaste.ListenerWindow(exe, title) != window ||
                        ExplorerPaste.ListenerWindow(exe + ".other", title) != IntPtr.Zero)
                    {
                        problem = "listener window does not match its owning executable";
                        return null;
                    }
                    Thread.Sleep(settle * 1000);
                    if (Ended(started.Process))
                    {
                        problem = "ended with code " + ExitCode(started.Process) + " while it waited";
                        return null;
                    }
                    listener.Refresh();
                    var sample = new Sample
                    {
                        Build = name, Ready = ready, Private = listener.PrivateMemorySize64, WorkingSet = listener.WorkingSet64,
                        Peak = listener.PeakPagedMemorySize64, Threads = listener.Threads.Count
                    };
                    Modules(listener, out sample.Clr, out sample.Wpf, out _);
                    bool asynchronous = false;
                    if (warm)
                    {
                        // Older listeners block until WPF is ready. The new one answers
                        // at once, then keeps answering while preparation runs.
                        var preparing = Stopwatch.StartNew();
                        if (SendMessageTimeoutW(window, ExplorerPaste.ProbeWarm, IntPtr.Zero, IntPtr.Zero, 2, 30000, out var pending) == IntPtr.Zero)
                        {
                            problem = Ended(started.Process) ? "ended with code " + ExitCode(started.Process) + " while it prepared" : "not prepared after 30 s";
                            return null;
                        }
                        sample.Accepted = preparing.ElapsedMilliseconds;
                        asynchronous = pending != IntPtr.Zero;
                        while (pending != IntPtr.Zero)
                        {
                            if (preparing.ElapsedMilliseconds >= 30000 ||
                                SendMessageTimeoutW(window, ExplorerPaste.ProbeReady, IntPtr.Zero, IntPtr.Zero, 2, 1500, out var readyNow) == IntPtr.Zero)
                            {
                                problem = "listener stopped responding while preparing";
                                return null;
                            }
                            if (readyNow != IntPtr.Zero)
                            {
                                sample.Prepared = readyNow.ToInt32() - 1;
                                break;
                            }
                            Thread.Sleep(1);
                        }
                        if (!asynchronous) sample.Prepared = preparing.ElapsedMilliseconds;
                        Thread.Sleep(settle * 1000);
                        listener.Refresh();
                        sample.PreparedPrivate = listener.PrivateMemorySize64;
                        sample.PreparedWorkingSet = listener.WorkingSet64;
                        Modules(listener, out _, out sample.PreparedWpf, out sample.PreparedDirect3D);
                    }
                    for (int i = 1; i <= ask; i++)
                    {
                        PostMessage(window, ExplorerPaste.ProbeAsk, IntPtr.Zero, IntPtr.Zero);
                        string[] answers = Array.Empty<string>();
                        var asked = Stopwatch.StartNew();
                        while (asked.ElapsedMilliseconds < 30000 && !Ended(started.Process) && (answers = Answers(report)).Length < i)
                            Thread.Sleep(20);
                        if (answers.Length < i)
                        {
                            problem = Ended(started.Process) ? "ended with code " + ExitCode(started.Process) + " during question " + i : "question " + i + " not drawn after 30 s";
                            return null;
                        }
                        var times = answers[i - 1].Split(' ');
                        if (times.Length != 2 || !long.TryParse(times[0], out long drawn) || !long.TryParse(times[1], out long closed) || drawn < 0)
                        {
                            problem = "question " + i + ": " + answers[i - 1];
                            return null;
                        }
                        Thread.Sleep(settle * 1000);
                        listener.Refresh();
                        var question = new Question { Drawn = drawn, Closed = closed, Private = listener.PrivateMemorySize64, WorkingSet = listener.WorkingSet64 };
                        Modules(listener, out _, out question.Wpf, out question.Direct3D);
                        sample.Questions.Add(question);
                    }
                    // An install can stop an idle listener without removing the sign-in entry.
                    // Older listeners understand only the ordinary Settings command.
                    if (!asynchronous) PostMessage(window, ExplorerPaste.Quit, IntPtr.Zero, IntPtr.Zero);
                    else if (SendMessageTimeoutW(window, ExplorerPaste.StopForUpgrade, IntPtr.Zero, IntPtr.Zero, 2, 1500, out var idle) == IntPtr.Zero ||
                        idle == IntPtr.Zero)
                    {
                        problem = "idle listener refused to stop for an upgrade";
                        return null;
                    }
                    if (WaitForSingleObject(started.Process, 10000) != 0)
                    {
                        problem = "did not end when asked";
                        return null;
                    }
                    return sample;
                }
                finally
                {
                    if (!Ended(started.Process)) { TerminateProcess(started.Process, 1); WaitForSingleObject(started.Process, 5000); }
                    CloseHandle(started.Process);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable(ExplorerPaste.ProbeVariable, null);
                try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        static string[] Answers(string report)
        {
            try { return File.Exists(report) ? File.ReadAllLines(report) : Array.Empty<string>(); }
            catch (IOException) { return Array.Empty<string>(); } // still being written
        }

        static void Modules(Process process, out bool clr, out bool wpf, out bool direct3D)
        {
            clr = wpf = direct3D = false;
            process.Refresh();
            foreach (ProcessModule module in process.Modules)
            {
                string file = module.ModuleName;
                clr |= file.Equals("clr.dll", StringComparison.OrdinalIgnoreCase);
                wpf |= file.StartsWith("PresentationFramework", StringComparison.OrdinalIgnoreCase) ||
                       file.StartsWith("PresentationCore", StringComparison.OrdinalIgnoreCase) ||
                       file.StartsWith("WindowsBase", StringComparison.OrdinalIgnoreCase) ||
                       file.StartsWith("wpfgfx", StringComparison.OrdinalIgnoreCase);
                direct3D |= file.Equals("d3d9.dll", StringComparison.OrdinalIgnoreCase);
                module.Dispose();
            }
        }

        static bool Ended(IntPtr process) => WaitForSingleObject(process, 0) == 0;

        static uint ExitCode(IntPtr process) => GetExitCodeProcess(process, out uint code) ? code : uint.MaxValue;

        static long Median<T>(List<T> samples, Func<T, long> value)
        {
            var sorted = samples.Select(value).OrderBy(v => v).ToArray();
            return sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
        }

        static string MB(long bytes) => (bytes / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        static string Yes(bool value) => value ? "yes" : "no";

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct StartupInfo
        {
            public int Size;
            public string Reserved, Desktop, Title;
            public int X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
            public short Show, Reserved2;
            public IntPtr Reserved3, Input, Output, Error;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ProcessInformation { public IntPtr Process, Thread; public int ProcessId, ThreadId; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string name);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr window, int message, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(IntPtr desktop);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateProcessW(string application, StringBuilder commandLine, IntPtr processSecurity, IntPtr threadSecurity, bool inherit,
            uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInformation information);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out uint code);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    }
}
