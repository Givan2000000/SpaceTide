using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Spacetide.Core;

namespace Spacetide.Cli
{
    /// <summary>
    /// The check for a newer version: reading the website's version file, what is offered, which copies ask (a valid
    /// signature of the publisher), and the request itself against a small server on this PC (no internet): what it
    /// sends, and that every failure (not found, too long, no answer, nobody there) ends quietly with nothing.
    /// </summary>
    static class UpdateFixtures
    {
        internal static void Run(StringBuilder sb, string folder, Action<bool, string> check)
        {
            Directory.CreateDirectory(folder);
            string file = "# newest versions\r\nSpaceTide=1.5.0 https://www.spacetide.app/download\r\nSpaceTide Free=1.4.2 https://www.spacetide.app/get\r\n";
            var full = UpdateCheck.Read(file, "SpaceTide");
            var other = UpdateCheck.Read(file, "SpaceTide Free");
            check(full?.Version == new Version(1, 5, 0, 0) && full.Page == "https://www.spacetide.app/download" &&
                  other?.Version == new Version(1, 4, 2, 0) && other.Page == "https://www.spacetide.app/get",
                "each app reads only the line with its own name, and the page on it");
            check(UpdateCheck.Read(file, "SpaceTide Pro") == null && UpdateCheck.Read(file, "spacetide") == null && UpdateCheck.Read(file, "") == null &&
                  UpdateCheck.Read("", "SpaceTide") == null && UpdateCheck.Read(null, "SpaceTide") == null,
                "an app the file does not name, by its exact name, hears of nothing");
            check(UpdateCheck.Read("\uFEFFSpaceTide = 1.6\n", "SpaceTide")?.Version == new Version(1, 6, 0, 0) &&
                  UpdateCheck.Read("SpaceTide=1.6.0\tnot-a-page", "SpaceTide")?.Page == UpdateCheck.Website,
                "a byte order mark, spaces and a version of two numbers are read; a line without a page sends people to the website");
            check(UpdateCheck.Read("SpaceTide=1.5.0-beta", "SpaceTide") == null && UpdateCheck.Read("SpaceTide=", "SpaceTide") == null &&
                  UpdateCheck.Read("SpaceTide=latest https://www.spacetide.app/", "SpaceTide") == null &&
                  UpdateCheck.Read("<html><body>Not found</body></html>", "SpaceTide") == null,
                "a line that is not a version, or an error page, offers nothing");
            check(UpdateCheck.OurPage("https://www.spacetide.app/download") && UpdateCheck.OurPage("https://spacetide.app/") &&
                  UpdateCheck.OurPage("https://free.spacetide.app/x.zip") && !UpdateCheck.OurPage("http://www.spacetide.app/download") &&
                  !UpdateCheck.OurPage("https://www.spacetide.app.example.com/") && !UpdateCheck.OurPage("https://evilspacetide.app/") &&
                  !UpdateCheck.OurPage("https://user@www.spacetide.app/") && !UpdateCheck.OurPage("https://www.spacetide.app:8443/") &&
                  !UpdateCheck.OurPage("file:///C:/Windows/notepad.exe") && !UpdateCheck.OurPage("C:\\Windows\\notepad.exe"),
                "only an https page of spacetide.app is ever opened from the file");

            var running = new Version(1, 4, 0, 0);
            UpdateCheck.Release R(string v) => new UpdateCheck.Release { Version = UpdateCheck.Normal(Version.Parse(v)), Page = UpdateCheck.Website };
            check(UpdateCheck.Offers(R("1.5.0"), running, "") && UpdateCheck.Offers(R("1.4.1"), running, null) && UpdateCheck.Offers(R("1.4.0.1"), running, ""),
                "a newer version is offered");
            check(!UpdateCheck.Offers(R("1.4.0"), running, "") && !UpdateCheck.Offers(R("1.4"), running, "") && !UpdateCheck.Offers(R("1.3.9"), running, "") &&
                  !UpdateCheck.Offers(null, running, ""),
                "the version running, or an older one, is not offered");
            check(!UpdateCheck.Offers(R("1.5.0"), running, "1.5.0") && !UpdateCheck.Offers(R("1.5.0"), running, "1.5") && UpdateCheck.Offers(R("1.5.1"), running, "1.5.0") &&
                  UpdateCheck.Offers(R("1.5.0"), running, "not a version"),
                "a skipped version is not offered again, a later one is");

            // which copies ask: a valid signature, and the publisher's name on it
            string own = Process.GetCurrentProcess().MainModule.FileName;
            string framework = typeof(object).Assembly.Location;   // signed by Microsoft, as every .NET Framework file is
            var sw = Stopwatch.StartNew();
            bool ownSigned = UpdateCheck.SignedBy(own, UpdateCheck.Publisher);
            double ownMs = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            bool microsoft = UpdateCheck.SignedBy(framework, "Microsoft Corporation");
            double signedMs = sw.Elapsed.TotalMilliseconds;
            bool notOurs = UpdateCheck.SignedBy(framework, UpdateCheck.Publisher);
            string copy = Path.Combine(folder, "unsigned.exe");
            File.Copy(own, copy);
            check(!ownSigned && !UpdateCheck.SignedProgram() && microsoft && !notOurs && !UpdateCheck.SignedBy(copy, "Microsoft Corporation") &&
                  !UpdateCheck.SignedBy(Path.Combine(folder, "missing.exe"), UpdateCheck.Publisher) && !UpdateCheck.SignedBy(null, UpdateCheck.Publisher),
                $"only a copy signed by {UpdateCheck.Publisher} asks: this unsigned build does not ({ownMs:N1} ms to tell), a file Microsoft signed is " +
                $"Microsoft's ({signedMs:N1} ms) and not {UpdateCheck.Publisher}'s, a missing file is no one's");
            byte[] bytes = File.ReadAllBytes(framework);
            bytes[bytes.Length / 2] ^= 0xFF;
            string changed = Path.Combine(folder, "changed.dll");
            File.WriteAllBytes(changed, bytes);
            check(!UpdateCheck.SignedBy(changed, "Microsoft Corporation"), "a signed file changed after signing is no one's");

            // the request, against a server on this PC
            using (var server = new TestServer())
            {
                string address = server.Address + "/version.txt";
                server.Answer = () => (200, file);
                sw.Restart();
                var found = UpdateCheck.Ask("SpaceTide", address, 3000);
                double asked = sw.Elapsed.TotalMilliseconds;
                string request = server.LastRequest ?? "";
                var lines = request.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                var headers = lines.Skip(1).Select(l => l.Substring(0, Math.Max(0, l.IndexOf(':'))).Trim().ToLowerInvariant()).ToList();
                string agent = lines.FirstOrDefault(l => l.StartsWith("User-Agent:", StringComparison.OrdinalIgnoreCase)) ?? "";
                check(found?.Version == new Version(1, 5, 0, 0) && lines.Length > 0 && lines[0] == "GET /version.txt HTTP/1.1",
                    $"the whole request: a GET of the file, read and understood in {asked:N0} ms");
                check(headers.All(h => h == "host" || h == "user-agent" || h == "connection") && agent.Trim() == "User-Agent: SpaceTide",
                    "it sends nothing about the person or the PC: the address, \"User-Agent: SpaceTide\" and how to keep the connection (" +
                    string.Join(", ", headers) + "), no cookie, no key, no version");

                server.Answer = () => (404, "<html>Not found</html>");
                check(UpdateCheck.Ask("SpaceTide", address, 3000) == null, "a missing file (404) is nothing to tell");
                server.Answer = () => (200, file + new string('#', UpdateCheck.MaxBytes));
                check(UpdateCheck.Ask("SpaceTide", address, 3000) == null, $"an answer longer than {UpdateCheck.MaxBytes:N0} bytes is not the version file");
                server.Answer = () => (200, "");
                check(UpdateCheck.Ask("SpaceTide", address, 3000) == null, "an empty answer is nothing to tell");
                // WinHTTP keeps its time limits in steps of about 4 s: 1 s asked for gives up at about 4 s
                server.Answer = () => { Thread.Sleep(9000); return (200, file); };
                sw.Restart();
                var late = UpdateCheck.Ask("SpaceTide", address, 1000);
                double waited = sw.Elapsed.TotalMilliseconds;
                check(late == null && waited < 6000, $"no answer in time: given up after {waited:N0} ms (1 s asked for; the answer would have come at 9 s), nothing to tell");
            }
            sw.Restart();
            bool online = UpdateCheck.Online();
            double told = sw.Elapsed.TotalMilliseconds;
            check(told < 2000, $"Windows tells whether the PC is online, on this PC alone: {(online ? "online" : "offline")}, in {told:N1} ms (without a connection nothing is asked)");
            int closedPort;
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            closedPort = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            sw.Restart();
            var nobody = UpdateCheck.Ask("SpaceTide", $"http://127.0.0.1:{closedPort}/version.txt", 3000);
            check(nobody == null && sw.ElapsedMilliseconds < 3500, $"nobody there (offline): nothing to tell, after {sw.ElapsedMilliseconds:N0} ms");
            check(UpdateCheck.Fetch("http://www.spacetide.app/version.txt", 1000) == null && UpdateCheck.Fetch("ftp://www.spacetide.app/version.txt", 1000) == null &&
                  UpdateCheck.Fetch("not an address", 1000) == null,
                "only https is asked (plain http only to this PC, in the developer copy's own checks)");

            // the two settings, as the file keeps them
            string ini = Path.Combine(folder, "settings.ini");
            File.WriteAllText(ini, "ReopenLastScan=True\r\n");
            var fresh = UI.Settings.Read(ini);
            File.WriteAllText(ini, "CheckForUpdates=False\r\nUpdateSkip=1.5.0\r\n");
            var chosen = UI.Settings.Read(ini);
            var written = chosen.Entries().ToDictionary(e => e.Key, e => e.Value);
            var freshWritten = fresh.Entries().ToDictionary(e => e.Key, e => e.Value);
            check(fresh.CheckForUpdates && fresh.UpdateSkip == "" && !freshWritten.ContainsKey("UpdateSkip") && freshWritten["CheckForUpdates"] == "True" &&
                  !chosen.CheckForUpdates && chosen.UpdateSkip == "1.5.0" && written["CheckForUpdates"] == "False" && written["UpdateSkip"] == "1.5.0",
                "\"Check for new versions\" is on in a new profile; turned off, and a skipped version, are kept");
        }

        /// <summary>One answer per connection, on a port of its own on this PC; keeps the last request it was sent.</summary>
        internal sealed class TestServer : IDisposable
        {
            readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
            readonly Thread _thread;
            volatile bool _stopping;
            internal Func<(int Status, string Body)> Answer = () => (404, "");
            internal volatile string LastRequest;
            internal string Address => "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;

            internal TestServer()
            {
                _listener.Start();
                _thread = new Thread(Serve) { IsBackground = true, Name = "Version file test server" };
                _thread.Start();
            }

            void Serve()
            {
                while (!_stopping)
                {
                    TcpClient client;
                    try { client = _listener.AcceptTcpClient(); }
                    catch { return; }
                    using (client)
                    {
                        try
                        {
                            var stream = client.GetStream();
                            stream.ReadTimeout = 5000;
                            var request = new StringBuilder();
                            var buffer = new byte[2048];
                            while (!request.ToString().Contains("\r\n\r\n"))
                            {
                                int read = stream.Read(buffer, 0, buffer.Length);
                                if (read <= 0) break;
                                request.Append(Encoding.ASCII.GetString(buffer, 0, read));
                            }
                            LastRequest = request.ToString();
                            var (status, body) = Answer();
                            byte[] content = Encoding.UTF8.GetBytes(body);
                            string head = $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\nContent-Type: text/plain; charset=utf-8\r\n" +
                                          $"Content-Length: {content.Length}\r\nConnection: close\r\n\r\n";
                            byte[] start = Encoding.ASCII.GetBytes(head);
                            stream.Write(start, 0, start.Length);
                            stream.Write(content, 0, content.Length);
                        }
                        catch { }   // the client gave up (the timeout check)
                    }
                }
            }

            public void Dispose()
            {
                _stopping = true;
                _listener.Stop();
                _thread.Join(5000);
            }
        }
    }
}
