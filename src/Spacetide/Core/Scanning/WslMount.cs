using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Spacetide.Core.Scanning
{
    // Distribution roots are for reading. Only a separate, uniquely mounted block device can be unmounted.
    internal sealed class WslMount
    {
        internal readonly string Distro, Folder, Device, Path;
        readonly string _record;

        internal WslMount(string distro) : this(distro, "", null, null) { }

        WslMount(string distro, string folder, string device, string record)
        {
            Distro = distro;
            Folder = folder;
            Device = device;
            Path = Wsl.BridgeRoot + distro + folder.Replace('/', '\\');
            _record = record;
        }

        internal bool Partition => _record != null;
        internal string Name => Partition ? Folder.Substring(Folder.LastIndexOf('/') + 1) : Distro;

        // The listing has escaped spaces and tabs. Compare the full original record (including mount ID,
        // device number and mount point) again after confirmation, in the namespace doing the unmount.
        internal static List<WslMount> Attached(string distro, string mounts)
        {
            var found = new List<WslMount>();
            if (!SafeName(distro) || string.IsNullOrEmpty(mounts)) return found;
            const string parent = "/mnt/wsl/";
            var rows = new List<(string Device, string At)>();
            foreach (string line in mounts.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = line.Split(' ');
                int end = Array.IndexOf(fields, "-");
                if (end < 6 || end + 3 >= fields.Length || !int.TryParse(fields[0], out _)) return new List<WslMount>();
                string at = WslScanner.Listing.Unescape(fields[4]), source = fields[end + 2];
                rows.Add((fields[2], at));
                if (fields[3] != "/" || !at.StartsWith(parent, StringComparison.Ordinal) ||
                    !source.StartsWith("/dev/sd", StringComparison.Ordinal) || source.Length < 8 ||
                    source[7] < 'a' || source[7] > 'z' || !source.Skip(8).All(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9') ||
                    fields[2].StartsWith("0:")) continue;
                string name = at.Substring(parent.Length);
                if (name.Length == 0 || name.EndsWith(".") || name.Trim() != name ||
                    name.StartsWith("docker", StringComparison.OrdinalIgnoreCase) || name.StartsWith("wsl", StringComparison.OrdinalIgnoreCase) ||
                    name.Any(c => !(char.IsLetterOrDigit(c) || " ._-".Contains(c)))) continue;
                found.Add(new WslMount(distro, at, source, line));
            }
            found.RemoveAll(m =>
            {
                string id = m._record.Split(' ')[2];
                return rows.Count(r => r.Device == id || string.Equals(r.At, m.Folder, StringComparison.OrdinalIgnoreCase)) != 1 ||
                    rows.Any(r => r.At.StartsWith(m.Folder + "/", StringComparison.Ordinal));
            });
            return found;
        }

        internal static bool SafeName(string name) => Wsl.IsName(name) && name[0] != '-' && name != "." && name != "..";

        internal static Task<List<WslMount>> Read() => Task.Run(ReadRunning);

        internal static async Task<string[]> Running()
        {
            string names = await Run("--list --running --quiet").ConfigureAwait(false);
            if (names == null) return null;
            var lines = names.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int count = 0;
            foreach (string line in lines)
            {
                string name = line.Trim();
                if (SafeName(name) && Wsl.Registered(name)) lines[count++] = name;
            }
            if (count != lines.Length) Array.Resize(ref lines, count);
            return lines;
        }

        internal static async Task<bool> Stop(string name) => SafeName(name) && Wsl.Registered(name) &&
            await Run("--terminate " + name).ConfigureAwait(false) != null;

        static async Task<List<WslMount>> ReadRunning()
        {
            var entries = new List<WslMount>();
            if (!Wsl.HasDistros) return entries;
            var running = await Running();
            if (running == null) return entries;
            foreach (string name in running)
            {
                var mounts = await IfRunning(name, "-d " + name + " --exec /bin/cat /proc/self/mountinfo");
                if (mounts == null) continue;
                entries.Add(new WslMount(name));
                entries.AddRange(Attached(name, mounts));
            }
            return entries;
        }

        internal bool Matches(WslMount other) => Partition && other != null && Distro == other.Distro && _record == other._record;

        static Task<string> IfRunning(string name, string args, string input = null) =>
            WslSessions.Current is { } sessions ? sessions.WhileRunning(name, () => Run(args, input)) : Run(args, input);

        internal Task<bool> Unmount() => Task.Run(() => Unmount(ReadRunning, (args, input) => IfRunning(Distro, args, input)));

        internal async Task<bool> Unmount(Func<Task<List<WslMount>>> read, Func<string, string, Task<string>> run)
        {
            if (!Partition || !SafeName(Distro) || !(await read()).Exists(Matches)) return false;
            // Keep the device attached. Never use wsl --unmount, terminate a distro, force or lazy-unmount.
            // The name is a single validated component. Read it as data, never as a command.
            string check = "cd / || exit 1\nset -f\n" +
                "IFS= read -r expected <<'END'\n" + _record + "\nEND\n" +
                "set -- $expected\ndev=$3\nat=$5\nfound=0\n" +
                "while IFS= read -r row; do\n" +
                "  if [ \"$row\" = \"$expected\" ]; then found=$((found+1)); continue; fi\n" +
                "  set -- $row\n  [ \"$3\" != \"$dev\" ] || exit 1\n" +
                "  case \"$5\" in \"$at\"|\"$at\"/*) exit 1;; esac\n" +
                "done < /proc/self/mountinfo\n" +
                "[ \"$found\" = 1 ] || exit 1\nexec /bin/umount -i --no-canonicalize -- '" + Folder + "'\n";
            return await run("-d " + Distro + " -u root --exec /bin/sh", check) != null;
        }

        static async Task<string> Run(string args, string input = null)
        {
            var start = new ProcessStartInfo
            {
                FileName = WslScanner.Executable, Arguments = args, WorkingDirectory = Environment.SystemDirectory,
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
            };
            start.EnvironmentVariables["WSL_UTF8"] = "1";
            try
            {
                using var process = Process.Start(start);
                if (process == null) return null;
                async Task<string> ReadAll()
                {
                    var output = process.StandardOutput.ReadToEndAsync();
                    var error = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
                    if (input != null)
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(input);
                        await process.StandardInput.BaseStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                    }
                    process.StandardInput.Close();
                    await Task.WhenAll(output, error).ConfigureAwait(false);
                    if (!process.WaitForExit(1000) || process.ExitCode != 0) return null;
                    return output.Result.Replace("\0", "").TrimStart('\uFEFF');
                }
                var task = ReadAll();
                if (await Task.WhenAny(task, Task.Delay(5000)).ConfigureAwait(false) == task) return await task.ConfigureAwait(false);
                if (!process.HasExited) process.Kill();
                return null;
            }
            catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException) { return null; }
        }
    }
}
