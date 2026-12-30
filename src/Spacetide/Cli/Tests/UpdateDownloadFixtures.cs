using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Spacetide.Core;
using Spacetide.UI;

namespace Spacetide.Cli
{
    /// <summary>
    /// Download and install: the buyer's key, in the installer's name (kept by Setup) or inside an earlier one (kept by <c>--take-key</c>), the
    /// download against a small server on this PC (no internet), and the checks before an installer may start.  Never
    /// starts an installer.
    /// </summary>
    static class UpdateDownloadFixtures
    {
        // Keep both halves visibly synthetic in the public test source.
        internal static readonly string Key = Encode("{\"k\":\"license\",\"s\":\"cs_test_example\"}") + "." + Encode("signature-of-the-website-test");

        // For a machine running an unsigned preview, point the test at a genuine older installer.
        // Only its bytes are used. It must pass the same publisher check as an installed copy.
        internal static string SignedSample => Environment.GetEnvironmentVariable("SPACETIDE_TEST_SIGNED_INSTALLER") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SpaceTide", "SpaceTide.exe");

        static string Encode(string text) =>
            Convert.ToBase64String(Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        internal static void Run(StringBuilder sb, string folder, Action<bool, string> check)
        {
            Directory.CreateDirectory(folder);

            // A check or retry cleans up old installers without sweeping a shared temporary directory.
            string updates = Path.Combine(folder, "update cleanup");
            string old = Directory.CreateDirectory(Path.Combine(updates, Guid.NewGuid().ToString("N"))).FullName;
            string free = Directory.CreateDirectory(Path.Combine(updates, Guid.NewGuid().ToString("N"))).FullName;
            string unrelated = Directory.CreateDirectory(Path.Combine(updates, "other")).FullName;
            const string setup = "SpaceTide-1.2.0-setup.exe";
            string setupFree = Path.Combine(free, "SpaceTide-Free-1.2.3.4-setup.exe");
            File.WriteAllText(Path.Combine(old, setup), "");
            File.WriteAllText(setupFree, "");
            string[] keep = { Path.Combine(updates, setup), Path.Combine(unrelated, setup), Path.Combine(free, "SpaceTide-log-setup.exe"),
                              Path.Combine(free, "keep.txt") };
            foreach (string file in keep) File.WriteAllText(file, "kept");
            UpdateDownload.Forget(updates);
            check(!Directory.Exists(old) && !File.Exists(setupFree) && keep.All(file => File.Exists(file) && File.ReadAllText(file) == "kept"),
                "cleanup removes only the full and Free installers in their own download folders");

            // ---- the key, as the website writes it
            check(UpdateDownload.Valid(Key) && !UpdateDownload.Valid(null) && !UpdateDownload.Valid("") && !UpdateDownload.Valid("abc.def") &&
                  !UpdateDownload.Valid(Key.Replace(".", "")) && !UpdateDownload.Valid(Key + ".x") && !UpdateDownload.Valid("." + Key.Replace(".", "")) &&
                  !UpdateDownload.Valid(Key.Replace("c", "c ")) && !UpdateDownload.Valid(Key.Replace("c", "+")) && !UpdateDownload.Valid(new string('a', 1100) + ".b"),
                "a key is base64url, a dot and base64url; anything else is not one");

            // ---- the key in the installer's signature
            string Put(string name, byte[] bytes)
            {
                string path = Path.Combine(folder, name);
                File.WriteAllBytes(path, bytes);
                return path;
            }
            string stamped = Put("stamped.exe", FakeInstaller(false, KeyAttribute("SpaceTide-Key:" + Key)));
            check(UpdateDownload.StampedKey(stamped) == Key, "the key the website stamped into the signature, as an unsigned attribute of the signer, is read");
            check(UpdateDownload.StampedKey(Put("plus.exe", FakeInstaller(true, KeyAttribute("SpaceTide-Key:" + Key)))) == Key &&
                  UpdateDownload.StampedKey(Put("utf8.exe", FakeInstaller(false, KeyAttribute("SpaceTide-Key:" + Key, 0x0c)))) == Key &&
                  UpdateDownload.StampedKey(Put("second.exe", FakeInstaller(false, KeyAttribute("Something else"), KeyAttribute("SpaceTide-Key:" + Key)))) == Key,
                "also in a 64-bit file, as a UTF8String, and after another attribute");
            check(UpdateDownload.StampedKey(Put("none.exe", FakeInstaller(false))) == null &&
                  UpdateDownload.StampedKey(Put("other.exe", FakeInstaller(false, KeyAttribute("Something else")))) == null &&
                  UpdateDownload.StampedKey(Put("bad.exe", FakeInstaller(false, KeyAttribute("SpaceTide-Key:not a key")))) == null,
                "no unsigned attributes, another attribute, or words that are not a key: no key");
            byte[] whole = File.ReadAllBytes(stamped);
            byte[] cut = whole.Take(whole.Length - 9).ToArray();
            byte[] notPe = (byte[])whole.Clone();
            notPe[0] = (byte)'X';
            byte[] longer = whole.Concat(new byte[16]).ToArray();   // the table no longer ends the file
            check(UpdateDownload.StampedKey(Put("cut.exe", cut)) == null && UpdateDownload.StampedKey(Put("notpe.exe", notPe)) == null &&
                  UpdateDownload.StampedKey(Put("longer.exe", longer)) == null && UpdateDownload.StampedKey(Path.Combine(folder, "missing.exe")) == null &&
                  UpdateDownload.StampedKey(Process.GetCurrentProcess().MainModule.FileName) == null,
                "a file cut short, not a program, with more after its signature, missing, or not signed at all: no key, no error");

            // ---- --take-key, which the installer runs: only a signed installer's key is kept
            string app = Path.Combine(folder, "app");
            Directory.CreateDirectory(app);
            string keyFile = Path.Combine(app, UpdateDownload.KeyFile), installFile = Path.Combine(app, UpdateDownload.InstallFile);
            var report = new StringBuilder();
            bool tookUnsigned = UpdateDownload.Take(stamped, app, report);
            check(!tookUnsigned && !File.Exists(keyFile) && !File.Exists(installFile) && report.ToString().Contains("not signed"),
                $"a key in an installer {UpdateCheck.Publisher} did not sign is not kept, and no install number is made");
            bool tookNothing = UpdateDownload.Take(Path.Combine(folder, "none.exe"), app, report);
            check(tookNothing && !File.Exists(keyFile) && !File.Exists(installFile), "a copy without a key (SpaceTide Free) gets no install number");
            File.WriteAllText(keyFile, Key + "\r\n");
            bool tookNone = UpdateDownload.Take(Path.Combine(folder, "none.exe"), app, report);
            check(tookNone && UpdateDownload.ReadKey(app) == Key, "an installer without a key (one the app fetched itself) leaves the kept key alone");
            string number = UpdateDownload.ReadInstall(app) ?? "";
            UpdateDownload.Take(Path.Combine(folder, "none.exe"), app, report);
            string other = Path.Combine(folder, "other app");
            Directory.CreateDirectory(other);
            File.WriteAllText(Path.Combine(other, UpdateDownload.KeyFile), Key + "\r\n");
            UpdateDownload.Take(Path.Combine(folder, "none.exe"), other, report);
            check(UpdateDownload.ValidInstall(number) && UpdateDownload.ReadInstall(app) == number && !File.Exists(installFile + ".new") &&
                  UpdateDownload.ValidInstall(UpdateDownload.ReadInstall(other)) && UpdateDownload.ReadInstall(other) != number,
                "a copy with a key gets an install number of its own, 32 hexadecimal digits at random, and an update keeps it");
            // the key from the installer's name, which Setup has written by then (installer\Updates.iss)
            const string shortKey = "license1.ABCDEFGH23456789";
            string kept = UpdateDownload.ReadInstall(other), fresh = Path.Combine(folder, "fresh app");
            Directory.CreateDirectory(fresh);
            foreach (string place in new[] { other, fresh })
            {
                File.WriteAllText(Path.Combine(place, UpdateDownload.KeyFile), shortKey + "\r\n");
                UpdateDownload.Take(Path.Combine(folder, "none.exe"), place, report);
            }
            check(UpdateDownload.Valid(shortKey) && UpdateDownload.ReadKey(other) == shortKey && UpdateDownload.ReadInstall(other) == kept &&
                  UpdateDownload.ReadKey(fresh) == shortKey && UpdateDownload.ValidInstall(UpdateDownload.ReadInstall(fresh)),
                "the shorter key from an installer's name works the same: a new copy gets its number, one with a longer key before keeps its own");
            File.WriteAllText(installFile, "not a number\r\n");
            string junkNumber = UpdateDownload.ReadInstall(app);
            File.WriteAllText(installFile, number.ToUpperInvariant());
            string upper = UpdateDownload.ReadInstall(app);
            File.WriteAllText(installFile, "  " + number + "\r\n\r\n");
            check(junkNumber == null && upper == null && UpdateDownload.ReadInstall(app) == number && !UpdateDownload.ValidInstall(null) &&
                  !UpdateDownload.ValidInstall(number + "0") && !UpdateDownload.ValidInstall(number.Substring(1)),
                "the install number is read with spaces and line ends around it; anything else is none");
            File.WriteAllText(keyFile, "  " + Key + "  \r\n\r\n");
            string spaced = UpdateDownload.ReadKey(app);
            File.WriteAllText(keyFile, "not a key at all");
            string junk = UpdateDownload.ReadKey(app);
            File.WriteAllText(keyFile, Key + new string(' ', 3000));
            string big = UpdateDownload.ReadKey(app);
            File.Delete(keyFile);
            check(spaced == Key && junk == null && big == null && UpdateDownload.ReadKey(app) == null && UpdateDownload.ReadKey(Path.Combine(folder, "nowhere")) == null,
                "the kept key is read with spaces and line ends around it; anything else, an oversized file or none is no key");
            bool portable = UpdateDownload.Installed(app);
            File.WriteAllBytes(Path.Combine(app, "unins000.exe"), new byte[1]);
            check(!portable && UpdateDownload.Installed(app), "a copy counts as installed when its uninstaller sits beside it (a portable copy gets the download page)");

            // ---- the download, against a server on this PC
            byte[] installer = new byte[700 * 1024 + 123];
            new Random(7).NextBytes(installer);
            string sha = Hex(installer);
            string into = Path.Combine(folder, "download.exe");
            using (var server = new DownloadServer())
            {
                string register = server.Address + "/api/install";
                var release = new Version(1, 5, 0, 0);
                server.Answer = () => new DownloadServer.Reply { Status = 204 };
                check(UpdateDownload.Register(register, app, release, out _) == UpdateDownload.Outcome.Refused &&
                      UpdateDownload.Register(register, other, release, out _) == UpdateDownload.Outcome.Refused && server.Requests == 0,
                    "no registration from a copy without a key or from a portable folder");
                File.WriteAllText(keyFile, Key);
                File.Delete(installFile);
                check(UpdateDownload.Register(register, app, release, out _) == UpdateDownload.Outcome.Refused && server.Requests == 0,
                    "no registration without the installation number");
                File.WriteAllText(installFile, number);
                check(UpdateDownload.Register(register, app, release, out _) == UpdateDownload.Outcome.Done && server.Requests == 1 &&
                      server.LastRequest.StartsWith("POST /api/install HTTP/1.1") && !server.LastRequest.Contains(Key) &&
                      !server.LastRequest.Contains(number) && server.LastBody == Key + "\n" + number + "\n1.5.0" && !File.Exists(into),
                    "setup sends only the key, number and version in the body, with no download");
                server.Answer = () => new DownloadServer.Reply { Status = 204, Headers = "X-SpaceTide-Licensed-To: j%C3%B6rg%2Bpc%40example.com\r\n" };
                string data = Path.Combine(folder, "data");
                var told = UpdateDownload.Register(register, app, release, out string owner);
                UpdateDownload.KeepOwner(data, Key, owner);
                bool shown = told == UpdateDownload.Outcome.Done && owner == "j\u00f6rg+pc@example.com" && UpdateDownload.Owner(data, app) == owner;
                UpdateDownload.KeepOwner(data, Key, "two words@example.com");
                UpdateDownload.KeepOwner(data, Key, "a@example.com\u202e");
                shown &= UpdateDownload.Owner(data, app) == owner && UpdateDownload.Owner(data, folder) == null;
                File.WriteAllText(keyFile, Key + "x");
                shown &= UpdateDownload.Owner(data, app) == null;
                File.WriteAllText(keyFile, Key);
                check(shown, "the address the website answers with is kept for this key alone, and only an address");
                int attempts = 0, asked = server.Requests;
                server.Answer = () => new DownloadServer.Reply { Status = ++attempts == 1 ? 503 : 204 };
                check(UpdateDownload.Register(register, app, release, out _) == UpdateDownload.Outcome.Done && attempts == 2 &&
                      server.LastBody == Key + "\n" + number + "\n1.5.0", "one retry after a temporary failure keeps the same install number");
                server.Answer = () => new DownloadServer.Reply { Status = 403 };
                check(UpdateDownload.Register(register, app, release, out _) == UpdateDownload.Outcome.Refused && server.Requests == asked + 3,
                    "a refused license is never retried");
                using (var elsewhere = new DownloadServer())
                {
                    server.Answer = () => new DownloadServer.Reply { Status = 307, Headers = "Location: " + elsewhere.Address + "/api/install\r\n" };
                    check(UpdateDownload.Fetch(server.Address + "/api/update", Key, into, null, null, out _, out _, 3000) == UpdateDownload.Outcome.Failed &&
                          UpdateDownload.Register(register, app, release, out _) == UpdateDownload.Outcome.Failed &&
                          elsewhere.Requests == 0 && !File.Exists(into), "a redirect can never forward either licensed request");
                }
                File.Delete(keyFile);
                server.Answer = () => new DownloadServer.Reply
                {
                    Body = installer,
                    Headers = "X-SpaceTide-Version: 1.6.0\r\nX-SpaceTide-SHA256: " + sha + "\r\n",
                };
                var steps = new List<(long Got, long Whole)>();
                var sw = Stopwatch.StartNew();
                var outcome = UpdateDownload.Fetch(server.Address + "/api/update", Key, into, (g, w) => steps.Add((g, w)), () => false, out string version, out string sum, 3000, number);
                double ms = sw.Elapsed.TotalMilliseconds;
                string head = server.LastRequest ?? "";
                var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                var names = lines.Skip(1).Select(l => l.Substring(0, Math.Max(0, l.IndexOf(':'))).Trim().ToLowerInvariant()).ToList();
                check(outcome == UpdateDownload.Outcome.Done && File.Exists(into) && File.ReadAllBytes(into).SequenceEqual(installer) && version == "1.6.0" && sum == sha,
                    $"the installer is fetched whole ({installer.Length:N0} bytes in {ms:N0} ms), with the version and SHA-256 the website named");
                check(lines.Length > 0 && lines[0] == "POST /api/update HTTP/1.1" && server.LastBody == Key + "\n" + number &&
                      names.All(n => n == "host" || n == "user-agent" || n == "connection" || n == "content-type" || n == "content-length") &&
                      !head.Contains(Key) && !head.Contains(number),
                    "the key and the copy's install number go as the body of a POST, never in the address or a header; nothing about the PC is sent (" + string.Join(", ", names) + ")");
                check(steps.Count > 1 && steps.Last().Got == installer.Length && steps.All(s => s.Whole == installer.Length) &&
                      steps.Zip(steps.Skip(1), (a, b) => b.Got > a.Got).All(x => x),
                    $"the card is told the progress: {steps.Count} steps up to the whole");

                server.Answer = () => new DownloadServer.Reply { Body = installer };
                File.Delete(into);
                outcome = UpdateDownload.Fetch(server.Address + "/SpaceTide-Free-1.6.0-setup.exe", null, into, null, null, out version, out sum, 3000);
                check(outcome == UpdateDownload.Outcome.Done && (server.LastRequest ?? "").StartsWith("GET /SpaceTide-Free-1.6.0-setup.exe HTTP/1.1") &&
                      server.LastBody == "" && version == null && sum == null,
                    "SpaceTide Free sends no key: a GET of its installer by name");
                File.Delete(into);

                foreach (int status in new[] { 403, 404 })
                {
                    server.Answer = () => new DownloadServer.Reply { Status = status, Body = Encoding.ASCII.GetBytes("No.") };
                    outcome = UpdateDownload.Fetch(server.Address + "/api/update", Key, into, null, null, out _, out _, 3000);
                    check(outcome == UpdateDownload.Outcome.Refused && !File.Exists(into), $"{status} (a key the website does not take, a refund): refused, no file");
                }
                check(server.LastBody == Key, "a copy without an install number sends its key alone");
                UpdateDownload.Fetch(server.Address + "/api/update", Key, into, null, null, out _, out _, 3000, "not a number");
                check(server.LastBody == Key, "and a broken one is not sent");
                server.Answer = () => new DownloadServer.Reply { Status = 503, Body = Encoding.ASCII.GetBytes("Later.") };
                outcome = UpdateDownload.Fetch(server.Address + "/api/update", Key, into, null, null, out _, out _, 3000);
                check(outcome == UpdateDownload.Outcome.Failed && !File.Exists(into), "an error page (503): failed, no file");

                server.Answer = () => new DownloadServer.Reply { Body = installer, Length = installer.Length + 5000, Send = installer.Length / 2 };
                outcome = UpdateDownload.Fetch(server.Address + "/api/update", Key, into, null, null, out _, out _, 3000);
                check(outcome == UpdateDownload.Outcome.Failed && !File.Exists(into), "the connection lost halfway: failed, the part is removed");

                server.Answer = () => new DownloadServer.Reply { Length = UpdateDownload.MaxBytes + 1, Send = 0 };
                outcome = UpdateDownload.Fetch(server.Address + "/api/update", Key, into, null, null, out _, out _, 3000);
                check(outcome == UpdateDownload.Outcome.Failed && !File.Exists(into), $"more than {UpdateDownload.MaxBytes >> 20} MB announced: not fetched");

                server.Answer = () => new DownloadServer.Reply { Body = installer, ChunkDelayMs = 20 };
                bool stop = false;
                sw.Restart();
                outcome = UpdateDownload.Fetch(server.Address + "/api/update", Key, into, (g, w) => stop = true, () => stop, out _, out _, 3000);
                check(outcome == UpdateDownload.Outcome.Cancelled && !File.Exists(into) && sw.ElapsedMilliseconds < 2000,
                    $"Cancel: stopped after the first piece ({sw.ElapsedMilliseconds:N0} ms), the part is removed");
            }
            check(UpdateDownload.Fetch("http://www.spacetide.app/api/update", Key, into, null, null, out _, out _, 1000) == UpdateDownload.Outcome.Failed &&
                  UpdateDownload.Fetch("https://example.com/api/update", Key, into, null, null, out _, out _, 1000) == UpdateDownload.Outcome.Failed &&
                  UpdateDownload.Fetch("https://free.spacetide.app/api/update", Key, into, null, null, out _, out _, 1000) == UpdateDownload.Outcome.Failed &&
                  UpdateDownload.Fetch("https://www.spacetide.app/other", Key, into, null, null, out _, out _, 1000) == UpdateDownload.Outcome.Failed &&
                  UpdateDownload.Fetch("not an address", Key, into, null, null, out _, out _, 1000) == UpdateDownload.Outcome.Failed && !File.Exists(into),
                "the key is only ever sent over https to spacetide.app (plain http only to this PC, in the developer copy's own checks)");

            CancelAtOnce(Path.Combine(folder, "cancel"), offerOf: new Version(99, 0, 0), check);

            // ---- the checks before an installer starts
            string own = Process.GetCurrentProcess().MainModule.FileName;
            string unsigned = Path.Combine(folder, "unsigned.exe");
            File.Copy(own, unsigned, true);
            using (var held = new FileStream(unsigned, FileMode.Open, FileAccess.Read, FileShare.Read))
                check(UpdateDownload.Check(held, null, Branding.AppName, new Version(0, 1), null) == "signature",
                    $"a file {UpdateCheck.Publisher} did not sign never starts");
            string installed = SignedSample;
            if (File.Exists(installed) && UpdateCheck.SignedBy(installed, UpdateCheck.Publisher))
            {
                string signed = Path.Combine(folder, "signed.exe");
                File.Copy(installed, signed, true);
                // Two paths exercise the x64 launcher's signature gate. Neither file is run.
                check(UpdateCheck.SignedComponents(signed, signed) && UpdateCheck.SignedComponents(installed, signed) &&
                      !UpdateCheck.SignedComponents(unsigned, signed) && !UpdateCheck.SignedComponents(signed, unsigned) &&
                      !UpdateCheck.SignedComponents(signed, null),
                    "updates require our signature on the program and on any separate desktop assembly");
                var info = FileVersionInfo.GetVersionInfo(signed);
                var its = UpdateCheck.Normal(Version.Parse(info.ProductVersion.Trim()));
                string name = info.ProductName.Trim();
                string right = Hex(File.ReadAllBytes(signed));
                using var held = new FileStream(signed, FileMode.Open, FileAccess.Read, FileShare.Read);
                string ok = UpdateDownload.Check(held, right, name, new Version(0, 1), its);
                string okNoSum = UpdateDownload.Check(held, null, name, new Version(0, 1), null);
                string badSum = UpdateDownload.Check(held, new string('0', 64), name, new Version(0, 1), null);
                string otherApp = UpdateDownload.Check(held, right, name == "SpaceTide" ? "SpaceTide Free" : "SpaceTide", new Version(0, 1), null);
                string same = UpdateDownload.Check(held, right, name, its, null);
                string notNamed = UpdateDownload.Check(held, right, name, new Version(0, 1), new Version(its.Major, its.Minor + 1, 0));
                check(ok == null && okNoSum == null, $"{name} {its.ToString(3)}, signed by {UpdateCheck.Publisher}, newer than the version running: may start (with its SHA-256, or without one named)");
                check(badSum == "SHA-256" && otherApp == "product" && same == "version" && notNamed == "version",
                    "another SHA-256 than the website named, the other edition (SpaceTide Free never installs the full app, nor the other way), " +
                    "the version running, or another version than named: never starts");
                bool written;
                try
                {
                    using (new FileStream(signed, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { }
                    written = true;
                }
                catch (IOException) { written = false; }
                check(!written, "while it is held for starting, nothing can change the checked file");
            }
            else if (Environment.GetEnvironmentVariable("SPACETIDE_TEST_SIGNED_INSTALLER") != null)
                check(false, "the supplied installer must exist and be signed by the publisher");
            else sb.AppendLine("NOTE  no signed SpaceTide installed on this PC: the checks of a signed installer were not run");
        }

        static string Hex(byte[] bytes)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        // ------------------------------------------------------------------ a made-up signed installer

        /// <summary>Cancel while the server says nothing: the card has its buttons back at once, another download goes its own
        /// way, and what the first one comes back with is nobody's.</summary>
        static void CancelAtOnce(string folder, Version offerOf, Action<bool, string> check)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, UpdateDownload.KeyFile), Key + "\r\n");
            string downloads = Path.Combine(Path.GetTempPath(), "SpaceTide update");
            using var server = new DownloadServer();
            System.Windows.Threading.Dispatcher window = null;
            using var ready = new ManualResetEventSlim();
            var thread = new Thread(() =>
            {
                window = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                ready.Set();
                System.Windows.Threading.Dispatcher.Run();
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait();
            int changes = 0;
            void Changed() => changes++;
            UpdateInstall.Stage Now() => window.Invoke(() => UpdateInstall.Now);
            var offer = new UpdateCheck.Release { Version = offerOf, Page = "https://www.spacetide.app/download" };
            void Begin() => window.Invoke(() => UpdateInstall.Begin(offer, window, startWhenReady: false));
            try
            {
                window.Invoke(() =>
                {
                    UpdateInstall.ResetForTest();
                    UpdateInstall.FolderForTest = folder;
                    UpdateInstall.RunningForTest = new Version(0, 1);
                    UpdateInstall.AddressForTest = server.Address + "/api/update";
                    UpdateInstall.Changed += Changed;
                });
                server.Answer = () => new DownloadServer.Reply { Silent = true };
                Begin();
                bool asked = SpinWait.SpinUntil(() => server.Requests == 1, 5000);
                var clock = Stopwatch.StartNew();
                var (after, told) = window.Invoke(() =>
                {
                    int before = changes;
                    UpdateInstall.Cancel();
                    return (UpdateInstall.Now, changes - before);
                });
                check(asked && after == UpdateInstall.Stage.None && told == 1 && clock.ElapsedMilliseconds < 500,
                    $"Cancel while the server does not answer: the card is back at once ({clock.ElapsedMilliseconds} ms)");

                // the next one, while the first still waits: a file of another program, so that it ends at the checks
                var other = new byte[300_000];
                server.Answer = () => new DownloadServer.Reply { Body = other, ChunkDelayMs = 20 };
                Begin();
                bool going = SpinWait.SpinUntil(() => window.Invoke(() => UpdateInstall.Received) > 0, 5000);
                server.HangUp();
                Thread.Sleep(150);
                var stage = Now();
                bool ended = SpinWait.SpinUntil(() => Now() == UpdateInstall.Stage.Failed, 5000);
                check(going && stage == UpdateInstall.Stage.Downloading && ended && window.Invoke(() => UpdateInstall.Problem) == "signature",
                    "a download begun after it goes its own way, whatever the first one ends with");

                // cancelled just as everything is there
                Begin();
                window.Invoke(() => UpdateInstall.Cancel());
                bool emptied = SpinWait.SpinUntil(() => !Directory.Exists(downloads) || !Directory.EnumerateFileSystemEntries(downloads).Any(), 5000);
                check(Now() == UpdateInstall.Stage.None && emptied, "nothing of a cancelled download is left behind");
            }
            finally
            {
                window.Invoke(() => { UpdateInstall.Changed -= Changed; UpdateInstall.ResetForTest(); });
                window.InvokeShutdown();
                thread.Join(5000);
            }
        }

        static byte[] D(int tag, params byte[][] parts)
        {
            int n = parts.Sum(p => p.Length);
            var head = new List<byte> { (byte)tag };
            if (n < 0x80) head.Add((byte)n);
            else if (n < 0x100) head.AddRange(new[] { (byte)0x81, (byte)n });
            else if (n < 0x10000) head.AddRange(new[] { (byte)0x82, (byte)(n >> 8), (byte)n });
            else head.AddRange(new[] { (byte)0x83, (byte)(n >> 16), (byte)(n >> 8), (byte)n });
            return head.Concat(parts.SelectMany(p => p)).ToArray();
        }

        static readonly byte[] SignedData = { 0x06, 0x09, 0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x07, 0x02 };
        static readonly byte[] UnstructuredName = { 0x06, 0x09, 0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x09, 0x02 };

        /// <summary>An unsigned attribute holding <paramref name="text"/>, as the website's stamp writes it (an IA5String).</summary>
        internal static byte[] KeyAttribute(string text, int tag = 0x16) =>
            D(0x30, UnstructuredName, D(0x31, D(tag, Encoding.ASCII.GetBytes(text))));

        /// <summary>
        /// A program's headers and a certificate table at its end, holding the shape of an Authenticode signature: one
        /// signer, with these unsigned attributes (none: without the [1] set).  Not a real signature: Windows finds it
        /// unsigned.
        /// </summary>
        internal static byte[] FakeInstaller(bool pe64, params byte[][] unsignedAttributes)
        {
            var signerParts = new List<byte[]> { D(0x02, new byte[] { 1 }), D(0x30), D(0x30), D(0x30), D(0x04, new byte[] { 1, 2, 3 }) };
            if (unsignedAttributes.Length > 0) signerParts.Add(D(0xa1, unsignedAttributes));
            byte[] signedData = D(0x30, D(0x02, new byte[] { 1 }), D(0x31), D(0x30, D(0x06, new byte[] { 0x2a })), D(0x31, D(0x30, signerParts.ToArray())));
            byte[] info = D(0x30, SignedData, D(0xa0, signedData));
            int length = 8 + info.Length, padded = (length + 7) & ~7;
            var table = new byte[padded];
            BitConverter.GetBytes(length).CopyTo(table, 0);
            BitConverter.GetBytes((ushort)0x0200).CopyTo(table, 4);
            BitConverter.GetBytes((ushort)2).CopyTo(table, 6);
            info.CopyTo(table, 8);

            var headers = new byte[0x200];
            headers[0] = (byte)'M';
            headers[1] = (byte)'Z';
            BitConverter.GetBytes(0x40).CopyTo(headers, 0x3c);
            BitConverter.GetBytes(0x4550).CopyTo(headers, 0x40);                          // "PE\0\0"
            BitConverter.GetBytes((ushort)(pe64 ? 0x8664 : 0x14c)).CopyTo(headers, 0x44);
            BitConverter.GetBytes((ushort)(pe64 ? 240 : 224)).CopyTo(headers, 0x54);
            int optional = 0x58, dirs = optional + (pe64 ? 112 : 96);
            BitConverter.GetBytes((ushort)(pe64 ? 0x20b : 0x10b)).CopyTo(headers, optional);
            BitConverter.GetBytes(16).CopyTo(headers, optional + (pe64 ? 108 : 92));
            BitConverter.GetBytes(0x200).CopyTo(headers, dirs + 32);                     // the certificate table, by file offset
            BitConverter.GetBytes(padded).CopyTo(headers, dirs + 36);
            return headers.Concat(table).ToArray();
        }
    }

    /// <summary>A server on this PC that answers each connection once, in pieces, and keeps the last request and its body.</summary>
    internal sealed class DownloadServer : IDisposable
    {
        internal sealed class Reply
        {
            internal int Status = 200;
            internal byte[] Body = new byte[0];
            internal string Headers = "";
            /// <summary>The Content-Length to announce; the body's own by default.</summary>
            internal long? Length;
            /// <summary>Bytes of the body to send before closing; all by default.</summary>
            internal int Send = -1;
            internal int ChunkDelayMs;
            /// <summary>Wait for HangUp after the last piece, as on a stalled download.</summary>
            internal bool KeepOpen;
            /// <summary>The connection stays open and nothing is said on it, until <see cref="HangUp"/>.</summary>
            internal bool Silent;
        }

        readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
        readonly Thread _thread;
        volatile bool _stopping;
        internal Func<Reply> Answer = () => new Reply { Status = 404 };
        internal volatile string LastRequest, LastBody;
        internal int Requests;
        readonly List<TcpClient> _silent = new List<TcpClient>();
        internal void HangUp() { lock (_silent) { foreach (var client in _silent) client.Dispose(); _silent.Clear(); } }
        internal string Address => "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;

        internal DownloadServer()
        {
            _listener.Start();
            _thread = new Thread(Serve) { IsBackground = true, Name = "Download test server" };
            _thread.Start();
        }

        void Serve()
        {
            while (!_stopping)
            {
                TcpClient client;
                try { client = _listener.AcceptTcpClient(); }
                catch { return; }
                {
                    try
                    {
                        var stream = client.GetStream();
                        stream.ReadTimeout = 5000;
                        var got = new List<byte>();
                        var buffer = new byte[4096];
                        int end;
                        while ((end = IndexOf(got, "\r\n\r\n")) < 0)
                        {
                            int read = stream.Read(buffer, 0, buffer.Length);
                            if (read <= 0) break;
                            got.AddRange(buffer.Take(read));
                        }
                        if (end < 0) continue;
                        string head = Encoding.ASCII.GetString(got.Take(end + 4).ToArray());
                        int length = 0;
                        foreach (string line in head.Split(new[] { "\r\n" }, StringSplitOptions.None))
                            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(line.Substring(15).Trim(), out length);
                        var body = got.Skip(end + 4).ToList();
                        while (body.Count < length)
                        {
                            int read = stream.Read(buffer, 0, buffer.Length);
                            if (read <= 0) break;
                            body.AddRange(buffer.Take(read));
                        }
                        LastRequest = head;
                        LastBody = Encoding.ASCII.GetString(body.ToArray());
                        Interlocked.Increment(ref Requests);
                        var reply = Answer();
                        if (reply.Silent)
                        {
                            lock (_silent) _silent.Add(client);
                            client = null;
                            continue;
                        }
                        string start = $"HTTP/1.1 {reply.Status} {(reply.Status == 200 ? "OK" : "No")}\r\nContent-Type: application/octet-stream\r\n" +
                                       $"Content-Length: {reply.Length ?? reply.Body.Length}\r\n{reply.Headers}Connection: close\r\n\r\n";
                        byte[] bytes = Encoding.ASCII.GetBytes(start);
                        stream.Write(bytes, 0, bytes.Length);
                        int send = reply.Send < 0 ? reply.Body.Length : Math.Min(reply.Send, reply.Body.Length);
                        for (int at = 0; at < send && !_stopping; at += 16 * 1024)
                        {
                            stream.Write(reply.Body, at, Math.Min(16 * 1024, send - at));
                            stream.Flush();
                            if (reply.ChunkDelayMs > 0) Thread.Sleep(reply.ChunkDelayMs);
                        }
                        if (reply.KeepOpen)
                        {
                            lock (_silent) _silent.Add(client);
                            client = null;
                        }
                    }
                    catch { }   // the client gave up (Cancel)
                    finally { client?.Dispose(); }
                }
            }
        }

        static int IndexOf(List<byte> bytes, string text)
        {
            for (int i = 0; i + text.Length <= bytes.Count; i++)
            {
                int j = 0;
                while (j < text.Length && bytes[i + j] == text[j]) j++;
                if (j == text.Length) return i;
            }
            return -1;
        }

        public void Dispose()
        {
            _stopping = true;
            _listener.Stop();
            _thread.Join(5000);
            HangUp();
        }
    }
}
