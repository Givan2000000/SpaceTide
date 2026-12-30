using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>A small FTP server on this PC only, for the checks.  It knows one person, "me@home".</summary>
    sealed class SmallFtpServer : IDisposable
    {
        internal const string Password = "pass word#1";
        readonly TcpListener _door = new TcpListener(IPAddress.Loopback, 0);
        readonly string _home;
        internal readonly ConcurrentQueue<string> Asked = new ConcurrentQueue<string>();
        internal volatile string NoSecure = "500 not here";
        internal volatile string CutOff;      // half of what is asked of this file is sent, and the connection ends
        internal volatile bool GoesOn = true;  // it sends a file from the middle on
        internal volatile int Drops;          // so many uploads it breaks off, with the whole connection
        internal volatile bool NoSizes;       // it does not know how long a file is
        internal volatile Func<string, string> Lists;    // what it says is in this folder, or why it does not say; null for what there is
        internal volatile Func<string, string> Stores;   // what comes instead of taking a file
        internal readonly Dictionary<string, string> Called = new Dictionary<string, string>();   // files with another name there than on the drive
        readonly ConcurrentBag<TcpClient> _in = new ConcurrentBag<TcpClient>();

        internal SmallFtpServer(string home)
        {
            _home = home;
            _door.Start();
            new Thread(() =>
            {
                try { while (true) { var one = _door.AcceptTcpClient(); _in.Add(one); new Thread(() => { try { Serve(one); } catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException) { } }) { IsBackground = true }.Start(); } }
                catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { }
            }) { IsBackground = true }.Start();
        }

        internal string Root => ServerFolder.RootFor(false, "127.0.0.1", ((IPEndPoint)_door.LocalEndpoint).Port, "me@home");
        public void Dispose() => _door.Stop();

        /// <summary>All connections end, without a word.</summary>
        internal void Cut()
        {
            while (_in.TryTake(out var one)) one.Client?.Close(0);
        }

        void Serve(TcpClient one)
        {
            using var stream = one.GetStream();
            using var read = new StreamReader(stream, new UTF8Encoding(false));
            void Say(string text) { var bytes = Encoding.UTF8.GetBytes(text + "\r\n"); stream.Write(bytes, 0, bytes.Length); }
            string at = "/", user = null;
            bool known = false;
            TcpListener data = null;
            int rest = 0;
            string Full(string name) => name.StartsWith("/") ? name : at.TrimEnd('/') + "/" + name;
            string Real(string name) => Path.Combine(_home, string.Join("\\", Full(name).Trim('/').Split('/').Select(part => Called.FirstOrDefault(one => one.Value == part).Key ?? part)));
            void Send(Action<Stream> what)
            {
                Say("150 now");
                using (var line = data.AcceptTcpClient())
                using (var to = line.GetStream()) what(to);
                data.Stop();
            }
            Say("220 ready");
            for (string line; (line = read.ReadLine()) != null;)
            {
                Asked.Enqueue(line);
                var parts = line.Split(new[] { ' ' }, 2);
                string what = parts[0].ToUpperInvariant(), about = parts.Length > 1 ? parts[1] : "";
                if (what == "USER") { user = about; Say("331 password"); }
                else if (what == "PASS") Say((known = user == "me@home" && about == Password) ? "230 in" : "530 no");
                else if (what == "AUTH") Say(NoSecure);
                else if (what is "OPTS" or "TYPE" or "NOOP") Say("200 good");
                else if (what == "QUIT") { Say("221 bye"); return; }
                else if (!known) Say("530 sign in");
                else if (what == "PWD") Say("257 \"" + at + "\"");
                else if (what == "CWD")
                {
                    if (Directory.Exists(Real(about))) { at = Full(about); Say("250 there"); }
                    else Say("550 no such folder");
                }
                else if (what == "PASV")
                {
                    data = new TcpListener(IPAddress.Loopback, 0);
                    data.Start();
                    int port = ((IPEndPoint)data.LocalEndpoint).Port;
                    Say("227 (127,0,0,1," + (port >> 8) + "," + (port & 255) + ")");
                }
                else if (what == "REST") Say(GoesOn && int.TryParse(about, out rest) ? "350 from there" : "502 not here");
                else if (what == "LIST")
                {
                    var all = new DirectoryInfo(Real(about.StartsWith("-") ? "" : about)).GetFileSystemInfos().Select(item => FormattableString.Invariant(
                        $"{(item is DirectoryInfo ? "d" : "-")}rw-r--r-- 1 me us {(item as FileInfo)?.Length ?? 0} {item.LastWriteTime:MMM d HH:mm} {(Called.TryGetValue(item.Name, out string called) ? called : item.Name)}\r\n"));
                    string says = Lists?.Invoke(Path.GetFileName(at)) ?? string.Concat(all);
                    if (says.StartsWith("550")) { data.Stop(); Say(says); continue; }
                    Send(to => { var bytes = Encoding.UTF8.GetBytes(says); to.Write(bytes, 0, bytes.Length); });
                    Say("226 done");
                }
                else if (what == "SIZE") Say(NoSizes ? "502 not here" : File.Exists(Real(about)) ? "213 " + new FileInfo(Real(about)).Length : "550 no such file");
                else if (what == "RETR")
                {
                    if (!File.Exists(Real(about))) { data.Stop(); Say("550 no such file"); continue; }
                    var bytes = File.ReadAllBytes(Real(about)).Skip(rest).ToArray();
                    rest = 0;
                    Send(to => to.Write(bytes, 0, CutOff == Path.GetFileName(Real(about)) ? (bytes.Length + 1) / 2 : bytes.Length));
                    Say("226 done");
                }
                else if (what == "STOR")
                {
                    if (Stores?.Invoke(Real(about)) is { } instead) { data.Stop(); Say(instead); continue; }
                    bool drops = Drops > 0;
                    if (drops) Drops--;
                    Send(from =>
                    {
                        using var file = File.Create(Real(about));
                        if (drops) from.Read(new byte[500], 0, 500);
                        else from.CopyTo(file);
                    });
                    if (drops) return;
                    Say("226 done");
                }
                else if (what == "MKD" && !Directory.Exists(Real(about))) { Directory.CreateDirectory(Real(about)); Say("257 \"" + about + "\""); }
                else if (what == "DELE" && File.Exists(Real(about)))
                {
                    try { File.Delete(Real(about)); Say("250 gone"); }
                    catch (IOException) { Say("550 in use"); }
                }
                else Say("550 no");
            }
        }
    }

    /// <summary>ZIP files and servers as folders: what is in them, and what comes out of them.</summary>
    static class FarFolderFixtures
    {
        public static void Run(string dir, Action<bool, string> check)
        {
            Directory.CreateDirectory(dir);
            Details(Path.Combine(dir, "details"), check);
            Preview(Path.Combine(dir, "preview.zip"), check);
            Zip(Path.Combine(dir, "zip"), check);
            MadeUp(Path.Combine(dir, "made up"), check);
            Making(Path.Combine(dir, "making"), check);
            Links(Path.Combine(dir, "links"), check);
            Kept(check);
            Sizes(Path.Combine(dir, "sizes"), check);
            Directory.CreateDirectory(Path.Combine(dir, "archives"));
            Archives(Path.Combine(dir, "archives"), check);
            Lines(check);
            Server(Path.Combine(dir, "ftp"), check);
            SftpFixtures.Run(Path.Combine(dir, "sftp"), check);
        }

        /// <summary>Links are not followed into a new ZIP file, and nobody is left to believe they are in it.</summary>
        static void Links(string dir, Action<bool, string> check)
        {
            string from = Path.Combine(dir, "from"), elsewhere = Path.Combine(dir, "elsewhere"), zip = Path.Combine(dir, "made.zip");
            Directory.CreateDirectory(Path.Combine(from, "in"));
            Directory.CreateDirectory(elsewhere);
            File.WriteAllText(Path.Combine(from, "in", "file.txt"), "here");
            File.WriteAllText(Path.Combine(elsewhere, "secret.txt"), "there");
            string link = Path.Combine(from, "link");
            Fixtures.Junction(link, elsewhere);
            const string why = "A link to a folder is not copied.";
            try
            {
                var job = new ZipMaker(new[] { from }, default);
                check(job.Failed.SequenceEqual(new[] { ("link", why) }) && job.Found.All(one => !one.Name.Contains("link")), "a link in a folder is not in the ZIP file, and is named as left out: " + string.Join(", ", job.Failed));
                check(new ZipMaker(new[] { link }, default).Failed.SequenceEqual(new[] { ("link", why) }), "and so is one that was picked itself");
                job.Write(zip, _ => { }, default);
            }
            finally { Directory.Delete(link); }

            // Hindi and others have no code page of the first PCs.
            var usual = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("hi-IN");
                string to = Path.Combine(dir, "to");
                Directory.CreateDirectory(to);
                var archive = ZipFolder.Open(zip, default);
                check(archive.FoldersOnly(new[] { zip + @"\from" }) && !archive.FoldersOnly(new[] { zip + @"\from\in\file.txt" }),
                    "adding a folder from an archive needs no right to add loose files beside it");
                var failed = archive.Unpack(new[] { zip + @"\from" }, to, _ => { }, default);
                check(failed.Count == 0 && File.ReadAllText(Path.Combine(to, "from", "in", "file.txt")) == "here", "a ZIP file opens under a regional format without such a code page");
            }
            catch (Exception ex) { check(false, "a ZIP file opens under a regional format without such a code page: " + ex.Message); }
            finally { System.Globalization.CultureInfo.CurrentCulture = usual; }
        }

        /// <summary>A server allows names in which what parts the kept tabs stands.</summary>
        static void Kept(Action<bool, string> check)
        {
            foreach (string name in new[] { @"C:\100% ""0", @"\\ftp\a>b|c*d?e<f", "\"", "\"1\"\"5<", "two\nlines\r", "", null })
            {
                string written = Spacetide.UI.Controls.FilePanel.Written(name);
                check(Spacetide.UI.Controls.FilePanel.Written(written, back: true) == name && (written ?? "").IndexOfAny(new[] { '<', '>', '|', '*', '?', '\r', '\n' }) < 0,
                    "a folder is the same after it was kept with its tab: " + (name ?? "the drives").Replace("\n", " ").Replace("\r", " "));
            }
            const string plain = @"C:\Usual folder (1)";
            check(Spacetide.UI.Controls.FilePanel.Written(plain) == plain, "one of this PC is kept as it is");
        }

        static void Making(string dir, Action<bool, string> check)
        {
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "one"), missing = Path.Combine(dir, "missing");
            File.WriteAllBytes(file, new byte[1024 * 1024]);
            var job = new ZipMaker(new[] { file, missing }, default);
            check(job.Failed.Count == 1 && job.Failed[0].Name == "missing" && job.Bytes == 1024 * 1024,
                "ZIP reports a selection that disappeared before listing and counts only the remaining file");

            var pause = new WorkPause();
            using var stop = new CancellationTokenSource();
            int pieces = 0;
            bool stopped = false;
            try
            {
                WorkPause.Run(pause, () => job.Write(Path.Combine(dir, "paused.zip"), n =>
                {
                    if (++pieces != 1) return;
                    pause.Set(true);
                    stop.CancelAfter(150);
                }, stop.Token));
            }
            catch (OperationCanceledException) { stopped = stop.IsCancellationRequested; }
            finally { pause.Set(false); }
            check(stopped && pieces == 1, "Pause waits during a single file in a ZIP until Stop");

            using var last = new CancellationTokenSource();
            File.WriteAllText(file, "last");
            stopped = false;
            try { new ZipMaker(new[] { file }, default).Write(Path.Combine(dir, "last.zip"), n => last.Cancel(), last.Token); }
            catch (OperationCanceledException) { stopped = last.IsCancellationRequested; }
            check(stopped, "Stop as the final bytes are read cannot report a completed ZIP");
        }

        static string Why(Action work)
        {
            try { work(); return null; }
            catch (IOException ex) { return ex.Message; }
        }

        /// <summary>A ZIP file with these names just as they are, each holding its name.</summary>
        /// <param name="said">What the table says of a file instead: how it is packed, its size, its packed size and its place.</param>
        static unsafe byte[] Zipped(string[] names, Func<string, int> flags, Func<string, (int Method, long Size, long Packed, long At)?> said = null, string emptyFolder = null)
        {
            using var file = new MemoryStream();
            using var write = new BinaryWriter(file);
            var starts = new List<int>();
            void Head(string name, bool last, int at)
            {
                var text = Encoding.UTF8.GetBytes(name);
                int length = name == emptyFolder ? 0 : text.Length;
                uint check;
                fixed (byte* first = text) check = ZipFolder.Check(0, first, length);
                write.Write(last ? 0x02014b50 : 0x04034b50);
                if (last) write.Write((short)20);
                var other = last ? said?.Invoke(name) : null;
                foreach (int part in new[] { 20, 0x800 | flags(name), other?.Method ?? 0, 0, 0x5A21 }) write.Write((short)part);
                write.Write(check);
                write.Write(other == null ? length : -1);
                write.Write(other == null ? length : -1);
                write.Write((short)text.Length);
                write.Write((short)(other == null ? 0 : 28));
                if (last)
                {
                    write.Write(new byte[6]);
                    write.Write(name == emptyFolder ? Native.FILE_ATTRIBUTE_DIRECTORY : 0u);
                    write.Write(other == null ? at : -1);
                }
                write.Write(text);
                if (!(other is { } large)) return;
                write.Write((short)1);
                write.Write((short)24);
                foreach (long number in new[] { large.Size, large.Packed, large.At }) write.Write(number);
            }
            foreach (string name in names)
            {
                starts.Add((int)file.Position);
                Head(name, false, 0);
                if (name != emptyFolder) write.Write(Encoding.UTF8.GetBytes(name));
            }
            int table = (int)file.Position;
            for (int i = 0; i < names.Length; i++) Head(names[i], true, starts[i]);
            int size = (int)file.Position - table;
            write.Write(0x06054b50);
            write.Write(0);
            write.Write((short)names.Length);
            write.Write((short)names.Length);
            write.Write(size);
            write.Write(table);
            write.Write((short)0);
            write.Flush();
            return file.ToArray();
        }

        static void Details(string dir, Action<bool, string> check)
        {
            Directory.CreateDirectory(dir);
            check(ZipOut.ArchiveName(dir, ".gitignore", false) == ".gitignore.zip" &&
                ZipOut.ArchiveName(dir, "photo.jpg", false) == "photo.zip" && ZipOut.ArchiveName(dir, "set.1", true) == "set.1.zip" &&
                ZipOut.ArchiveName(@"C:\", null, false) == "C.zip", "ZIP names keep dotfiles and folder names and work at a drive root");
            string stem = new string('a', 250);
            string name = ZipOut.ArchiveName(dir, stem + "\U0001F600abc", true);
            File.WriteAllText(Core.Organize.Organizer.Long(Path.Combine(dir, name)), "taken");
            check(name == stem + ".zip" && FileTree.NameIn(ZipOut.Free(dir, name)) == stem.Substring(0, 247) + " (2).zip",
                "a ZIP name leaves room for the ending and a number without cutting an emoji");
            check(PackedFolder.Named("com\u00b2.bin/NUL .txt/CONIN$/ConOut$.log") == "_com\u00b2.bin\\_NUL .txt\\_CONIN$\\_ConOut$.log" &&
                PackedFolder.Named("COM10/console") == @"COM10\console", "archive names follow the same Windows device rules as Rename");

            var bytes = Zipped(new[] { "a.txt", "empty" }, _ => 0, emptyFolder: "empty");
            int end = bytes.Length - 22;
            bool Listed(string file, byte[] data)
            {
                string path = Path.Combine(dir, file);
                File.WriteAllBytes(path, data);
                var archive = FarFolder.Open(path, default);
                var items = archive.Contents(path, new List<long>());
                return items.Count == 2 && items[0].Name == "a.txt" && items[1].Name == "empty" &&
                    archive.Contents(path + @"\empty", new List<long>())?.Count == 0;
            }
            check(Listed("trailing.zip", bytes.Concat(new byte[4]).ToArray()), "extra bytes after a ZIP and a directory marked only by its attributes");
            var comment = new byte[48];
            BitConverter.GetBytes(0x06054b50).CopyTo(comment, 3);
            bytes[end + 20] = (byte)comment.Length;
            check(Listed("comment.zip", bytes.Concat(comment).ToArray()), "an end signature in the ZIP comment does not hide the contents");
            BitConverter.GetBytes(0x06054b50).CopyTo(comment, comment.Length - 22);
            check(Listed("empty end.zip", bytes.Concat(comment).ToArray()), "even a complete empty record at the end of the comment is ignored");
            check(Listed("prefix.zip", new byte[80].Concat(bytes).Concat(comment).ToArray()), "the table is still found after a self-extracting prefix");

            using var large = new MemoryStream();
            using var write = new BinaryWriter(large);
            write.Write(bytes, 0, end);
            write.Write(0x06064b50);
            write.Write(44L);
            write.Write(0x002d002d);
            write.Write(0L);
            write.Write(2L);
            write.Write(2L);
            write.Write((long)BitConverter.ToUInt32(bytes, end + 12));
            write.Write((long)BitConverter.ToUInt32(bytes, end + 16));
            write.Write(0x07064b50);
            write.Write(0);
            write.Write((long)end);
            write.Write(1);
            write.Write(bytes, end, 8);
            write.Write(Enumerable.Repeat((byte)255, 14).ToArray());
            write.Write(new byte[ushort.MaxValue]);
            check(Listed("long comment.zip", large.ToArray()), "a full-length comment leaves the ZIP64 locator in reach");

            string huge = Path.Combine(dir, "total.zip");
            File.WriteAllBytes(huge, Zipped(new[] { "x/a", "x/b" }, _ => 0, _ => (8, long.MaxValue - 1, 7, 0)));
            var held = new List<long>();
            var far = FarFolder.Open(huge, default);
            far.Contents(huge, held);
            check(held.Single() == long.MaxValue && held[0] == far.SizeOf(new[] { huge + @"\x" }), "the folder size shown cannot wrap around");
            if (PackedFolder.Is("a.rar"))
            {
                string rar = Path.Combine(dir, "one.part\u0661.rar");
                File.WriteAllBytes(rar, new byte[0]);
                check(Why(() => FarFolder.Open(rar, default))?.Contains("damaged") == true, "a non-ASCII digit in a RAR name cannot break volume numbering");
            }
        }

        static void Preview(string zip, Action<bool, string> check)
        {
            string path = zip + @"\one.txt";
            try
            {
                File.WriteAllBytes(zip, Zipped(new[] { "one.txt" }, _ => 0));
                var when = File.GetLastWriteTimeUtc(zip);
                string first = ZipOut.Real(path);
                check(File.ReadAllText(first) == "one.txt" && ZipOut.Real(path, 7) == first && ZipOut.Real(path, 6) == null,
                    "a cached preview still respects the size limit");
                File.WriteAllBytes(zip, Zipped(new[] { "./one.txt" }, _ => 0));
                File.SetLastWriteTimeUtc(zip, when);
                check(File.ReadAllText(ZipOut.Real(path)) == "./one.txt", "a replacement archive of another size can keep its date without keeping its old preview");

                // What a SpaceTide left that ended too early goes, but for what is open; what is in use, or of others, stays.
                string temp = Path.GetTempPath(), ending = "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string left = Path.Combine(temp, "SpaceTide-ZIP-" + int.MaxValue + ending), other = Path.Combine(temp, "SpaceTide-ZIP-notes" + ending);
                string used = Path.Combine(temp, "SpaceTide-ZIP-" + System.Diagnostics.Process.GetCurrentProcess().Id + ending);
                string deep = Core.Organize.Organizer.Long(Path.Combine(left, "1", new string('d', 120), new string('n', 120) + ".txt")), open = Path.Combine(left, "2", "open.txt");
                foreach (string file in new[] { deep, open, Path.Combine(other, "mine.txt"), Path.Combine(used, "1", "in use.txt") })
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.WriteAllText(file, "left");
                }
                File.SetAttributes(deep, FileAttributes.ReadOnly);
                string waiting = Path.Combine(left, System.Diagnostics.Process.GetCurrentProcess().Id + ".paste");
                File.WriteAllText(waiting, "");
                ZipOut.DropLeft();
                check(File.Exists(deep) && File.Exists(open), "a paste that has not opened its files yet keeps all of them when the first window ends");
                File.Delete(waiting);
                check(Core.Copy.CopyHistory.SourceOf(open) == "" && Core.Copy.CopyHistory.SourceOf(Path.Combine(other, "2", "open.txt")) != "",
                    "the action log leaves out a temporary source, but keeps a folder with a similar name");
                using (new FileStream(open, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    ZipOut.DropLeft();
                    check(!File.Exists(deep) && File.Exists(open), "a temporary copy that was left behind goes, one that is open in a program stays");
                }
                ZipOut.DropLeft();
                check(!Directory.Exists(left), "that one goes the next time");
                check(Directory.Exists(other) && Directory.Exists(used), "the copies of a SpaceTide that is running, and other folders, stay");
                Directory.Delete(other, true);
                Directory.Delete(used, true);
            }
            finally { ZipOut.Clear(); }
        }

        static void Zip(string dir, Action<bool, string> check)
        {
            Directory.CreateDirectory(dir);
            string zip = Path.Combine(dir, "odd.zip"), to = Path.Combine(dir, "out", "in"), again = Path.Combine(dir, "again");
            var names = new[] { "../../away.txt", "..\\away2.txt", "/rooted.txt", "C:/drive.txt", "good/a.txt", "good/con.txt", "good/dot.", "good/what?.txt", "good/locked.txt" };
            var bytes = Zipped(names, name => name.Contains("locked") ? 1 : 0);
            File.WriteAllBytes(zip, bytes);
            var far = FarFolder.Open(zip, default);
            var top = far.Contents(zip, new List<long>()).Select(item => item.Name).ToArray();
            check(top.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(new[] { "C_", "good", "rooted.txt" }), "odd names in a ZIP file are shown as they can be on a drive, and none that lead out of it: " + string.Join(", ", top));
            Directory.CreateDirectory(to);
            var failed = far.Unpack(top.Select(name => zip + "\\" + name).ToArray(), to, _ => { }, default);
            string[] Got(string of) => Directory.GetFiles(of, "*", SearchOption.AllDirectories).Where(path => path != zip).Select(path => path.Substring(dir.Length + 1)).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            check(Got(dir).Length == 6 && Got(dir).All(path => path.StartsWith(@"out\in\")) && File.ReadAllText(Path.Combine(to, "good", "a.txt")) == "good/a.txt", "and all of it stays in the folder it is unpacked to: " + string.Join(", ", Got(dir)));
            check(failed.Count == 1 && failed[0].Name == "locked.txt" && failed[0].Why.Contains("password"), "one with a password is named: " + string.Join(", ", failed));
            string cut = Path.Combine(dir, "cut.zip");
            File.WriteAllBytes(cut, bytes.Take(bytes.Length / 2).ToArray());
            check(Why(() => FarFolder.Open(cut, default)) != null, "a ZIP file that is not complete is refused");
            File.Delete(cut);
            // (another first letter in what "good/a.txt" holds)
            int at = Encoding.UTF8.GetString(bytes).IndexOf("good/a.txtgood/a.txt", StringComparison.Ordinal) + 10;
            bytes[at] ^= 1;
            File.WriteAllBytes(zip, bytes);
            Directory.CreateDirectory(again);
            failed = FarFolder.Open(zip, default).Unpack(new[] { zip + @"\good" }, again, _ => { }, default);
            check(failed.Any(one => one.Name == "a.txt" && one.Why.Contains("damaged")) && Got(again).Length == 3, "a damaged file is named, and nothing of it stays: " + string.Join(", ", Got(again)));
        }

        /// <summary>What the table of a ZIP file says of a file can be made up: a place far outside of it, or numbers that no file has.</summary>
        static void MadeUp(string dir, Action<bool, string> check)
        {
            string zip = Path.Combine(dir, "made up.zip"), to = Path.Combine(dir, "out");
            Directory.CreateDirectory(to);
            var names = new[] { "x/far.txt", "x/far too.txt", "x/none.txt", "x/none too.txt", "x/long.txt", "x/good.txt" };
            File.WriteAllBytes(zip, Zipped(names, name => 0, name => name switch
            {
                "x/far.txt" => (0, 9, 9, long.MaxValue - 5),
                "x/far too.txt" => (8, 5 << 20, 9, long.MaxValue - 40),
                "x/none.txt" => (8, 5 << 20, -4000, 0),
                "x/none too.txt" => (8, 300, long.MinValue, 0),
                "x/long.txt" => (8, 5 << 20, long.MaxValue - 100, 0),
                _ => null
            }));
            // (on a thread that ends with the program: unpacking such a file went on forever)
            List<(string Name, string Why)> failed = null;
            var work = new Thread(() => failed = FarFolder.Open(zip, default).Unpack(new[] { zip + @"\x" }, to, _ => { }, default)) { IsBackground = true };
            work.Start();
            bool ends = work.Join(20000);
            string whole = string.Join(", ", Directory.GetFiles(to, "*", SearchOption.AllDirectories).Select(Path.GetFileName));
            check(ends && failed.Count == 5 && failed.All(one => one.Why.Contains("damaged")) && whole == "good.txt",
                "files whose places in a ZIP file are made up are named as damaged, and the others come out: " + (ends ? string.Join(", ", failed) : "it does not end") + "; " + whole);
            if (!ends) return;
            string huge = Path.Combine(dir, "huge.zip");
            File.WriteAllBytes(huge, Zipped(new[] { "x/a.txt", "x/b.txt" }, name => 0, name => (8, long.MaxValue - 1, 7, 0)));
            var far = FarFolder.Open(huge, default);
            check(far.SizeOf(new[] { huge + @"\x" }) == long.MaxValue && Why(() => { if (far.Unpack(new[] { huge + @"\x" }, to, _ => { }, default).Count == 2) throw new IOException(); }) != null && !Directory.GetFiles(to, "?.txt", SearchOption.AllDirectories).Any(),
                "sizes that are more than a number holds stop nothing but these files");
        }

        /// <summary>Files of every size and kind packed and unpacked again, with the library and with what .NET has.</summary>
        static Random _random = new Random(5);

        static byte[] Made(int size, bool noise)
        {
            var bytes = new byte[size];
            if (noise) _random.NextBytes(bytes);
            else for (int i = 0; i < size; i++) bytes[i] = (byte)(_random.Next(9) == 0 ? _random.Next(256) : i > 40 ? bytes[i - 1 - _random.Next(1, 40)] : 'a' + i % 26);
            return bytes;
        }

        static unsafe void Sizes(string dir, Action<bool, string> check)
        {
            string from = Path.Combine(dir, "from"), zip = Path.Combine(dir, "sizes.zip");
            _random = new Random(11);
            void Put(string name, byte[] bytes)
            {
                string path = Path.Combine(from, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, bytes);
                File.SetLastWriteTimeUtc(path, new DateTime(2020, 5, 6, 7, 8, 10, DateTimeKind.Utc));
            }
            foreach (int size in new[] { 0, 1, 300, 65536, (1 << 20) - 1, 1 << 20, (1 << 20) + 1, 9 << 20 })
                foreach (bool noise in new[] { false, true }) Put(Path.Combine("a " + size, noise ? "noise" : "text"), Made(size, noise));
            Put(@"deep\er\and\deeper\ä ö.txt", Made(700, false));
            Put("same.bin", new byte[20 << 20]);
            for (int i = 0; i < 300; i++) Put(@"many\" + i + ".txt", Made(i * 7, false));
            Directory.CreateDirectory(Path.Combine(from, "empty", "in it"));
            File.SetAttributes(Path.Combine(from, "same.bin"), FileAttributes.Hidden);
            using (var file = File.Create(zip)) { }
            File.Delete(zip);
            new ZipMaker(new[] { from }, default).Write(zip, _ => { }, default);
            var mark = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");
            ZipFolder.Mark(zip, mark);
            Dictionary<string, FileInfo> Of(string folder) => new DirectoryInfo(folder).GetFiles("*", SearchOption.AllDirectories).ToDictionary(file => file.FullName.Substring(folder.Length));
            var there = Of(from);
            var library = ZipFolder._inflate;
            try
            {
                foreach (bool own in new[] { true, false })
                {
                    if (own && library == null) continue;
                    ZipFolder._inflate = own ? library : null;
                    string to = Path.Combine(dir, own ? "own" : "net"), says = own ? " (own library)" : " (.NET)";
                    Directory.CreateDirectory(to);
                    long told = 0;
                    var failed = ZipFolder.Open(zip, default).Unpack(new[] { zip + @"\from" }, to, bytes => Interlocked.Add(ref told, bytes), default);
                    var made = Of(Path.Combine(to, "from"));
                    check(failed.Count == 0 && made.Count == there.Count && told == there.Values.Sum(file => file.Length), $"all {there.Count} files come out of a ZIP file, and every byte is counted{says}: {made.Count}, {told}, " + string.Join(", ", failed));
                    var wrong = there.Where(one => !made.TryGetValue(one.Key, out var file) || !File.ReadAllBytes(file.FullName).SequenceEqual(File.ReadAllBytes(one.Value.FullName))).Select(one => one.Key).ToArray();
                    check(wrong.Length == 0, "each with its bytes, whatever its size" + says + ": " + string.Join(", ", wrong));
                    check(made.Values.All(file => Math.Abs((file.LastWriteTimeUtc - new DateTime(2020, 5, 6, 7, 8, 10)).TotalSeconds) <= 2), "each with its time" + says);
                    check(made.All(one => (one.Value.Attributes & FileAttributes.Hidden) != 0 == (one.Key == @"\same.bin")), "a hidden one stays hidden" + says);
                    check(Directory.Exists(Path.Combine(to, "from", "empty", "in it")), "an empty folder is there" + says);
                    bool marks = ZipFolder.Mark(zip, null) != null;     // (not on every drive)
                    check(made.Values.All(file => marks == (ZipFolder.Mark(file.FullName, null)?.SequenceEqual(mark) == true)), "and each says that it came from the internet, as the ZIP file does" + says);
                    // one bit of a large one, packed and not
                    var bytes = File.ReadAllBytes(zip);
                    foreach (string name in new[] { "from/a 9437184/text", "from/a 9437184/noise" })
                    {
                        int at = Find(bytes, Encoding.UTF8.GetBytes(name)) + name.Length + 5000000;
                        bytes[at] ^= 4;
                    }
                    string bad = Path.Combine(dir, own ? "bad.zip" : "bad2.zip"), rest = Path.Combine(dir, own ? "rest" : "rest2");
                    File.WriteAllBytes(bad, bytes);
                    Directory.CreateDirectory(rest);
                    failed = ZipFolder.Open(bad, default).Unpack(new[] { bad + @"\from" }, rest, _ => { }, default);
                    check(failed.Count == 2 && failed.All(one => one.Why.Contains("damaged")) && Of(Path.Combine(rest, "from")).Count == there.Count - 2, "large files that are damaged are named, and nothing of them stays" + says + ": " + string.Join(", ", failed));
                }
            }
            finally { ZipFolder._inflate = library; }
            if (library == null) return;
            // The library against .NET: the same bytes, or the same no, for packed bytes that were changed and cut.
            int taken = 0, refused = 0;
            var state = new byte[16384];
            for (int round = 0; round < 400; round++)
            {
                var text = Made(_random.Next(1, 70000), _random.Next(4) == 0);
                using var packed = new MemoryStream();
                using (var by = new System.IO.Compression.DeflateStream(packed, (System.IO.Compression.CompressionLevel)_random.Next(3), true)) by.Write(text, 0, text.Length);
                var bytes = packed.ToArray();
                if (round % 2 == 1) bytes[_random.Next(Math.Min(bytes.Length, _random.Next(3) == 0 ? 60 : bytes.Length))] ^= (byte)(1 << _random.Next(8));
                var net = new byte[text.Length];
                int got = 0;
                try
                {
                    using var by = new System.IO.Compression.DeflateStream(new MemoryStream(bytes), System.IO.Compression.CompressionMode.Decompress);
                    for (int more; got < net.Length && (more = by.Read(net, got, net.Length - got)) > 0; got += more) { }
                }
                catch (InvalidDataException) { got = -1; }
                var mine = new byte[text.Length + 64];
                int said;
                long length;
                Array.Clear(state, 0, 64);
                for (int i = text.Length; i < mine.Length; i++) mine[i] = 0xA5;
                fixed (byte* first = bytes, to = mine, own = state)
                {
                    byte* input = first, output = to;
                    said = library(own, ref input, first + bytes.Length, to, ref output, to + text.Length, 1);
                    length = output - to;
                }
                bool whole = length == text.Length;
                if (round % 2 == 0 ? !whole || !mine.Take(text.Length).SequenceEqual(text) : whole != (got == text.Length) || whole && !mine.Take(text.Length).SequenceEqual(net) || mine.Skip(text.Length).Any(b => b != 0xA5))
                {
                    check(false, "packed bytes are read as .NET reads them: round " + round + ", " + said + ", " + length + " and " + got + " of " + text.Length);
                    return;
                }
                if (whole) taken++; else refused++;
            }
            check(taken >= 200 && refused > 20, "packed bytes are read, or refused, as .NET does: " + taken + " and " + refused);
        }

        // ------------------------------------------------------------------ the archives Windows reads

        /// <summary>A 7z file with "one.txt" and "deep\\two.txt".</summary>
        internal const string Seven = "N3q8ryccAAPSCZnkmQAAAAAAAAAbAAAAAAAAAECrJ0QBABpvbmUgaW4gYSA3eiBmaWxldHdvLCBkZWVwZXIA4ADGAHJdAACBMweuD8/88GwP6+qcvwzdeyNli7JuZ6Hz1r+7NPhMW8ubk19CkX9wcYH0DFNt+gn1YxMlXMqXERfkMI2Z5/jqorUKHNgT3Y4jszotlu1jhVnpMofOnAAB0iv2Zmxff427uWgKz1RbCm9Hr5VvzAAAAAAXBh8BCXoABwsBAAEhIQEWDIDHCgGE803aAAA=";

        static void Archives(string dir, Action<bool, string> check)
        {
            if (!PackedFolder.Is("a.tar"))
            {
                check(!PackedFolder.Is("a.7z") && PackedFolder.Is("a.zip"), "this Windows reads no archives but ZIP files, and none is offered");
                return;
            }
            var named = new (string Name, string Without)[] { ("a.ZIP", "a"), ("b.tar.gz", "b"), ("c.d.7z", "c.d"), ("e.tgz", "e"), ("f.tar", "f"), ("g.rar", "g") };
            check(named.All(one => PackedFolder.Is(one.Name) && PackedFolder.WithoutEnding(one.Name) == one.Without) && !new[] { "a.gz", ".tar", ".zip", "tar.gz", "7z", "a.zipx", "a.tar.txt", "", "a." }.Any(PackedFolder.Is), "an archive is known by its name");

            // A TAR file, by hand: names as they come, a link, one that leads out, a large file.
            var large = Made(3_000_000, false);
            var tar = new MemoryStream();
            void Tar(string name, byte[] bytes, char kind = '0', string link = "")
            {
                var head = new byte[512];
                void Put(int at, string text) => Encoding.UTF8.GetBytes(text).CopyTo(head, at);
                Put(0, name); Put(100, "0000644"); Put(108, "0000000"); Put(116, "0000000");
                Put(124, Convert.ToString(bytes.Length, 8).PadLeft(11, '0')); Put(136, Convert.ToString(1600000000L, 8).PadLeft(11, '0'));
                Put(148, "        "); head[156] = (byte)kind; Put(157, link); Put(257, "ustar"); Put(263, "00");
                Put(148, Convert.ToString(head.Sum(one => one), 8).PadLeft(6, '0')); head[154] = 0;
                tar.Write(head, 0, 512);
                tar.Write(bytes, 0, bytes.Length);
                tar.Write(head = new byte[512], 0, (512 - bytes.Length % 512) % 512);
            }
            Tar("./here/\u00fcn\u00ef \u65e5\u672c.txt", Encoding.UTF8.GetBytes("unicode"));
            Tar("../away.txt", new byte[] { 1 });
            Tar("here/what?.txt", new byte[] { 2 });
            Tar("here/none.txt", new byte[0]);
            Tar("here/large.bin", large);
            Tar("here/link", new byte[0], '2', "C:/Windows/win.ini");
            for (int i = 0; i < 200; i++) Tar("here/many/" + i + ".txt", Encoding.ASCII.GetBytes("number " + i));
            Tar("here/nothing in it/", new byte[0], '5');
            tar.Write(new byte[1024], 0, 1024);

            string file = Path.Combine(dir, "a.tar.gz"), to = Path.Combine(dir, "unpacked");
            using (var by = new System.IO.Compression.GZipStream(File.Create(file), System.IO.Compression.CompressionMode.Compress)) by.Write(tar.ToArray(), 0, (int)tar.Length);
            ZipFolder.Mark(file, Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n"));
            check(PackedFolder.FileOf(file + @"\here\many") == file && PackedFolder.FileOf(dir + @"\none.tar") == null, "a path that leads into it is known");
            var archive = FarFolder.Open(file, default);
            var held = new List<long>();
            var top = archive.Contents(file, held);
            check(top.Count == 1 && top[0].Name == "here" && held[0] == 7 + 1 + large.Length + Enumerable.Range(0, 200).Sum(i => ("number " + i).Length), "a TAR file lists what is in it, and nothing that leads out of it: " + string.Join(", ", top.Select(one => one.Name)));
            long told = 0;
            Directory.CreateDirectory(to);
            var failed = archive.Unpack(new[] { file + @"\here" }, to, count => Interlocked.Add(ref told, count), default);
            string here = Path.Combine(to, "here");
            check(failed.Count == 1 && failed[0].Name == "link", "a link is named and not made: " + string.Join(", ", failed));
            check(told == held[0], "every byte is counted: " + told + " of " + held[0]);
            check(File.ReadAllText(Path.Combine(here, "\u00fcn\u00ef \u65e5\u672c.txt")) == "unicode" && File.Exists(Path.Combine(here, "what_.txt")) && new FileInfo(Path.Combine(here, "none.txt")).Length == 0 && Directory.Exists(Path.Combine(here, "nothing in it")),
                "names from Linux, an empty file and an empty folder come out as they are");
            check(File.ReadAllBytes(Path.Combine(here, "large.bin")).SequenceEqual(large), "a large file comes out whole");
            check(Enumerable.Range(0, 200).All(i => File.ReadAllText(Path.Combine(here, "many", i + ".txt")) == "number " + i), "and so do many small ones");
            check(File.GetLastWriteTimeUtc(Path.Combine(here, "large.bin")) == new DateTime(2020, 9, 13, 12, 26, 40, DateTimeKind.Utc) && ZipFolder.Mark(Path.Combine(here, "many", "7.txt"), null) != null, "with their time, and the mark that they came from the internet");
            check(!File.Exists(Path.Combine(dir, "away.txt")), "nothing is written beside the folder");
            string one = Path.Combine(dir, "single");
            Directory.CreateDirectory(one);
            check(archive.Unpack(new[] { file + @"\here\many\7.txt" }, one, _ => { }, default).Count == 0 && Directory.GetFileSystemEntries(one).Single() is var alone && File.ReadAllText(alone) == "number 7", "one file of it comes out alone");
            using (var stop = new CancellationTokenSource())
            {
                string halt = Path.Combine(dir, "halted");
                Directory.CreateDirectory(halt);
                bool stopped = false;
                try { archive.Unpack(new[] { file + @"\here" }, halt, _ => stop.Cancel(), stop.Token); }
                catch (OperationCanceledException) { stopped = true; }
                check(stopped, "it can be stopped");
            }

            string Why(string name, byte[] bytes)
            {
                File.WriteAllBytes(Path.Combine(dir, name), bytes);
                try { FarFolder.Open(Path.Combine(dir, name), default); return null; }
                catch (IOException ex) { return ex.Message; }
            }
            var whole = File.ReadAllBytes(file);
            check(new[] { Why("cut.tar.gz", whole.Take(whole.Length / 2).ToArray()), Why("no.7z", Encoding.ASCII.GetBytes("hello")), Why("empty.rar", new byte[0]), Why("no.tar", new byte[] { 9 }) }.All(why => why?.Contains("damaged") == true), "one that is cut, and files that are none, are refused");

            // A RAR 5 file, by hand; the last file of it has a password.
            static byte[] V(long number)
            {
                var bytes = new List<byte>();
                for (; number > 127; number >>= 7) bytes.Add((byte)(number | 128));
                bytes.Add((byte)number);
                return bytes.ToArray();
            }
            static byte[] Joined(params byte[][] all) => all.SelectMany(part => part).ToArray();
            static unsafe byte[] Sum(byte[] bytes) { fixed (byte* first = bytes) return BitConverter.GetBytes(ZipFolder.Check(0, first, bytes.Length)); }
            static byte[] Block(int kind, byte[] body, byte[] data, byte[] extra)
            {
                var head = Joined(V(kind), V((extra.Length > 0 ? 1 : 0) | (data.Length > 0 ? 2 : 0)), extra.Length > 0 ? V(extra.Length) : extra, data.Length > 0 ? V(data.Length) : data, body, extra);
                head = Joined(V(head.Length), head);
                return Joined(Sum(head), head, data);
            }
            static byte[] Rar(string name, string text, bool locked = false)
            {
                byte[] data = Encoding.UTF8.GetBytes(text), called = Encoding.UTF8.GetBytes(name), key = Joined(V(1), V(0), V(0), new byte[] { 15 }, new byte[32]);
                return Block(2, Joined(V(6), V(data.Length), V(0x20), BitConverter.GetBytes(1600000000), Sum(data), V(0), V(0), V(called.Length), called), data, locked ? Joined(V(key.Length), key) : new byte[0]);
            }
            var none = new byte[0];
            byte[] mark = { 0x52, 0x61, 0x72, 0x21, 0x1a, 7, 1, 0 }, end = Block(5, V(0), none, none);
            string rar = Path.Combine(dir, "five.rar"), out5 = Path.Combine(dir, "five");
            File.WriteAllBytes(rar, Joined(mark, Block(1, V(0), none, none), Rar("in/\u00fcn\u00ef.txt", "in a RAR file"), Rar("in/locked.txt", "not to be read", true), end));
            Directory.CreateDirectory(out5);
            failed = FarFolder.Open(rar, default).Unpack(new[] { rar + @"\in" }, out5, _ => { }, default);
            check(File.ReadAllText(Path.Combine(out5, "in", "\u00fcn\u00ef.txt")) == "in a RAR file", "a RAR file is read");
            check(failed.Count == 1 && failed[0].Name == "locked.txt" && failed[0].Why.Contains("password") && !File.Exists(Path.Combine(out5, "in", "locked.txt")), "the file in it with a password is named: " + string.Join(", ", failed));
            check(Why("secret.rar", Joined(mark, Block(4, Joined(V(0), V(0), new byte[] { 15 }, new byte[16]), none, none), new byte[64]))?.Contains("password") == true, "one whose names are locked too says that it needs a password");

            string seven = Path.Combine(dir, "small.7z"), out7 = Path.Combine(dir, "seven");
            File.WriteAllBytes(seven, Convert.FromBase64String(Seven));
            Directory.CreateDirectory(out7);
            failed = FarFolder.Open(seven, default).Unpack(new[] { seven + @"\one.txt", seven + @"\deep" }, out7, _ => { }, default);
            check(failed.Count == 0 && File.ReadAllText(Path.Combine(out7, "one.txt")) == "one in a 7z file" && File.ReadAllText(Path.Combine(out7, "deep", "two.txt")) == "two, deeper", "a 7z file is read");
        }

        static int Find(byte[] all, byte[] part)
        {
            for (int i = 0; ; i++)
            {
                int j = 0;
                while (j < part.Length && all[i + j] == part[j]) j++;
                if (j == part.Length) return i;
            }
        }

        static void Lines(Action<bool, string> check)
        {
            var now = new DateTime(2026, 3, 10, 12, 0, 0);
            foreach (var (line, name, size, time, attributes) in new (string, string, long, DateTime, uint)[]
            {
                ("-rw-r--r-- 1 me us 120 Mar 5 10:30 a file.txt", "a file.txt", 120L, new DateTime(2026, 3, 5, 10, 30, 0), 0u),
                ("-rw-r--r--    1 1000     my group  5000000000 Dec 24  2019 big 2020.bin", "big 2020.bin", 5000000000, new DateTime(2019, 12, 24), 0),
                ("-rw-r--r-- 1 me us 1 Nov 30 23:59 last year.txt", "last year.txt", 1, new DateTime(2025, 11, 30, 23, 59, 0), 0),
                ("drwxr-xr-x+ 2 me us 4096 5 Mar 10:30 Pictures", "Pictures", 0, new DateTime(2026, 3, 5, 10, 30, 0), 16),
                ("lrwxrwxrwx 1 me us 7 Mar 5 10:30 www -> /var/www", "www", 0, new DateTime(2026, 3, 5, 10, 30, 0), 0x410),
                ("-rw-r--r-- 1 me us 3 Mar 5 10:30 .profile", ".profile", 3, new DateTime(2026, 3, 5, 10, 30, 0), 2),
                ("03-05-26  10:30PM                  120 a file.txt", "a file.txt", 120, new DateTime(2026, 3, 5, 22, 30, 0), 0),
                ("03-05-26   1:10 PM                 321 short.dat", "short.dat", 321, new DateTime(2026, 3, 5, 13, 10, 0), 0),
                ("11-30-2026  23:59                   15 dated.txt", "dated.txt", 15, new DateTime(2026, 11, 30, 23, 59, 0), 0),
                ("11-30-2026  11:59PM                 15 later.txt", "later.txt", 15, new DateTime(2026, 11, 30, 23, 59, 0), 0),
                ("03-05-2026  10:30AM       <DIR>          My files", "My files", 0, new DateTime(2026, 3, 5, 10, 30, 0), 16)
            })
                check(FtpFolder.Reads(line, now, out var item) && item.Name == name && item.Size == size && item.Modified == time.ToFileTime() && item.Attributes == attributes,
                    "a server's line is read: " + line + " = " + item.Name + ", " + item.Size + ", " + DateTime.FromFileTime(item.Modified) + ", " + item.Attributes);
            foreach (string line in new[] { "total 12", "", "drwxr-xr-x 2 me us 4096 Mar 5 10:30 ..", "-rw-r--r-- 1 me us 1 Mar 5 10:30 ../away.txt", "-rw-r--r-- 1 me us 1 Mar 5 10:30 ..\\away.txt",
                "-rw-r--r-- 1 me us 123456789012345678901 Mar 5 10:30 odd.bin", "03-05-26  10:30PM  123456789012345678901 odd.bin" })
                check(!FtpFolder.Reads(line, now, out _), "and what is no file of the folder is left out: " + line);
            string[] copied = { @"\\example@FTP2121\me\a b\c.txt", @"C:\d.txt" };
            check(PathCopy.Format(copied, PathCopy.Form.Full) == "ftp://example:2121/a b/c.txt" + Environment.NewLine + @"C:\d.txt" &&
                PathCopy.Format(copied, PathCopy.Form.Parent) == "ftp://example:2121/a b" + Environment.NewLine + @"C:\", "the path of a file on a server is copied as its address");
            check(ServerFolder.Is(@"\\example@FTP\me") && ServerFolder.Is(@"\\example@FTP2121\me\folder") &&
                !ServerFolder.Is(@"\\example@FTPbackup\share") && !ServerFolder.Is(@"\\example@FTP21x\share"),
                "only the FTP marker and an optional port identify a server in a network path");
        }

        static void Server(string dir, Action<bool, string> check)
        {
            string home = Path.Combine(dir, "home"), down = Path.Combine(dir, "down"), up = Path.Combine(dir, "up");
            var random = new Random(5);
            void Put(string path, int size)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var bytes = new byte[size];
                random.NextBytes(bytes);
                File.WriteAllBytes(path, bytes);
                File.SetLastWriteTime(path, DateTime.Today.AddDays(-3).AddHours(9));
            }
            Dictionary<string, string> Of(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(path => path.Substring(folder.Length + 1), path => Convert.ToBase64String(File.ReadAllBytes(path)));
            Put(Path.Combine(home, "100% #1 ä.bin"), 300000);
            for (int i = 0; i < 20; i++) Put(Path.Combine(home, "Set", "in " + i % 3, i + ".dat"), 1000 + i);
            Directory.CreateDirectory(Path.Combine(home, "Set", "empty"));
            Directory.CreateDirectory(down);
            using var server = new SmallFtpServer(home);
            string root = server.Root;
            check(ServerFolder.Is(root) && FarFolder.FileOf(root + @"\Set\in 1") == root && !ServerFolder.Is(@"\\server\share\x@FTP") && !ServerFolder.Is(@"C:\a@FTP\b"), "a folder of a server is told from one of a network: " + root);
            List<string> Names(string path) => new FtpFolder(path).Contents(path, new List<long>()).Select(item => item.Name).OrderBy(x => x, StringComparer.Ordinal).ToList();
            check(Why(() => Names(root)) != null && server.Asked.IsEmpty, "without signing in, no server is asked");
            ServerFolder.Login(root, new SignIn { Password = "wrong" });
            check(Why(() => Names(root)) == "the server did not accept the name and password", "a wrong password is said to be one");
            while (server.Asked.TryDequeue(out _)) { }
            ServerFolder.Login(root, new SignIn { Password = SmallFtpServer.Password, Secure = true });
            check(Why(() => Names(root)) == "the server has no secure connection that Windows trusts" && !server.Asked.Any(line => line.StartsWith("PASS") || line.StartsWith("USER")), "no password is sent without protection where protection was asked for: " + string.Join(", ", server.Asked));
            server.NoSecure = "530 Please login with USER and PASS.";
            check(Why(() => Names(root)) == "the server has no secure connection that Windows trusts", "a server that asks for the name before it speaks of protection is not taken for one that refused it");
            ServerFolder.Login(root, new SignIn { Password = SmallFtpServer.Password });
            check(Names(root).SequenceEqual(new[] { "100% #1 ä.bin", "Set" }) && Names(root + @"\Set").Count == 4, "its folders are listed");
            var far = FarFolder.Open(root, default);
            var paths = new[] { root + @"\Set", root + @"\100% #1 ä.bin" };
            long told = 0;
            var failed = far.Unpack(paths, down, bytes => Interlocked.Add(ref told, bytes), default);
            var (was, now) = (Of(home), Of(down));
            check(failed.Count == 0 && was.Count == 21 && was.All(one => now.TryGetValue(one.Key, out string same) && same == one.Value) && now.Count == 21 && told == far.SizeOf(paths) && Directory.Exists(Path.Combine(down, "Set", "empty")) &&
                File.GetLastWriteTime(Path.Combine(down, "Set", "in 1", "1.dat")) == DateTime.Today.AddDays(-3).AddHours(9), "files come from it whole, with their times and empty folders");
            string cut = Directory.CreateDirectory(Path.Combine(dir, "gone on")).FullName;
            ServerFolder.Hurry = 1000;
            server.CutOff = "100% #1 ä.bin";
            failed = new FtpFolder(root).Unpack(new[] { root + @"\100% #1 ä.bin" }, cut, _ => { }, default);
            check(failed.Count == 0 && Of(cut)["100% #1 ä.bin"] == was["100% #1 ä.bin"] && server.Asked.Count(line => line.StartsWith("REST")) > 5, "a file whose connection ends again and again goes on where it was, and is whole: " + string.Join(", ", failed));
            server.CutOff = "7.dat";
            server.GoesOn = false;
            cut = Directory.CreateDirectory(Path.Combine(dir, "cut")).FullName;
            failed = new FtpFolder(root).Unpack(new[] { root + @"\Set" }, cut, _ => { }, default);
            check(failed.Count == 1 && failed[0].Name == "7.dat" && Of(cut).Count == 19, "one whose connection ends halfway is named, and no half of it stays: " + string.Join(", ", failed));
            server.CutOff = null;
            server.Cut();
            check(Names(root).Count == 2, "after its connections were cut, its folders are listed again without a word");
            for (int i = 0; i < 10; i++) Put(Path.Combine(up, "Mine", "part " + i % 2, i + " #.txt"), 2000 + i);
            Put(Path.Combine(up, "100% #1 ä.bin"), 10);
            for (int i = 0; i < 2; i++)
            {
                server.Drops = i * 3;
                var (not, made) = ServerFolder.Take(new[] { Path.Combine(up, "Mine"), Path.Combine(up, "100% #1 ä.bin") }, root, _ => { }, _ => { }, default);
                check(not.Count == 0 && made.SequenceEqual(new[] { i == 0 ? "Mine" : "Mine (2)", "100% #1 ä (" + (i + 2) + ").bin" }), "files go to it" + (i > 0 ? ", also where the connection broke," : "") + " and get a number where the name is taken: " + string.Join(", ", made) + string.Join(", ", not));
            }
            ServerFolder.Hurry = 1;
            var there = Of(home);
            check(was.All(one => there[one.Key] == one.Value) && Of(up).All(one => there[one.Key.StartsWith("Mine") ? one.Key : "100% #1 ä (2).bin"] == one.Value) && there.Count == 21 + 22, "whole, and nothing that was there is changed");
            string first = Path.Combine(up, "A", "same"), second = Path.Combine(up, "B", "same");
            Put(Path.Combine(first, "a.bin"), 302);
            Put(Path.Combine(second, "b.bin"), 303);
            try
            {
                var names = ServerFolder.Take(new[] { first, second }, root, _ => { }, _ => { }, default);
                check(names.Failed.Count == 0 && names.Made.SequenceEqual(new[] { "same", "same (2)" }) &&
                    File.ReadAllBytes(Path.Combine(first, "a.bin")).SequenceEqual(File.ReadAllBytes(Path.Combine(home, "same", "a.bin"))) &&
                    File.ReadAllBytes(Path.Combine(second, "b.bin")).SequenceEqual(File.ReadAllBytes(Path.Combine(home, "same (2)", "b.bin"))),
                    "two folders of the same name keep their own names and contents when numbered for a server");
            }
            catch (IOException e) { check(false, "numbering a repeated folder for a server: " + e.Message); }
            string held = Path.Combine(up, "held.bin");
            using (File.Create(held))
            {
                var missed = ServerFolder.Take(new[] { held, Path.Combine(up, "absent.bin") }, root, _ => { }, _ => { }, default);
                check(missed.Failed.Count == 2 && missed.Made.Length == 0 && !File.Exists(Path.Combine(home, "held.bin")),
                    "no upload is reported as made for a missing file or a source that cannot be opened");
            }
            using var stop = new CancellationTokenSource();
            Put(Path.Combine(up, "large.bin"), 4 << 20);
            string stopped = "went on";
            try { ServerFolder.Take(new[] { Path.Combine(up, "large.bin") }, root, _ => { }, _ => stop.Cancel(), stop.Token); }
            catch (OperationCanceledException) { stopped = "stopped"; }
            check(stopped == "stopped" && !File.Exists(Path.Combine(home, "large.bin")), "stopped halfway, the half that was sent is taken away again: " + stopped);

            // ---------------------------------------- nothing that is there is replaced or deleted

            (List<(string Name, string Why)> Failed, string[] Made) Take(string name, CancellationToken token = default) => ServerFolder.Take(new[] { Path.Combine(up, name) }, root, _ => { }, _ => { }, token);
            string There(string name) => File.ReadAllText(Path.Combine(home, name));
            File.WriteAllText(Path.Combine(home, ".profile"), "theirs");
            File.WriteAllText(Path.Combine(up, ".profile"), "mine");
            server.Lists = folder => "total 1\r\n";
            foreach (bool knows in new[] { true, false })
            {
                server.NoSizes = !knows;
                var (not, made) = Take(".profile");
                string name = ".profile (" + (knows ? 2 : 3) + ")";
                check(not.Count == 0 && made.SequenceEqual(new[] { name }) && There(".profile") == "theirs" && There(name) == "mine",
                    "a file the server leaves out of its list is not replaced" + (knows ? "" : ", also where it knows no sizes") + ": " + string.Join(", ", made) + string.Join(", ", not));
            }
            (server.NoSizes, server.Lists) = (false, null);
            foreach (bool stops in new[] { false, true })
            {
                using var ends = new CancellationTokenSource();
                string name = stops ? "stopped.txt" : "refused.txt", said = null;
                File.WriteAllText(Path.Combine(up, name), "mine");
                server.Stores = path =>
                {
                    File.WriteAllText(path, "theirs");
                    if (stops) { ends.Cancel(); Thread.Sleep(300); }
                    return "553 not allowed";
                };
                while (server.Asked.TryDequeue(out _)) { }
                try { said = string.Join(", ", Take(name, ends.Token).Failed); }
                catch (OperationCanceledException) { said = "stopped"; }
                check(There(name) == "theirs" && said.Contains(stops ? "stopped" : "553") && !server.Asked.Any(line => line.StartsWith("DELE")),
                    "an upload that " + (stops ? "was stopped before it" : "never") + " began deletes nothing: " + said);
            }
            server.Stores = null;
            while (server.Asked.TryDequeue(out _)) { }
            server.Lists = folder => "Directory DISK$USER:[ME]\r\nREPORT.TXT;1  5  5-MAR-2026 10:30\r\n";
            check(Why(() => Names(root)) == "the folder could not be read" && Why(() => Take(".profile")) == "the folder could not be read" && !server.Asked.Any(line => line.StartsWith("STOR")),
                "a list in a way of its own is not taken for an empty folder, and nothing is put there");
            server.Lists = folder => "total 0\r\n";
            check(Names(root).Count == 0, "an empty folder is still one");

            // ---------------------------------------- every file that does not come is named

            server.Lists = null;
            string[] odd = { "a:b.sql", "what?.txt", "foo.", "CON" };
            for (int i = 0; i < odd.Length; i++)
            {
                server.Called["odd " + i] = odd[i];
                Put(Path.Combine(home, "Odd", "odd " + i), 100 + i);
            }
            var from = Array.ConvertAll(odd, name => root + @"\Odd\" + name);
            var places = ZipOut.Places(from);
            failed = ZipOut.Unpack(from, places);
            check(failed.Count == 0 && places.Select((place, i) => File.Exists(place) && File.ReadAllBytes(place).SequenceEqual(File.ReadAllBytes(Path.Combine(home, "Odd", "odd " + i)))).All(same => same),
                "files whose names Windows does not allow come under one it does, and where they are expected: " + string.Join(", ", places.Select(Path.GetFileName)) + " " + string.Join(", ", failed));
            foreach (string name in new[] { @"Open\a.txt", @"Open\Private\b.txt", @"Open\Free\c.txt" }) Put(Path.Combine(home, name), 10);
            server.Lists = folder => folder == "Private" ? "550 not yours" : null;
            string open = Directory.CreateDirectory(Path.Combine(dir, "open")).FullName;
            from = new[] { root + @"\Open", root + @"\gone.txt" };
            far = new FtpFolder(root);
            failed = far.Unpack(from, open, _ => { }, default);
            check(failed.OrderBy(one => one.Name).SequenceEqual(new[] { ("gone.txt", "this item no longer exists"), ("Private", "the server did not allow it") }) && far.FilesOf(from) - failed.Count + far.Uncounted == 2 &&
                File.Exists(Path.Combine(open, "Open", "a.txt")) && File.Exists(Path.Combine(open, "Open", "Free", "c.txt")), "a folder that may not be read is named, and the others come: " + string.Join(", ", failed));
            places = ZipOut.Places(from);
            check(ZipOut.Unpack(from, places).Count == 2, "the clipboard and a drag hear of it too");
            using (var ends = new CancellationTokenSource())
            {
                server.Lists = folder => { ends.Cancel(); Thread.Sleep(5000); return null; };
                var clock = System.Diagnostics.Stopwatch.StartNew();
                string said = "went on";
                try { new FtpFolder(root, ends.Token).SizeOf(from); }
                catch (OperationCanceledException) { said = "stopped"; }
                check(said == "stopped" && clock.ElapsedMilliseconds < 4000, "Stop counts while the folders are still listed: " + said + " after " + clock.ElapsedMilliseconds + " ms");
            }
            Put(Path.Combine(home, "growing.log"), 400000);
            server.Lists = folder => "-rw-r--r-- 1 me us 200000 Mar 5 10:30 growing.log\r\n";
            failed = new FtpFolder(root).Unpack(new[] { root + @"\growing.log" }, open, _ => { }, default);
            check(failed.Count == 0 && File.ReadAllBytes(Path.Combine(open, "growing.log")).SequenceEqual(File.ReadAllBytes(Path.Combine(home, "growing.log")).Take(200000)),
                "a file that has grown since comes as long as it was: " + string.Join(", ", failed));
            server.Lists = null;

            // ---------------------------------------- a way in that does not work

            var with = ServerFolder.With(root);
            check(Why(() => ServerFolder.Of(root, default, new SignIn { Password = "wrong" }).Home()) is null or "the server did not accept the name and password" &&
                Why(() => ServerFolder.Of(root, default, new SignIn { Password = "wrong" }).Contents(root, new List<long>())) == "the server did not accept the name and password" && ServerFolder.With(root) == with && Names(root).Count > 0,
                "a wrong password that is tried leaves the way in that is in use");
            ZipOut.Clear();
            ServerFolder.Logout(root);
        }
    }
}
