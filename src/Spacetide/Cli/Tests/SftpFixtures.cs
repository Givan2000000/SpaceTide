using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using Spacetide.Core;
using Spacetide.UI.Views;
using Parcel = Spacetide.Core.SftpLine.Parcel;

namespace Spacetide.Cli
{
    /// <summary>
    /// Stands in for ssh.exe and for a server behind it, for the checks: this program itself, started with the arguments of ssh.exe.
    /// The server knows one person, "me", who starts in /home/me.
    /// </summary>
    static class SmallSftpServer
    {
        internal const string Password = "päss \"word\" 100% #1";
        // Its folder, the mark of its key, and after how many bytes of files the connection breaks (-1: never).
        const string Told = "SPACETIDE_TEST_SFTP";
        internal static readonly string Mark = "SHA256:" + new string('k', 43), OtherMark = "SHA256:" + new string('o', 43);

        internal static void Is(string home, string mark, int breaks = -1) => Environment.SetEnvironmentVariable(Told, home == null ? null : breaks + "|" + mark + "|" + home);

        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);

        static int No(string why)
        {
            var bytes = Encoding.UTF8.GetBytes(why + "\r\n");
            using var to = Console.OpenStandardError();
            to.Write(bytes, 0, bytes.Length);
            return 255;
        }

        /// <summary>Asks as ssh.exe does: another program, which writes the answer.</summary>
        static string Ask(string prompt)
        {
            using var asked = Process.Start(new ProcessStartInfo(Environment.GetEnvironmentVariable("SSH_ASKPASS"), "\"" + prompt + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 });
            string said = asked.StandardOutput.ReadToEnd();
            asked.WaitForExit();
            return asked.ExitCode == 0 ? said.TrimEnd('\n') : null;
        }

        internal static int Run(string[] args)
        {
            var told = Environment.GetEnvironmentVariable(Told).Split(new[] { '|' }, 3);
            string After(string name) => args[Array.IndexOf(args, name) + 1];
            string host = args[args.Length - 2], user = After("-l"), mark = told[1], known = SftpLine.KnownServers;
            if (host == "silent.test") return No("ssh: connect to host silent.test port 22: Connection timed out");
            var line = File.Exists(known) ? File.ReadAllLines(known).FirstOrDefault(one => one.StartsWith(host + " ")) : null;
            if (line != null && line != host + " " + mark) return No("@ WARNING: REMOTE HOST IDENTIFICATION HAS CHANGED! @\r\nThe fingerprint for the ED25519 key sent by the remote host is\r\n" + mark + ".\r\nHost key verification failed.");
            if (line == null)
            {
                if (Ask("The authenticity of host '" + host + "' can't be established.\nED25519 key fingerprint is " + mark + ".\nAre you sure you want to continue connecting (yes/no/[fingerprint])? ") != mark) return No("Host key verification failed.");
                File.AppendAllText(known, host + " " + mark + "\n");
            }
            if (Ask(user + "@" + host + "'s password: ") != Password) return No(user + "@" + host + ": Permission denied (publickey,password).");
            if (host == "code.test" && Ask("Verification code: ") == null) return No(user + "@" + host + ": Permission denied (keyboard-interactive).");
            if (host == "without.test") return No("subsystem request failed on channel 0");
            try { Serve(told[2], int.Parse(told[0])); }
            catch (Exception ex) { return No(ex.ToString()); }
            return No("Connection reset");
        }

        static void Serve(string home, int breaks)
        {
            // (they can be read ahead, which the streams of Console cannot do: they would wait forever)
            using var from = new BinaryReader(new FileStream(new SafeFileHandle(GetStdHandle(-10), false), FileAccess.Read, 1, true));
            using var to = new FileStream(new SafeFileHandle(GetStdHandle(-11), false), FileAccess.Write, 1, true);
            var open = new Dictionary<string, FileStream>();
            var listed = new Dictionary<string, Queue<FileSystemInfo[]>>();
            long passed = 0;
            int reads = 0;
            string Real(string path) => Path.Combine(home, path.Trim('/').Replace('/', '\\'));
            uint Number(byte[] bytes, int at) => (uint)(bytes[at] << 24 | bytes[at + 1] << 16 | bytes[at + 2] << 8 | bytes[at + 3]);
            // (one named so is a link, one so a device)
            static uint Kind(FileSystemInfo item, bool follow) => item.Name.StartsWith("link") && !follow ? 0xA000u : item.Name.StartsWith("device") ? 0x2000u : item is DirectoryInfo ? 0x4000u : 0x8000u;
            static Parcel About(Parcel said, FileSystemInfo item, bool follow)
            {
                uint time = (uint)new DateTimeOffset(item.LastWriteTimeUtc).ToUnixTimeSeconds();
                return said.Add(1u | 4 | 8 | 0x80000000).Add((item as FileInfo)?.Length ?? 0).Add(Kind(item, follow) | 0x1ED).Add(time).Add(time).Add(1u).Add("more@example.com").Add("anything");
            }
            FileSystemInfo Item(string path) => Directory.Exists(Real(path)) ? new DirectoryInfo(Real(path)) : File.Exists(Real(path)) ? new FileInfo(Real(path)) : throw new FileNotFoundException();
            static Parcel Status(uint code, string text = "") => new Parcel(101).Add(code).Add(text).Add("");
            bool Broken(int count) => breaks >= 0 && (passed += count) > breaks;
            while (true)
            {
                var head = from.ReadBytes(4);
                if (head.Length < 4) return;
                var bytes = from.ReadBytes((int)Number(head, 0));
                var asked = new Parcel(bytes, bytes.Length);
                uint id = Number(bytes, 1);
                Parcel said;
                try
                {
                    switch (asked.Kind)
                    {
                        case 1: said = new Parcel(2); break;
                        case 16: said = new Parcel(104).Add(1u).Add(asked.Text() == "." ? "/home/me" : "/").Add("").Add(0u); break;
                        case 17: said = About(new Parcel(105), Item(asked.Text()), follow: true); break;
                        case 7: said = About(new Parcel(105), Item(asked.Text()), follow: false); break;
                        case 11:
                            var folder = (DirectoryInfo)Item(asked.Text());
                            var parts = folder.GetFileSystemInfos().Select((item, i) => (item, i)).GroupBy(one => one.i / 7, one => one.item).Select(part => part.ToArray());
                            listed["list" + id] = new Queue<FileSystemInfo[]>(parts);
                            said = new Parcel(102).Add("list" + id);
                            break;
                        case 12:
                            var left = listed[asked.Text()];
                            if (left.Count == 0) { said = Status(1, "End of file"); break; }
                            var some = left.Dequeue();
                            said = new Parcel(104).Add((uint)some.Length + 1).Add("..").Add("..").Add(0u);
                            foreach (var item in some) About(said.Add(item.Name.Replace("_slash_", "\\")).Add("a line for people"), item, follow: false);
                            break;
                        case 3:
                            string path = Real(asked.Text());
                            uint how = asked.Number();
                            open["file" + id] = new FileStream(path, (how & 0x20) != 0 ? FileMode.CreateNew : (how & 8) != 0 ? FileMode.OpenOrCreate : FileMode.Open, (how & 2) != 0 ? FileAccess.Write : FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                            said = new Parcel(102).Add("file" + id);
                            break;
                        case 5:
                            var read = open[asked.Text()];
                            read.Position = asked.Long();
                            // (now and then it gives less than it was asked for)
                            var room = new byte[Math.Min((int)asked.Number(), ++reads % 5 == 0 ? 3000 : 32768)];
                            int got = read.Read(room, 0, room.Length);
                            if (Broken(got)) return;
                            said = got == 0 ? Status(1, "End of file") : new Parcel(103).Add(room.Take(got).ToArray());
                            break;
                        case 6:
                            var write = open[asked.Text()];
                            write.Position = asked.Long();
                            var piece = asked.Raw();
                            if (Broken(piece.Length)) return;
                            write.Write(piece, 0, piece.Length);
                            write.Flush();
                            said = Status(0);
                            break;
                        case 10:
                            var marked = open[asked.Text()];
                            asked.Number();
                            asked.Number();
                            File.SetLastWriteTimeUtc(marked.Name, DateTimeOffset.FromUnixTimeSeconds(asked.Number()).UtcDateTime);
                            said = Status(0);
                            break;
                        case 4:
                            string name = asked.Text();
                            if (open.TryGetValue(name, out var file)) file.Dispose();
                            said = Status(0);
                            break;
                        case 13: File.Delete(Item(asked.Text()).FullName); said = Status(0); break;
                        case 14:
                            string made = Real(asked.Text());
                            if (Directory.Exists(made)) { said = Status(4, "Failure"); break; }
                            Directory.CreateDirectory(made);
                            // (the connection ends before the answer has come)
                            if (made.EndsWith("unanswered")) return;
                            said = Status(0);
                            break;
                        default: said = Status(8, "Operation unsupported"); break;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { said = ex is FileNotFoundException or DirectoryNotFoundException ? Status(2, "No such file") : ex is IOException ? Status(4, "Failure") : Status(3, "Permission denied"); }
                said.Seal(asked.Kind == 1 ? 3 : id);
                to.Write(said.Bytes, 0, said.End);
            }
        }
    }

    /// <summary>The folders of an SFTP server: signing in, what is copied, and connections that break.</summary>
    static class SftpFixtures
    {
        internal static void Run(string dir, Action<bool, string> check)
        {
            string data = Environment.GetEnvironmentVariable("SPACETIDE_DATA"), windows = SftpLine.KnownToWindows, ssh = SftpLine.Program;
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Directory.CreateDirectory(Path.Combine(dir, "data")).FullName);
            (SftpLine.KnownToWindows, ServerFolder.Hurry) = ("~/none", 100);
            try { All(dir, check); }
            finally
            {
                (SftpLine.KnownToWindows, SftpLine.Program, ServerFolder.Hurry) = (windows, ssh, 1);
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", data);
                SmallSftpServer.Is(null, null);
            }
        }

        static string Why(Action work)
        {
            try { work(); return null; }
            catch (Exception ex) when (ex is IOException or OperationCanceledException) { return ex.Message; }
        }

        static void All(string dir, Action<bool, string> check)
        {
            string server = Path.Combine(dir, "server"), home = Path.Combine(server, "home", "me"), known = Path.Combine(AppData.Dir, SftpLine.KnownServers);
            string root = ServerFolder.RootFor(true, "small.test", 22, "me"), mine = root + @"\home\me";
            var random = new Random(8);
            void Put(string path, int size)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var bytes = new byte[size];
                random.NextBytes(bytes);
                File.WriteAllBytes(path, bytes);
                File.SetLastWriteTime(path, DateTime.Today.AddDays(-3).AddHours(9));
            }
            static Dictionary<string, string> Of(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(path => path.Substring(folder.Length + 1), path => File.GetLastWriteTime(path) + Convert.ToBase64String(File.ReadAllBytes(path)));
            static bool Same(Dictionary<string, string> one, Dictionary<string, string> other) => one.Count == other.Count && one.All(item => other.TryGetValue(item.Key, out string same) && same == item.Value);
            string New(string name) => Directory.CreateDirectory(Path.Combine(dir, name)).FullName;
            // In to it, with a yes to its key.
            string In(string at, string password = SmallSftpServer.Password)
            {
                var with = new SignIn { Password = password };
                ServerFolder.Login(at, with);
                try { return ServerFolder.Of(at).Home(); }
                catch (NewServerException ex) { with.Trusted = ex.Mark; }
                return ServerFolder.Of(at).Home();
            }

            Put(Path.Combine(home, "100% #1 ä 日本.bin"), 300000);
            for (int i = 0; i < 20; i++) Put(Path.Combine(home, "Set", "in " + i % 3, i + ".dat"), 1000 + i);
            Put(Path.Combine(home, "Set", "nothing.txt"), 0);
            Directory.CreateDirectory(Path.Combine(home, "Set", "empty"));
            Put(Path.Combine(home, "link to a folder", "in it.txt"), 10);
            Put(Path.Combine(home, "link to a file"), 11);
            Put(Path.Combine(home, "device"), 12);
            Put(Path.Combine(home, ".profile"), 13);

            // ---------------------------------------- signing in

            check(ServerFolder.Is(root) && ServerFolder.IsSftp(root) && FarFolder.FileOf(mine + @"\Set") == root && ServerFolder.Said(mine) == "sftp://small.test/home/me" && !ServerFolder.Is(@"\\small.test@SFTPx\me"), "a folder of an SFTP server is told from others: " + ServerFolder.Said(mine));
            foreach (var (typed, name, ftp, to) in new[]
            {
                ("example.com", "me", false, @"\\example.com@SFTP\me"), ("example.com:2222/a b/c", "me", false, @"\\example.com@SFTP2222\me\a b\c"), ("sftp://you@example.com/%23x/", "", true, @"\\example.com@SFTP\you\#x"),
                ("ftp://example.com", "", false, @"\\example.com@FTP\anonymous"), ("192.168.1.5:2121", "me", true, @"\\192.168.1.5@FTP2121\me"), ("example.com", "", false, @"\\example.com@SFTP\")
            })
            {
                var (at, folder) = ServerDialog.Meant(typed, name, "", ftp);
                check(at + folder == to, "an address is read: " + typed + " = " + at + folder);
            }
            ServerFolder.Login(root, new SignIn());
            SftpLine.Program = Path.Combine(dir, "none.exe");
            check(Why(() => ServerFolder.Of(root).Home())?.StartsWith("SFTP needs Windows' OpenSSH Client.") == true, "where Windows has no ssh.exe, it says how to get it");
            SftpLine.Program = Elevation.ExecutablePath;
            SmallSftpServer.Is(server, SmallSftpServer.Mark);
            var first = new SignIn { Password = SmallSftpServer.Password };
            ServerFolder.Login(root, first);
            NewServerException Asked() { try { ServerFolder.Of(root).Home(); return null; } catch (NewServerException ex) { return ex; } }
            var asked = Asked();
            check(asked?.Mark == SmallSftpServer.Mark && !asked.Changed && !File.Exists(known), "a server never met before is asked about, and not remembered before the yes");
            first.Trusted = SmallSftpServer.OtherMark;
            check(Asked()?.Mark == SmallSftpServer.Mark && !File.Exists(known), "a yes to another key does not count");
            first.Trusted = SmallSftpServer.Mark;
            check(ServerFolder.Of(root).Home() == mine && File.ReadAllText(known).Contains("small.test"), "after the yes one is in, and starts in the own folder");
            SmallSftpServer.Is(server, SmallSftpServer.OtherMark);
            File.AppendAllText(known, "small.test,192.0.2.7 before\nother.test keep\n");     // (the first as an older ssh.exe writes it)
            var next = new SignIn { Password = SmallSftpServer.Password };
            ServerFolder.Login(root, next);
            asked = Asked();
            check(asked?.Mark == SmallSftpServer.OtherMark && asked.Changed, "a server with another key than before is a warning of its own");
            next.Trusted = SmallSftpServer.OtherMark;
            check(ServerFolder.Of(root).Home() == mine && File.ReadAllText(known) == "other.test keep\r\nsmall.test " + SmallSftpServer.OtherMark + "\n", "after a yes the old key is forgotten, and only that one");
            const string wrong = "the server did not accept the name and password";
            check(Why(() => In(root, "wrong")) == wrong && Why(() => In(root, "")) == wrong, "a wrong password is said to be one");
            string Host(string name) => Why(() => In(ServerFolder.RootFor(true, name, 22, "me")));
            check(Host("code.test") == "the server asks for more than a password, which SpaceTide cannot answer", "a server that wants a code as well is said to be one");
            check(Host("without.test") == "this server has no SFTP" && Host("silent.test") == "the server did not answer", "and so is one without SFTP, and one that does not answer");
            string putty = Path.Combine(dir, "me.ppk");
            File.WriteAllText(putty, "PuTTY-User-Key-File-3: ssh-ed25519\r\n");
            ServerFolder.Login(root, new SignIn { Key = putty });
            check(Why(() => ServerFolder.Of(root).Home())?.StartsWith("This key is in PuTTY's own format.") == true, "a key in PuTTY's own format says what to do");
            string Key(string file)
            {
                ServerFolder.Login(root, new SignIn { Key = file });
                return Why(() => ServerFolder.Of(root).Home());
            }
            check(new[] { "a|b", @"C:\a:b", dir, Path.Combine(dir, "none") }.All(file => Key(file)?.Length > 0), "what is no key file is refused with a reason: " + Key("a|b"));

            // ---------------------------------------- what is there, and copies of it

            In(root);
            var items = ServerFolder.Of(mine).Contents(mine, new List<long>()).ToDictionary(item => item.Name);
            check(items.Count == 5 && !items.ContainsKey("device") && items["100% #1 ä 日本.bin"].Size == 300000 && DateTime.FromFileTime(items["Set"].Modified).Year > 2000, "its folders are listed, without devices: " + string.Join(", ", items.Keys));
            check(items["link to a folder"].Attributes == (Native.FILE_ATTRIBUTE_DIRECTORY | Native.FILE_ATTRIBUTE_REPARSE_POINT) && items["link to a file"].Attributes == 0 && items["link to a file"].Size == 11 && items[".profile"].Attributes == Native.FILE_ATTRIBUTE_HIDDEN, "a link shows as what it leads to, and a name with a dot in front as hidden");
            check(Why(() => ServerFolder.Of(mine + @"\none").Contents(mine + @"\none", new List<long>())) == "this item no longer exists", "a folder that is not there is said to be gone");
            string down = New("down");
            var paths = new[] { mine + @"\Set", mine + @"\100% #1 ä 日本.bin" };
            var far = FarFolder.Open(root, default);
            long told = 0;
            var failed = far.Unpack(paths, down, bytes => Interlocked.Add(ref told, bytes), default);
            var was = Of(home).Where(one => one.Key.StartsWith("Set") || one.Key.StartsWith("100")).ToDictionary(one => one.Key, one => one.Value);
            check(failed.Count == 0 && was.Count == 22 && Same(was, Of(down)) && told == far.SizeOf(paths) && Directory.Exists(Path.Combine(down, "Set", "empty")), "files come from it whole, with their times and empty folders: " + string.Join(", ", failed));
            string up = New("up");
            for (int i = 0; i < 10; i++) Put(Path.Combine(up, "Mine", "part " + i % 2, i + " #.txt"), 2000 + i);
            Put(Path.Combine(up, "100% #1 ä 日本.bin"), 70000);
            foreach (string number in new[] { "2", "3" })
            {
                var (not, made) = ServerFolder.Take(new[] { Path.Combine(up, "Mine"), Path.Combine(up, "100% #1 ä 日本.bin") }, mine, _ => { }, _ => { }, default);
                string folder = number == "2" ? "Mine" : "Mine (2)", file = "100% #1 ä 日本 (" + number + ").bin";
                check(not.Count == 0 && made.SequenceEqual(new[] { folder, file }) && Same(Of(Path.Combine(up, "Mine")), Of(Path.Combine(home, folder))) &&
                    File.ReadAllBytes(Path.Combine(up, "100% #1 ä 日本.bin")).SequenceEqual(File.ReadAllBytes(Path.Combine(home, file))), "files go to it whole, with their times, and get a number where the name is taken: " + string.Join(", ", made));
            }
            check(was.All(one => Of(home)[one.Key] == one.Value), "nothing that was there is changed");
            ServerFolder.MakeFolder(mine + @"\new");
            check(Directory.Exists(Path.Combine(home, "new")) && Why(() => ServerFolder.MakeFolder(mine + @"\new")) == "the server did not allow it", "a folder is made, but not where there is one");
            Put(Path.Combine(home, "Odd", "a_slash_b.txt"), 10);
            Put(Path.Combine(home, "Odd", "c.txt"), 10);
            failed = ServerFolder.Of(root).Unpack(new[] { mine + @"\Odd" }, New("odd"), _ => { }, default);
            check(failed.SequenceEqual(new[] { ("Odd", "the folder could not be read") }) && Directory.GetFiles(Path.Combine(dir, "odd", "Odd")).Select(Path.GetFileName).SequenceEqual(new[] { "c.txt" }), "a folder with a name that can be none here is named, and the rest of it comes: " + string.Join(", ", failed));

            // ---------------------------------------- connections that break

            int lines = SftpLine.Made;
            var tried = new SignIn { Password = "wrong", Trusted = SmallSftpServer.OtherMark };
            check(Why(() => ServerFolder.Of(root, default, tried).Home()) == "the server did not accept the name and password" && ServerFolder.Of(root).Home() == mine && SftpLine.Made == lines, "a wrong password that is tried leaves the connection that is in use");
            SftpLine.Leave(tried);
            lines = SftpLine.Made;
            ServerFolder.MakeFolder(mine + @"\unanswered");
            check(Directory.Exists(Path.Combine(home, "unanswered")) && SftpLine.Made == lines + 1, "a folder whose answer was lost with the connection is no error, and the next connection is made by itself");
            Put(Path.Combine(home, "Far", "large.bin"), 900000);
            for (int i = 0; i < 6; i++) Put(Path.Combine(home, "Far", i + ".bin"), 5000);
            SmallSftpServer.Is(server, SmallSftpServer.OtherMark, 200000);
            string Broken(Func<string> work)
            {
                In(root);
                lines = SftpLine.Made;
                string got = work();
                return got == null && SftpLine.Made - lines >= 4 ? null : (got ?? "") + " after " + (SftpLine.Made - lines) + " new connections";
            }
            string cut = Broken(() => string.Join(", ", ServerFolder.Of(root).Unpack(new[] { mine + @"\Far" }, New("cut"), _ => { }, default)) is { Length: > 0 } not ? not : null);
            check(cut == null && Same(Of(Path.Combine(home, "Far")), Of(Path.Combine(dir, "cut", "Far"))), "a copy goes on where its connection broke, again and again, and the files are whole " + cut);
            cut = Broken(() => string.Join(", ", ServerFolder.Take(new[] { Path.Combine(home, "Far") }, root, _ => { }, _ => { }, default).Failed) is { Length: > 0 } not ? not : null);
            check(cut == null && Same(Of(Path.Combine(home, "Far")), Of(Path.Combine(server, "Far"))), "and so does one to the server " + cut);
            SmallSftpServer.Is(server, SmallSftpServer.OtherMark, 0);
            In(root);
            failed = ServerFolder.Of(root).Unpack(new[] { mine + @"\link to a file" }, New("never"), _ => { }, default);
            check(failed.Count == 1 && Directory.GetFiles(Path.Combine(dir, "never")).Length == 0, "one that never comes is named in the end, and no half of it stays: " + string.Join(", ", failed));
            failed = ServerFolder.Take(new[] { Path.Combine(up, "Mine", "part 0", "0 #.txt") }, root, _ => { }, _ => { }, default).Failed;
            check(failed.Count == 1 && !File.Exists(Path.Combine(server, "0 #.txt")), "nor of one that never arrives: " + string.Join(", ", failed));
            SmallSftpServer.Is(server, SmallSftpServer.OtherMark);
            In(root);
            Put(Path.Combine(up, "large.bin"), 6 << 20);
            foreach (bool there in new[] { true, false })
            {
                using var stop = new CancellationTokenSource();
                string stopped = Why(() =>
                {
                    if (there) ServerFolder.Take(new[] { Path.Combine(up, "large.bin") }, root, _ => { }, _ => stop.Cancel(), stop.Token);
                    else ServerFolder.Of(root).Unpack(new[] { mine + @"\Far\large.bin" }, New("stopped"), _ => stop.Cancel(), stop.Token);
                });
                check(stopped != null && !File.Exists(there ? Path.Combine(server, "large.bin") : Path.Combine(dir, "stopped", "large.bin")), "stopped halfway " + (there ? "to" : "from") + " the server, no half stays: " + stopped);
            }
            ServerFolder.Logout(root);
        }
    }
}
