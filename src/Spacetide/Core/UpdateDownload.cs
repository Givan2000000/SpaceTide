using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Spacetide.Core
{
    /// <summary>
    /// Download and install: an installed copy fetches the newer version's installer itself, checks it and starts it.
    ///
    /// SpaceTide asks www.spacetide.app for it with the buyer's key, which the website puts in the name of the
    /// installer they download.  Setup keeps it beside the app as SpaceTide.key (installer\Updates.iss) and then runs
    /// <c>SpaceTide.exe --take-key</c>, which gives the copy its install number.  The
    /// website checks the key with the shop and answers with the newest installer, its version and its SHA-256.  SpaceTide
    /// Free needs no key: it fetches its own installer from free.spacetide.app.  Setup also counts
    /// each installation of the full app and is told whom it is licensed to (<see cref="ReportInstall"/>).  No download starts before the person chooses Download and install.  The installer
    /// must pass every check before it starts: its SHA-256 (when the
    /// website gives one), Zitah LLC's signature, the edition's own product name (so SpaceTide Free can only ever install
    /// SpaceTide Free, and the full app only the full app) and a version newer than the one running.
    /// </summary>
    internal static class UpdateDownload
    {
        internal const string Address = "https://www.spacetide.app/api/update";
        const string InstallAddress = "https://www.spacetide.app/api/install";
        internal const string FreeInstaller = "https://free.spacetide.app/SpaceTide-Free-{0}-setup.exe";
        internal const string KeyFile = "SpaceTide.key";
        /// <summary>
        /// The install number, kept beside the key: 32 hexadecimal digits made at random when the full app is installed
        /// with a key (<see cref="Take"/>), nothing taken from the PC or the person.  It goes with the key, so the website
        /// can count how many copies fetch each version with one key, and see a key passed around.
        /// </summary>
        internal const string InstallFile = "SpaceTide.install";
        /// <summary>What the website writes before the key in the installer's signature.</summary>
        const string KeyWords = "SpaceTide-Key:";
        /// <summary>More than this is not an installer of SpaceTide: the download stops.</summary>
        internal const long MaxBytes = 256L << 20;

        /// <summary>The folder SpaceTide runs from.</summary>
        internal static string Folder => AppDomain.CurrentDomain.BaseDirectory;

        /// <summary>Whether SpaceTide in <paramref name="folder"/> was installed by its installer, which leaves its
        /// uninstaller beside it.  A portable copy was not, and gets the download page instead.</summary>
        internal static bool Installed(string folder) => File.Exists(Path.Combine(folder, "unins000.exe"));

        /// <summary>The key kept beside the app, or null.</summary>
        internal static string ReadKey(string folder)
        {
            try
            {
                var file = new FileInfo(Path.Combine(folder, KeyFile));
                if (!file.Exists || file.Length > 2048) return null;
                string key = File.ReadAllText(file.FullName, Encoding.ASCII).Trim();
                return Valid(key) ? key : null;
            }
            catch { return null; }
        }

        /// <summary>The install number kept beside the app, or null.</summary>
        internal static string ReadInstall(string folder)
        {
            try
            {
                var file = new FileInfo(Path.Combine(folder, InstallFile));
                if (!file.Exists || file.Length > 256) return null;
                string number = File.ReadAllText(file.FullName, Encoding.ASCII).Trim();
                return ValidInstall(number) ? number : null;
            }
            catch { return null; }
        }

        /// <summary>An install number: 32 hexadecimal digits, in small letters.</summary>
        internal static bool ValidInstall(string number)
        {
            if (number == null || number.Length != 32) return false;
            foreach (char c in number)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }

        /// <summary>A key as the website writes it: base64url, a dot, base64url.</summary>
        internal static bool Valid(string key)
        {
            if (key == null || key.Length < 20 || key.Length > 1024) return false;
            int dots = 0;
            foreach (char c in key)
            {
                if (c == '.') dots++;
                else if (!(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '_')) return false;
            }
            return dots == 1 && key[0] != '.' && key[key.Length - 1] != '.';
        }

        // ------------------------------------------------------------------ the key in the installer

        /// <summary>
        /// The key inside <paramref name="installer"/>, or null: the website put it there until 26 December 2026.  It is an unsigned attribute of the
        /// signer in the file's Authenticode signature (outside what the signature covers): a string reading
        /// "SpaceTide-Key:" and the key.  Only the PE header and the certificate table at the file's end are read.
        /// </summary>
        internal static string StampedKey(string installer)
        {
            try
            {
                using var file = new FileStream(installer, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                var head = new byte[(int)Math.Min(4096, file.Length)];
                if (Read(file, 0, head) != head.Length || head.Length < 0x40 || head[0] != 'M' || head[1] != 'Z') return null;
                int pe = BitConverter.ToInt32(head, 0x3c);
                if (pe < 0 || pe + 24 + 112 + 5 * 8 > head.Length || BitConverter.ToUInt32(head, pe) != 0x4550) return null;
                int magic = BitConverter.ToUInt16(head, pe + 24);
                if (magic != 0x10b && magic != 0x20b) return null;
                int optional = pe + 24, dirs = optional + (magic == 0x20b ? 112 : 96);
                if (BitConverter.ToUInt32(head, optional + (magic == 0x20b ? 108 : 92)) < 5) return null;
                long at = BitConverter.ToUInt32(head, dirs + 32), size = BitConverter.ToUInt32(head, dirs + 36);
                if (at == 0 || size < 16 || size > 1 << 20 || at + size != file.Length) return null;
                var table = new byte[size];
                if (Read(file, at, table) != size) return null;
                int length = BitConverter.ToInt32(table, 0);
                if (BitConverter.ToUInt16(table, 4) != 0x0200 || BitConverter.ToUInt16(table, 6) != 2 || length < 16 || length > size) return null;

                // ContentInfo { signedData, [0] { SignedData { ..., signerInfos SET { SignerInfo { ..., [1] attributes } } } } }
                var info = Der.At(table, 8, length);
                var infoKids = info.Kids(table);
                if (info.Tag != 0x30 || infoKids.Count != 2 || infoKids[1].Tag != 0xa0) return null;
                var signed = infoKids[1].Kids(table);
                if (signed.Count != 1 || signed[0].Tag != 0x30) return null;
                var signedKids = signed[0].Kids(table);
                var signers = signedKids[signedKids.Count - 1];
                if (signers.Tag != 0x31) return null;
                var signerList = signers.Kids(table);
                if (signerList.Count != 1 || signerList[0].Tag != 0x30) return null;
                var signerKids = signerList[0].Kids(table);
                var unsigned = signerKids[signerKids.Count - 1];
                if (unsigned.Tag != 0xa1) return null;
                foreach (var attribute in unsigned.Kids(table))
                {
                    var parts = attribute.Kids(table);
                    if (attribute.Tag != 0x30 || parts.Count != 2 || parts[1].Tag != 0x31) continue;
                    foreach (var value in parts[1].Kids(table))
                    {
                        // an IA5String, UTF8String or OCTET STRING whose words start "SpaceTide-Key:"
                        if (value.Tag != 0x16 && value.Tag != 0x0c && value.Tag != 0x04) continue;
                        string text = Encoding.ASCII.GetString(table, value.Inner, value.End - value.Inner);
                        if (!text.StartsWith(KeyWords, StringComparison.Ordinal)) continue;
                        string key = text.Substring(KeyWords.Length);
                        return Valid(key) ? key : null;
                    }
                }
                return null;
            }
            catch { return null; }
        }

        static int Read(Stream stream, long at, byte[] into)
        {
            stream.Position = at;
            int got = 0;
            while (got < into.Length)
            {
                int n = stream.Read(into, got, into.Length - got);
                if (n == 0) break;
                got += n;
            }
            return got;
        }

        /// <summary>One element of DER: its tag, where its content starts and where it ends.</summary>
        readonly struct Der
        {
            internal readonly int Tag, Inner, End;
            Der(int tag, int inner, int end) { Tag = tag; Inner = inner; End = end; }

            internal static Der At(byte[] b, int at, int limit)
            {
                if (at + 2 > limit) throw new InvalidDataException();
                int length = b[at + 1], head = 2;
                if ((length & 0x80) != 0)
                {
                    int n = length & 0x7f;
                    if (n < 1 || n > 3 || at + 2 + n > limit) throw new InvalidDataException();
                    length = 0;
                    for (int i = 0; i < n; i++) length = length << 8 | b[at + 2 + i];
                    head = 2 + n;
                }
                if (at + head + length > limit) throw new InvalidDataException();
                return new Der(b[at], at + head, at + head + length);
            }

            internal System.Collections.Generic.List<Der> Kids(byte[] b)
            {
                var kids = new System.Collections.Generic.List<Der>();
                for (int p = Inner; p < End;)
                {
                    var kid = At(b, p, End);
                    kids.Add(kid);
                    p = kid.End;
                }
                return kids;
            }
        }

        /// <summary>
        /// <c>SpaceTide.exe --take-key &lt;installer&gt;</c>, which the installer runs as it finishes: keeps the key of that
        /// installer beside this app.  An installer without one inside (every one since 27 December 2026, whose key is in its
        /// name and kept by Setup) leaves the key that is there.  Only a key from an installer
        /// Zitah LLC signed is taken.  A copy with a key gets its install number then, once (an update keeps it).
        /// </summary>
        internal static bool Take(string installer, string folder, StringBuilder report)
        {
            string key = StampedKey(installer);
            if (key == null)
            {
                report.AppendLine("No key inside this installer: the one beside the app, if any, stays.");
                if (ReadKey(folder) != null) Number(folder, report);
                return true;
            }
            if (!UpdateCheck.SignedBy(installer, UpdateCheck.Publisher))
            {
                report.AppendLine("This installer is not signed by " + UpdateCheck.Publisher + ": its key is not taken.");
                return false;
            }
            string path = Path.Combine(folder, KeyFile), part = path + ".new";
            try
            {
                File.WriteAllText(part, key + "\r\n", Encoding.ASCII);
                if (File.Exists(path)) File.Replace(part, path, null);
                else File.Move(part, path);
            }
            catch (Exception ex)
            {
                try { File.Delete(part); } catch { }
                report.AppendLine("The key could not be kept: " + ex.Message);
                return false;
            }
            report.AppendLine("The key of this installer is kept beside the app.");
            Number(folder, report);
            return true;
        }

        /// <summary>Makes this copy's install number when it has none: 16 random bytes.  Without one the key still works,
        /// so a failure here only reports.</summary>
        static void Number(string folder, StringBuilder report)
        {
            if (ReadInstall(folder) != null)
            {
                report.AppendLine("This copy keeps its install number.");
                return;
            }
            var bytes = new byte[16];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            string number = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            string path = Path.Combine(folder, InstallFile), part = path + ".new";
            try
            {
                File.WriteAllText(part, number + "\r\n", Encoding.ASCII);
                if (File.Exists(path)) File.Replace(part, path, null);
                else File.Move(part, path);
                report.AppendLine("This copy's install number is kept beside the app.");
            }
            catch (Exception ex)
            {
                try { File.Delete(part); } catch { }
                report.AppendLine("The install number could not be kept: " + ex.Message);
            }
        }

        /// <summary>Setup calls this separately as the original user, once for each installation and update.
        /// No scan, fingerprint, regular check-in or dependency on reaching the shop to finish installing.</summary>
        internal static bool ReportInstall()
        {
            if (!string.Equals(Branding.AppName, "SpaceTide", StringComparison.Ordinal) ||
                !Installed(Folder) || !UpdateCheck.SignedProgram()) return false;
            return Register(InstallAddress, Folder, typeof(UpdateDownload).Assembly.GetName().Version, out _, AppData.Dir) == Outcome.Done;
        }

        /// <param name="owner">The email address the license was bought with, as the website knows it, or null.</param>
        internal static Outcome Register(string address, string folder, Version version, out string owner, string data = null)
        {
            string to = owner = null, key = ReadKey(folder), number = ReadInstall(folder);
            if (key == null || number == null || version == null || !Installed(folder)) return Outcome.Refused;
            string release = UpdateCheck.Normal(version).ToString(version.Revision > 0 ? 4 : 3);
            Outcome Send() => Get(address, key, null, null, null, out _, out _, out to, 4000, number, release);
            var result = Send();
            if (result == Outcome.Failed)
            {
                // A lost acknowledgement is safe to retry. The shop counts the same number only once.
                System.Threading.Thread.Sleep(2000);
                result = Send();
            }
            owner = to;
            if (data != null)
            {
                if (result == Outcome.Done) KeepOwner(data, key, owner);
                if (result == Outcome.Done || result == Outcome.Revoked) RememberAccess(data, key, result == Outcome.Revoked);
            }
            return result;
        }

        /// <summary>Whom this copy is licensed to, for the About page: kept in the user's own data, with the start of the
        /// key's SHA-256, so that it is never shown for another key.</summary>
        const string OwnerFile = "licensed-to.txt";

        static string Mark(string key)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(key)), 0, 8);
        }

        // Setup and the updater run separately. A marker belongs to the key that got the reply, never to the
        // whole profile: a different purchase or a portable copy must not inherit the restriction.
        static string Revocation(string data, string key) => Path.Combine(data, "updates-" + Mark(key) + ".revoked");

        // If the data drive is held for recovery or read-only, still honour the reply in this session.
        static (string File, bool Revoked) _unsavedAccess;

        internal static bool Revoked(string data, string folder)
        {
            if (!Installed(folder) || ReadKey(folder) is not string key) return false;
            string file = Revocation(data, key);
            return _unsavedAccess.File == file ? _unsavedAccess.Revoked : File.Exists(file);
        }

        internal static void RememberAccess(string data, string key, bool revoked)
        {
            try
            {
                string file = Revocation(data, key);
                _unsavedAccess = (file, revoked);
                if (File.Exists(file) != revoked)
                {
                    if (AppData.IsHeld(data)) return;
                    if (revoked)
                    {
                        Directory.CreateDirectory(data);
                        using var marker = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
                    }
                    else File.Delete(file);
                }
                _unsavedAccess = default;
            }
            catch { }   // A profile that cannot be written must not stop an update.
        }

        internal static void KeepOwner(string data, string key, string owner)
        {
            if (key == null || !ValidOwner(owner)) return;
            try
            {
                if (AppData.IsHeld(data)) return;
                Directory.CreateDirectory(data);
                File.WriteAllText(Path.Combine(data, OwnerFile), Mark(key) + "\r\n" + owner + "\r\n");
            }
            catch { }   // only the About page goes without it
        }

        /// <summary>The email address the key in <paramref name="folder"/> was bought with, or null while that is not known.</summary>
        internal static string Owner(string data, string folder)
        {
            try
            {
                string key = ReadKey(folder);
                var file = new FileInfo(Path.Combine(data, OwnerFile));
                if (key == null || !file.Exists || file.Length > 2048) return null;
                var lines = File.ReadAllLines(file.FullName);
                return lines.Length == 2 && lines[0] == Mark(key) && ValidOwner(lines[1]) ? lines[1] : null;
            }
            catch { return null; }
        }

        /// <summary>An address to show: one @, and nothing that would not be seen or would turn the text around.</summary>
        static bool ValidOwner(string text)
        {
            if (text == null || text.Length > 254 || text.IndexOf('@') < 1 || text.IndexOf('@') != text.LastIndexOf('@') || text[text.Length - 1] == '@') return false;
            foreach (char c in text)
                if (char.IsWhiteSpace(c) || char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) return false;
            return true;
        }

        // ------------------------------------------------------------------ the download

        internal enum Outcome { Done, Refused, Failed, Cancelled, Revoked }

        /// <summary>
        /// Fetches the installer into <paramref name="file"/>: a POST of <paramref name="key"/> (and on a line of its own the
        /// <paramref name="install"/> number, when there is one) to <paramref name="address"/>, or without a key a GET.
        /// <paramref name="progress"/> is told the bytes so far and the whole (0 when unknown); <paramref name="cancelled"/>
        /// is asked between pieces, and once more when the fetch fails.  Refused: the website said no (a key it does not take, a refund).  The version and
        /// SHA-256 are the website's headers, or null without them.  Blocks: call it off the window's thread.
        /// </summary>
        internal static Outcome Fetch(string address, string key, string file, Action<long, long> progress, Func<bool> cancelled,
                                      out string version, out string sha256, int timeoutMs = 30000, string install = null)
        {
            var outcome = Get(address, key, file, progress, cancelled, out version, out sha256, out _, timeoutMs, install);
            return outcome == Outcome.Failed && cancelled?.Invoke() == true ? Outcome.Cancelled : outcome;
        }

        static Outcome Get(string address, string key, string file, Action<long, long> progress, Func<bool> cancelled,
                           out string version, out string sha256, out string owner, int timeoutMs, string install, string registration = null)
        {
            version = sha256 = owner = null;
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return Outcome.Failed;
            if (key != null && !Valid(key)) return Outcome.Failed;
            bool secure = key == null ? UpdateCheck.OurPage(address) : address == (registration == null ? Address : InstallAddress);
#if TESTS
            if (!secure && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) return Outcome.Failed;
#else
            if (!secure) return Outcome.Failed;
#endif
            IntPtr session = IntPtr.Zero, connection = IntPtr.Zero, request = IntPtr.Zero, body = IntPtr.Zero;
            bool written = false;
            try
            {
                session = UpdateCheck.WinHttp.WinHttpOpen("SpaceTide", UpdateCheck.WinHttp.AutomaticProxy, null, null, 0);
                if (session == IntPtr.Zero) session = UpdateCheck.WinHttp.WinHttpOpen("SpaceTide", UpdateCheck.WinHttp.DefaultProxy, null, null, 0);
                if (session == IntPtr.Zero) return Outcome.Failed;
                UpdateCheck.WinHttp.WinHttpSetTimeouts(session, timeoutMs, timeoutMs, timeoutMs, timeoutMs);
                uint protocols = UpdateCheck.WinHttp.Tls12 | UpdateCheck.WinHttp.Tls13;
                if (!UpdateCheck.WinHttp.WinHttpSetOption(session, UpdateCheck.WinHttp.SecureProtocols, ref protocols, 4))
                {
                    protocols = UpdateCheck.WinHttp.Tls12;
                    UpdateCheck.WinHttp.WinHttpSetOption(session, UpdateCheck.WinHttp.SecureProtocols, ref protocols, 4);
                }
                connection = UpdateCheck.WinHttp.WinHttpConnect(session, uri.Host, (ushort)uri.Port, 0);
                if (connection == IntPtr.Zero) return Outcome.Failed;
                request = UpdateCheck.WinHttp.WinHttpOpenRequest(connection, key != null ? "POST" : "GET", uri.PathAndQuery, null, null, IntPtr.Zero,
                    uri.Scheme == Uri.UriSchemeHttps ? UpdateCheck.WinHttp.Secure : 0);
                if (request == IntPtr.Zero) return Outcome.Failed;
                // Never follow a redirect carrying the license, even to another site of ours.
                uint disabled = UpdateCheck.WinHttp.DisableCookies;
                if (key != null) disabled |= UpdateCheck.WinHttp.DisableRedirects;
                if (!UpdateCheck.WinHttp.WinHttpSetOption(request, UpdateCheck.WinHttp.DisableFeature, ref disabled, 4))
                    return Outcome.Failed;
                bool sent;
                if (key != null)
                {
                    // the key (and the install number) as the body, never in the address; WinHTTP may read it until the answer comes
                    string fields = ValidInstall(install) ? key + "\n" + install : key;
                    if (registration != null) fields += "\n" + registration;
                    byte[] bytes = Encoding.ASCII.GetBytes(fields);
                    body = Marshal.AllocHGlobal(bytes.Length);
                    Marshal.Copy(bytes, 0, body, bytes.Length);
                    sent = UpdateCheck.WinHttp.WinHttpSendRequestBody(request, "Content-Type: text/plain; charset=us-ascii\r\n", uint.MaxValue,
                        body, (uint)bytes.Length, (uint)bytes.Length, IntPtr.Zero);
                }
                else sent = UpdateCheck.WinHttp.WinHttpSendRequest(request, IntPtr.Zero, 0, IntPtr.Zero, 0, 0, IntPtr.Zero);
                if (!sent || !UpdateCheck.WinHttp.WinHttpReceiveResponse(request, IntPtr.Zero)) return Outcome.Failed;
                if (body != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(body);
                    body = IntPtr.Zero;
                }
                uint status = 0, size = 4;
                if (!UpdateCheck.WinHttp.WinHttpQueryHeaders(request, UpdateCheck.WinHttp.StatusCode | UpdateCheck.WinHttp.AsNumber, IntPtr.Zero, ref status, ref size, IntPtr.Zero))
                    return Outcome.Failed;
                // A filter can also return 403. Only the shop's explicit revocation response identifies a blocked purchase.
                if (status == 403 && key != null && Header(request, "X-SpaceTide-Key") == "refused" &&
                    UpdateCheck.ReadBody(request, 256) == "{\"ok\":false,\"reason\":\"revoked\"}") return Outcome.Revoked;
                if (status == 403 || status == 404) return Outcome.Refused;
                if (registration != null)
                {
                    if (status != 204) return Outcome.Failed;
                    if (Header(request, "X-SpaceTide-Licensed-To") is string to) owner = Uri.UnescapeDataString(to);
                    return Outcome.Done;
                }
                if (status != 200) return Outcome.Failed;
                uint whole = 0;
                size = 4;
                if (!UpdateCheck.WinHttp.WinHttpQueryHeaders(request, UpdateCheck.WinHttp.ContentLength | UpdateCheck.WinHttp.AsNumber, IntPtr.Zero, ref whole, ref size, IntPtr.Zero))
                    whole = 0;
                if (whole > MaxBytes) return Outcome.Failed;
                version = Header(request, "X-SpaceTide-Version");
                sha256 = Header(request, "X-SpaceTide-SHA256");

                var chunk = new byte[64 * 1024];
                long got = 0;
                using (var output = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.Read))
                {
                    written = true;
                    while (true)
                    {
                        if (cancelled?.Invoke() == true) return Outcome.Cancelled;
                        if (!UpdateCheck.WinHttp.WinHttpReadData(request, chunk, (uint)chunk.Length, out uint read)) return Outcome.Failed;
                        if (read == 0) break;
                        output.Write(chunk, 0, (int)read);
                        got += read;
                        if (got > MaxBytes) return Outcome.Failed;
                        progress?.Invoke(got, whole);
                    }
                }
                if (got == 0 || whole != 0 && got != whole) return Outcome.Failed;
                written = false;   // complete: it stays
                return Outcome.Done;
            }
            catch { return Outcome.Failed; }
            finally
            {
                if (request != IntPtr.Zero) UpdateCheck.WinHttp.WinHttpCloseHandle(request);
                if (connection != IntPtr.Zero) UpdateCheck.WinHttp.WinHttpCloseHandle(connection);
                if (session != IntPtr.Zero) UpdateCheck.WinHttp.WinHttpCloseHandle(session);
                if (body != IntPtr.Zero) Marshal.FreeHGlobal(body);
                if (written) try { File.Delete(file); } catch { }
            }
        }

        static string Header(IntPtr request, string name)
        {
            var text = new StringBuilder(1024);
            uint length = (uint)(text.Capacity * 2);
            return UpdateCheck.WinHttp.WinHttpQueryHeaderText(request, UpdateCheck.WinHttp.Custom, name, text, ref length, IntPtr.Zero)
                ? text.ToString().Trim() : null;
        }

        // ------------------------------------------------------------------ the checks, and starting it

        /// <summary>
        /// Why <paramref name="held"/> is not the installer to start, or null when it is: the SHA-256 the website named
        /// (when it named one), Zitah LLC's signature, the product name of this edition (<paramref name="appName"/>) and a
        /// version newer than <paramref name="running"/> (and <paramref name="expected"/>, when given).  The caller keeps
        /// the file open, readable only, until the installer has started, so nothing can change it in between.
        /// </summary>
        internal static string Check(FileStream held, string sha256, string appName, Version running, Version expected)
        {
            if (held == null || held.Length == 0) return "empty";
            if (!string.IsNullOrEmpty(sha256))
            {
                held.Position = 0;
                using var hash = SHA256.Create();
                string found = BitConverter.ToString(hash.ComputeHash(held)).Replace("-", "");
                if (!string.Equals(found, sha256, StringComparison.OrdinalIgnoreCase)) return "SHA-256";
            }
            if (!UpdateCheck.SignedBy(held.Name, UpdateCheck.Publisher)) return "signature";
            var about = FileVersionInfo.GetVersionInfo(held.Name);
            if (!string.Equals(about.ProductName?.Trim(), appName, StringComparison.Ordinal)) return "product";
            if (!Version.TryParse(about.ProductVersion?.Trim() ?? "", out var version)) return "version";
            version = UpdateCheck.Normal(version);
            if (version <= UpdateCheck.Normal(running) || expected != null && version != UpdateCheck.Normal(expected)) return "version";
            return null;
        }

        internal enum Started { Yes, Declined, Failed }

        /// <summary>
        /// Starts the installer: silently but for its progress, closing what runs from the app's folder, and starting the
        /// app again when it is done (/RELAUNCH=1, installer\Updates.iss).  Windows asks the person whether to let it
        /// change the PC; Declined when they say no, here or (as the installer asks itself) when it ends early.
        /// <paramref name="process"/> is the installer, to wait for.
        /// </summary>
        internal static Started Start(string installer, out Process process)
        {
            process = null;
            try
            {
                var start = new ProcessStartInfo(installer, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RELAUNCH=1")
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(installer),
                };
                process = Process.Start(start);
                return process != null ? Started.Yes : Started.Failed;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return Started.Declined; }   // ERROR_CANCELLED
            catch { return Started.Failed; }
        }

        /// <summary>Each attempt gets a new folder. A cancelled download may still hold its file.</summary>
        internal static string FreshFolder()
        {
            try
            {
                string root = Downloads;
                Forget(root);
                if ((Directory.CreateDirectory(root).Attributes & FileAttributes.ReparsePoint) != 0) return null;
                return Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString("N"))).FullName;
            }
            catch { return null; }
        }

        /// <summary>Removes a download, and the folder it was in.</summary>
        internal static void Remove(string file)
        {
            try
            {
                File.Delete(file);
                Directory.Delete(Path.GetDirectoryName(file));
            }
            catch { }   // the next one empties it
        }

        static string Downloads => Path.Combine(Path.GetTempPath(), "SpaceTide update");

        internal static void Forget() => Forget(Downloads);

        // The temporary folder can already exist. Remove only our versioned installers in our
        // per-attempt folders. Leave links, other files, and folders containing anything else alone.
        internal static void Forget(string root)
        {
            try
            {
                if (!Directory.Exists(root) || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) return;
                foreach (string dir in Directory.EnumerateDirectories(root))
                {
                    if (!Guid.TryParseExact(Path.GetFileName(dir), "N", out _)) continue;
                    try
                    {
                        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) continue;
                        foreach (string file in Directory.GetFiles(dir, "SpaceTide-*-setup.exe"))
                        {
                            string name = Path.GetFileName(file);
                            string prefix = name.StartsWith("SpaceTide-Free-", StringComparison.Ordinal) ? "SpaceTide-Free-" : "SpaceTide-";
                            const string suffix = "-setup.exe";
                            int length = name.Length - prefix.Length - suffix.Length;
                            if (length > 0 && name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith(suffix, StringComparison.Ordinal) &&
                                Version.TryParse(name.Substring(prefix.Length, length), out _) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0)
                                Remove(file);
                        }
                    }
                    catch { }   // still in use or not empty
                }
                Directory.Delete(root);
            }
            catch { }   // the next check can try again
        }
    }
}
