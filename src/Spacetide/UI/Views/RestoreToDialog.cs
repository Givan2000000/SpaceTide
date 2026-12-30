using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// Where recovered files go: the drives of this PC with the room they have, and a folder on one of them.  The drive the
    /// files were deleted from stands there too, so that nobody looks for it, but it cannot be chosen.
    /// </summary>
    sealed class RestoreToDialog
    {
        /// <summary>What is to be written: how many files, how many of them only in part, how large at most, and from which drives.</summary>
        internal sealed class Order
        {
            internal int Files, InPart;
            internal long Bytes;
            internal string[] From;                 // the drives' roots
            internal Func<string, bool> IsFrom;     // whether a folder is on one of them, whatever it is called there
        }

        sealed class Place
        {
            internal VolumeInfo Volume;
            public ItemSymbol Icon => ItemSymbol.ForPath(Volume.Root, true);
            public string Name => Volume.DisplayNameIn(Words.Get);
            public string Free => Volume.Waits ? "" : Format.Bytes(Volume.FreeBytes);
            public string About => Volume.Waits ? Words.Get("Reading the drive…") : !CanTake ? Words.Get("The files were deleted from here")
                : Volume.Kind == DriveKind.Network ? Words.Get("Network drive")
                : Volume.BusType == "USB" || Volume.Kind == DriveKind.Removable ? Words.Get("USB drive")
                : Volume.SeekPenalty == true ? Words.Get("Hard disk") : Volume.SeekPenalty == false ? Words.Get("Built-in SSD") : Words.Get("Local disk");
            public bool CanTake { get; internal set; }
        }

        static string _last;        // the folder of the last time, until SpaceTide closes

        readonly Window _window;
        readonly Order _order;
        readonly ContentControl _drives = new ContentControl { MinHeight = 28 * 4, Focusable = false };
        readonly TextBox _folder = new TextBox { FlowDirection = FlowDirection.LeftToRight };
        readonly TextBlock _says = V.Text("", brush: V.Res("Text2")), _room = V.Text("", brush: V.Res("Text2"));
        readonly Button _ok;
        List<Place> _places = new List<Place>();
        SmallTable<Place> _table;
        int _asked;
        bool _choosing;
        string _answer;

        RestoreToDialog(Window owner, Order order)
        {
            _order = order;
            bool part = order.InPart == order.Files;
            string count = order.Files.ToString("N0");
            string title = order.Files == 1 ? Words.Get("Restore 1 file into a folder on another drive")
                : string.Format(Words.Get(part ? "Save {0} partial files into a folder on another drive" : "Restore {0} files into a folder on another drive"), count);
            _window = Dialogs.NewWindow(owner, title);

            var about = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = V.Space(bottom: 14) };
            about.Inlines.Add(new Run(Format.Bytes(order.Bytes)) { FontWeight = FontWeights.SemiBold });
            about.Inlines.Add(new Run("  " + (order.From.Length == 1
                ? string.Format(Words.Get("Each file is read from {0} and written to the folder you choose. Nothing is written to {0}."), order.From[0])
                : Words.Get("Each file is read from the drive it was deleted from and written to the folder you choose. Nothing is written to that drive.")) +
                (order.InPart > 0 ? " " + string.Format(Words.Get("Partial files get a folder of their own, \"{0}\"."), Core.Recover.Recovery.NotCompleteFolder) : "")));

            AutomationProperties.SetName(_folder, Words.Get("Folder"));
            FolderBox.TakesPaths(_folder);
            _folder.TextChanged += (s, e) => Look();
            var browse = V.Button(Words.Get("Browse…"), (s, e) =>
            {
                string picked = FolderPicker.Pick(_window, title, Folder);
                if (!string.IsNullOrEmpty(picked)) _folder.Text = picked;
            });
            browse.Margin = V.Space(left: 8);
            DockPanel.SetDock(browse, Dock.Right);
            var name = V.Text(Words.Get("Folder"));
            name.VerticalAlignment = VerticalAlignment.Center;
            name.Margin = V.Space(right: 14);
            DockPanel.SetDock(name, Dock.Left);
            _says.TextWrapping = TextWrapping.Wrap;
            _says.MinHeight = 20;
            _says.Margin = V.Space(top: 8);
            AutomationProperties.SetLiveSetting(_says, AutomationLiveSetting.Polite);

            _ok = new Button { Content = Words.Get(part ? "Save" : "Restore"), Style = V.StyleOf("Primary"), IsDefault = true, IsEnabled = false, MinWidth = 90 };
            if (order.Files > 1) _ok.Content = string.Format(Words.Get(part ? "Save {0} files" : "Restore {0} files"), count);
            _ok.Click += (s, e) =>
            {
                _answer = _last = Folder;
                _window.Close();
            };
            var cancel = new Button { Content = Words.Get("Cancel"), IsCancel = true, MinWidth = 90 };
            _room.VerticalAlignment = VerticalAlignment.Center;
            _room.TextTrimming = TextTrimming.CharacterEllipsis;

            Dialogs.Fill(_window, Math.Min(640, Dialogs.Room(owner).Width), new UIElement[]
            {
                about, _drives, new DockPanel { Margin = V.Space(top: 14), Children = { browse, name, _folder } }, _says,
            }, new[] { cancel, _ok }, _room);
        }

        string Folder => _folder.Text.Trim().Trim('"');

        /// <summary>Asks for the folder; null when nothing is to be written.</summary>
        internal static string Ask(Window owner, Order order)
        {
            var dialog = new RestoreToDialog(owner, order);
            var watch = new DriveWatch();
            var others = new List<VolumeInfo>();
            void List()
            {
                if (dialog._window.IsLoaded) dialog.Show(watch.All.Concat(others).OrderBy(drive => drive.Letter).ToList());
            }
            dialog._window.Loaded += async (s, e) =>
            {
                // (a slow drive, or a server that is off, never keeps the window from opening, nor this PC's own drives from the list)
                await watch.Began;
                List();
                watch.Changed += List;
#if TESTS
                if (HomeView.FakeDrives != null) return;
#endif
                others.AddRange(await Task.Run(() => VolumeInfo.OtherRoots().ConvertAll(VolumeInfo.Query).FindAll(drive => drive.IsReady && drive.TotalBytes > 0 && drive.Kind != DriveKind.Optical)));
                if (others.Count > 0) List();
            };
            Dialogs.ShowModal(dialog._window);
            watch.Close();
            return dialog._answer;
        }

        void Show(List<VolumeInfo> drives)
        {
            _places = drives.Where(drive => (drive.TotalBytes > 0 || drive.Waits) && drive.Kind != DriveKind.Optical)
                .Select(drive => new Place { Volume = drive, CanTake = !drive.Waits && !_order.From.Contains(drive.Root, StringComparer.OrdinalIgnoreCase) }).ToList();
            var row = new Style(typeof(ListViewItem), (Style)Application.Current.FindResource(typeof(ListViewItem)));
            row.Setters.Add(new Setter(UIElement.IsEnabledProperty, new System.Windows.Data.Binding(nameof(Place.CanTake))));
            string Dim(Place place) => place.CanTake ? null : "Muted";
            _table = new SmallTable<Place>(Words.Get("Drives"), _places) { SelectionMode = SelectionMode.Single, ItemContainerStyle = row, MaxHeight = 28 * 7.5, Margin = V.Space(left: -10, right: -10) }
                .Column(Words.Get("Drive"), 270, nameof(Place.Name), places => places.OrderBy(place => place.Volume.Root, StringComparer.OrdinalIgnoreCase), icon: nameof(Place.Icon), ink: Dim)
                .Column(Words.Get("Free space"), 110, nameof(Place.Free), places => places.OrderBy(place => place.Volume.FreeBytes), ink: Dim, number: true)
                .Column(Words.Get("Type"), 240, nameof(Place.About), places => places.OrderBy(place => place.About, StringComparer.CurrentCulture))
                .SortedBy(nameof(Place.Name), descending: false);
            _table.SelectionChanged += (s, e) =>
            {
                if (_choosing || !(_table.SelectedItem is Place place)) return;
                _folder.Text = place.Volume.Root + Words.Get("Rescued");
            };
            _drives.Content = _table;
            if (Folder.Length > 0) { Look(); return; }
            if (_last != null && _places.Any(place => place.CanTake && OnDrive(_last, place))) { _folder.Text = _last; return; }
            // a drive that is not Windows' own first, then the one with the most room
            string windows = Path.GetPathRoot(Environment.SystemDirectory);
            var best = _places.Where(place => place.CanTake && place.Volume.IsLocal).OrderBy(place => place.Volume.FreeBytes < _order.Bytes)
                .ThenBy(place => string.Equals(place.Volume.Root, windows, StringComparison.OrdinalIgnoreCase)).ThenByDescending(place => place.Volume.FreeBytes).FirstOrDefault();
            if (best != null) _table.SelectedItem = best;
            else if (_places.Exists(place => place.Volume.Waits)) Say("", "Text2");   // (it may be the one)
            else Say(Words.Get("There is no other drive. Connect a USB drive, or type a folder on another PC."), "Warning");
        }

        static bool OnDrive(string folder, Place place) => folder.StartsWith(place.Volume.Root, StringComparison.OrdinalIgnoreCase);

        void Say(string words, string ink)
        {
            _says.Text = words;
            _says.SetResourceReference(TextBlock.ForegroundProperty, ink);
        }

        /// <summary>What there is to say about the folder in the box; whatever asks a drive does so off the window's thread.</summary>
        async void Look()
        {
            string folder = Folder;
            int asked = ++_asked;
            _ok.IsEnabled = false;
            _room.Text = "";
            _choosing = true;
            if (_table != null) _table.SelectedItem = _places.FirstOrDefault(place => place.CanTake && OnDrive(folder, place));
            _choosing = false;
            if (folder.Length == 0) { Say("", "Text2"); return; }
            bool whole = folder.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathRooted(folder) && (folder.StartsWith(@"\\", StringComparison.Ordinal) || folder.Length > 2 && folder[1] == ':' && folder[2] == '\\');
            if (!whole) { Say(Words.Get("Type a whole path, such as E:\\Rescued."), "Warning"); return; }
            var known = _places.FirstOrDefault(place => OnDrive(folder, place))?.Volume;
            var (from, there, file, root, free) = await Task.Run(() =>
            {
                try
                {
                    string drive = VolumeInfo.GetVolumeRoot(folder);
                    long room = string.Equals(known?.Root, drive, StringComparison.OrdinalIgnoreCase) ? known.FreeBytes
                        : Native.GetDiskFreeSpaceExW(drive, out ulong available, out _, out _) ? (long)Math.Min(available, long.MaxValue) : -1;
                    return (_order.IsFrom(folder), Directory.Exists(folder), File.Exists(folder), drive, room);
                }
                catch (Exception e) when (e is ArgumentException || e is IOException || e is NotSupportedException || e is UnauthorizedAccessException) { return (false, false, false, folder, -1L); }
            });
            if (asked != _asked) return;
            string name = root.TrimEnd('\\');
            if (from) Say(Words.Get("Writing to this drive could overwrite files you want to recover. Choose a folder on a different drive, such as a USB drive."), "Warning");
            else if (file) Say(Words.Get("This is a file. Choose a folder."), "Warning");
            else if (free < 0) Say(string.Format(Words.Get("{0} is not ready."), name), "Warning");
            else Say(Words.Get(there ? "The original folders are recreated inside it." : "A new folder. The original folders are recreated inside it."), "Text2");
            _ok.IsEnabled = !from && !file && free >= 0;
            if (free < 0 || from) return;
            bool enough = free >= _order.Bytes;
            _room.Text = enough ? string.Format(Words.Get("{0} free on {1}"), Format.Bytes(free), name)
                : string.Format(Words.Get("Only {0} free on {1}, but {2} is needed"), Format.Bytes(free), name, Format.Bytes(_order.Bytes));
            _room.SetResourceReference(TextBlock.ForegroundProperty, enough ? "Text2" : "Text");
        }

#if TESTS
        /// <summary>The dialog's card with made-up drives, for a picture of it.</summary>
        internal static FrameworkElement ForRender(Order order, List<VolumeInfo> drives, string typed)
        {
            var dialog = new RestoreToDialog(null, order);
            if (typed != null) dialog._folder.Text = typed;
            dialog.Show(drives);
            var card = (FrameworkElement)dialog._window.Content;
            dialog._window.Content = null;
            card.LayoutTransform = null;
            return card;
        }
#endif
    }
}
