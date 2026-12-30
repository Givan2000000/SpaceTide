using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Overview, what is said of each place that can be scanned: the drives, the Linux distributions, the recent groups.
    public partial class HomeView
    {
        sealed class Place
        {
            internal string Target, Icon, Name, NameTip;
            internal string Figure, FigureTip;      // the number beside the name
            internal double Used = -1;              // the part of it that is used; below 0 where nobody knows
            internal bool Low;
            internal string UsedShare, UsedText, Device, DeviceTip, Status, StatusTip, Method, MethodTip;
            internal readonly List<Button> Links = new List<Button>(), Buttons = new List<Button>();
            internal readonly List<FrameworkElement> More = new List<FrameworkElement>();
            internal string[] Paths;
            internal VolumeInfo Drive;
            internal FileTree Tree;                 // its open results, and where it is in them
            internal bool Unread;                   // a drive without a scan, and none running
            internal int Node = -1;
            internal bool Whole;                    // the results are of all of it, not of one folder on it
            internal Action Open;                   // shows its results in Explore; null without any

            /// <summary>All that is shown of it, in one text: a place that says the same as before keeps its box.</summary>
            internal string Says() => string.Join("\n", new object[]
            {
                Target, Icon, Name, NameTip, Figure, FigureTip, Used.ToString("F3"), Low, UsedShare, UsedText, Device, DeviceTip, Status, StatusTip, Method, MethodTip, Unread,
                Tree == null ? 0 : RuntimeHelpers.GetHashCode(Tree), Tree?.Version, Tree?.Metric, Node, Whole, Open != null,
            }.Concat(Links.Concat(Buttons).Concat(More).SelectMany(part => new object[] { Text(part), part.ToolTip, part.IsEnabled })));

            internal static string Text(object part) => part is TextBlock text ? text.Text : part is Button button ? Text(button.Content) :
                part is Panel panel ? string.Join("\n", panel.Children.Cast<object>().Select(Text)) : part as string;
        }

        Button Link(string text, string tip, Action chosen)
        {
            var link = new Button { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, Style = (Style)FindResource("PlaceLink"), ToolTip = tip };
            link.Click += (s, e) => chosen();
            return link;
        }

        static string Age(DateTime when) => Words.Age(when.ToUniversalTime().ToFileTimeUtc());

        static string ScannedText(DateTime when) => string.Format(Words.Get("Scanned {0}"), Age(when));

        void OpenIn(FileTree tree, int node)
        {
            if (AppState.I.Tree != tree) AppState.I.SetTree(tree);
            _main.ShowSavedExplore(node);
        }

        // ------------------------------------------------------------------ a drive

        /// <summary>The newest open results with this drive in them: its own, those of a group, or what a running scan has so far.</summary>
        static (FileTree Tree, int Node) ResultsOf(VolumeInfo drive)
        {
            var now = AppState.I.Tree;
            if (now?.LiveSession != null && now.FindByPath(drive.Root) is int there && there >= 0) return (now, there);
            AppState.I.Trees.TryGetValue(drive.Root, out var tree);
            var combined = AppState.I.Trees.Values.Where(t => t.IsSet && t.Parts.Contains(drive.Root, StringComparer.OrdinalIgnoreCase))
                .OrderByDescending(t => t.ScannedOf(drive.Root)).FirstOrDefault();
            if (combined != null && (tree == null || combined.ScannedOf(drive.Root) >= tree.ScannedAt)) tree = combined;
            return (tree, tree?.FindByPath(drive.Root) ?? -1);
        }

        Place DrivePlace(VolumeInfo v)
        {
            var (tree, node) = ResultsOf(v);
            bool low = v.AlmostFull;
            var place = new Place
            {
                Target = v.Root, Paths = new[] { v.Root }, Icon = "IcDrive", Name = v.DisplayNameIn(Words.Get), Drive = v, Tree = tree, Node = node >= 0 ? node : tree?.Root ?? -1, Whole = node >= 0,
                Low = low, Figure = string.Format(Words.Get(low ? "{0} free, almost full" : "{0} free"), Format.Bytes(v.FreeBytes)),
            };
            if (v.TotalBytes > 0)
            {
                place.Used = v.UsedBytes / (double)v.TotalBytes;
                place.UsedShare = Format.Percent(Math.Round(place.Used * 100) / 100, 0);
                place.UsedText = string.Format(Words.Get("{0} used of {1}"), Format.Bytes(v.UsedBytes), Format.Bytes(v.TotalBytes));
            }
            SayDevice(place, v);
            SayMethod(place, v);
            SayTracking(place, v);
            SayState(place, v);
            if (v.Eject != null)
            {
                var eject = V.Button(Words.Get("Eject…"), async (s, e) => await EjectDrive(v));
                eject.IsEnabled = !_ejecting;
                eject.ToolTip = string.Format(Words.Get("Safely eject {0}"), place.Name);
                AutomationProperties.SetName(eject, string.Format(Words.Get("Eject {0}"), place.Name));
                place.Buttons.Insert(0, eject);
            }
            return place;
        }

        /// <summary>The file system and the kind of device, with TRIM where it is on: such a drive erases what is deleted, which
        /// decides whether a deleted file can ever be brought back.</summary>
        static void SayDevice(Place place, VolumeInfo v)
        {
            bool? erases = TrimStatus.ErasesDeleted(v, TrimStatus.WindowsSendsTrim(string.Equals(v.FileSystem, "ReFS", StringComparison.OrdinalIgnoreCase)));
            bool trimOff = erases == false && v.Trim == true;   // an SSD that takes the command, with Windows set not to send it
            string device = Words.Get(v.DeviceDescription) + (erases == true ? " (" + Words.Get("TRIM on") + ")" : trimOff ? " (" + Words.Get("TRIM off") + ")" : "");
            place.Device = string.Join(", ", new[] { v.FileSystemName, device }.Where(text => !string.IsNullOrEmpty(text)));
            place.DeviceTip = erases == true ? Words.Get("This drive erases deleted data automatically (TRIM), so deleted files often cannot be recovered after a few seconds.")
                : trimOff ? Words.Get("Deleted files stay on this SSD until their space is needed again.") : null;
        }

        /// <summary>How a scan will read it, said before the scan: the standard way is slow, so with the reason.</summary>
        void SayMethod(Place place, VolumeInfo v)
        {
            bool asAdministrator = false;
#if TESTS
            asAdministrator = FakeDrives != null && !StandardRights;   // the made-up drives as most people see them: started as administrator
#endif
            string whySlow = ScanEngine.WhyNotFast(v, Settings.Current.ScanOptionsFor(v.Root).Method, asAdministrator, Words.Get);
            place.Method = Words.Get(whySlow == null ? "Fast scan" : "Standard scan");
            place.MethodTip = whySlow == null ? Words.Get("Fast scan reads the drive's file index.")
                : Words.Get("Scanning this drive takes much longer, because SpaceTide has to read it folder by folder.") + " " + whySlow;
            if (whySlow == null || !ScanEngine.CanFastScanIfElevated(v)) return;
            bool restart = !asAdministrator && !Elevation.IsAdministrator;
            place.Links.Add(Link(Words.Get(restart ? "Enable Fast scan…" : "Enable Fast scan"),
                Words.Get(restart ? "Restart as administrator for faster full scans." : "Use the drive\u2019s file index for faster full scans."), _main.EnableFastScan));
        }

        void SayTracking(Place place, VolumeInfo v)
        {
            if (!v.IsLocal || !v.IsNtfs) return;
            if (TrackingSetup.Offered(v, Settings.Current.JournalRefresh))
            {
                var setup = Link(Words.Get("Enable faster rescans…"), Words.Get("Your next scan of this drive can be much faster. See how."), () => SetUpTracking(v));
                setup.IsEnabled = !TrackingSetup.IsPending(v.Letter);
                AutomationProperties.SetName(setup, string.Format(Words.Get("Enable faster rescans on {0}"), v.Letter + ":"));
                place.Links.Add(setup);
            }
            else place.MethodTip += "\n" + Words.Get(v.JournalActive == true ? "After one full scan, SpaceTide only looks at what changed."
                : "Windows could not report whether it tracks changes on this drive.");
        }

        /// <summary>Whether it was scanned, and the button for it.  While a scan runs the button leads into what it has so far.</summary>
        void SayState(Place place, VolumeInfo v)
        {
            var tree = place.Tree;
            string state = _main.ScanStateOf(v.Root, out bool behind);
            var live = behind ? null : _main.ActiveScan?.For(v.Root);
            if (tree != null && (live == null || live.Ready != null)) place.Open = () => OpenIn(tree, place.Node);
            if (live != null)
            {
                place.Status = Words.Get(live.Status);
                place.Buttons.Add(V.Button(Words.Get(live.Ready != null ? "Open results" : "Browse scan"), (s, e) => Browse(live)));
                place.Buttons[0].IsEnabled = !live.Unavailable;
                return;
            }
            var saved = tree == null ? ScanCache.Find(v.Root) : null;
            if (saved != null) place.Open = () => _ = _main.OpenSavedScan(saved);
            if (saved != null || _tiles && place.Open != null)
                place.Buttons.Add(V.Button(Words.Get("Open results"), (s, e) => place.Open()));
            string scan = place.Whole || saved != null ? Words.Get("Scan again") : v.Letter != '\0' ? string.Format(Words.Get("Scan {0}"), v.Letter + ":") : Words.Get("Scan");
            place.Buttons.Add(ScanButton(scan, v.Root));
            var when = tree?.ScannedOf(v.Root) ?? default;
            place.Status = state != null ? Words.Get(state) : tree != null ? ScannedText(when) : saved != null ? ScannedText(saved.CheckedAt) : Words.Get("Ready to scan");
            place.Unread = tree == null && saved == null && state == null;
            if (tree == null) return;
            string files = tree.Files[place.Node].ToString("N0");
            // (its last scan may have been of one folder on it)
            place.StatusTip = place.Whole ? string.Format(Words.Get("Ready, scanned {0}, {1} files"), Age(when), files)
                : string.Format(Words.Get("Last scan here: {0}, {1}, {2} files"), tree.RootPath, Age(when), files);
            if (!place.Whole && state == null) place.Status = ExploreView.ShortName(tree.RootPath) + ", " + Age(when);
        }

        /// <summary>Off while a scan has the place already: nothing is read twice at once.</summary>
        Button ScanButton(string text, string target)
        {
            var button = V.Button(text, (s, e) => _main.ScanOverview(target));
            if (!_main.BeingScanned(target)) return button;
            button.IsEnabled = false;
            button.ToolTip = Words.Get("Scanning now");
            ToolTipService.SetShowOnDisabled(button, true);
            return button;
        }

        async void Browse(LiveScan.Part part)
        {
            if (part.Ready != null) await _main.OpenLocations("explore", part.Path);
            else _main.BrowseLocation(part.Path);
        }

        // ------------------------------------------------------------------ Linux

        readonly Dictionary<string, string> _startingLinux = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// A Linux distribution of WSL: what it takes on the Windows drive - known without starting it - and a way to look
        /// inside, which does start it and says so.  Nothing else in the app starts one.
        /// </summary>
        Place LinuxPlace(WslDistro d)
        {
            bool one = d.Version == 1;
            var here = _mounted.Where(m => string.Equals(m.Distro, d.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            bool running = here.Count != 0 || WslSessions.Current?.InUse(d.Name) == true;
            bool starting = _startingLinux.TryGetValue(d.Name, out string phase);
            string disk = one ? d.Folder : d.DiskFile, target = one ? d.Folder : d.Root;
            string drive = disk.Length >= 2 && disk[1] == ':' ? disk.Substring(0, 2).ToUpperInvariant() : "";
            FileTree tree = null;
            if (!one) AppState.I.Trees.TryGetValue(d.Root + "\\", out tree);
            bool whole = tree != null && string.Equals(tree.RootPath.TrimEnd('\\'), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            string kept = Words.Alone(drive.Length > 0 ? string.Format(Words.Get(one ? "a folder on {0}" : "one disk file on {0}"), drive) : Words.Get(one ? "a folder" : "one disk file"));
            var place = new Place
            {
                Target = target, Paths = new[] { target }, Icon = "IcTerminal", Name = d.Name, Tree = tree, Node = tree?.Root ?? -1, Whole = whole,
                Figure = one ? "" : d.DiskFileBytes < 0 ? Words.Get("Its virtual disk file was not found")
                    : drive.Length > 0 ? string.Format(Words.Get("{0} on {1}"), Format.Bytes(d.DiskFileBytes), drive) : Format.Bytes(d.DiskFileBytes),
                FigureTip = d.DiskFileBytes >= 0 && !one ? disk + "\n" + Words.Get("The file grows as Linux uses more space, and does not shrink automatically when files are deleted there.") : disk,
                Device = string.Join(", ", Words.Get("Linux (WSL)"), one ? Words.Get("WSL 1") : "ext4", kept),
                DeviceTip = Words.Get(one ? "WSL 1: Linux files kept as ordinary files in a folder of the Windows drive" : "WSL 2: a Linux file system inside one disk file on the Windows drive"),
                Status = one ? Words.Get("SpaceTide reads this Linux distribution from its folder on the Windows drive.")
                    : Words.Get(running ? "Running" : "Stopped") + ", " + Words.Get("Read-only") +
                        (tree == null ? "" : " · " + ScannedText(tree.ScannedAt)),
                StatusTip = tree == null ? one ? null : Words.Get("SpaceTide keeps this Linux distribution available until you stop it or exit the app.") : string.Format(Words.Get("Scanned {0}, {1} files in {2}"), Age(tree.ScannedAt), tree.Files[tree.Root].ToString("N0"), tree.RootPath),
            };
            // after a look inside: how much of the disk file the files in it account for
            long used = whole && !one ? tree.VolumeTotalBytes - tree.VolumeFreeBytes : 0;
            if (used > 0)
                place.More.Add(Fact(string.Format(Words.Get("{0} used inside"), Format.Bytes(used)), d.DiskFileBytes > used ? Words.Get("Linux freed this space, but its disk file has not shrunk.") : null, "Text2"));
            if (tree != null)
            {
                place.Open = () => OpenIn(tree, tree.Root);
                place.Buttons.Add(V.Button(Words.Get("Open results"), (s, e) => place.Open()));
            }
            if (starting)
            {
                place.Status = place.StatusTip = phase;
            }
            else if (!one && running && _main.ScanStateOf(target, out _) is string step)
                place.Status = Words.Get(step) + " · " + Words.Get("Read-only");
            if (!one && (!running || starting))
            {
                place.Buttons.Add(V.Button(Words.Get("Start now"), (s, e) => StartLinux(d, scan: false)));
                place.Buttons.Add(V.Button(Words.Get("Start and scan"), (s, e) => StartLinux(d, scan: true)));
                if (starting) foreach (var button in place.Buttons) button.IsEnabled = false;
            }
            else
            {
                if (!one)
                {
                    var stop = V.Button(Words.Get("Stop distro") + "…", (s, e) => StopLinux(d));
                    stop.IsEnabled = !_main.ReadingLinux(target);
                    place.Buttons.Add(stop);
                }
                place.Buttons.Add(ScanButton(Words.Get(tree != null ? "Scan again" : "Scan"), target));
            }
            if (!one && running && !starting)
            {
                foreach (var mount in here.Where(m => m.Partition)) place.More.Add(OtherDisk(d, mount.Folder, mount));
                foreach (string mounted in WslScanner.OtherDisks(d.Name))
                    if (!mounted.StartsWith("/mnt/wsl/", StringComparison.Ordinal) && !here.Exists(m => m.Folder == mounted))
                        place.More.Add(OtherDisk(d, mounted));
            }
            return place;
        }

        /// <summary>Another disk the last look found mounted in it (Docker's images, "wsl --mount"): a scan of its own.</summary>
        FrameworkElement OtherDisk(WslDistro d, string mounted, WslMount mount = null)
        {
            string at = d.Root + mounted.Replace('/', '\\');
            var scan = Link(Words.Get("Scan"), string.Format(Words.Get("Scan {0}"), at), () => _main.ScanOverview(at));
            scan.IsEnabled = !_main.BeingScanned(at);
            scan.Margin = V.Space(left: 12);
            var row = new WrapPanel();
            row.Children.Add(Fact(mounted, string.Format(Words.Get("Another disk, mounted in {0} at {1}. A scan of the distro does not include it."), d.Name, mounted), "Text2"));
            row.Children.Add(scan);
            if (mount != null)
            {
                var unmount = Link(Words.Get("Unmount") + "…", at + " (" + mount.Device + ")", () => Unmount(mount));
                unmount.Margin = V.Space(left: 12);
                unmount.IsEnabled = !_main.ReadingLinux(at);
                row.Children.Add(unmount);
            }
            return row;
        }

        async void StartLinux(WslDistro distro, bool scan)
        {
            var sessions = WslSessions.Current;
#if TESTS
            if (FakeDrives != null || FakeDistros != null) return;
#endif
            string name = distro.Name, key = "wsl:" + name;
            if (sessions == null || _startingLinux.ContainsKey(name)) return;
            string title = name + " · " + Words.Get("Linux (WSL)");
            void Show(string phase)
            {
                _startingLinux[name] = phase;
                _main.ShowToolActivity(this, "home", title, operation: key, now: phase);
                RefreshDriveCards();
            }

            string issue;
            using (Loading.Begin(this, title, report: false))
            {
                try
                {
                    Show(Words.Get("Starting…"));
                    var opening = sessions.OpenSession(name, start: true);
                    if (await Task.WhenAny(opening, Task.Delay(1500)) != opening && !_main.IsClosed)
                        Show(string.Format(Words.Get(ScanProgress.NoAnswer), name));
                    issue = await opening;
                }
                finally
                {
                    _startingLinux.Remove(name);
                    _main.ShowToolActivity(this, "home", null, operation: key);
                }
            }
            if (_main.IsClosed) return;
            if (issue != null)
                _main.Toast(string.Format(Words.Get(issue), name), kind: NoteKind.Problem);
            else if (scan) _main.ScanOverview(distro.Root);
            // Scanning can begin as soon as this connection answers. Other distros may take longer.
            RefreshDriveCards();
            await RefreshLinux();
        }

        async void StopLinux(WslDistro distro)
        {
#if TESTS
            if (FakeDrives != null || FakeDistros != null) return;
#endif
            if (_main.ReadingLinux(distro.Root)) return;
            if (await _main.StopLinux(distro.Name, onExit: false)) await RefreshLinux();
        }

        async System.Threading.Tasks.Task RefreshLinux()
        {
            _mounted = await Views.Places.LinuxPlaces();
            if (!_main.IsClosed)
            {
                if (_main.InUse is CommanderView panels) panels.ShowLinux(_mounted);
                RefreshDriveCards();
                DriveWatch.Tell();
            }
        }

        async void Unmount(WslMount mount)
        {
            string title = Words.Get("Unmount");
            if (_main.ReadingLinux(mount.Path) || !Dialogs.Confirm(_main, title,
                mount.Distro + "   " + mount.Folder + "   " + mount.Device + "\n\n" +
                Words.Get("Close files here first. This unmounts only this location. The disk stays attached to WSL."), title, danger: true, review: true)) return;
            using (Loading.Begin(this, title))
                if (_main.ReadingLinux(mount.Path) || !await mount.Unmount())
                    _main.Toast(Words.Get("Could not unmount. The location may be busy or may have changed."), kind: NoteKind.Problem);
            await RefreshLinux();
        }

        // ------------------------------------------------------------------ drives and folders scanned together

        Place GroupPlace(string target)
        {
            var parts = ScanSet.Parts(target);
            AppState.I.Trees.TryGetValue(target, out var tree);
            if (AppState.I.Tree is { LiveSession: not null } live && live.Target == target) tree = live;
            var saved = tree == null ? ScanCache.Find(target) : null;
            DateTime? when = tree?.ScannedAt ?? saved?.CheckedAt;
            long bytes = tree != null ? tree.Alloc[tree.Root] : saved?.Bytes ?? 0;
            int drives = parts.Count(ScanSet.IsDriveRoot), folders = parts.Length - drives;
            var letters = parts.Select(p => p.Substring(0, Math.Min(2, p.Length)).ToUpperInvariant()).Distinct().ToList();
            var place = new Place
            {
                Target = target, Paths = parts, Icon = "IcFiles", Name = drives == parts.Length && drives > 3 && Settings.Current.GroupName(target) == null ? string.Join(", ", letters) : Words.Label(target), NameTip = string.Join("\n", parts),
                Tree = tree, Node = tree?.Root ?? -1, Whole = tree != null, Figure = tree != null ? Format.Bytes(bytes) : "",
                // (a name that already says how many: where they are instead)
                Device = parts.Length > 3 && drives < parts.Length ? Words.Alone(string.Format(Words.Get("on {0}"), letters.Count == 1 ? letters[0] : ToolList.Count(letters.Count, "drive", "drives")))
                    : folders == 0 ? ToolList.Count(drives, "drive", "drives") : drives == 0 ? ToolList.Count(folders, "folder", "folders")
                    : ToolList.Count(drives, "drive", "drives") + ", " + ToolList.Count(folders, "folder", "folders"),
                DeviceTip = string.Join("\n", parts),
                Status = when == null ? Words.Get("No saved results")
                    : ScannedText(when.Value) + (tree != null && tree.MissingParts.Length > 0 ? ", " + string.Format(Words.Get("{0} missing"), tree.MissingParts.Length) : ""),
            };
            if (tree != null) place.Open = () => OpenIn(tree, tree.Root);
            else if (saved != null) place.Open = () => _ = _main.OpenSavedScan(saved);
            if (tree?.LiveSession != null)
            {
                place.Status = Words.Get("Scanning");
                place.Buttons.Add(V.Button(Words.Get("Browse scan"), (s, e) => place.Open()));
                return place;
            }
            void Add(string text, string tip, Action chosen)   // (as large as the button beside it)
            {
                var button = V.Button(text, (s, e) => chosen());
                button.ToolTip = tip;
                place.Links.Add(button);
            }
            Add(Words.Get("Rename"), Words.Get("Give this group a name."), () =>
            {
                GroupNameDialog.Ask(Window.GetWindow(this), target);
                Refresh();
            });
            Add(Words.Get("Edit…"), Words.Get("Edit this group. The new group starts its own scan history."), async () =>
            {
                if (await GroupNameDialog.Change(Window.GetWindow(this), target) is { } changed) _main.ScanOverview(changed);
            });
            Add(Words.Get("Remove"), Words.Get("Remove this group from Overview. Its scan history is kept."), () =>
            {
                Settings.Current.ForgetSet(target);
                Refresh();
            });
            if (place.Open != null) place.Buttons.Add(V.Button(Words.Get("Open results"), (s, e) => place.Open()));
            place.Buttons.Add(ScanButton(Words.Get(place.Open != null ? "Scan again" : "Scan"), target));
            return place;
        }
    }
}
