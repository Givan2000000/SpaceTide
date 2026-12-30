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
        /// <param name="panel">The panel of Commander it is for: it opens the place itself, without a scan. Any other folder
        /// is reached in its list or by its path, so there is no window to choose one in.</param>
        internal void OfferLocations(ButtonBase button, string view, string current = null, FilePanel panel = null) => ButtonMenu.Toggle(button, () =>
        {
            current = panel != null ? panel.Folder : current ?? AppState.I.BrowseTarget;
            var menu = new ContextMenu { MaxWidth = 560 };
            var m = new PageMenu(menu.Items);
            void Go(string target)
            {
                if (panel == null) _ = OpenLocations(view, target);
                else panel.ShowPlace(ScanSet.IsSet(target) ? null : target);
            }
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
                Place(Pins.NameOf(path), !Pins.Connected(path) ? Words.Alone(Words.Get("not connected")) : drive ? null : FileTree.FolderOf(path), drive ? "IcDrive" : "IcFolder",
                    () => { if (panel == null) Pins.Open(this, path, view); else Go(path); }, Pins.KeysOf(i), Here(path));
            }
            m.Line();
            m.Heading(Words.Get("Drives"));
            int drives = menu.Items.Count;
            AddPlaces();
            AddLinux(menu.Items[drives - 1]);
            var sets = Settings.Current.ScanSets;
            if (sets.Count > 0 && panel == null)
            {
                m.Line();
                m.Heading(Words.Get("Scanned together"));
                // (those with a name were made to be picked)
                foreach (string set in sets.Where(set => Settings.Current.GroupName(set) != null).Concat(sets.Where(set => Settings.Current.GroupName(set) == null).Take(5)))
                    m.Add(LocationButton.Label(set).Replace("_", "__"), () => Go(set), on: Here(set) ? true : (bool?)null, icon: "IcFiles", tip: string.Join("\n", ScanSet.Parts(set)));
            }
            m.Line();
            if (panel == null) m.Add(Words.Get("Choose drives and folders…"), () => ChooseLocations(view, current), "IcFolderOpen");
            else m.Add(Words.Get("Enter a path…"), panel.EditPath, "IcText", keys: "Ctrl+L");
            return menu;

            async void AddLinux(object head)
            {
                await Task.Yield();   // the menu is still being built if the list is already available
                if (!menu.IsOpen) return;
                var places = await Places.LinuxPlaces();
                var shown = places.Where(place => !IgnoredPaths.Current.Hides(place.Path)).ToList();
                if (shown.Count == 0 || !menu.IsOpen) return;
                int at = menu.Items.IndexOf(head) + 1;
                while (at < menu.Items.Count && menu.Items[at] is MenuItem { Tag: string }) ++at;
                int first = menu.Items.Count;
                m.Line();
                m.Heading(Words.Get("Linux (WSL)"));
                foreach (var place in shown)
                    Place(place.Name, place.Partition ? place.Distro : Words.Get("Read-only"), "IcTerminal", () => Go(place.Path), StateFor(place.Path), Here(place.Path));
                // Moving a row earlier shifts the remaining rows back to their original indices.
                // Move the separator, heading and entries in order, without touching other groups.
                for (int i = first; i < menu.Items.Count; i++)
                {
                    var item = menu.Items[i];
                    menu.Items.RemoveAt(i);
                    menu.Items.Insert(at++, item);
                }

                string StateFor(string path) => panel == null && BeingScanned(path) ? Words.Get("Scanning now") : null;
            }

            // (a drive that wakes slowly must not hold up the menu: these come when they were read, usually before it is seen)
            async void AddPlaces()
            {
                bool saves = view == "explore" && Settings.Current.ReopenLastScan;
                object head = menu.Items[drives - 1];
                var watch = new DriveWatch();
                menu.Closed += (s, e) => watch.Close();
                var saved = await Task.Run(() => saves ? ScanCache.List(removeObsolete: false) : new List<ScanCache.Info>());
                await watch.Began;
                var held = AppState.I.Trees.Values.Where(t => t.LiveSession == null).ToList();
                var scans = held.Select(t => (t.Target, t.ScannedAt)).Concat(saved.Select(s => (s.Target, ScannedAt: s.CheckedAt))).OrderByDescending(s => s.ScannedAt).ToList();
                int at;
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
                    if (panel != null) return null;
                    if (BeingScanned(target)) return Words.Get("Scanning now");
                    var when = held.Where(t => t.FindByPath(target) >= 0).Select(t => t.ScannedOf(target))
                        .Concat(scans.Where(s => string.Equals(s.Target, target, StringComparison.OrdinalIgnoreCase)).Select(s => s.ScannedAt)).DefaultIfEmpty().Max();
                    return when == default ? Words.Get("Scan") : string.Format(Words.Get("Scanned {0}"), Age(when));
                }

                ListDrives();
                watch.Changed += ListDrives;

                var known = new HashSet<string>(Settings.Current.Pinned, StringComparer.OrdinalIgnoreCase);
                var newest = scans.Where(s => !ScanSet.IsSet(s.Target) && !Wsl.ReadOnly(s.Target) && !ScanSet.IsDriveRoot(s.Target) && known.Add(s.Target)).Take(5).ToList();
                if (newest.Count == 0) return;
                at = folders;
                Insert(() => m.Heading(Words.Get("Scanned folders")));
                foreach (var (target, when) in newest)
                    Insert(() => Place(Pins.NameOf(target), FileTree.FolderOf(target), "IcFolder", () => Go(target), Age(when), Here(target)));
                Insert(m.Line);

                // (a row stays when its drive does: the menu closes over one that is taken out from under the keyboard)
                void ListDrives()
                {
                    var found = watch.All;
                    string all = ScanSet.Canonical(found.Select(drive => drive.Root));
                    at = menu.Items.IndexOf(head) + 1;
                    var shown = menu.Items.Cast<object>().Skip(at).TakeWhile(item => item is MenuItem { Tag: string }).Cast<MenuItem>().ToDictionary(item => (string)item.Tag);
                    foreach (var gone in shown.Where(row => row.Key.Length > 0 ? !found.Exists(drive => drive.Root == row.Key) : panel == null && found.Count < 2)) menu.Items.Remove(gone.Value);
                    void Drive(string root, string name, string detail, string icon, Action open, string keys, bool here)
                    {
                        if (shown.TryGetValue(root, out var row))
                        {
                            (row.Header, row.InputGestureText) = (Named(name, detail), keys);
                            at++;
                            return;
                        }
                        Insert(() => Place(name, detail, icon, open, keys, here));
                        ((MenuItem)menu.Items[at - 1]).Tag = root;
                    }
                    if (panel != null) Drive("", Words.Get("This PC"), null, "ItemLocations", () => panel.ShowPlace(null), null, current == null);
                    else if (found.Count > 1) Drive("", Words.Get("This PC"), null, "ItemLocations", () => Go(ScanSet.Canonical(watch.All.Select(drive => drive.Root))), State(all), Here(all));
                    foreach (var drive in found)
                        Drive(drive.Root, drive.DisplayNameIn(Words.Get), drive.Waits ? Words.Get("Reading the drive…") : string.Format(Words.Get("{0} free"), Format.Bytes(drive.FreeBytes)),
                            "IcDrive", () => Go(drive.Root), State(drive.Root), Here(drive.Root));
                }
            }
        });

        /// <summary>A name with what tells it from others of that name, fainter behind it.</summary>
        internal static FrameworkElement Named(string name, string detail)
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
