using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Spacetide.Core.Rename;

namespace Spacetide.Core
{
    /// <summary>The folders of an SFTP server, from its topmost one on: \\server@SFTP\user\home\user.</summary>
    internal sealed class SftpFolder : ServerFolder
    {
        const byte Opens = 3, Closes = 4, Reads = 5, Writes = 6, Looks = 7, Marks = 10, OpensFolder = 11, ReadsFolder = 12, Removes = 13, Makes = 14, IsReally = 16, Follows = 17;
        const uint ToRead = 1, ToWrite = 2, New = 8 | 0x20;    // (new: only where there is none)
        const int Ahead = 64;       // so many pieces are on their way

        internal SftpFolder(string path, CancellationToken token = default, SignIn trial = null) : base(path, token, trial) { }

        // (small files are mostly waited for, and many can be at the same time; of large ones a few fill the line, and more would only make a hard disk jump)
        protected override int AtOnce => 32;
        const int Large = 1 << 20;
        static readonly SemaphoreSlim _large = new SemaphoreSlim(4);

        SftpLine Line(CancellationToken token) => SftpLine.Of(Mine, Host, Port, User, token);

        string There(string path) => path.Length <= Root.Length + 1 ? "/" : path.Substring(Root.Length).Replace('\\', '/').TrimEnd('/');

        internal override string Home()
        {
            var line = Line(default);
            var said = line.Ask(new SftpLine.Parcel(IsReally).Add("."), default);
            string home = said.Kind == 104 && said.Number() == 1 ? said.Text() : "/";
            return home.StartsWith("/", StringComparison.Ordinal) && home.IndexOf('\\') < 0 ? Root + home.TrimEnd('/').Replace('/', '\\') : Root;
        }

        // ------------------------------------------------------------------ a folder

        protected override List<FolderListing.Item> List(string path, CancellationToken token)
        {
            var line = Line(token);
            string there = There(path);
            var folder = line.Ask(new SftpLine.Parcel(OpensFolder).Add(there), token).Raw();
            var items = new List<FolderListing.Item>();
            var links = new List<(FolderListing.Item Link, SftpLine.Reply About)>();
            try
            {
                var asked = new Queue<SftpLine.Reply>();
                for (bool more = true; more;)
                {
                    while (asked.Count < 3) asked.Enqueue(line.Send(new SftpLine.Parcel(ReadsFolder).Add(folder)));
                    if (line.Take(asked.Dequeue(), token, ends: true) is not { } said) break;
                    uint count = said.Kind == 104 ? said.Number() : throw new LostException();
                    more = count > 0;
                    for (; count > 0; count--)
                    {
                        var item = new FolderListing.Item { Name = said.Text() };
                        said.Skip();
                        uint kind = About(said, ref item);
                        if (item.Name is "." or "..") continue;
                        if (item.Name.IndexOfAny(new[] { '\\', '/' }) >= 0)
                        {
                            Unread[path] = true;
                            continue;
                        }
                        if (item.Name.StartsWith(".", StringComparison.Ordinal)) item.Attributes |= Native.FILE_ATTRIBUTE_HIDDEN;
                        // (what a link leads to says whether it is a folder)
                        if (kind == 0xA000) links.Add((item, line.Send(new SftpLine.Parcel(Follows).Add((there == "/" ? "" : there) + "/" + item.Name))));
                        else if (Is(kind)) items.Add(item);
                    }
                }
            }
            finally { line.Tell(new SftpLine.Parcel(Closes).Add(folder)); }
            foreach (var (link, about) in links)
            {
                var item = link;
                uint kind = 0x8000;
                try { kind = About(line.Take(about, token), ref item); }
                catch (IOException ex) when (ex is not LostException) { }      // (it leads nowhere)
                if ((item.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0) item.Attributes |= Native.FILE_ATTRIBUTE_REPARSE_POINT;
                if (Is(kind)) items.Add(item);
            }
            return items;
        }

        // Files and folders.  The rest are devices and the like: to read one could take forever.
        static bool Is(uint kind) => kind is 0 or 0x4000 or 0x8000;

        /// <summary>Reads size, time and kind of a file.</summary>
        static uint About(SftpLine.Parcel said, ref FolderListing.Item item)
        {
            uint has = said.Number(), kind = 0;
            if ((has & 1) != 0) item.Size = said.Long();
            if ((has & 2) != 0) said.Long();
            if ((has & 4) != 0) kind = said.Number() & 0xF000;
            if ((has & 8) != 0)
            {
                said.Number();
                item.Modified = 116444736000000000 + said.Number() * 10000000L;
            }
            if ((has & 0x80000000) != 0)
                for (uint more = said.Number() * 2; more > 0; more--) said.Skip();
            if (kind == 0x4000) (item.Size, item.Attributes) = (0, item.Attributes | Native.FILE_ATTRIBUTE_DIRECTORY);
            return kind;
        }

        protected override void MakeDirectory(string path, CancellationToken token) => Line(token).Ask(new SftpLine.Parcel(Makes).Add(There(path)).Add(0u), token);

        protected override void Remove(string path, CancellationToken token) => Line(token).Ask(new SftpLine.Parcel(Removes).Add(There(path)), token);

        // ------------------------------------------------------------------ a file

        static byte[] Open(SftpLine line, string there, uint to, CancellationToken token) => line.Ask(new SftpLine.Parcel(Opens).Add(there).Add(to).Add(0u), token).Raw();

        static void Alone(long size, Action copy, CancellationToken token)
        {
            if (size <= Large)
            {
                copy();
                return;
            }
            _large.Wait(token);
            try { copy(); }
            finally { _large.Release(); }
        }

        protected override void Receive(string path, FolderListing.Item about, FileStream to, Action<long> wrote, CancellationToken token) =>
            Alone(about.Size, () => Fetch(path, about, to, wrote, token), token);

        protected override void Send(FileStream from, string path, Upload upload, Action<long> sent, CancellationToken token) =>
            Alone(from.Length, () => Put(from, path, upload, sent, token), token);

        void Fetch(string path, FolderListing.Item about, FileStream to, Action<long> wrote, CancellationToken token)
        {
            var line = Line(token);
            var file = Open(line, There(path), ToRead, token);
            try
            {
                SftpLine.Reply Read(long at, int count) => line.Send(new SftpLine.Parcel(Reads).Add(file).Add(at).Add((uint)count));
                var asked = new Queue<SftpLine.Reply>();
                long at = to.Position, next = at;
                while (at < about.Size)
                {
                    WorkPause.Point(token);
                    token.ThrowIfCancellationRequested();
                    for (; next < about.Size && asked.Count < Ahead; next += SftpLine.Piece) asked.Enqueue(Read(next, (int)Math.Min(SftpLine.Piece, about.Size - next)));
                    int left = (int)Math.Min(SftpLine.Piece, about.Size - at);
                    // (a server may give less than it was asked for)
                    for (var reply = asked.Dequeue(); left > 0; reply = left > 0 ? Read(at, left) : null)
                    {
                        var said = line.Take(reply, token, ends: true) ?? throw new IOException("this file changed while it was being read");
                        int count = said.Count();
                        if (count == 0 || count > left) throw new LostException();
                        to.Write(said.Bytes, said.At, count);
                        line.Spare(said);
                        (at, left) = (at + count, left - count);
                        wrote(count);
                    }
                }
            }
            finally { line.Tell(new SftpLine.Parcel(Closes).Add(file)); }
        }

        void Put(FileStream from, string path, Upload upload, Action<long> sent, CancellationToken token)
        {
            var line = Line(token);
            string there = There(path);
            bool again = upload.Begun;
            upload.Begun = true;
            byte[] file;
            try { file = Open(line, there, upload.Ours ? ToWrite : ToWrite | New, token); }
            catch (Exception ex) when (!upload.Ours && (ex is OperationCanceledException || again && ex is not LostException) && IsEmpty(there))
            {
                // (it was made after all, by the request whose answer did not come)
                upload.Ours = true;
                if (ex is OperationCanceledException) throw;
                file = Open(line, there, ToWrite, token);
            }
            upload.Ours = true;
            SftpLine.Reply closed = null;
            try
            {
                from.Position = upload.Done;
                var asked = new Queue<(SftpLine.Reply Reply, int Count)>();
                while (closed == null || asked.Count > 0)
                {
                    WorkPause.Point(token);
                    token.ThrowIfCancellationRequested();
                    if (closed == null && asked.Count < Ahead)
                    {
                        var piece = new SftpLine.Parcel(Writes, line.Room()).Add(file).Add(from.Position).Add(0u);
                        int count = from.Read(piece.Bytes, piece.End, SftpLine.Piece);
                        if (count > 0)
                        {
                            piece.Fill(count);
                            asked.Enqueue((line.Send(piece), count));
                            continue;
                        }
                        // (what is asked of one file is done in its order: its time and its end need not wait for the answers)
                        long time = File.GetLastWriteTimeUtc(from.Name).ToFileTimeUtc() / 10000000 - 11644473600;
                        if (time > 0 && time <= uint.MaxValue) line.Tell(new SftpLine.Parcel(Marks).Add(file).Add(8u).Add((uint)time).Add((uint)time));
                        closed = line.Send(new SftpLine.Parcel(Closes).Add(file));
                        continue;
                    }
                    var (reply, length) = asked.Dequeue();
                    line.Take(reply, token);
                    upload.Done += length;
                    sent(length);
                }
                line.Take(closed, token);
            }
            finally { if (closed == null) line.Tell(new SftpLine.Parcel(Closes).Add(file)); }
        }

        bool IsEmpty(string there)
        {
            using var soon = new CancellationTokenSource(5000);
            try
            {
                var item = default(FolderListing.Item);
                return About(Line(soon.Token).Ask(new SftpLine.Parcel(Looks).Add(there), soon.Token), ref item) == 0x8000 && item.Size == 0;
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException) { return false; }
        }
    }
}
