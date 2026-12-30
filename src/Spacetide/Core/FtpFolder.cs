using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Spacetide.Core.Rename;

namespace Spacetide.Core
{
    /// <summary>The folders of an FTP server, from the one it lets in to on: \\server@FTP\user\folder.  Windows speaks to the server.</summary>
    internal sealed class FtpFolder : ServerFolder
    {
        internal FtpFolder(string path, CancellationToken token = default, SignIn trial = null) : base(path, token, trial) { }

        protected override int AtOnce => 4;

        // ------------------------------------------------------------------ one request

        /// <summary>The server said no.</summary>
        sealed class RefusedException : IOException
        {
            internal readonly int Code;
            internal readonly string Said;
            internal RefusedException(string why, FtpWebResponse said) : base(why) => (Code, Said) = ((int)(said?.StatusCode ?? 0), said?.StatusDescription ?? "");
        }

        FtpWebRequest Ask(string path, string method, bool folder = false)
        {
            var with = Mine;
            var ask = (FtpWebRequest)WebRequest.Create("ftp://" + Host + ":" + Port +
                string.Concat(path.Substring(Root.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries).Select(part => "/" + Uri.EscapeDataString(part))) + (folder ? "/" : ""));
            (ask.Method, ask.EnableSsl, ask.Proxy, ask.Timeout, ask.ReadWriteTimeout) = (method, with.Secure, null, 20000, 30000);
            ask.Credentials = new NetworkCredential(User, with.Password);
            // (one way in never goes over a connection of another)
            ask.ConnectionGroupName = RuntimeHelpers.GetHashCode(with).ToString();
            ask.ServicePoint.ConnectionLimit = AtOnce + 1;
            // (while a long file is on its way nothing else is said, which some routers take for the end of the connection)
            ask.ServicePoint.SetTcpKeepAlive(true, 20000, 5000);
            return ask;
        }

        // (what it was doing may fail here too, and not only where that is waited for)
        static void End(FtpWebRequest ask)
        {
            try { ask.Abort(); }
            catch (Exception ex) when (ex is InvalidOperationException or IOException) { }
        }

        /// <summary>Does it, and says in plain words why it did not work.</summary>
        static T Try<T>(FtpWebRequest ask, CancellationToken token, Func<T> work)
        {
            try
            {
                using (token.Register(() => End(ask))) return work();
            }
            catch (WebException ex)
            {
                token.ThrowIfCancellationRequested();
                var said = ex.Response as FtpWebResponse;
                // (some servers without encryption answer the wish for it with "530 Please login with USER and PASS", before any name was sent)
                bool unasked = ask.EnableSsl && said?.StatusDescription?.IndexOf("USER and PASS", StringComparison.OrdinalIgnoreCase) >= 0;
                // (a refusal is 400 or more: where the last it said is "150 here it comes", the connection broke)
                if (!unasked && (said == null || (int)said.StatusCode < 400 || said.StatusCode is FtpStatusCode.ServiceNotAvailable or FtpStatusCode.CantOpenData or FtpStatusCode.ConnectionClosed) &&
                    ex.Status is not (WebExceptionStatus.TrustFailure or WebExceptionStatus.SecureChannelFailure))
                    throw new LostException("the server did not answer", ex.Status is not (WebExceptionStatus.NameResolutionFailure or WebExceptionStatus.ConnectFailure or WebExceptionStatus.Timeout));
                throw new RefusedException(!unasked && said?.StatusCode is FtpStatusCode.NotLoggedIn or FtpStatusCode.AccountNeeded ? "the server did not accept the name and password"
                    : ex.Status is WebExceptionStatus.TrustFailure or WebExceptionStatus.SecureChannelFailure || unasked || ask.EnableSsl && (int?)said?.StatusCode is >= 500 and < 505 or 534 ? "the server has no secure connection that Windows trusts"
                    : said.StatusCode == FtpStatusCode.ActionNotTakenFileUnavailable ? "the server did not allow it" : said.StatusDescription.Trim(), said);
            }
            catch (System.Security.Authentication.AuthenticationException) { throw new IOException("the server has no secure connection that Windows trusts"); }
        }

        void Tell(string path, string method, CancellationToken token)
        {
            var ask = Ask(path, method);
            Try(ask, token, () => { ask.GetResponse().Close(); return 0; });
        }

        protected override void MakeDirectory(string path, CancellationToken token) => Tell(path, WebRequestMethods.Ftp.MakeDirectory, token);
        protected override void Remove(string path, CancellationToken token) => Tell(path, WebRequestMethods.Ftp.DeleteFile, token);

        protected override Func<string, CancellationToken, bool> Has => (path, token) => LengthOf(path, token) != null;

        /// <summary>How long a file is, -1 where the server does not say; null where there is none.</summary>
        long? LengthOf(string path, CancellationToken token)
        {
            foreach (string how in new[] { WebRequestMethods.Ftp.GetFileSize, WebRequestMethods.Ftp.DownloadFile })
                try
                {
                    var ask = Ask(path, how);
                    return Try(ask, token, () =>
                    {
                        var said = ask.GetResponse();
                        if (how == WebRequestMethods.Ftp.DownloadFile) End(ask);     // (it is there, which is all that was asked)
                        else said.Close();
                        return how == WebRequestMethods.Ftp.DownloadFile ? -1 : said.ContentLength;
                    });
                }
                // (some servers know no lengths, others only after a file was sent: "550 SIZE not allowed in ASCII mode")
                catch (RefusedException ex) when (ex.Code is >= 500 and < 505 || ex.Code == 550 && ex.Said.IndexOf("ASCII", StringComparison.OrdinalIgnoreCase) >= 0) { }
                catch (RefusedException ex) when (ex.Code == 550) { return null; }
            return null;
        }

        // ------------------------------------------------------------------ a folder

        // As most servers list it, "-rw-r--r-- 1 me us 120 Mar 5 10:30 name", and as those on Windows do, "03-05-26 10:30AM 120 name".
        static readonly Lazy<Regex> Unix = new Lazy<Regex>(() => new Regex(@"^([-dl])\S+\s.*?\s(\d+)\s+(\p{L}{3}\s+\d{1,2}|\d{1,2}\s+\p{L}{3})\s+(\d{4}|\d{1,2}:\d{2})\s(.+)$"));
        static readonly Lazy<Regex> Dos = new Lazy<Regex>(() => new Regex(@"^(\d\d-\d\d-\d{2,4}\s+\d{1,2}:\d{2}(?:\s?[AP]M)?)\s+(<DIR>|\d+)\s+(.+)$"));

        // What is no file: how much there is in all, the folder itself and the one above, and devices.
        static readonly Lazy<Regex> Beside = new Lazy<Regex>(() => new Regex(@"^\s*$|^\S+\s+\d+\s*$|\s\.\.?$|^[bcps][-rwxsStT]{9}"));

        static readonly string[] UnixDate = { "MMM d yyyy", "d MMM yyyy" };
        static readonly string[] UnixTime = { "MMM d yyyy H:mm", "d MMM yyyy H:mm" };
        static readonly string[] DosTime = { "MM-dd-yy h:mmtt", "MM-dd-yyyy h:mmtt", "MM-dd-yy H:mm", "MM-dd-yyyy H:mm" };

        internal static bool Reads(string line, DateTime now, out FolderListing.Item item)
        {
            item = default;
            // Only a Unix listing with no year needs the turn-of-year adjustment.
            long When(string text, string[] forms) => DateTime.TryParseExact(text, forms, CultureInfo.InvariantCulture,
                DateTimeStyles.AllowInnerWhite | DateTimeStyles.AssumeLocal | DateTimeStyles.AdjustToUniversal, out var time) && time.Year >= 1601
                ? (forms == UnixTime && time > now.ToUniversalTime().AddDays(1) ? time.AddYears(-1) : time).ToFileTimeUtc() : 0;
            string name;
            if (Unix.Value.Match(line) is { Success: true } unix)
            {
                bool folder = unix.Groups[1].Value != "-", link = unix.Groups[1].Value == "l", timed = unix.Groups[4].Value.Contains(":");
                name = unix.Groups[5].Value;
                if (!long.TryParse(unix.Groups[2].Value, out long size)) return false;
                if (link && name.IndexOf(" -> ", StringComparison.Ordinal) is var to && to > 0) name = name.Substring(0, to);
                (item.Size, item.Attributes) = (folder ? 0 : size, (folder ? Native.FILE_ATTRIBUTE_DIRECTORY : 0) | (link ? Native.FILE_ATTRIBUTE_REPARSE_POINT : 0));
                item.Modified = When(unix.Groups[3].Value + " " + (timed ? now.Year + " " : "") + unix.Groups[4].Value, timed ? UnixTime : UnixDate);
            }
            else if (Dos.Value.Match(line) is { Success: true } dos)
            {
                bool folder = dos.Groups[2].Value == "<DIR>";
                name = dos.Groups[3].Value;
                long size = 0;
                if (!folder && !long.TryParse(dos.Groups[2].Value, out size)) return false;
                (item.Size, item.Attributes) = (size, folder ? Native.FILE_ATTRIBUTE_DIRECTORY : 0);
                item.Modified = When(dos.Groups[1].Value, DosTime);
            }
            else return false;
            if (name.StartsWith(".", StringComparison.Ordinal)) item.Attributes |= Native.FILE_ATTRIBUTE_HIDDEN;
            item.Name = name;
            return name is not ("." or "..") && name.IndexOfAny(new[] { '\\', '/' }) < 0;
        }

        protected override List<FolderListing.Item> List(string path, CancellationToken token)
        {
            var ask = Ask(path, WebRequestMethods.Ftp.ListDirectoryDetails, folder: true);
            var bytes = Try(ask, token, () =>
            {
                using var said = ask.GetResponse();
                using var all = new MemoryStream();
                Pass(said.GetResponseStream(), all, _ => { }, token, from: true);
                return all.ToArray();
            });
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { text = Encoding.Default.GetString(bytes); }
            var items = new List<FolderListing.Item>();
            var now = DateTime.Now;
            bool odd = false;
            foreach (string line in text.Split('\n'))
                if (Reads(line.TrimEnd('\r'), now, out var item)) items.Add(item);
                else odd |= !Beside.Value.IsMatch(line.TrimEnd('\r'));
            // (a list in a way of its own is not an empty folder)
            if (odd && items.Count == 0) throw new IOException("the folder could not be read");
            if (odd) Unread[path] = true;
            return items;
        }

        // ------------------------------------------------------------------ a file

        protected override void Receive(string path, FolderListing.Item about, FileStream to, Action<long> wrote, CancellationToken token)
        {
            long from = to.Position;
            var ask = Ask(path, WebRequestMethods.Ftp.DownloadFile);
            ask.ContentOffset = from;
            try
            {
                Try(ask, token, () =>
                {
                    using var said = (FtpWebResponse)ask.GetResponse();
                    using var bytes = said.GetResponseStream();
                    // (one that has grown since comes as long as it was listed)
                    if (!Pass(bytes, to, wrote, token, from: true, about.Size - from)) End(ask);
                    return 0;
                });
            }
            catch (LostException) when (to.Position == about.Size) { }     // (all of it is here)
            catch (IOException ex) when (from > 0 && to.Position == from && ex is not LostException)
            {
                // (a server that cannot go on in the middle of a file)
                wrote(-from);
                to.SetLength(0);
                Receive(path, about, to, wrote, token);
            }
        }

        protected override void Send(FileStream from, string path, Upload upload, Action<long> sent, CancellationToken token)
        {
            // (all of it was on its way when the connection ended: it may have arrived)
            if (upload.Done > 0 && upload.Done == from.Length && LengthOf(path, token) == from.Length) return;
            // What did arrive is not known: it is sent from the start.
            sent(-upload.Done);
            (upload.Done, from.Position) = (0, 0);
            var ask = Ask(path, WebRequestMethods.Ftp.UploadFile);
            try
            {
                Try(ask, token, () =>
                {
                    using (var to = ask.GetRequestStream())
                    {
                        upload.Ours = true;
                        Pass(from, to, count =>
                        {
                            upload.Done += count;
                            sent(count);
                        }, token, from: false);
                    }
                    ask.GetResponse().Close();
                    return 0;
                });
            }
            catch (OperationCanceledException) when (!upload.Ours)
            {
                // (it may have been made just then: an empty one is ours)
                using var soon = new CancellationTokenSource(5000);
                try { upload.Ours = LengthOf(path, soon.Token) == 0; }
                catch (Exception ex) when (ex is IOException or OperationCanceledException) { }
                throw;
            }
        }

        /// <param name="from">Whether the server is where they come from, and not where they go.</param>
        /// <param name="most">No more than so many.</param>
        /// <returns>Whether that was all of it.</returns>
        static bool Pass(Stream one, Stream other, Action<long> told, CancellationToken token, bool from, long most = long.MaxValue)
        {
            var bytes = new byte[1 << 16];
            T Far<T>(bool server, Func<T> work)
            {
                try { return work(); }
                catch (Exception ex) when (server && ex is IOException or ObjectDisposedException)
                {
                    token.ThrowIfCancellationRequested();
                    throw new LostException();
                }
            }
            for (int got; (got = Far(from, () => one.Read(bytes, 0, bytes.Length))) > 0; told(got))
            {
                WorkPause.Point(token);
                if (most == 0) return false;
                got = (int)Math.Min(got, most);
                Far(!from, () => { other.Write(bytes, 0, got); return 0; });
                most -= got;
            }
            return true;
        }
    }
}
