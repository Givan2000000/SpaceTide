using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>
    /// What the button with the location offers: the folders above it, the folders with results, the pinned ones, this PC's
    /// drives and what was scanned together last, each a click away, and the window where several can be chosen. A place
    /// says whether it opens at once or is scanned first.
    /// </summary>
    public partial class MainWindow
    {
        internal void OfferLocations(ButtonBase button, string view, string current = null) => ButtonMenu.Toggle(button, () =>
        {
            current ??= AppState.I.BrowseTarget;
            var menu = new ContextMenu { MaxWidth = 560 };
            var m = new PageMenu(menu.Items);
            void Go(string target) => _ = OpenLocations(view, target);
            void Place(string name, string detail, string icon, Action open, string keys, bool here)
            {
                var item = m.Add(name, open, here ? null : icon, on: here ? true : (bool?)null, keys: keys);
                item.Header = Named(name, detail);
            }
            bool Here(string target) => string.Equals(target, current, StringComparison.OrdinalIgnoreCase);

            if (button is LocationButton place)
                foreach (var (path, open) in place.Above())
                    m.Add(path.Replace("_", "__"), open, "IcArrowUp");
            m.Line();
            var pinned = Settings.Current.Pinned;
            int folders = menu.Items.Count;
            if (pinned.Count > 0) m.Heading(Words.Get("Pinned"));
            for (int i = 0; i < pinned.Count; i++)
            {
                string path = pinned[i];
                bool drive = ScanSet.IsDriveRoot(path);
                Place(Pins.NameOf(path), !Pins.Connected(path) ? Words.Get("not connected") : drive ? null : FileTree.FolderOf(path), drive ? "IcDrive" : "IcFolder",
                    () => Pins.Open(this, path, view), Pins.KeysOf(i), Here(path));
            }
            m.Line();
            m.Heading(Words.Get("Drives"));
            int drives = menu.Items.Count;
            AddPlaces();
            var sets = Settings.Current.ScanSets;
            if (sets.Count > 0)
            {
                m.Line();
                m.Heading(Words.Get("Scanned together"));
                foreach (string set in sets.Take(5))
                    m.Add(LocationButton.Label(set).Replace("_", "__"), () => Go(set), on: Here(set) ? true : (bool?)null, icon: "IcFiles", tip: string.Join("\n", ScanSet.Parts(set)));
            }
            m.Line();
            m.Add(Words.Get("Choose drives and folders…"), () => ChooseLocations(view, current), "IcFolderOpen");
            return menu;

            // (a drive that wakes slowly must not hold up the menu: these come when they were read, usually before it is seen)
            async void AddPlaces()
            {
                bool saves = view == "explore" && Settings.Current.ReopenLastScan;
                var (found, saved) = await Task.Run(() => (HomeView.FakeDrives ?? ScanSet.LocalDrives(), saves ? ScanCache.List(removeObsolete: false) : new List<ScanCache.Info>()));
                var held = AppState.I.Trees.Values.Where(t => t.LiveSession == null).ToList();
                var scans = held.Select(t => (t.Target, t.ScannedAt)).Concat(saved.Select(s => (s.Target, s.ScannedAt))).OrderByDescending(s => s.ScannedAt).ToList();
                int at = drives;
                void Insert(Action add)
                {
                    int last = menu.Items.Count;
                    add();
                    if (menu.Items.Count == last) return;
                    var item = menu.Items[last];
                    menu.Items.RemoveAt(last);
                    menu.Items.Insert(at++, item);
                }
                string Age(DateTime when) => Words.Age(when.ToUniversalTime().ToFileTimeUtc());
                string State(string target)
                {
                    if (_scansBehind.ContainsKey(target) || AppState.I.IsScanning && ActiveScan?.For(target) != null) return Words.Get("Scanning now");
                    var when = held.Where(t => t.FindByPath(target) >= 0).Select(t => t.ScannedAt)
                        .Concat(scans.Where(s => string.Equals(s.Target, target, StringComparison.OrdinalIgnoreCase)).Select(s => s.ScannedAt)).DefaultIfEmpty().Max();
                    return when == default ? Words.Get("Scan") : string.Format(Words.Get("Scanned {0}"), Age(when));
                }

                string all = ScanSet.Canonical(found.Select(d => d.Root));
                if (found.Count > 1) Insert(() => Place(Words.Get("This PC"), null, "ItemLocations", () => Go(all), State(all), Here(all)));
                foreach (var drive in found)
                    Insert(() => Place(drive.DisplayNameIn(Words.Get), string.Format(Words.Get("{0} free"), Format.Bytes(drive.FreeBytes)), "IcDrive", () => Go(drive.Root), State(drive.Root), Here(drive.Root)));

                var known = new HashSet<string>(Settings.Current.Pinned, StringComparer.OrdinalIgnoreCase);
                var newest = scans.Where(s => !ScanSet.IsSet(s.Target) && !ScanSet.IsDriveRoot(s.Target) && known.Add(s.Target)).Take(5).ToList();
                if (newest.Count == 0) return;
                at = folders;
                Insert(() => m.Heading(Words.Get("Scanned folders")));
                foreach (var (target, when) in newest)
                    Insert(() => Place(Pins.NameOf(target), FileTree.FolderOf(target), "IcFolder", () => Go(target), Age(when), Here(target)));
                Insert(m.Line);
            }
        });

        /// <summary>A name with what tells it from others of that name, fainter behind it.</summary>
        static FrameworkElement Named(string name, string detail)
        {
            var row = new DockPanel { MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left };
            var text = V.Text(name);
            text.MinWidth = 150;
            text.MaxWidth = 240;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            row.Children.Add(text);
            if (string.IsNullOrEmpty(detail)) return row;
            var more = V.Text(detail, brush: V.Res("Muted"));
            more.Margin = new Thickness(16, 0, 0, 0);
            more.TextTrimming = TextTrimming.CharacterEllipsis;
            row.Children.Add(more);
            return row;
        }
    }
}
