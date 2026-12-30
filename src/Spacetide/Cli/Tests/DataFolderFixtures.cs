using System;
using System.IO;
using System.Text;
using Spacetide.Core;

namespace Spacetide.Cli
{
    /// <summary>The local profile is shared. Old portable folders are read only on request.</summary>
    static class DataFolderFixtures
    {
        public static void Run(StringBuilder sb, string dir, Action<bool, string> check)
        {
            sb.AppendLine("-- where the data is kept --");
            string plain = Path.Combine(dir, "plain"), portable = Path.Combine(dir, "portable"), stuck = Path.Combine(dir, "stuck");
            foreach (string d in new[] { plain, portable, stuck }) Directory.CreateDirectory(d);

            check(AppData.PortableDir(plain) == null && !Directory.Exists(Path.Combine(plain, "Data")),
                  "a copy without portable.txt keeps its data in the usual place, and makes no Data folder beside it");

            File.WriteAllText(Path.Combine(portable, "portable.txt"), "portable");
            string data = Path.Combine(portable, "Data");
            check(AppData.PortableDir(portable) == null && !Directory.Exists(data),
                  "portable.txt does not create a profile beside the executable");
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "settings.ini"), "kept");
            check(AppData.PortableDir(portable + @"\") == data && File.ReadAllText(Path.Combine(data, "settings.ini")) == "kept",
                  "the old Data folder can be found for explicit import and is left untouched");

            // Where the folder cannot be made, Windows refuses it: a file of that name stands in for a read-only drive
            File.WriteAllText(Path.Combine(stuck, "portable.txt"), "portable");
            File.WriteAllText(Path.Combine(stuck, "Data"), "");
            check(AppData.PortableDir(stuck) == null && File.Exists(Path.Combine(stuck, "Data")),
                  "an unavailable old Data directory does not prevent normal use or replace a file");

            string old = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            try
            {
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(dir, "named"));
                check(AppData.Dir == Path.Combine(dir, "named"), "SPACETIDE_DATA names the data folder, portable copy or not");
                string along = Elevation.WithData("--no-elevate");
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", null);
                check(along == "--no-elevate --data-folder \"" + Path.Combine(dir, "named") + "\"" && Elevation.WithData("--no-elevate") == "--no-elevate",
                    "a restart as administrator is told of a data folder of its own, and only then");
                Elevation.TakeData(new[] { "--no-elevate", "--data-folder", Path.Combine(dir, "named"), "--restart-after", "1" });
                check(AppData.Dir == Path.Combine(dir, "named"), "the program started that way keeps to that folder");
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", null);
                string usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpaceTide");
                check(AppData.Dir == usual && AppData.Sub("snapshots") == Path.Combine(usual, "snapshots"),
                    "installed and portable copies share local settings and Disk changes under the current Windows user");
            }
            finally { Environment.SetEnvironmentVariable("SPACETIDE_DATA", old); }
            string local = Directory.CreateDirectory(Path.Combine(dir, "local")).FullName;
            check(AppData.FirstPreferences(portable, local) == Path.Combine(data, "settings.ini") &&
                !File.Exists(Path.Combine(local, "settings.ini")), "a fresh account can review old preferences without adopting a profile");
            string export = Path.Combine(portable, AppData.PreferencesFile);
            File.WriteAllText(export, "Simple=True");
            check(AppData.FirstPreferences(portable, local) == export, "a deliberate preference export takes priority over old portable data");
            File.WriteAllText(Path.Combine(local, "settings.ini"), "Simple=False");
            check(AppData.FirstPreferences(portable, local) == null, "an established local profile is not prompted or replaced by a portable launch");
            PreferenceFixtures.Run(Path.Combine(dir, "preferences"), check);
            Fixtures.HistoryImport(sb, Path.Combine(dir, "history"), check);
        }
    }
}
