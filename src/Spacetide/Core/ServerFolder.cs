using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Security.Policy;
using System.Text;
using System.Threading;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;

namespace Spacetide.Core
{
    /// <summary>A place whose files are looked at and copied, and that is no folder of a drive: an archive, or a server.</summary>
    internal abstract class FarFolder
    {
        /// <summary>The archive or the server this path is or leads into; null for any other place.</summary>
        internal static string FileOf(string path) => ServerFolder.Is(path) ? ServerFolder.RootOf(path) : PackedFolder.FileOf(path);

        internal static FarFolder Open(string file, CancellationToken token) => ServerFolder.Is(file) ? ServerFolder.Of(file, token) : PackedFolder.Open(file, token);

        /// <summary>What is directly in a folder of it, with what each folder in it holds, -1 where that is not known; null where there is no such folder.</summary>
        internal abstract List<FolderListing.Item> Contents(string path, List<long> held);

        internal abstract long SizeOf(string[] paths);
        /// <summary>How many files these are, with those in the folders.</summary>
        internal abstract int FilesOf(string[] paths);
        /// <summary>How many of those that could not be copied are not among these files: folders, and what was gone before.</summary>
        internal int Uncounted;

        /// <summary>Another one as soon as these have changed.</summary>
        internal abstract string Stamp(string[] paths);

        /// <summary>Copies these files and folders of it, which are all in one of its folders, into a folder that is empty.</summary>
        /// <param name="wrote">Told how many bytes were written since it was told last, from many threads.</param>
        /// <returns>What could not be copied, each with why.</returns>
        internal abstract List<(string Name, string Why)> Unpack(string[] paths, string to, Action<long> wrote, CancellationToken token);
    }

    /// <summary>What lets one in at a server.  It is kept only while the program runs.</summary>
    internal sealed class SignIn
    {
        /// <summary>The password; with a key file, the one that opens the key.</summary>
        internal string Password = "";
        /// <summary>FTP: only over an encrypted connection.</summary>
        internal bool Secure;
        /// <summary>SFTP: the file with one's key, where one is chosen.</summary>
        internal string Key = "";
        /// <summary>SFTP: the mark of the server's own key that the person said yes to, for a server not met before.</summary>
        internal string Trusted;
        /// <summary>How many copies wait for the connection to come back.</summary>
        internal int Waiting;
    }

    /// <summary>The connection was lost, or could not be made: the same may work a moment later.</summary>
    internal sealed class LostException : IOException
    {
        /// <summary>There was one before.</summary>
        internal readonly bool Broke;
        internal LostException(string why = "the connection to the server was lost", bool broke = true) : base(why) => Broke = broke;
    }

    /// <summary>
    /// The folders of a server, as paths such as \\server@SFTP\user\folder or \\server@FTP2121\user\folder.  What was signed in to stays so while
    /// the program runs: a connection that is lost is made again, and a copy goes on where it was.
    /// </summary>
    internal abstract partial class ServerFolder : FarFolder
    {
        static readonly ConcurrentDictionary<string, SignIn> _signIns = new ConcurrentDictionary<string, SignIn>(StringComparer.OrdinalIgnoreCase);
        // How long a copy waits before each new try: a router has time to start anew.
        static readonly int[] Pauses = { 0, 1000, 2000, 4000, 8000, 15000, 30000, 30000, 30000 };
#if TESTS
        internal static int Hurry = 1;
#else
        const int Hurry = 1;
#endif
        protected readonly string Root, Host, User;
        protected readonly int Port;
        readonly CancellationToken _token;
        readonly SignIn _trial;
        bool _copies;               // files are on their way: a lost connection is waited for
        volatile bool _gone;        // it did not come back

        /// <summary>The folders there is something in that could not be read, or whose name can be no name here.</summary>
        protected readonly ConcurrentDictionary<string, bool> Unread = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);

        protected ServerFolder(string path, CancellationToken token, SignIn trial)
        {
            _trial = trial;
            Read(path, out _, out int sign, out Port);
            Root = RootOf(path);
            Host = path.Substring(2, sign - 2);
            User = Root.Substring(Root.IndexOf('\\', 2) + 1);
            _token = token;
        }

        /// <param name="trial">To try this way in, beside the one that is in use.</param>
        internal static ServerFolder Of(string path, CancellationToken token = default, SignIn trial = null) => IsSftp(path) ? new SftpFolder(path, token, trial) : new FtpFolder(path, token, trial);

        // ------------------------------------------------------------------ its paths

        internal static string RootOf(string path) => path.IndexOf('\\', path.IndexOf('\\', 2) + 1) is var end && end < 0 ? path : path.Substring(0, end);

        /// <summary>The name of the server; null for a folder in it, and for any other place.</summary>
        internal static string ServerOf(string path) => Read(path, out _, out int sign, out _) && RootOf(path).Length == path.TrimEnd('\\').Length ? path.Substring(2, sign - 2) : null;

        /// <summary>The server as it is typed to sign in to it: with its port where that is another than usual.</summary>
        internal static string Address(string path)
        {
            Read(path, out bool sftp, out int sign, out int port);
            return path.Substring(2, sign - 2) + (port == (sftp ? 22 : 21) ? "" : ":" + port);
        }

        /// <summary>A path as people know it: that of a server as its address.</summary>
        internal static string Said(string path) => !Read(path, out bool sftp, out _, out _) ? path
            : (sftp ? "sftp://" : "ftp://") + Address(path) + path.Substring(RootOf(path).Length).Replace('\\', '/');

        internal static string RootFor(bool sftp, string server, int port, string user) => @"\\" + server + (sftp ? "@SFTP" : "@FTP") + (port == (sftp ? 22 : 21) ? "" : port.ToString()) + "\\" + user;

        // ------------------------------------------------------------------ signing in

        internal static void Login(string root, SignIn with)
        {
            _signIns.TryGetValue(root, out var before);
            _signIns[root] = with;
            // (what is on its way goes on with the new one)
            if (before != null && before != with) SftpLine.Leave(before);
        }

        internal static void Logout(string root)
        {
            if (_signIns.TryRemove(root, out var with)) SftpLine.Leave(with);
        }

        /// <summary>A copy to or from it waits for the connection to come back.</summary>
        internal static bool Waits(string path) => Is(path) && _signIns.TryGetValue(RootOf(path), out var with) && Volatile.Read(ref with.Waiting) > 0;

        internal static bool Knows(string path) => _signIns.ContainsKey(RootOf(path));

        internal static SignIn With(string root) => _signIns.TryGetValue(root, out var with) ? with : throw new IOException("sign in to this server first");

        protected SignIn Mine => _trial ?? With(Root);

        /// <summary>The folder one starts in.</summary>
        internal virtual string Home() => Root;

        // ------------------------------------------------------------------ what each kind does in its own way

        /// <summary>How many files go at once.</summary>
        protected abstract int AtOnce { get; }
        protected abstract List<FolderListing.Item> List(string path, CancellationToken token);
        protected abstract void MakeDirectory(string path, CancellationToken token);
        protected abstract void Remove(string path, CancellationToken token);
        /// <summary>Whether there is something of this name, for a server that may leave names out of its lists and replaces what is there; null where it does neither.</summary>
        protected virtual Func<string, CancellationToken, bool> Has => null;
        /// <summary>Writes the file on, from where this one ends.</summary>
        protected abstract void Receive(string path, FolderListing.Item about, FileStream to, Action<long> wrote, CancellationToken token);
        /// <summary>Sends the file, or what is missing of it.</summary>
        protected abstract void Send(FileStream from, string path, Upload upload, Action<long> sent, CancellationToken token);

        protected sealed class Upload
        {
            internal long Done;     // what has arrived
            internal bool Begun;    // it was tried before
            internal bool Ours;     // the file there was made by this copy
        }

        // ------------------------------------------------------------------ a lost connection

        /// <summary>Does it, and again where the connection was lost meanwhile.</summary>
        /// <param name="reached">How far it has come: while it gets on, the tries begin anew.</param>
        protected T Kept<T>(Func<T> work, CancellationToken token, Func<long> reached = null)
        {
            long best = reached?.Invoke() ?? 0;
            for (int again = 0; ; again++)
                try { return work(); }
                catch (LostException ex)
                {
                    token.ThrowIfCancellationRequested();
                    if (reached != null && reached() is var now && now > best) (best, again) = (now, 0);
                    if (_gone || again >= (_copies ? Pauses.Length : ex.Broke ? 1 : 0)) throw;
                    var with = Mine;
                    Interlocked.Increment(ref with.Waiting);
                    try { token.WaitHandle.WaitOne(Pauses[again] / Hurry); }
                    finally { Interlocked.Decrement(ref with.Waiting); }
                    WorkPause.Point(token);
                    token.ThrowIfCancellationRequested();
                }
        }

        void Kept(Action work, CancellationToken token, Func<long> reached = null) => Kept(() => { work(); return 0; }, token, reached);

        // One file may be to blame. If the server itself is out of reach, those after it are not waited for as well.
        void Lost(string folder)
        {
            if (_gone) return;
            try { List(folder, default); }
            catch (LostException) { _gone = true; }
            catch (IOException) { }
        }

        static void Each<T>(IList<T> all, int most, CancellationToken token, Action<T> work)
        {
            int next = -1;
            Exception failed = null;
            void Run()
            {
                try
                {
                    for (int i; Volatile.Read(ref failed) == null && (i = Interlocked.Increment(ref next)) < all.Count;)
                    {
                        WorkPause.Point(token);
                        token.ThrowIfCancellationRequested();
                        work(all[i]);
                    }
                }
                catch (Exception ex) { Interlocked.CompareExchange(ref failed, ex, null); }
            }
            // (they wait for the server most of the time: threads of their own, which start at once)
            var more = new Thread[Math.Max(0, Math.Min(most, all.Count) - 1)];
            for (int i = 0; i < more.Length; i++) (more[i] = new Thread(Run, 256 << 10) { IsBackground = true }).Start();
            Run();
            foreach (var one in more) one.Join();
            if (failed != null) ExceptionDispatchInfo.Capture(failed).Throw();
        }

        // ------------------------------------------------------------------ a folder

        internal override List<FolderListing.Item> Contents(string path, List<long> held)
        {
            var items = Kept(() => List(path, _token), _token);
            foreach (var _ in items) held.Add(-1);
            return items;
        }

        internal static void MakeFolder(string path) => Of(path).Make(path, default);

        void Make(string path, CancellationToken token)
        {
            bool again = false;
            Kept(() =>
            {
                try { MakeDirectory(path, token); }
                catch (IOException ex) when (again && ex is not LostException && List(path, token).Count == 0) { }     // (made by the try whose answer was lost)
                finally { again = true; }
            }, token);
        }

        // ------------------------------------------------------------------ from the server

        string[] _for;
        List<(string Path, string Name, FolderListing.Item About)> _found;
        List<(string Name, string Why)> _left;

        /// <summary>All files and folders to copy for these.  A link to a folder is not followed.</summary>
        List<(string Path, string Name, FolderListing.Item About)> All(string[] paths)
        {
            if (_for == paths) return _found;
            string at = FileTree.FolderOf(paths[0]);
            var names = new HashSet<string>(paths.Select(FileTree.NameIn), StringComparer.Ordinal);
            var found = new List<(string, string, FolderListing.Item)>();
            var left = new List<(string, string)>();
            var next = Kept(() => List(at, _token), _token).Where(item => names.Contains(item.Name)).Select(item => (Path: FileTree.Join(at, item.Name), item.Name, About: item)).ToList();
            left.AddRange(names.Except(next.Select(one => one.Name)).Select(name => (name, OrganizeRun.NoItem)));
            while (next.Count > 0)
            {
                found.AddRange(next);
                var folders = next.Where(one => (one.About.Attributes & (Native.FILE_ATTRIBUTE_DIRECTORY | Native.FILE_ATTRIBUTE_REPARSE_POINT)) == Native.FILE_ATTRIBUTE_DIRECTORY).ToArray();
                var inside = new ConcurrentBag<(string, string, FolderListing.Item)>();
                Each(folders, AtOnce, _token, folder =>
                {
                    try
                    {
                        foreach (var item in Kept(() => List(folder.Path, _token), _token)) inside.Add((FileTree.Join(folder.Path, item.Name), folder.Name + "\\" + item.Name, item));
                        if (Unread.ContainsKey(folder.Path)) lock (left) left.Add((folder.About.Name, "the folder could not be read"));
                    }
                    catch (IOException ex) when (ex is not LostException)
                    {
                        lock (left) left.Add((folder.About.Name, ex.Message));
                    }
                });
                next = inside.Select(one => (Path: one.Item1, Name: one.Item2, About: one.Item3)).ToList();
            }
            (_for, _found, _left) = (paths, found, left);
            return found;
        }

        internal override string Stamp(string[] paths) => string.Join("|", All(paths).Select(one => one.About.Size + ":" + one.About.Modified));
        internal override long SizeOf(string[] paths) => All(paths).Sum(one => one.About.Size);
        internal override int FilesOf(string[] paths) => All(paths).Count(one => (one.About.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) == 0);

        internal override List<(string Name, string Why)> Unpack(string[] paths, string to, Action<long> wrote, CancellationToken token)
        {
            var failed = new List<(string, string)>();
            bool web = Zone.CreateFromUrl("ftp://" + Host + "/").SecurityZone is SecurityZone.Internet or SecurityZone.Untrusted;
            var files = new List<(string Path, string Place, FolderListing.Item About)>();
            foreach (var (path, name, about) in All(paths))
            {
                if (ZipFolder.Named(name) is not { } safe) continue;
                string place = Organizer.Long(FileTree.Join(to, safe));
                if ((about.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) == 0) files.Add((path, place, about));
                else if ((about.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) == 0) Directory.CreateDirectory(place);
                else failed.Add((about.Name, "A link to a folder is not copied."));
            }
            failed.AddRange(_left);
            Uncounted = failed.Count;
            _copies = true;
            Each(files, AtOnce, token, one =>
            {
                bool own = false, again = false;
                try
                {
                    if (_gone) throw new LostException();
                    using (var file = new FileStream(one.Place, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1))
                    {
                        own = true;
                        Kept(() =>
                        {
                            if (again && !Same(one.Path, one.About, token)) throw new IOException("this file changed while it was being read");
                            if (again && file.Position == one.About.Size) return;
                            again = true;
                            Receive(one.Path, one.About, file, wrote, token);
                            // (a connection that ends halfway looks like the end of the file)
                            if (file.Position != one.About.Size) throw new LostException();
                        }, token, () => file.Position);
                    }
                    if (web) ZipFolder.Mark(one.Place, Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n"));
                    if (one.About.Modified > 0) File.SetLastWriteTimeUtc(one.Place, DateTime.FromFileTimeUtc(one.About.Modified));
                }
                catch (Exception ex)
                {
                    if (own) File.Delete(one.Place);
                    if (ex is not (IOException or UnauthorizedAccessException) || ZipFolder.Full(ex)) throw;
                    if (ex is LostException) Lost(FileTree.FolderOf(one.Path));
                    lock (failed) failed.Add((FileTree.NameIn(one.Path), ex.Message));
                }
            });
            return failed;
        }

        bool Same(string path, FolderListing.Item about, CancellationToken token)
        {
            string name = FileTree.NameIn(path);
            return List(FileTree.FolderOf(path), token).Any(item => item.Name == name && item.Size == about.Size && item.Modified == about.Modified);
        }

        // ------------------------------------------------------------------ to the server

        /// <summary>Puts these files and folders into a folder of the server.  What is there stays: the new one has a number.</summary>
        /// <returns>What could not be copied, and the names they have there.</returns>
        internal static (List<(string Name, string Why)> Failed, string[] Made) Take(string[] paths, string folder, Action<long> total, Action<long> sent, CancellationToken token, Action arrived = null) =>
            Of(folder, token).Put(paths, folder, total, sent, token, arrived);

        (List<(string Name, string Why)> Failed, string[] Made) Put(string[] paths, string folder, Action<long> total, Action<long> sent, CancellationToken token, Action arrived)
        {
            var there = new HashSet<string>(Kept(() => List(folder, token), token).Select(item => item.Name), StringComparer.OrdinalIgnoreCase);
            var found = new ZipMaker(paths, token, there);
            total(found.Bytes);
            var made = new string[paths.Length];
            int top = 0;
            var files = new List<(string Path, string Name, int Index)>();
            var folders = new List<(string Name, int Index)>();
            foreach (var (path, name) in found.Found)
            {
                string relative = name.TrimEnd('/').Replace('/', '\\');
                int index = relative.IndexOf('\\') < 0 ? top++ : -1;
                if (path != null) files.Add((path, relative, index));
                else folders.Add((relative, index));
            }
            _copies = true;
            // (a folder before those in it)
            foreach (var level in folders.GroupBy(one => one.Name.Count(c => c == '\\')).OrderBy(level => level.Key))
                Each(level.ToArray(), AtOnce, token, one =>
                {
                    Make(FileTree.Join(folder, one.Name), token);
                    if (one.Index >= 0) made[one.Index] = one.Name;
                });
            Each(files, AtOnce, token, one =>
            {
                string name = one.Name;
                var upload = new Upload();
                try
                {
                    if (_gone) throw new LostException();
                    // (what goes into a new folder needs no question)
                    if (one.Index >= 0 && Has is { } has)
                        while (Kept(() => has(FileTree.Join(folder, name), token), token))
                            lock (there) there.Add(name = NumberedName(one.Name, there.Contains));
                    using (var file = new FileStream(Organizer.Long(one.Path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan))
                        Kept(() => Send(file, FileTree.Join(folder, name), upload, sent, token), token, () => upload.Done);
                    if (one.Index >= 0) made[one.Index] = name;
                    arrived?.Invoke();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
                {
                    if (ex is LostException) Lost(folder);
                    // (half a file is worse than none; the server may not have noticed yet that no more comes)
                    using (var soon = new CancellationTokenSource(8000))
                        for (int i = 0; upload.Ours && !_gone && i < 8; i++, Thread.Sleep(250))
                            try
                            {
                                Remove(FileTree.Join(folder, name), soon.Token);
                                break;
                            }
                            catch (OperationCanceledException) { break; }
                            catch (IOException) { }
                    if (ex is OperationCanceledException) throw;
                    lock (found.Failed) found.Failed.Add((FileTree.NameIn(one.Path), ex.Message));
                }
            });
            return (found.Failed, made.Where(name => name != null).ToArray());
        }

        /// <summary>The name, or with a number where that is taken.</summary>
        internal static string NumberedName(string name, Func<string, bool> taken)
        {
            string free = name, ending = Path.GetExtension(name);
            if (ending == name) ending = "";     // (".profile" is all name)
            for (int i = 2; taken(free); i++) free = name.Substring(0, name.Length - ending.Length) + " (" + i + ")" + ending;
            return free;
        }
    }
}
