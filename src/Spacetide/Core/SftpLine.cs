using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core
{
    /// <summary>The server was never met before, or not with this key: the person says whether this is it.</summary>
    internal sealed class NewServerException : IOException
    {
        /// <summary>The mark of its key, which its owner can compare.</summary>
        internal readonly string Mark;
        /// <summary>It had another one before.</summary>
        internal readonly bool Changed;
        internal NewServerException(string mark, bool changed) : base(changed ? "this may be a different server: its host key has changed" : "this server is not known yet") => (Mark, Changed) = (mark, changed);
    }

    /// <summary>
    /// The connection to an SFTP server.  Windows' own ssh.exe signs in, encrypts and keeps it alive; here are the requests (SFTP, version 3) that go
    /// through it, many at a time.  There is one for each server, for everything done there.
    /// </summary>
    internal sealed class SftpLine
    {
        internal const int Piece = 32 << 10;    // (as much as every server takes at once)
        const int Silence = 60000, Patience = 60000;
        const string Asking = "SPACETIDE_ASKS";
        static readonly Dictionary<SignIn, Task<SftpLine>> _lines = new Dictionary<SignIn, Task<SftpLine>>();
#if TESTS
        internal static string Program = ShellOps.SystemProgram(@"OpenSSH\ssh.exe"), KnownToWindows = "~/.ssh/known_hosts";
        internal static int Made;
#else
        static readonly string Program = ShellOps.SystemProgram(@"OpenSSH\ssh.exe");
        const string KnownToWindows = "~/.ssh/known_hosts";
#endif
        internal const string KnownServers = "known-servers.txt";

        readonly SignIn _with;
        readonly EventWaitHandle _ssh = new ManualResetEvent(false);    // (ssh.exe itself: set when it has ended)
        NamedPipeServerStream _to, _from;
        readonly Dictionary<uint, Reply> _open = new Dictionary<uint, Reply>();
        readonly BlockingCollection<Parcel> _going = new BlockingCollection<Parcel>();
        readonly ConcurrentBag<byte[]> _spare = new ConcurrentBag<byte[]>();
        readonly Reply _hello = new Reply();
        readonly long _asleep = Asleep();
        uint _last;
        int _ended;
        volatile bool _over;
        long _heard = Now();
        string _asked, _mark;           // what the server asked for, and the mark of its key where it is new
        bool _code;                     // it wants more than a password

        // ------------------------------------------------------------------ the one in use

        /// <summary>The connection to this server: the one there is, or a new one where there is none or it has ended.</summary>
        internal static SftpLine Of(SignIn with, string host, int port, string user, CancellationToken token)
        {
            Task<SftpLine> line;
            lock (_lines)
                if (!_lines.TryGetValue(with, out line) || line.IsFaulted || line.Status == TaskStatus.RanToCompletion && line.Result.Ended)
                    _lines[with] = line = Task.Factory.StartNew(() => new SftpLine(host, port, user, with), default, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            try { line.Wait(token); }
            catch (AggregateException ex) { ExceptionDispatchInfo.Capture(ex.InnerException).Throw(); }
            return line.Result;
        }

        internal static void Leave(SignIn with)
        {
            Task<SftpLine> line;
            lock (_lines)
            {
                if (!_lines.TryGetValue(with, out line)) return;
                _lines.Remove(with);
            }
            line.ContinueWith(one => one.Result.End(), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        // (a connection does not outlive the sleep of the PC, but nobody says so: it would be waited for in vain)
        bool Ended
        {
            get
            {
                if (!_over && Asleep() - _asleep > 5000) End();
                return _over;
            }
        }

        [DllImport("kernel32.dll")] static extern long GetTickCount64();
        [DllImport("kernel32.dll")] static extern bool QueryUnbiasedInterruptTime(out long time);
        static long Now() => GetTickCount64();
        static long Asleep() => QueryUnbiasedInterruptTime(out long awake) ? Now() - awake / 10000 : 0;

        // ------------------------------------------------------------------ signing in

        SftpLine(string host, int port, string user, SignIn with)
        {
            _with = with;
            if (!File.Exists(Program)) throw new IOException("SFTP needs Windows' OpenSSH Client. Add it in Windows Settings, under Optional features.");
            string key = with.Key;
            if (key.Length > 0)
            {
                if (key.EndsWith(".pub", StringComparison.OrdinalIgnoreCase) && File.Exists(key.Substring(0, key.Length - 4))) key = key.Substring(0, key.Length - 4);
                string first;
                try { using var read = new StreamReader(key); first = read.ReadLine(); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or ArgumentException or NotSupportedException) { throw new IOException(ex.Message); }
                if (first?.StartsWith("PuTTY-User-Key-File", StringComparison.Ordinal) == true)
                    throw new IOException("This key is in PuTTY's own format. Open it in PuTTYgen, choose Export OpenSSH key under Conversions, and use that file.");
            }
            host = host.Trim('[', ']');
            // (nothing in them may be read as something else than a name)
            if (host.Length == 0 || host[0] == '-' || (host + user + key).IndexOf('"') >= 0 || user.EndsWith("\\", StringComparison.Ordinal)) throw new IOException("the server did not answer");
            if (with.Trusted != null) Forget(port == 22 ? host : "[" + host + "]:" + port);
            string pipe = "SpaceTide.Asks." + Guid.NewGuid().ToString("N");
            string how = "\"" + Program + "\" -F none -s -p " + port + " -l \"" + user + "\"" +
                " -o ConnectTimeout=15 -o ServerAliveInterval=10 -o ServerAliveCountMax=3 -o StrictHostKeyChecking=ask -o CheckHostIP=no" +
                " -o \"UserKnownHostsFile=" + KnownServers + (with.Trusted == null ? " " + KnownToWindows : "") + "\" -o NumberOfPasswordPrompts=1" +
                (key.Length > 0 ? " -o IdentitiesOnly=yes -o PreferredAuthentications=publickey -o \"IdentityFile=\\\"" + key.Replace('\\', '/').Replace("%", "%%") + "\\\"\"" : " -o PreferredAuthentications=publickey,keyboard-interactive,password") +
                " " + host + " sftp";
            using var known = new CancellationTokenSource();
            var asks = Answer(pipe, known.Token);
            NamedPipeServerStream errors;
            try { errors = Start(how, pipe); }
            catch
            {
                known.Cancel();
                throw;
            }
            var says = new StreamReader(errors, Encoding.UTF8).ReadToEndAsync();
            new Thread(Listen) { IsBackground = true, Name = "SFTP in" }.Start();
            new Thread(Talk) { IsBackground = true, Name = "SFTP out" }.Start();
            try
            {
                var hi = new Parcel(1);
                hi.Seal(3);     // (its version, where others have their number)
                _going.Add(hi);
                var hello = Take(_hello, default);
                if (hello.Kind != 2) throw new LostException();
            }
            catch (LostException)
            {
                End();
                throw Why(says.Wait(2000) ? says.Result : "");
            }
            finally { known.Cancel(); }
            with.Trusted = null;    // (it is known now)
#if TESTS
            Interlocked.Increment(ref Made);
#endif
        }

        // ------------------------------------------------------------------ ssh.exe

        [StructLayout(LayoutKind.Sequential)]
        struct StartInfo
        {
            internal int Size;
            readonly IntPtr _reserved, _desktop, _title;
            readonly int _x, _y, _width, _height, _columns, _rows, _fill;
            internal int Flags;
            readonly int _show;
            readonly IntPtr _data;
            internal IntPtr In, Out, Error;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Started { internal IntPtr Process, Thread; readonly int _process, _thread; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern bool CreateProcessW(string program, StringBuilder command, IntPtr process, IntPtr thread, bool inherit, uint flags, byte[] environment, string folder, ref StartInfo how, out Started made);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetHandleInformation(SafeFileHandle handle, uint which, uint flags);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(SafeWaitHandle process, uint code);

        /// <summary>
        /// Starts ssh.exe, without a window, and gives what it says about errors.  It is started as Windows' own sftp.exe does that, with pipes that
        /// can be read and written ahead, and told so: from those of an ordinary start it takes 2 KB at a time, which is many times slower.
        /// </summary>
        NamedPipeServerStream Start(string command, string asks)
        {
            var theirs = new List<SafeFileHandle>();
            NamedPipeServerStream Pipe(PipeDirection way)
            {
                string name = "SpaceTide.Line." + Guid.NewGuid().ToString("N");
                var ours = new NamedPipeServerStream(name, way, 1, PipeTransmissionMode.Byte, PipeOptions.None, 1 << 18, 1 << 18, OnlyMe());
                var end = Native.CreateFileW(@"\\.\pipe\" + name, way == PipeDirection.Out ? 0x80000000 : 0x40000000, 0, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);   // (opened to read or to write; overlapped)
                theirs.Add(end);
                if (end.IsInvalid || !SetHandleInformation(end, 1, 1)) throw new IOException(new System.ComponentModel.Win32Exception().Message);
                ours.WaitForConnection();
                return ours;
            }
            // It asks for the password through a program, which is SpaceTide itself: it is on no command line and in no file.
            var environment = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (System.Collections.DictionaryEntry one in Environment.GetEnvironmentVariables()) environment[(string)one.Key] = (string)one.Value;
            (environment["SSH_ASKPASS"], environment["SSH_ASKPASS_REQUIRE"], environment["DISPLAY"], environment[Asking]) = (Elevation.ExecutablePath, "force", "SpaceTide", asks);
            // (the kind of the three pipes: up to version 9.5, and from then on)
            (environment["c28fc6f98a2c44abbbd89d6a3037d0d9_POSIX_FD_STATE"], environment["OPENSSH_STDIO_MODE"]) = (Convert.ToBase64String(new byte[] { 0, 0, 0, 0, 2, 2, 2, 0 }), "nonsock");
            try
            {
                (_to, _from) = (Pipe(PipeDirection.Out), Pipe(PipeDirection.In));
                var errors = Pipe(PipeDirection.In);
                var how = new StartInfo { Size = Marshal.SizeOf(typeof(StartInfo)), Flags = 0x100, In = theirs[0].DangerousGetHandle(), Out = theirs[1].DangerousGetHandle(), Error = theirs[2].DangerousGetHandle() };
                if (!CreateProcessW(Program, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, true, 0x08000400, Encoding.Unicode.GetBytes(string.Concat(environment.Select(one => one.Key + "=" + one.Value + "\0")) + "\0"),
                    Directory.CreateDirectory(AppData.Dir).FullName, ref how, out var made)) throw new IOException(new System.ComponentModel.Win32Exception().Message);
                Native.CloseHandle(made.Thread);
                _ssh.SafeWaitHandle = new SafeWaitHandle(made.Process, true);
                return errors;
            }
            finally { foreach (var end in theirs) end.Dispose(); }
        }

        /// <summary>Why it could not be made, from what ssh.exe says (which it does in English only).</summary>
        IOException Why(string says)
        {
            bool Says(string what) => says.IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0;
            if (_mark != null) return new NewServerException(_mark, false);
            if (Says("IDENTIFICATION HAS CHANGED") && Marked(says) is { } mark) return new NewServerException(mark, true);
            if (_code) return new IOException("the server asks for more than a password, which SpaceTide cannot answer");
            if (Says("UNPROTECTED PRIVATE KEY")) return new IOException("Other people on this PC can read this key file, so Windows does not use it. Move it into your own user folder.");
            if (Says("Permission denied") || Says("Too many authentication failures"))
                return new IOException(_with.Key.Length > 0 ? "the server did not accept the key, or the password of the key is wrong" : "the server did not accept the name and password");
            if (Says("subsystem request failed")) return new IOException("this server has no SFTP");
            string last = "";
            foreach (string line in says.Split('\n'))
                if (line.Trim().Length > 0) last = line.Trim();
            return last.StartsWith("Unable to negotiate", StringComparison.Ordinal) || last.StartsWith("Bad ", StringComparison.Ordinal) ? new IOException(last) : new LostException("the server did not answer", broke: false);
        }

        // ------------------------------------------------------------------ the password

        static PipeSecurity OnlyMe()
        {
            var rights = new PipeSecurity();
            using (var me = WindowsIdentity.GetCurrent()) rights.AddAccessRule(new PipeAccessRule(me.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            rights.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            return rights;
        }

        async Task Answer(string name, CancellationToken known)
        {
            var rights = OnlyMe();
            while (!known.IsCancellationRequested)
                try
                {
                    using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, rights);
                    await pipe.WaitForConnectionAsync(known).ConfigureAwait(false);
                    string answer = Answer(new BinaryReader(pipe, Encoding.UTF8, true).ReadString());
                    var write = new BinaryWriter(pipe, Encoding.UTF8, true);
                    write.Write(answer != null);
                    write.Write(answer ?? "");
                    pipe.WaitForPipeDrain();
                }
                catch (OperationCanceledException) { }
                catch (IOException) { }
        }

        /// <summary>The mark of a key in a text of ssh.exe.</summary>
        static string Marked(string text) => text.IndexOf("SHA256:", StringComparison.Ordinal) is var at && at < 0 ? null : text.Substring(at).Split(' ', '\r', '\n')[0].TrimEnd('.');

        /// <summary>The server is known by the key that was said yes to, and no longer by one it had before.</summary>
        static void Forget(string name)
        {
            string file = AppData.Sub(KnownServers);
            // (an older ssh.exe writes the address behind the name: "name,1.2.3.4 key")
            try { if (File.Exists(file)) File.WriteAllLines(file, File.ReadAllLines(file).Where(line => !line.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase) && !line.StartsWith(name + ",", StringComparison.OrdinalIgnoreCase)).ToArray()); }
            catch (UnauthorizedAccessException ex) { throw new IOException(ex.Message); }
        }

        /// <summary>What is said to ssh.exe when it asks; null to leave it at that.</summary>
        string Answer(string prompt)
        {
            if (prompt.Contains("authenticity") && Marked(prompt) is { } mark)
            {
                if (mark == _with.Trusted) return mark;
                _mark = mark;
                return "no";
            }
            // (one's own key, on this PC)
            if (prompt.StartsWith("Enter passphrase for", StringComparison.Ordinal)) return _with.Password;
            // The password is said once.  Asked for it again, it was wrong; asked for something else, that is a code or the like.
            if (_asked == null)
            {
                _asked = prompt;
                return _with.Password;
            }
            _code |= prompt != _asked && !prompt.EndsWith("'s password: ", StringComparison.Ordinal);
            return null;
        }

        /// <summary>Whether this program was started by ssh.exe to ask for the password: then with what to end.</summary>
        internal static int? Asks(string[] args, int first = 0) =>
            Environment.GetEnvironmentVariable(Asking) is { Length: > 0 } name ? Answer(name, args, first) : null;

        // Apart from the question, which every start asks: compiling this loads what pipes need.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Answer(string name, string[] args, int first)
        {
#if TESTS
            if (args.Length > first && args[first] == "-F") return Cli.SmallSftpServer.Run(args);
#endif
            try
            {
                using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Anonymous);
                pipe.Connect(10000);
                new BinaryWriter(pipe, Encoding.UTF8, true).Write(string.Join(" ", args, first, args.Length - first));
                var read = new BinaryReader(pipe, Encoding.UTF8, true);
                if (!read.ReadBoolean()) return 1;
                var answer = Encoding.UTF8.GetBytes(read.ReadString() + "\n");
                using var to = Console.OpenStandardOutput();
                to.Write(answer, 0, answer.Length);
                return 0;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { return 1; }
        }

        // ------------------------------------------------------------------ requests and answers

        /// <summary>One request, or what is left to read of an answer.</summary>
        internal sealed class Parcel
        {
            internal byte[] Bytes;
            internal int At, End;

            internal Parcel(byte kind, byte[] room = null)
            {
                Bytes = room ?? new byte[256];
                Bytes[4] = kind;
                End = 9;    // (its length, its kind and its number come first)
            }

            internal Parcel(byte[] bytes, int end) => (Bytes, End, At) = (bytes, end, 5);

            internal byte Kind => Bytes[0];

            void Room(int more)
            {
                if (End + more > Bytes.Length) Array.Resize(ref Bytes, Math.Max(End + more, Bytes.Length * 2));
            }

            static void Set(byte[] bytes, int at, uint value) => (bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]) = ((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);

            internal Parcel Add(uint value)
            {
                Room(4);
                Set(Bytes, End, value);
                End += 4;
                return this;
            }

            internal Parcel Add(long value) => Add((uint)(value >> 32)).Add((uint)value);
            internal Parcel Add(string text) => Add(Encoding.UTF8.GetBytes(text));

            internal Parcel Add(byte[] bytes)
            {
                Add((uint)bytes.Length);
                Room(bytes.Length);
                Buffer.BlockCopy(bytes, 0, Bytes, End, bytes.Length);
                End += bytes.Length;
                return this;
            }

            /// <summary>So many bytes were put in after the last number, which is their count.</summary>
            internal void Fill(int count)
            {
                Set(Bytes, End - 4, (uint)count);
                End += count;
            }

            internal void Seal(uint id)
            {
                Set(Bytes, 0, (uint)(End - 4));
                Set(Bytes, 5, id);
            }

            internal uint Number()
            {
                if (End - At < 4) throw new LostException();
                At += 4;
                return (uint)(Bytes[At - 4] << 24 | Bytes[At - 3] << 16 | Bytes[At - 2] << 8 | Bytes[At - 1]);
            }

            internal long Long() => (long)Number() << 32 | Number();

            /// <summary>How long the bytes are that come now, from <see cref="At"/>.</summary>
            internal int Count() => Number() is var count && count > End - At ? throw new LostException() : (int)count;

            internal void Skip()
            {
                int count = Count();
                At += count;
            }

            internal byte[] Raw()
            {
                var bytes = new byte[Count()];
                Buffer.BlockCopy(Bytes, At, bytes, 0, bytes.Length);
                At += bytes.Length;
                return bytes;
            }

            internal string Text() => Encoding.UTF8.GetString(Raw());
        }

        internal sealed class Reply
        {
            internal Parcel Parcel;
            internal bool Come;
            internal long Asked = Now();

            internal void Is(Parcel parcel)
            {
                lock (this)
                {
                    (Parcel, Come) = (parcel, true);
                    Monitor.PulseAll(this);
                }
            }
        }

        /// <summary>Room for a request with a piece of a file in it.</summary>
        internal byte[] Room() => _spare.TryTake(out var room) ? room : new byte[Piece + 1024];

        /// <summary>The answer has been read: its room serves the next one.</summary>
        internal void Spare(Parcel read)
        {
            if (read.Bytes.Length == Piece + 1024) _spare.Add(read.Bytes);
        }

        internal Reply Send(Parcel request)
        {
            var reply = new Reply();
            lock (_open)
            {
                if (_over) throw new LostException();
                request.Seal(++_last);
                _open.Add(_last, reply);
            }
            Go(request);
            return reply;
        }

        /// <summary>For what is done whether or not an answer comes.</summary>
        internal void Tell(Parcel request)
        {
            lock (_open) request.Seal(++_last);
            try { Go(request); }
            catch (LostException) { }
        }

        void Go(Parcel request)
        {
            try { _going.Add(request); }
            catch (InvalidOperationException) { throw new LostException(); }
        }

        /// <summary>Waits for the answer.  A no of the server is an error; its "that was all" is null, where that is expected.</summary>
        internal Parcel Take(Reply reply, CancellationToken token, bool ends = false)
        {
            lock (reply)
                while (!reply.Come)
                    if (!Monitor.Wait(reply, 100))
                    {
                        token.ThrowIfCancellationRequested();
                        long quiet = Now() - Math.Max(reply.Asked, Volatile.Read(ref _heard));
                        if (Ended || quiet > (reply == _hello ? Patience : Silence)) End();
                    }
            var parcel = reply.Parcel ?? throw new LostException();
            if (parcel.Kind != 101) return parcel;
            uint code = parcel.Number();
            if (code == 0) return parcel;
            if (code == 1 && ends) return null;
            string says = parcel.End > parcel.At ? parcel.Text().Trim() : "";
            throw code is 6 or 7 ? new LostException() : new IOException(code == 2 ? Organize.OrganizeRun.NoItem : code == 3 || says.Length == 0 || says == "Failure" ? "the server did not allow it" : says);
        }

        internal Parcel Ask(Parcel request, CancellationToken token) => Take(Send(request), token);

        void Listen()
        {
            try
            {
                using var from = new BufferedStream(_from, 1 << 16);
                bool Fill(byte[] to, int count)
                {
                    for (int at = 0, got; at < count; at += got)
                        if ((got = from.Read(to, at, count - at)) == 0) return false;
                    return true;
                }
                var head = new byte[4];
                bool first = true;
                while (Fill(head, 4))
                {
                    int size = head[0] << 24 | head[1] << 16 | head[2] << 8 | head[3];
                    if (size < 5 || size > 1 << 20) break;      // (not what an SFTP server says)
                    var bytes = size > 4096 && size <= Piece + 1024 ? Room() : new byte[size];
                    if (!Fill(bytes, size)) break;
                    Volatile.Write(ref _heard, Now());
                    var reply = _hello;
                    if (!first)
                    {
                        uint id = (uint)(bytes[1] << 24 | bytes[2] << 16 | bytes[3] << 8 | bytes[4]);
                        lock (_open)
                        {
                            if (!_open.TryGetValue(id, out reply)) continue;
                            _open.Remove(id);
                        }
                    }
                    first = false;
                    reply.Is(new Parcel(bytes, size));
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
            End();
        }

        void Talk()
        {
            try
            {
                using var to = _to;
                foreach (var one in _going.GetConsumingEnumerable())
                {
                    to.Write(one.Bytes, 0, one.End);
                    Spare(one);
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
            End();
        }

        void End()
        {
            if (Interlocked.Exchange(ref _ended, 1) != 0) return;
            var waiting = new List<Reply> { _hello };
            lock (_open)
            {
                _over = true;
                waiting.AddRange(_open.Values);
                _open.Clear();
            }
            foreach (var reply in waiting)
                if (!reply.Come) reply.Is(null);
            _going.CompleteAdding();
            // (it ends by itself where it was the one that gave up, and has said why)
            if (!_ssh.WaitOne(500)) TerminateProcess(_ssh.SafeWaitHandle, 1);
        }
    }
}
