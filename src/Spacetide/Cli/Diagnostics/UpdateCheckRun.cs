using System;
using System.Diagnostics;
using System.Text;
using Spacetide.Core;

namespace Spacetide.Cli
{
    /// <summary>
    /// --update-check: the question the app asks the website for a newer version, asked once here with what it costs:
    /// the time, the processor time and the memory it adds to the program, and what it found.  With --signed, how long
    /// reading a signed copy's signature takes (only reads that file).
    /// </summary>
    static class UpdateCheckRun
    {
        internal static bool Run(StringBuilder sb, string address, string app, string signed, int timeoutMs)
        {
            var me = Process.GetCurrentProcess();
            sb.AppendLine($"SpaceTide {typeof(UpdateCheckRun).Assembly.GetName().Version} asking {address} for the newest version of \"{app}\"");

            var sw = Stopwatch.StartNew();
            bool own = UpdateCheck.SignedProgram();
            sb.AppendLine($"this copy is {(own ? "" : "not ")}signed by {UpdateCheck.Publisher} ({sw.Elapsed.TotalMilliseconds:N1} ms): the app itself would {(own ? "" : "not ")}ask");
            if (!string.IsNullOrEmpty(signed))
            {
                sw.Restart();
                bool ours = UpdateCheck.SignedBy(signed, UpdateCheck.Publisher);
                double first = sw.Elapsed.TotalMilliseconds;
                sw.Restart();
                UpdateCheck.SignedBy(signed, UpdateCheck.Publisher);
                sb.AppendLine($"{signed}: {(ours ? "" : "not ")}signed by {UpdateCheck.Publisher}, told in {first:N1} ms (again: {sw.Elapsed.TotalMilliseconds:N1} ms)");
            }

            sw.Restart();
            bool online = UpdateCheck.Online();
            sb.AppendLine($"Windows says this PC is {(online ? "" : "not ")}connected to the internet ({sw.Elapsed.TotalMilliseconds:N1} ms): the app would {(online ? "" : "not ")}ask");

            me.Refresh();
            long privateBefore = me.PrivateMemorySize64;
            int modulesBefore = me.Modules.Count;
            var cpuBefore = me.TotalProcessorTime;
            sw.Restart();
            string text = UpdateCheck.Fetch(address, timeoutMs);
            double fetchMs = sw.Elapsed.TotalMilliseconds;
            me.Refresh();
            var cpu = me.TotalProcessorTime - cpuBefore;
            sb.AppendLine(text == null
                ? $"no version file: offline, no answer in {timeoutMs:N0} ms, not 200 OK, empty or longer than {UpdateCheck.MaxBytes:N0} bytes ({fetchMs:N0} ms)"
                : $"read {Encoding.UTF8.GetByteCount(text):N0} bytes in {fetchMs:N0} ms");
            sb.AppendLine($"cost: {cpu.TotalMilliseconds:N0} ms of processor time; private memory {(me.PrivateMemorySize64 - privateBefore) / 1048576.0:+0.0;-0.0} MB; " +
                          $"{me.Modules.Count - modulesBefore} more modules loaded");
            sw.Restart();
            string again = UpdateCheck.Fetch(address, timeoutMs);
            sb.AppendLine($"asked again: {(again == null ? "nothing" : again.Length + " characters")} in {sw.Elapsed.TotalMilliseconds:N0} ms");

            var found = UpdateCheck.Read(text, app);
            var running = typeof(UpdateCheckRun).Assembly.GetName().Version;
            sb.AppendLine(found == null ? $"no line for \"{app}\": nothing would be said"
                : $"newest {app}: {found.Version.ToString(3)}, page {found.Page}; offered to this copy ({running.ToString(3)}): {UpdateCheck.Offers(found, running, "")}");
            return true;
        }
    }
}
