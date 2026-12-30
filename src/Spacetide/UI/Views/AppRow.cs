using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Programs;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>One installed app or game, with what its folder takes in the scan.</summary>
    public sealed class AppRow : INotifyPropertyChanged
    {
        /// <summary>The apps' own icons are shown; without them each has a tile with its initial, in the colour of its kind.</summary>
        internal static bool Icons = true;

        public InstalledApp App { get; set; }
        public string Name => App.Name;
        public override string ToString() => Name;
        public string Publisher => App.Publisher.Length > 0 ? App.Publisher + (App.IsStore ? " (" + Words.Get("Microsoft Store") + ")" : "") : Words.Get(App.Source);
        public string Version => App.Version;
        public string Installed => App.InstallDate is DateTime day ? Format.Day(day) : "";
        public string Folder => App.Folder.Length > 0 ? App.Folder : App.OwnFolder;
        /// <summary>The newest change in its folder; 0 while that was not read.</summary>
        internal long Modified { get; private set; }
        public string Changed => Modified > 0 ? Settings.Current.LastChange(Modified) : "";
        internal bool InScan => App.Node >= 0;
        internal bool HasFolder => InScan || App.DiskFolder.Length > 0;
        internal string FolderTip => HasFolder ? null : Words.Get("Windows has no install location for this app.");
        public bool CanUninstall => App.CanUninstall;
        public string UninstallTip => !App.CanUninstall ? App.WhyNotUninstallIn(Words.Get) : App.UninstallInLauncher ? App.HowUninstalledIn(Words.Get) : null;

        // ---- its size
        public long Bytes { get; set; }
        long _combinedBytes = -1;
        public bool Measured { get; set; }
        bool ByName => Measured && App.MatchedBy == "folder name";
        public string SizeText => Measured && App.SharesFolder ? Words.Get("Shared") : !Measured && Bytes <= 0 ? Format.Unknown : (Measured && !ByName ? "" : "~") + Format.Bytes(Bytes);
        // Measured sizes are the normal case and need no label; only the exceptions say what they are.
        public string SizeNote => Words.Alone(Measured && App.EditionFolder.Length > 0 ? Words.Get("edition only") :
            Bytes <= 0 || (Measured && !ByName) ? "" : Measured ? Words.Get("by name") : Words.Get("estimate"));
        public string SizeTip => Measured && App.SharesFolder ? string.Format(Words.Get("{0} in a folder used by multiple apps. Counted once in the total."), Format.Bytes(_combinedBytes))
            : Measured && App.EditionFolder.Length > 0 ? Words.Get("Files in this edition's folder. Other game data is stored outside it.") +
                (_combinedBytes >= 0 ? " " + string.Format(Words.Get("The whole installation uses {0}."), Format.Bytes(_combinedBytes)) : "")
            : !Measured && Bytes <= 0 ? Words.Get("No size is known for this app.")
            : !Measured ? Words.Get("Size reported by the installer. Scan the drive to measure it.")
            : ByName ? Words.Get("Estimated from a folder with a matching name.")
            : Words.Get("Space used by the app's folder in this scan.");

        // ---- its bar: behind the row, or in a column of its own
        /// <summary>The size of the largest app: a full bar.</summary>
        internal long Most;
        /// <summary>Games are green, programs blue, as their files are in the map; grey is what an installer said.</summary>
        internal FileCategory Kind => !Measured ? FileCategory.Folder : App.IsGame ? FileCategory.Data : FileCategory.Apps;
        public double BarShare => QueueRow.Share(Bytes, Most);
        public Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, Kind, Modified) : null;
        public double Proportion => Most > 0 ? Bytes / (double)Most : 0;
        public Brush BarBrush => Measured ? ShareBars.Fill(0, Kind, Modified) : Theme.Live("Muted");
        // (the row's look has a line for what there is to say about an item: here a column does)
        public string Why => null;
        public Brush Ink => null;

        internal static List<AppRow> Measure(InstalledApps apps, FileTree tree, out long total) => Measure(apps, tree, out total, out _);

        /// <param name="total">What all of them take, each folder counted once, also where several apps share it or one is in another's.</param>
        /// <param name="games">The part of it that is games.</param>
        internal static List<AppRow> Measure(InstalledApps apps, FileTree tree, out long total, out long games)
        {
            var rows = new List<AppRow>(apps.All.Count);
            var folders = new Dictionary<int, bool>();   // and whether a game is in it
            foreach (var app in apps.All)
            {
                var row = new AppRow { App = app, Bytes = app.EstimatedBytes };
                rows.Add(row);
                int node = app.Node;
                if (tree == null || node < 0 || node >= tree.Count || !tree.IsAlive(node)) continue;
                row.Measured = true;
                row.Bytes = app.SharesFolder ? 0 : tree.Alloc[node];
                row.Modified = tree.Modified[node];
                node = app.InstallationNode(tree);
                if (node != app.Node || app.SharesFolder) row._combinedBytes = tree.Alloc[node];
                folders[node] = app.IsGame || folders.TryGetValue(node, out bool game) && game;
            }
            bool CountedByParent(int node)
            {
                while (node != tree.Root)
                {
                    node = tree.Parent[node];
                    if (folders.ContainsKey(node)) return true;
                }
                return false;
            }
            total = games = 0;
            foreach (var folder in folders)
            {
                if (CountedByParent(folder.Key)) continue;
                total += tree.Alloc[folder.Key];
                if (folder.Value) games += tree.Alloc[folder.Key];
            }
            return rows;
        }

        // ---- its icon
        ImageSource _icon;
        public ImageSource Icon
        {
            get => Icons ? _icon : null;
            set
            {
                _icon = value;
                Redraw();
            }
        }

        // Many apps register no icon.  Instead of a grey placeholder they get their initial on a colour that is always
        // the same for the same name, so the list still reads as a list of different things.
        public string Initial
        {
            get
            {
                foreach (char c in App.Name)
                    if (char.IsLetterOrDigit(c)) return char.ToUpperInvariant(c).ToString();
                return "?";
            }
        }
        public Visibility AvatarVisibility => Icon == null ? Visibility.Visible : Visibility.Collapsed;

        uint Avatar
        {
            get
            {
                if (!Icons) return Theme.Look.Of(App.IsGame ? FileCategory.Data : FileCategory.Apps);
                int h = 17;
                foreach (char c in App.Name) h = unchecked(h * 31 + c);
                return Visuals.Shade(Visuals.PaletteColor(Math.Abs(h % 997)), -0.28);
            }
        }
        public Brush AvatarBrush
        {
            get
            {
                var b = new SolidColorBrush(Visuals.FromArgb(Avatar));
                b.Freeze();
                return b;
            }
        }
        public Brush AvatarInk => Theme.LettersOn(Avatar);

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>It looks otherwise now: other colours, another way to write sizes and days, its icon came.</summary>
        internal void Redraw() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}
