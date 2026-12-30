using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Spacetide.Core.Cleanup
{
    public enum Risk { Safe, Review }
    public enum CleanupAction { CleanFolders, EmptyRecycleBin, RunCommand, Open, Navigate, CleanRegistry }

    public sealed class CleanupItem
    {
        public string Id = "";
        public string Group = "";
        public string Title = "";
        public string Description = "";
        /// <summary>The same in a few words, for its line in the list.</summary>
        public string Short = "";
        /// <summary>The tool's own command that frees the space, where SpaceTide only measures.</summary>
        public string Command = "";
        public Risk Risk = Risk.Safe;
        public readonly List<string> Folders = new List<string>();
        public string FilePattern;
        public string[] ExcludeDirs;                  // sub folder names that are never touched
        public TimeSpan MinAge = TimeSpan.Zero;
        public bool PreviewTempFiles;
        public bool NeedsAdmin;
        public string[] BlockingProcesses = new string[0];
        public string BlockingName = "";
        public CleanupAction Action = CleanupAction.CleanFolders;
        public string ActionLabel = "Clean…";
        public string CommandFile = "", CommandArgs = "";
        public bool CommandElevated;
        public string OpenTarget = "";
        public Func<FileTree, long> TreeMeasure;      // size from the scan (big system items)
        public long FixedEstimate = -1;               // shown when a size cannot be measured
        internal WinappMatch Rule;                    // it comes from a cleaning list

        // measurement results
        public long Bytes = -1;
        public int Files;
        public string Note = "";
        public bool ShortOfRights;                    // the note says that it takes an administrator
        public string SilentDrives;                   // whose Recycle Bin is not in the size, as they did not answer
        public bool Measured;

        /// <summary>What another measurement of the same rule found.</summary>
        internal void Take(CleanupItem now)
        {
            (Rule, Bytes, Files, NeedsAdmin, Measured) = (now.Rule, now.Bytes, now.Files, now.NeedsAdmin, now.Measured);
            Folders.Clear();
            Folders.AddRange(now.Folders);
        }

        public bool Blocked => BlockingProcesses.Any(p => Process.GetProcessesByName(p).Length > 0);
    }

    /// <summary>
    /// Cleanup targets for Windows and common apps. "Mark suggested" marks safe folder cleanups. Review items need
    /// an explicit choice, either because the contents may still matter or because they open a separate tool.
    /// </summary>
    public static class CleanupCatalog
    {
        static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? "";
        static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        static string Profile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        static string WinDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        static string SystemDrive => (Env("SystemDrive").Length > 0 ? Env("SystemDrive") : "C:") + "\\";

        internal static CleanupItem RecycleBin() => new CleanupItem
        {
            Id = "recycle", Group = "Windows", Title = "Recycle Bin", Action = CleanupAction.EmptyRecycleBin, ActionLabel = "Empty…",
            Short = "Deleted files on all drives",
            Description = "Empty the Recycle Bin on all drives to free space.",
        };

        public static List<CleanupItem> Build()
        {
            var list = new List<CleanupItem>();

            // ---------------------------------------------------------------- Windows
            // With TMP and TEMP unset, Windows answers the profile folder, then Windows itself: never offer those as temporary files
            string userTemp = Path.GetTempPath();
            if (Safety.WhyKept(userTemp.TrimEnd('\\'), true) != null) userTemp = null;
            Add(list, new CleanupItem
            {
                Id = "temp-user", Group = "Windows", Title = "Temporary files (your account)", Risk = Risk.Review,
                Short = "Older than a day, may contain unfinished work",
                Description = "The folder may still contain exports or unfinished work.",
                PreviewTempFiles = true, ActionLabel = "Choose folders…",
                MinAge = TimeSpan.FromDays(1),
            }, userTemp);
            Add(list, new CleanupItem
            {
                Id = "temp-windows", Group = "Windows", Title = "Temporary files (Windows)", NeedsAdmin = true, Risk = Risk.Review,
                Short = "Older than a day, installers may need it",
                Description = "Windows or an installer may still need these files.",
                PreviewTempFiles = true, ActionLabel = "Choose folders…",
                MinAge = TimeSpan.FromDays(1),
            }, Path.Combine(WinDir, "Temp"));
            list.Add(RecycleBin());
            Add(list, new CleanupItem
            {
                Id = "wu-cache", Group = "Windows", Title = "Windows Update download cache", NeedsAdmin = true,
                Short = "Downloaded again if still needed",
                Description = "Update packages that were already downloaded. Windows downloads them again if they are still needed.",
                MinAge = TimeSpan.FromDays(1),
            }, Path.Combine(WinDir, @"SoftwareDistribution\Download"));
            Add(list, new CleanupItem
            {
                Id = "thumbs", Group = "Windows", Title = "Thumbnail cache", FilePattern = "thumbcache_*.db",
                Short = "File Explorer rebuilds it",
                Description = "File Explorer rebuilds picture previews automatically. Previews in use are skipped.",
            }, Path.Combine(Local, @"Microsoft\Windows\Explorer"));
            Add(list, new CleanupItem
            {
                Id = "error-reports", Group = "Windows", Title = "Error reports and crash dumps",
                Short = "Reports about programs that crashed",
                Description = "Reports about programs that crashed. They are no longer needed.",
            }, Path.Combine(ProgramData, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(ProgramData, @"Microsoft\Windows\WER\ReportQueue"),
               Path.Combine(Local, @"Microsoft\Windows\WER"), Path.Combine(Local, "CrashDumps"));
            Add(list, new CleanupItem
            {
                Id = "memory-dumps", Group = "Windows", Title = "System memory dumps", NeedsAdmin = true,
                Short = "Written after blue screens and driver crashes",
                Description = "Written when Windows itself crashed. Only useful for finding out why.",
            }, Path.Combine(WinDir, "MEMORY.DMP"), Path.Combine(WinDir, "Minidump"), Path.Combine(WinDir, "LiveKernelReports"));
            Add(list, new CleanupItem
            {
                Id = "shader-cache", Group = "Windows", Title = "DirectX and graphics shader caches",
                Short = "Rebuilt. Games may load slower once",
                Description = "Windows and graphics drivers rebuild these files. Games may load more slowly the next time.",
            }, Path.Combine(Local, "D3DSCache"), Path.Combine(Local, @"NVIDIA\DXCache"), Path.Combine(Local, @"NVIDIA\GLCache"),
               Path.Combine(Local, @"AMD\DxCache"), Path.Combine(Local, @"AMD\DxcCache"), Path.Combine(Local, @"AMD\GLCache"));
            Add(list, new CleanupItem
            {
                Id = "inetcache", Group = "Windows", Title = "Temporary Internet Files",
                Short = "Web cache of Windows and some apps",
                Description = "The Internet Explorer / WebView cache used by Windows and some apps. Outlook's attachment folder and Office's own temporary files are excluded.",
                // Content.Word and Content.MSO hold Office's temporary copies, which can be the only copy after a crash
                MinAge = TimeSpan.FromDays(1), ExcludeDirs = new[] { "Content.Outlook", "Content.Word", "Content.MSO" },
            }, Path.Combine(Local, @"Microsoft\Windows\INetCache"));

            // ---------------------------------------------------------------- browsers
            // Chrome and Edge layouts were verified; other Chromium browsers are only measured and opened.
            AddChromium(list, "chrome-cache", "Google Chrome cache", Path.Combine(Local, @"Google\Chrome\User Data"), new[] { "chrome" }, "Chrome", verified: true);
            AddChromium(list, "edge-cache", "Microsoft Edge cache", Path.Combine(Local, @"Microsoft\Edge\User Data"), new[] { "msedge" }, "Edge", verified: true);
            AddChromium(list, "brave-cache", "Brave cache", Path.Combine(Local, @"BraveSoftware\Brave-Browser\User Data"), new[] { "brave" }, "Brave", verified: false);
            AddChromium(list, "vivaldi-cache", "Vivaldi cache", Path.Combine(Local, @"Vivaldi\User Data"), new[] { "vivaldi" }, "Vivaldi", verified: false);
            string ff = Path.Combine(Local, @"Mozilla\Firefox\Profiles");
            if (FolderExists(ff))
            {
                var dirs = SafeDirs(ff).Select(p => Path.Combine(p, "cache2")).Where(Directory.Exists).ToArray();
                Add(list, new CleanupItem
                {
                    Id = "firefox-cache", Group = "Browsers", Title = "Firefox cache", BlockingProcesses = new[] { "firefox" }, BlockingName = "Firefox",
                    Short = "Pages and images, not logins or history",
                    Description = "Cached web pages and images. Your history, passwords and logins are not touched.",
                }, dirs);
            }

            // ---------------------------------------------------------------- apps
            AddChromiumApp(list, "discord-cache", "Discord cache", Path.Combine(Roaming, "discord"), new[] { "Discord" }, "Discord", verified: true);
            AddChromiumApp(list, "teams-cache", "Microsoft Teams (classic) cache", Path.Combine(Roaming, @"Microsoft\Teams"), new[] { "Teams" }, "Teams", verified: false);
            AddChromiumApp(list, "slack-cache", "Slack cache", Path.Combine(Roaming, "Slack"), new[] { "slack" }, "Slack", verified: false);
            Add(list, new CleanupItem
            {
                Id = "vscode-cache", Group = "Apps", Title = "Visual Studio Code caches", BlockingProcesses = new[] { "Code" }, BlockingName = "VS Code",
                Short = "Web cache, not settings or extensions",
                Description = "Web caches and cached extension installers of VS Code. Settings and extensions are not touched.",
            }, Path.Combine(Roaming, @"Code\Cache"), Path.Combine(Roaming, @"Code\CachedData"), Path.Combine(Roaming, @"Code\Code Cache"),
               Path.Combine(Roaming, @"Code\GPUCache"), Path.Combine(Roaming, @"Code\CachedExtensionVSIXs"));

            // ---------------------------------------------------------------- developer caches
            Add(list, new CleanupItem
            {
                Id = "npm-cache", Group = "Developers", Title = "npm package cache",
                Short = "Downloaded again when needed",
                Description = "Downloaded npm packages (same as 'npm cache clean --force'). Packages are downloaded again when needed.",
            }, Path.Combine(Local, "npm-cache"), Path.Combine(Roaming, "npm-cache"));
            Add(list, new CleanupItem
            {
                Id = "pip-cache", Group = "Developers", Title = "pip download cache",
                Short = "Downloaded again when needed",
                Description = "Python wheels pip downloaded before (same as 'pip cache purge').",
            }, Path.Combine(Local, @"pip\Cache"));
            // The following caches are measured and opened only; clean them with the tool's own command.
            Add(list, OpenOnly(new CleanupItem
            {
                Id = "yarn-cache", Group = "Developers", Title = "Yarn cache",
                Short = "Free it with Yarn’s own command",
                Description = "Downloaded Yarn packages. Free the space with 'yarn cache clean'.", Command = "yarn cache clean",
            }), Path.Combine(Local, @"Yarn\Cache"));
            Add(list, OpenOnly(new CleanupItem
            {
                Id = "nuget-cache", Group = "Developers", Title = "NuGet package caches",
                Short = "Free it with the dotnet command",
                Description = "Global NuGet packages and HTTP cache. Free the space with 'dotnet nuget locals all --clear'; projects restore them on the next build.",
                Command = "dotnet nuget locals all --clear",
            }), Path.Combine(Profile, @".nuget\packages"), Path.Combine(Local, @"NuGet\v3-cache"), Path.Combine(Local, @"NuGet\plugins-cache"));
            Add(list, OpenOnly(new CleanupItem
            {
                Id = "gradle-cache", Group = "Developers", Title = "Gradle caches",
                Short = "Delete only while no build is running",
                Description = "Downloaded dependencies and build caches of Gradle (re-downloaded on the next build). Delete them only while no Gradle build is running.",
            }), Path.Combine(Profile, @".gradle\caches"));
            Add(list, OpenOnly(new CleanupItem
            {
                Id = "cargo-cache", Group = "Developers", Title = "Cargo registry cache",
                Short = "Downloaded again when needed",
                Description = "Downloaded crate archives of Rust's Cargo (re-downloaded when needed).",
            }), Path.Combine(Profile, @".cargo\registry\cache"));

            // ---------------------------------------------------------------- big system items (handed to Windows tools)
            string hiber = Path.Combine(SystemDrive, "hiberfil.sys");
            if (FolderExists(hiber) || FileExistsSafe(hiber))
                list.Add(new CleanupItem
                {
                    Id = "hibernation", Group = "Bigger wins", Title = "Hibernation file", Risk = Risk.Review, NeedsAdmin = true,
                    Short = "Turns off Fast Startup too",
                    Description = "Windows uses this file for hibernation. Turning off hibernation removes it and also turns off Fast Startup.",
                    Action = CleanupAction.RunCommand, ActionLabel = "Turn off…", CommandFile = "cmd.exe", CommandArgs = "/k powercfg.exe /hibernate off && echo Hibernation is now off.",
                    CommandElevated = true, TreeMeasure = t => RootFileSize(t, "hiberfil.sys"), Folders = { },
                });
            if (OsVersion.IsWindows8OrNewer)
                list.Add(new CleanupItem
                {
                    Id = "component-store", Group = "Bigger wins", Title = "Windows component store (WinSxS)", NeedsAdmin = true,
                    Short = "Superseded parts of Windows updates",
                    Description = "Old parts of Windows updates. Microsoft's own tool removes them.",
                    Action = CleanupAction.RunCommand, ActionLabel = "Run DISM…", CommandFile = "cmd.exe",
                    CommandArgs = "/k Dism.exe /Online /Cleanup-Image /StartComponentCleanup", CommandElevated = true,
                    TreeMeasure = t => NodeSize(t, Path.Combine(WinDir, "WinSxS")),
                });
            if (FolderExists(Path.Combine(SystemDrive, "Windows.old")) || Directory.Exists(Path.Combine(SystemDrive, "$Windows.~BT")) || Directory.Exists(Path.Combine(SystemDrive, "$Windows.~WS")))
                list.Add(new CleanupItem
                {
                    Id = "windows-old", Group = "Bigger wins", Title = "Previous Windows installation",
                    Short = "Leftovers of the last Windows upgrade",
                    Description = "Windows.old and upgrade leftovers. Remove them with Disk Cleanup > Clean up system files > Previous Windows installation(s).",
                    Action = CleanupAction.RunCommand, ActionLabel = "Disk Cleanup", CommandFile = "cleanmgr.exe", CommandArgs = "/d " + SystemDrive.TrimEnd('\\'),
                    TreeMeasure = t => NodeSize(t, Path.Combine(SystemDrive, "Windows.old")) + NodeSize(t, Path.Combine(SystemDrive, "$Windows.~BT")) + NodeSize(t, Path.Combine(SystemDrive, "$Windows.~WS")),
                });
            list.Add(new CleanupItem
            {
                Id = "restore-points", Group = "Bigger wins", Title = "System Restore points", Risk = Risk.Review,
                Short = "Limit their space in System Protection",
                Description = "Windows keeps restore points so you can go back after a problem. Their size shows after a scan as administrator. Limit their space in System Protection.",
                Action = CleanupAction.Open, ActionLabel = "Open settings", OpenTarget = "SystemPropertiesProtection.exe",
                TreeMeasure = t => NodeSize(t, Path.Combine(SystemDrive, "System Volume Information")),
            });
            string pagefile = Path.Combine(SystemDrive, "pagefile.sys");
            list.Add(new CleanupItem
            {
                Id = "pagefile", Group = "Bigger wins", Title = "Page file", Risk = Risk.Review,
                Short = "Virtual memory, sized by Windows",
                Description = "Virtual memory. Windows sizes it automatically; only change it if you know you need to (Advanced > Virtual memory).",
                Action = CleanupAction.Open, ActionLabel = "Open settings", OpenTarget = "SystemPropertiesPerformance.exe",
                TreeMeasure = t => RootFileSize(t, "pagefile.sys"),
            });
            if (OsVersion.IsWindows10OrNewer)
            {
                list.Add(new CleanupItem
                {
                    Id = "compactos", Group = "Bigger wins", Title = "Compress Windows (CompactOS)", Risk = Risk.Review, NeedsAdmin = true,
                    Short = "Typically saves 2-4 GB",
                    Description = "Makes the files of Windows smaller. This often saves 2 to 4 GB, and a modern PC feels just as fast.",
                    Action = CleanupAction.RunCommand, ActionLabel = "Compress…", CommandFile = "cmd.exe", CommandArgs = "/k compact.exe /CompactOS:always",
                    CommandElevated = true, FixedEstimate = 3L << 30,
                });
                list.Add(new CleanupItem
                {
                    Id = "storage-sense", Group = "Bigger wins", Title = "Storage Sense", Risk = Risk.Review,
                    Short = "Windows cleans up on a schedule",
                    Description = "Let Windows automatically empty temp files, the Recycle Bin and old Downloads on a schedule.",
                    Action = CleanupAction.Open, ActionLabel = "Open settings", OpenTarget = "ms-settings:storagesense",
                });
            }
            list.Add(new CleanupItem
            {
                Id = "disk-cleanup", Group = "Bigger wins", Title = "Windows Disk Cleanup", Risk = Risk.Review,
                Short = "Windows’ built-in cleaner",
                Description = "Microsoft's built-in cleaner, including Windows Update Cleanup and Delivery Optimization files.",
                Action = CleanupAction.RunCommand, ActionLabel = "Open", CommandFile = "cleanmgr.exe", CommandArgs = "/d " + SystemDrive.TrimEnd('\\'),
            });
            return list;
        }

#if TESTS
        /// <summary>For the made-up drive of the pictures: every item is there, whatever this PC has.</summary>
        internal static bool Everything;
#endif

        static bool FolderExists(string path)
        {
#if TESTS
            if (Everything) return true;
#endif
            return Directory.Exists(path);
        }

        static IEnumerable<string> SafeDirs(string path)
        {
            try { return Directory.GetDirectories(path); }
            catch { return new string[0]; }
        }

        static bool FileExistsSafe(string path)
        {
            try { return File.Exists(path) || new DirectoryInfo(Path.GetDirectoryName(path)).GetFiles(Path.GetFileName(path)).Length > 0; }
            catch { return false; }
        }

        static void Add(List<CleanupItem> list, CleanupItem item, params string[] folders)
        {
            foreach (var f in folders)
                if (!string.IsNullOrEmpty(f) && (FolderExists(f) || File.Exists(f)) &&
                    (item.Action == CleanupAction.CleanFolders ? Real(f) : f) is string place) item.Folders.Add(place);
            if (item.Folders.Count == 0) return;
            if (item.Action == CleanupAction.Open && string.IsNullOrEmpty(item.OpenTarget)) item.OpenTarget = item.Folders[0];
            list.Add(item);
        }

        /// <summary>
        /// Where a folder to clean really is.  A Temp or cache folder moved to another place with a link is listed,
        /// measured and cleaned there: cleaning goes through no link, so by its old path a size was shown and not one
        /// file of it could go.  Null when the link leads to something that SpaceTide keeps.
        /// </summary>
        internal static string Real(string path)
        {
            string real = Safety.RealPath(path);
            if (real == null || string.Equals(real.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return path;
            return ScanSet.IsDriveRoot(real) || Safety.WhyKept(real, true) != null ? null : real;
        }

        /// <summary>Locations whose layout was not verified: show their size and open the folder, but never delete automatically.</summary>
        static CleanupItem OpenOnly(CleanupItem item)
        {
            item.Action = CleanupAction.Open;
            item.ActionLabel = "Open in File Explorer";
            item.Risk = Risk.Review;
            return item;
        }

        // Service Worker CacheStorage is deliberately excluded: some web apps keep offline data there.
        static readonly string[] ChromiumCacheDirs = { "Cache", "Code Cache", "GPUCache", @"Service Worker\ScriptCache" };

        static void AddChromium(List<CleanupItem> list, string id, string title, string userData, string[] procs, string procName, bool verified)
        {
            if (!FolderExists(userData)) return;
            var folders = new List<string>();
            foreach (var profile in SafeDirs(userData))
            {
                string name = Path.GetFileName(profile);
                if (name != "Default" && !name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) && name != "Guest Profile") continue;
                foreach (var c in ChromiumCacheDirs) folders.Add(Path.Combine(profile, c));
            }
            folders.Add(Path.Combine(userData, "ShaderCache"));
            folders.Add(Path.Combine(userData, "GrShaderCache"));
            var item = new CleanupItem
            {
                Id = id, Group = "Browsers", Title = title, BlockingProcesses = procs, BlockingName = procName,
                Short = "Pages and images, not logins or history",
                Description = "Cached web pages, images and scripts for every profile. History, passwords, cookies, logins and offline site data are not touched.",
            };
            if (!verified)
            {
                OpenOnly(item);
                item.Description = "Cached web pages and images. Clear them from the browser's own settings (Privacy > Clear browsing data > Cached images and files).";
                item.Short = "Clear it in the browser’s own settings";
                item.OpenTarget = userData;
            }
            Add(list, item, folders.ToArray());
        }

        static void AddChromiumApp(List<CleanupItem> list, string id, string title, string root, string[] procs, string procName, bool verified)
        {
            if (!FolderExists(root)) return;
            var item = new CleanupItem
            {
                Id = id, Group = "Apps", Title = title, BlockingProcesses = procs, BlockingName = procName,
                Short = "Web cache, not your account or messages",
                Description = "Web caches of the app. Your account, messages and settings are not touched.",
            };
            if (!verified)
            {
                OpenOnly(item);
                item.Description = "Web caches of the app. Close the app, then delete the Cache, Code Cache and GPUCache folders inside.";
                item.Short = "Close the app, then delete the caches inside";
                item.OpenTarget = root;
            }
            Add(list, item, Path.Combine(root, "Cache"), Path.Combine(root, "Code Cache"), Path.Combine(root, "GPUCache"), Path.Combine(root, @"Service Worker\ScriptCache"));
        }

        static long NodeSize(FileTree t, string path)
        {
            if (t == null) return -1;
            int n = t.FindByPath(path);
            return n >= 0 ? t.Alloc[n] : 0;
        }

        static long RootFileSize(FileTree t, string name)
        {
            if (t != null)
            {
                int vr = t.FindByPath(SystemDrive);
                if (vr >= 0)
                {
                    int n = t.FindChild(vr, name);
                    return n >= 0 ? t.Alloc[n] : 0;
                }
            }
            try
            {
                var fi = new DirectoryInfo(SystemDrive).GetFiles(name);
                return fi.Length > 0 ? fi[0].Length : 0;
            }
            catch { return -1; }
        }

        /// <summary>Measures an item (folders are walked directly, big system items come from the scan). Each note's
        /// English is passed through <paramref name="say"/> to translate it.</summary>
        public static void Measure(CleanupItem item, FileTree tree, CancellationToken ct, Func<string, string> say = null)
        {
            string Say(string english) => say == null ? english : say(english);
            item.Note = "";
            item.ShortOfRights = false;
            try
            {
                if (item.Rule != null) WinappStore.Measure(item, ct);
                else if (item.Action == CleanupAction.EmptyRecycleBin)
                {
                    item.Bytes = -1;
                    item.Files = 0;
                    if (RecycleBins.Count(ct, out long bytes, out long count, out item.SilentDrives))
                    {
                        item.Bytes = bytes;
                        item.Files = (int)Math.Min(int.MaxValue, count);
                    }
                    if (item.SilentDrives != null) item.Note = string.Format(Say("The Recycle Bin of {0} is not included, because the drive did not answer."), item.SilentDrives);
                }
                else if (item.TreeMeasure != null)
                {
                    bool treeOnSystem = tree != null && string.Equals(tree.VolumeRoot, SystemDrive, StringComparison.OrdinalIgnoreCase);
                    item.Bytes = item.TreeMeasure(treeOnSystem ? tree : null);
                    if (item.Bytes < 0) item.Note = string.Format(Say("Scan drive {0} to measure."), SystemDrive.TrimEnd('\\'));
                    else if (item.Id == "restore-points" && treeOnSystem && tree.ScanMethod != "NTFS MFT")
                    {
                        item.Note = Say("Only measurable when scanned as administrator.");
                        item.ShortOfRights = true;
                    }
                }
                else if (item.Folders.Count > 0)
                {
                    long total = 0;
                    int files = 0, failed = 0;
                    foreach (var f in item.Folders)
                    {
                        var r = CleanupRunner.Measure(f, item.FilePattern, item.MinAge, ct, item.ExcludeDirs);
                        total += r.Bytes;
                        files += r.Files;
                        failed += r.Failed;
                    }
                    item.Bytes = total;
                    item.Files = files;
                    if (failed > 0 && item.NeedsAdmin && !Elevation.IsAdministrator) item.Note = Say("Needs administrator rights to measure and clean fully.");
                }
                else if (item.FixedEstimate > 0)
                {
                    item.Bytes = item.FixedEstimate;
                    item.Note = Say("Typical saving (estimate).");
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { item.Note = ex.Message; }
            item.Measured = true;
        }

        public static CleanupRunner.Result Clean(CleanupItem item, CancellationToken ct, CleanupRunner.Progress progress = null)
        {
            var total = new CleanupRunner.Result();
            if (item.Action != CleanupAction.CleanFolders || item.Rule != null) return total; // open-only items are never deleted automatically (and of a rule only the files that were shown)
            foreach (var f in item.Folders)
            {
                var r = CleanupRunner.Clean(f, item.FilePattern, item.MinAge, ct, item.ExcludeDirs, progress);
                total.Bytes += r.Bytes;
                total.Files += r.Files;
                total.Failed += r.Failed;
                total.Skipped += r.Skipped;
                foreach (var e in r.Errors) if (total.Errors.Count < 10) total.Errors.Add(e);
            }
            return total;
        }

        public static string RunCommand(CleanupItem item)
        {
            try
            {
                // Windows' own programs by their full path, and started in Windows' folder: cmd.exe looks for what it
                // is told to run (powercfg, Dism, compact) in the folder it starts in before anywhere else
                var psi = new ProcessStartInfo(ShellOps.OwnProgram(item.CommandFile), item.CommandArgs)
                    { UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory };
                if (item.CommandElevated && !Elevation.IsAdministrator) psi.Verb = "runas";
                Process.Start(psi);
                return null;
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { return "Canceled."; }
            catch (Exception ex) { return ex.Message; }
        }

        public static void Open(CleanupItem item) => ShellOps.OpenWithShell(item.OpenTarget);
    }
}
