#if TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using Spacetide.Core;
using Spacetide.Core.Programs;
using Spacetide.Core.Scanning;
using Spacetide.UI;

namespace Spacetide.Cli
{
    /// <summary>What is installed on the made-up drive (<see cref="DemoTree"/>), for pictures: never what is on this PC.</summary>
    internal static class DemoApps
    {
        const string Steam = @"C:\Program Files (x86)\Steam\steamapps\common\";
        static InstalledApps _made;

        internal static void Show()
        {
            if (AppState.I.Apps != _made) AppState.I.SetAppsForTest(_made ??= Make(null));
        }

        /// <summary>The same, one of them uninstalled.</summary>
        internal static void ShowWithout(string name) => Show(Make(name));

        /// <summary>These from now on, for a check.</summary>
        internal static void Show(InstalledApps apps) => AppState.I.SetAppsForTest(_made = apps);

        static InstalledApps Make(string without) => InstalledApps.ForTest(All().Where(app => app.Name != without).ToArray());

        internal static IEnumerable<InstalledApp> All()
        {
            InstalledApp App(string name, string publisher, string version, int days, string folder, double mb = 0) => new InstalledApp
            {
                Name = name, Publisher = publisher, Version = version, InstallDate = DateTime.Today.AddDays(-days), DiskFolder = folder ?? "", FoundBy = folder == null ? "" : "install location",
                EstimatedBytes = (long)(mb * (1 << 20)), UninstallString = @"C:\ProgramData\Uninstall\" + name + ".exe", RegistryPath = @"HKLM\Sample\" + name, Source = "All users",
            };
            InstalledApp Game(string name, string publisher, string version, int days)
            {
                var game = App(name, publisher, version, days, Steam + name);
                (game.Store, game.UninstallString) = ("Steam", "steam://uninstall/1");
                return game;
            }
            yield return Game("Skyreach", "Saltline Games", "2.4.1", 21);
            yield return Game("Driftline Rally", "Fjordlight", "1.12", 402);
            yield return Game("Lanternfall", "Copper Lantern", "1.8.2", 43);
            yield return App("Adobe Photoshop 2026", "Adobe Inc.", "27.1", 70, @"C:\Program Files\Adobe\Photoshop 2026");
            yield return App("Adobe Premiere Pro 2026", "Adobe Inc.", "26.0.2", 70, @"C:\Program Files\Adobe\Premiere Pro 2026");
            yield return App("Microsoft 365", "Microsoft Corporation", "16.0.19328.20190", 560, @"C:\Program Files\Microsoft Office\root");
            yield return App("Docker Desktop", "Docker Inc.", "4.51.0", 150, @"C:\Program Files\Docker\Docker");
            yield return App("PostgreSQL 17", "PostgreSQL Global Development Group", "17.2", 340, @"C:\Program Files\PostgreSQL\17");
            yield return App("Blender", "Blender Foundation", "5.0.0", 34, @"C:\Program Files\Blender Foundation\Blender 5.0");
            yield return App("Microsoft Visual Studio Code (User)", "Microsoft Corporation", "1.107.1", 12, @"C:\Users\Alex\AppData\Local\Programs\Microsoft VS Code");
            yield return App("OBS Studio", "OBS Project", "31.0.3", 240, @"C:\Program Files\obs-studio");
            yield return App("Discord", "Discord Inc.", "1.0.9215", 9, @"C:\Users\Alex\AppData\Local\Discord");
            yield return App("Git", "The Git Development Community", "2.52.0", 64, @"C:\Program Files\Git");
            yield return App("VLC media player", "VideoLAN", "3.0.21", 850, @"C:\Program Files\VideoLAN\VLC");
            yield return App("Notepad++ (64-bit x64)", "Notepad++ Team", "8.8.8", 200, @"C:\Program Files\Notepad++");
            yield return App("7-Zip 24.09 (x64)", "Igor Pavlov", "24.09", 820, @"C:\Program Files\7-Zip");
            yield return App("NVIDIA Graphics Driver", "NVIDIA Corporation", "591.44", 18, null, 1126);
            yield return App("Python 3.13", "Python Software Foundation", "3.13.9", 220, null, 142);
            yield return App("Microsoft Visual C++ 2015-2022 Redistributable (x64)", "Microsoft Corporation", "14.44.35211", 580, null, 20.6);
            yield return App("Audio Switcher", "Small Tools", "1.8", 660, null, 2.8);
            yield return App("Printer Support", "", "", 900, null);
            var browser = App("Microsoft Edge", "Microsoft Corporation", "143.0.3650.80", 4, null, 640);
            browser.NoRemove = true;
            yield return browser;
            foreach (var (name, version, mb) in new[] { ("Photo Viewer", "2026.11.0", 64.0), ("Windows Calculator", "11.2508.4", 12.4), ("Sticky Notes", "6.1.4", 0) })
                yield return new InstalledApp
                {
                    Name = name, Publisher = "Microsoft", Version = version, IsStore = true, PackageFullName = name + "_1_x64__sample", Source = "Microsoft Store", EstimatedBytes = (long)(mb * (1 << 20)),
                };
        }

        /// <summary>What the uninstaller of a game left in its folder.</summary>
        internal static FileTree Left(string name, bool nothing)
        {
            var b = new TreeBuilder(1024, 1 << 14, false);
            string path = Steam + name;
            int root = b.AddNode(-1, path, NodeFlags.Directory);
            foreach (var (folder, files, mb, hours) in nothing ? new (string, int, double, int)[0] : new[] { ("Mods", 214, 786.0, 340), ("Saves", 38, 412.0, 4), ("Logs", 120, 41.0, 4) })
            {
                int into = b.AddNode(root, folder, NodeFlags.Directory);
                for (int i = 0; i < files; i++)
                {
                    int id = b.AddNode(into, folder + i + (folder == "Logs" ? ".log" : folder == "Mods" ? ".zip" : ".sav"), NodeFlags.None);
                    b.Size[id] = b.Alloc[id] = (long)(mb * (1 << 20) / files) / 4096 * 4096;
                    b.Modified[id] = DateTime.UtcNow.AddHours(-hours - i).ToFileTimeUtc();
                }
            }
            return FileTree.Build(b, root, path, SizeMetric.OnDisk, 30);
        }
    }
}
#endif
