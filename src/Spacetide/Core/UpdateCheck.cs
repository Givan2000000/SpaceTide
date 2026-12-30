using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;

namespace Spacetide.Core
{
    /// <summary>
    /// Is there a newer SpaceTide?  The website keeps one small text file with the newest version of each app it
    /// offers, a line each: the app's name, "=", the version, and the page that offers it, for example
    /// <c>SpaceTide=1.5.0 https://www.spacetide.app/download</c>.  An app reads only the line with its own name
    /// (<see cref="Branding.AppName"/>), so each one hears only of its own newer version, and its page.
    ///
    /// The request is a plain GET of that file over HTTPS and says nothing about the person or the PC: no key, no ID,
    /// not even the version that asks (the user agent is "SpaceTide"), and no cookie is kept or sent.  It goes through
    /// WinHTTP, which is part of Windows, rather than .NET's web classes: those would load several more assemblies
    /// and their configuration into the app for one small file.  Nothing is downloaded or installed here.
    /// </summary>
    internal static class UpdateCheck
    {
        internal const string Address = "https://www.spacetide.app/version.txt";
        /// <summary>Where a line without a page of its own sends people.</summary>
        internal const string Website = "https://www.spacetide.app/";
        /// <summary>More than this is not the version file: the request stops reading.</summary>
        internal const int MaxBytes = 4096;

        internal sealed class Release
        {
            internal Version Version;
            internal string Page;
            internal string Number => Version.ToString(Version.Revision > 0 ? 4 : 3);
            public override string ToString() => Number + " " + Page;
        }

        /// <summary>The newest version the website names for <paramref name="appName"/>, or null when it cannot be told:
        /// offline, a timeout, an error page, a file without a line for this app.  Blocks: call it off the window's thread.</summary>
        internal static Release Ask(string appName, string address = Address, int timeoutMs = 10000) =>
            Read(Fetch(address, timeoutMs), appName);

        /// <summary>Whether Windows counts this PC as connected to the internet: the test behind the network icon by the
        /// clock (Network List Manager), asked on this PC alone.  Without a connection nothing is asked at all.  True
        /// when Windows cannot tell, as the request then finds out for itself.</summary>
        internal static bool Online()
        {
            object manager = null;
            try
            {
                var type = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"), false);   // CLSID_NetworkListManager
                if (type == null) return true;
                manager = Activator.CreateInstance(type);
                return !(type.InvokeMember("IsConnectedToInternet", System.Reflection.BindingFlags.GetProperty, null, manager, null) is bool online) || online;
            }
            catch { return true; }
            finally
            {
                if (manager != null && Marshal.IsComObject(manager)) Marshal.ReleaseComObject(manager);
            }
        }

        /// <summary>The line of the version file that names <paramref name="appName"/>; null if there is none, or it is
        /// not a version.  Lines starting with # and lines of other apps are passed over.</summary>
        internal static Release Read(string text, string appName)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(appName)) return null;
            foreach (string raw in text.TrimStart('\uFEFF').Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (line.Length == 0 || line[0] == '#' || eq <= 0) continue;
                if (!string.Equals(line.Substring(0, eq).Trim(), appName, StringComparison.Ordinal)) continue;
                string[] parts = line.Substring(eq + 1).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0 || !TryVersion(parts[0], out var version)) return null;
                return new Release { Version = version, Page = parts.Length > 1 && OurPage(parts[1]) ? parts[1] : Website };
            }
            return null;
        }

        /// <summary>A version as the file writes it: two to four numbers ("1.5", "1.5.0").</summary>
        static bool TryVersion(string text, out Version version)
        {
            version = null;
            if (text.Length > 32 || !Version.TryParse(text, out var parsed)) return false;
            version = Normal(parsed);
            return true;
        }

        /// <summary>Only an https page of the website is opened from the file; anything else sends people to the website.</summary>
        internal static bool OurPage(string page)
        {
            if (!Uri.TryCreate(page, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort ||
                uri.UserInfo.Length > 0) return false;
            string host = uri.Host;
            return host == "spacetide.app" || host.EndsWith(".spacetide.app", StringComparison.Ordinal);
        }

        /// <summary>1.5 is 1.5.0.0, so versions written with more or fewer numbers compare as people read them.</summary>
        internal static Version Normal(Version v) =>
            new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

        /// <summary>Whether <paramref name="found"/> is worth telling of: newer than the version running, and newer than the
        /// one the person chose to skip (empty when none was).</summary>
        internal static bool Offers(Release found, Version running, string skipped)
        {
            if (found?.Version == null || running == null) return false;
            if (found.Version <= Normal(running)) return false;
            return !(TryVersion(skipped ?? "", out var skip) && found.Version <= skip);
        }

        /// <summary>The publisher whose signature turns the check on.  Zitah LLC signs the downloads of the website
        /// (docs/RELEASING.md); a copy built from this source is unsigned, so it never asks and is brought up to date by
        /// building the newest source.</summary>
        internal const string Publisher = "Zitah LLC";

        // SpaceTide.exe hosts the desktop DLL in the x64 package. The CLR then has no managed entry
        // assembly. Check the actual program and the desktop code it loaded, on the same terms as a release.
        internal static bool SignedProgram() => SignedComponents(ShellIntegration.ExePath, typeof(UpdateCheck).Assembly.Location);

        internal static bool SignedComponents(string exe, string desktop) =>
            SignedBy(exe, Publisher) && (string.Equals(exe, desktop, StringComparison.OrdinalIgnoreCase) || SignedBy(desktop, Publisher));

        /// <summary>Whether <paramref name="file"/> carries a valid Authenticode signature of <paramref name="publisher"/>.
        /// Revocation is not looked up (no request of its own for it).  Reads the file: call it off the window's thread.</summary>
        internal static bool SignedBy(string file, string publisher)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return false;
            IntPtr fileInfo = IntPtr.Zero;
            try
            {
                var info = new WinTrust.FileInfo { Size = (uint)Marshal.SizeOf(typeof(WinTrust.FileInfo)), Path = file };
                fileInfo = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WinTrust.FileInfo)));
                Marshal.StructureToPtr(info, fileInfo, false);
                var data = new WinTrust.Data
                {
                    Size = (uint)Marshal.SizeOf(typeof(WinTrust.Data)),
                    UiChoice = WinTrust.NoUi,
                    RevocationChecks = WinTrust.RevokeNone,
                    UnionChoice = WinTrust.ChoiceFile,
                    File = fileInfo,
                    ProviderFlags = WinTrust.RevocationCheckNone,
                };
                if (WinTrust.WinVerifyTrust(new IntPtr(-1), WinTrust.GenericVerifyV2, ref data) != 0) return false;
                using var signer = new System.Security.Cryptography.X509Certificates.X509Certificate2(
                    System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(file));
                return string.Equals(signer.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false),
                    publisher, StringComparison.Ordinal);
            }
            catch { return false; }
            finally
            {
                if (fileInfo != IntPtr.Zero)
                {
                    Marshal.DestroyStructure(fileInfo, typeof(WinTrust.FileInfo));
                    Marshal.FreeHGlobal(fileInfo);
                }
            }
        }

        [SuppressUnmanagedCodeSecurity]
        static class WinTrust
        {
            internal static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            internal const uint NoUi = 2, RevokeNone = 0, ChoiceFile = 1, RevocationCheckNone = 0x10;

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            internal struct FileInfo
            {
                internal uint Size;
                [MarshalAs(UnmanagedType.LPWStr)] internal string Path;
                internal IntPtr Handle;
                internal IntPtr KnownSubject;
            }

            [StructLayout(LayoutKind.Sequential)]
            internal struct Data
            {
                internal uint Size;
                internal IntPtr PolicyCallbackData, SipClientData;
                internal uint UiChoice, RevocationChecks, UnionChoice;
                internal IntPtr File;
                internal uint StateAction;
                internal IntPtr StateData, UrlReference;
                internal uint ProviderFlags, UiContext;
                internal IntPtr SignatureSettings;
            }

            [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
            internal static extern int WinVerifyTrust(IntPtr window, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref Data data);
        }

        /// <summary>The body of a GET of <paramref name="address"/> (https), or null: no network, no answer in time, not
        /// 200 OK, empty or longer than <paramref name="most"/>.</summary>
        internal static string Fetch(string address, int timeoutMs, int most = MaxBytes)
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return null;
            bool secure = uri.Scheme == Uri.UriSchemeHttps;
#if TESTS
            // the developer copy's check of the whole request serves a file from this PC, where there is no certificate
            if (!secure && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) return null;
#else
            if (!secure) return null;
#endif
            IntPtr session = IntPtr.Zero, connection = IntPtr.Zero, request = IntPtr.Zero;
            try
            {
                // Windows' own proxy settings (Windows 8.1 and later); before that, the proxy WinHTTP was told of
                session = WinHttp.WinHttpOpen("SpaceTide", WinHttp.AutomaticProxy, null, null, 0);
                if (session == IntPtr.Zero) session = WinHttp.WinHttpOpen("SpaceTide", WinHttp.DefaultProxy, null, null, 0);
                if (session == IntPtr.Zero) return null;
                // (WinHTTP keeps these in steps of about 4 s: 10 s gives up after about 12 s)
                WinHttp.WinHttpSetTimeouts(session, timeoutMs, timeoutMs, timeoutMs, timeoutMs);
                // TLS 1.2 and 1.3; a Windows that does not know 1.3 is asked for 1.2 alone
                uint protocols = WinHttp.Tls12 | WinHttp.Tls13;
                if (!WinHttp.WinHttpSetOption(session, WinHttp.SecureProtocols, ref protocols, 4))
                {
                    protocols = WinHttp.Tls12;
                    WinHttp.WinHttpSetOption(session, WinHttp.SecureProtocols, ref protocols, 4);
                }
                connection = WinHttp.WinHttpConnect(session, uri.Host, (ushort)uri.Port, 0);
                if (connection == IntPtr.Zero) return null;
                request = WinHttp.WinHttpOpenRequest(connection, "GET", uri.PathAndQuery, null, null, IntPtr.Zero, secure ? WinHttp.Secure : 0);
                if (request == IntPtr.Zero) return null;
                // a long text comes packed (Windows 8.1 and later)
                uint packed = WinHttp.AnyPacking;
                if (most > MaxBytes) WinHttp.WinHttpSetOption(request, WinHttp.Decompression, ref packed, 4);
                uint noCookies = WinHttp.DisableCookies;
                WinHttp.WinHttpSetOption(request, WinHttp.DisableFeature, ref noCookies, 4);
                if (!WinHttp.WinHttpSendRequest(request, IntPtr.Zero, 0, IntPtr.Zero, 0, 0, IntPtr.Zero) ||
                    !WinHttp.WinHttpReceiveResponse(request, IntPtr.Zero)) return null;
                uint status = 0, size = 4;
                if (!WinHttp.WinHttpQueryHeaders(request, WinHttp.StatusCode | WinHttp.AsNumber, IntPtr.Zero, ref status, ref size, IntPtr.Zero) ||
                    status != 200) return null;
                return ReadBody(request, most);
            }
            catch { return null; }   // winhttp.dll missing or refused: the same as no network
            finally
            {
                if (request != IntPtr.Zero) WinHttp.WinHttpCloseHandle(request);
                if (connection != IntPtr.Zero) WinHttp.WinHttpCloseHandle(connection);
                if (session != IntPtr.Zero) WinHttp.WinHttpCloseHandle(session);
            }
        }

        internal static string ReadBody(IntPtr request, int most)
        {
            var body = new MemoryStream();
            var chunk = new byte[most > MaxBytes ? 65536 : 1024];
            while (true)
            {
                if (!WinHttp.WinHttpReadData(request, chunk, (uint)chunk.Length, out uint read)) return null;
                if (read == 0) break;
                body.Write(chunk, 0, (int)read);
                if (body.Length > most) return null;
            }
            return body.Length == 0 ? null : new UTF8Encoding(false).GetString(body.GetBuffer(), 0, (int)body.Length);
        }

        /// <summary>WinHTTP, as this and <see cref="UpdateDownload"/> use it.</summary>
        [SuppressUnmanagedCodeSecurity]
        internal static class WinHttp
        {
            internal const uint DefaultProxy = 0, AutomaticProxy = 4;
            internal const uint Secure = 0x00800000;                          // WINHTTP_FLAG_SECURE
            internal const uint SecureProtocols = 84, Tls12 = 0x00000800, Tls13 = 0x00002000;
            internal const uint DisableFeature = 63, DisableCookies = 0x00000001, DisableRedirects = 0x00000002;
            internal const uint Decompression = 118, AnyPacking = 3;          // WINHTTP_OPTION_DECOMPRESSION
            internal const uint StatusCode = 19, AsNumber = 0x20000000;       // WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER
            internal const uint ContentLength = 5, Custom = 65535;            // WINHTTP_QUERY_CONTENT_LENGTH, WINHTTP_QUERY_CUSTOM

            [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            internal static extern IntPtr WinHttpOpen(string agent, uint accessType, string proxy, string bypass, uint flags);
            [DllImport("winhttp.dll", SetLastError = true)]
            internal static extern bool WinHttpSetTimeouts(IntPtr handle, int resolve, int connect, int send, int receive);
            [DllImport("winhttp.dll", SetLastError = true)]
            internal static extern bool WinHttpSetOption(IntPtr handle, uint option, ref uint value, uint length);
            [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            internal static extern IntPtr WinHttpConnect(IntPtr session, string server, ushort port, uint reserved);
            [DllImport("winhttp.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            internal static extern IntPtr WinHttpOpenRequest(IntPtr connection, string verb, string path, string version, string referrer, IntPtr acceptTypes, uint flags);
            [DllImport("winhttp.dll", SetLastError = true)]
            internal static extern bool WinHttpSendRequest(IntPtr request, IntPtr headers, uint headersLength, IntPtr optional, uint optionalLength, uint totalLength, IntPtr context);
            /// <summary>With headers of its own and a body (null-terminated headers: length uint.MaxValue).  The body must
            /// stay where it is until WinHttpReceiveResponse returns.</summary>
            [DllImport("winhttp.dll", EntryPoint = "WinHttpSendRequest", CharSet = CharSet.Unicode, SetLastError = true)]
            internal static extern bool WinHttpSendRequestBody(IntPtr request, string headers, uint headersLength, IntPtr optional, uint optionalLength, uint totalLength, IntPtr context);
            [DllImport("winhttp.dll", SetLastError = true)]
            internal static extern bool WinHttpReceiveResponse(IntPtr request, IntPtr reserved);
            [DllImport("winhttp.dll", SetLastError = true)]
            internal static extern bool WinHttpQueryHeaders(IntPtr request, uint infoLevel, IntPtr name, ref uint buffer, ref uint length, IntPtr index);
            /// <summary>A header by its name (WINHTTP_QUERY_CUSTOM) as text; length is in bytes.</summary>
            [DllImport("winhttp.dll", EntryPoint = "WinHttpQueryHeaders", CharSet = CharSet.Unicode, SetLastError = true)]
            internal static extern bool WinHttpQueryHeaderText(IntPtr request, uint infoLevel, string name, StringBuilder buffer, ref uint length, IntPtr index);
            [DllImport("winhttp.dll", SetLastError = true)]
            internal static extern bool WinHttpReadData(IntPtr request, [Out] byte[] buffer, uint toRead, out uint read);
            [DllImport("winhttp.dll")]
            internal static extern bool WinHttpCloseHandle(IntPtr handle);
        }
    }
}
