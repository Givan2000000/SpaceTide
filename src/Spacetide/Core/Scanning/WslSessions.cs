using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Scanning
{
    // One connection per distribution for the lifetime of the interactive app. The pipe is private to
    // this instance. Closing it releases only our process, even if the distribution was already running.
    internal sealed class WslSessions : IDisposable
    {
        internal static WslSessions Current;
        internal const string StartFirst = "Start {0} on Overview to access its files.";

        internal sealed class Connection
        {
            internal Func<bool> Alive;
            internal Action Release;
            internal bool StartedHere;
        }

        readonly Dictionary<string, Connection> _open = new Dictionary<string, Connection>(StringComparer.OrdinalIgnoreCase);
        readonly SemaphoreSlim _change = new SemaphoreSlim(1);
        readonly Func<string, CancellationToken, Task<Connection>> _connect;
        readonly Func<Task<string[]>> _running;
        readonly Func<string, Task<bool>> _terminate;
        bool _closed;

        internal WslSessions() : this(() => Task.Run(WslMount.Running), Connect, name => Task.Run(() => WslMount.Stop(name))) { }

        internal WslSessions(Func<Task<string[]>> running, Func<string, CancellationToken, Task<Connection>> connect, Func<string, Task<bool>> terminate)
            => (_running, _connect, _terminate) = (running, connect, terminate);

        internal bool InUse(string name)
        {
            lock (_open) return _open.TryGetValue(name, out var link) && link.Alive();
        }

        internal string[] StartedHere()
        {
            lock (_open) return _open.Where(p => p.Value.StartedHere && p.Value.Alive()).Select(p => p.Key).ToArray();
        }

        // Only the Start buttons in Overview may start a stopped distro. A scan, refresh or restored tab
        // can reuse a running one, but must never silently start one or take credit for another app's start.
        internal bool Available(string name, CancellationToken token = default) =>
            InUse(name) || OpenSession(name, start: false, token).GetAwaiter().GetResult() == null;

        // Call from a worker, before touching a network path. Windows can start a distro just to
        // check whether a folder exists, even for a saved path that is no longer in the picker.
        internal static bool CanRead(string path, bool existingOnly = false, CancellationToken token = default) => Current == null || !Wsl.ReadOnly(path) ||
            (Wsl.TryParse(path, out string name, out _) && (existingOnly ? Current.InUse(name) : Current.Available(name, token)));

        internal async Task<bool> Open(string name, bool start) =>
            await OpenSession(name, start).ConfigureAwait(false) == null;

        // A missing connection does not mean the distro was stopped. Only a successful
        // status query can tell a caller that it needs an explicit start on Overview.
        internal const string CannotOpen = "Could not open {0}";
        internal async Task<string> OpenSession(string name, bool start, CancellationToken token = default)
        {
            if (!WslMount.SafeName(name)) return CannotOpen;
            await _change.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (InUse(name)) return null;
                lock (_open) if (_closed) return CannotOpen;
                var running = await _running().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (running == null) return CannotOpen;
                bool active = running.Contains(name, StringComparer.OrdinalIgnoreCase);
                if (!active && !start) return StartFirst;
                Task<Connection> connecting;
                lock (_open)
                {
                    if (_closed) return CannotOpen;
                    connecting = _connect(name, token);
                }
                var link = await connecting.ConfigureAwait(false);
                if (link == null)
                {
                    token.ThrowIfCancellationRequested();
                    return CannotOpen;
                }
                link.StartedHere = !active;
                lock (_open)
                {
                    if (_closed || !link.Alive()) { link.Release(); return CannotOpen; }
                    if (_open.TryGetValue(name, out var previous)) previous.Release();
                    _open[name] = link;
                }
                return null;
            }
            finally { _change.Release(); }
        }

        // An earlier list of running distros can be stale by the time a menu probes the next
        // one. Serialize the actual probe with Stop and never run a command on a stopped distro.
        internal async Task<string> WhileRunning(string name, Func<Task<string>> command)
        {
            if (!WslMount.SafeName(name)) return null;
            await _change.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!InUse(name) && (await _running().ConfigureAwait(false))?.Contains(name, StringComparer.OrdinalIgnoreCase) != true) return null;
                Task<string> pending;
                lock (_open)
                {
                    if (_closed) return null;
                    pending = command();
                }
                return await pending.ConfigureAwait(false);
            }
            finally { _change.Release(); }
        }

        // Recheck after the warning. Once our process has gone, a new instance with the same name
        // belongs to somebody else and must never be stopped on exit.
        internal async Task<bool> Stop(string name, bool onExit)
        {
            if (!WslMount.SafeName(name)) return false;
            await _change.WaitAsync().ConfigureAwait(false);
            try
            {
                var running = await _running().ConfigureAwait(false);
                if (running == null) return false;
                if (!running.Contains(name, StringComparer.OrdinalIgnoreCase)) return true;
                lock (_open)
                {
                    if (_closed) return false;
                    if (onExit && (!_open.TryGetValue(name, out var ours) || !ours.StartedHere || !ours.Alive())) return true;
                }
                if (!await _terminate(name).ConfigureAwait(false)) return false;
                lock (_open)
                {
                    if (_open.TryGetValue(name, out var link)) link.Release();
                    _open.Remove(name);
                }
                return true;
            }
            finally { _change.Release(); }
        }

        public void Dispose()
        {
            lock (_open)
            {
                _closed = true;
                foreach (var link in _open.Values) link.Release();
                _open.Clear();
            }
        }

        // The pipe stays open for the life of the session. Writing to BaseStream bypasses
        // StandardInput's AutoFlush, so the small greeting can otherwise sit here until exit.
        internal static void SendHello(Stream input)
        {
            var hello = System.Text.Encoding.ASCII.GetBytes("SpaceTide\n");
            input.Write(hello, 0, hello.Length);
            input.Flush();
        }

        static Task<Connection> Connect(string name, CancellationToken token) => Task.Run(async () =>
        {
            if (token.IsCancellationRequested || !Wsl.Registered(name)) return null;
            Process child = null;
            void Release()
            {
                try { child.StandardInput.Close(); }
                catch (IOException) { }
                catch (InvalidOperationException) { }
                child.Dispose();
            }
            bool connected = false;
            try
            {
                // cat echoes one line to confirm the session is ready, then sleeps on stdin until EOF.
                // No shell, root, background daemon or writes to the Linux file system.
                var launch = new ProcessStartInfo(WslScanner.Executable, "-d " + name + " --exec /bin/cat")
                {
                    WorkingDirectory = Environment.SystemDirectory, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
                };
                launch.EnvironmentVariables["WSL_UTF8"] = "1";
                child = Process.Start(launch);
                if (child == null) return null;
                child.BeginErrorReadLine();
                SendHello(child.StandardInput.BaseStream);
                var reply = child.StandardOutput.ReadLineAsync();
                if (await Task.WhenAny(reply, Task.Delay(30000, token)) != reply || await reply != "SpaceTide" || child.HasExited) return null;
                connected = true;
                return new Connection { Alive = () => !child.HasExited, Release = Release };
            }
            catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException) { return null; }
            finally { if (child != null && !connected) Release(); }
        });
    }
}
