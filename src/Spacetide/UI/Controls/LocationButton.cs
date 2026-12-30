using System;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    public sealed class LocationButton : Button
    {
        static string _thisPc;
        static readonly Dictionary<string, string> DriveLabels = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
        bool _header;
        string _label, _place, _top;   // (in the header the place chosen; the folders in it follow in its trail)
        readonly FrameworkElement _arrow;
        internal string Target { get; private set; }

        // Only the complete set of local drives has this name. A single drive always keeps its own letter.
        /// <param name="drives">One that is still to answer belongs to this PC, and is called what it was.</param>
        internal static void NoteLocalDrives(List<VolumeInfo> drives)
        {
            _thisPc = ScanSet.Canonical(drives.Select(d => d.Root));
            foreach (string gone in DriveLabels.Keys.Where(root => !drives.Exists(drive => drive.Waits && drive.Root == root)).ToList()) DriveLabels.Remove(gone);
            foreach (var drive in drives.Where(drive => !drive.Waits))
            {
                DriveLabels[drive.Root] = drive.DisplayLabelIn(Words.Get);
                NoteUse(drive.Root, drive.TotalBytes, drive.FreeBytes);
            }
            long all = drives.Sum(d => d.TotalBytes);
            _allUsed = all > 0 ? (double)drives.Sum(d => d.UsedBytes) / all : (double?)null;
            DrivesNoted?.Invoke();
        }

        // how much of each drive is used, and of all of them
        static readonly Dictionary<string, double> Used = new Dictionary<string, double>(System.StringComparer.OrdinalIgnoreCase);
        static double? _allUsed;

        static void NoteUse(string root, long total, long free)
        {
            if (total > 0) Used[root] = Math.Max(0, 1 - (double)free / total);
        }

        internal static event Action DrivesNoted;

        static LocationButton() => DriveLabel.Follow(DriveLabels, (root, label) =>
        {
            DriveLabels[root] = new VolumeInfo { Label = label, Kind = Native.GetDriveTypeW(root) == 2 ? DriveKind.Removable : DriveKind.Fixed }.DisplayLabelIn(Words.Get);
            DrivesNoted?.Invoke();
        });

        static bool IsDrive(string label) => label != null && label.Length == 3 && label[1] == ':' && label[2] == '\\';

        static string HeaderLabel(string label)
        {
            if (!IsDrive(label)) return label;
            DriveLabels.TryGetValue(label, out var name);
            return (string.IsNullOrWhiteSpace(name) ? Words.Get("Local disk") : name) + " (" + label.Substring(0, 2) + ")";
        }

        /// <summary>A drive as its button in the header has it, "Data (D:)", once the drives were read; any other path as it is.</summary>
        internal static string DriveName(string path) =>
            IsDrive(path) && DriveLabels.TryGetValue(path, out var name) && !string.IsNullOrWhiteSpace(name) ? $"{name} ({path.Substring(0, 2)})" : path;

        internal static bool CoversThisPc(string target) =>
            !string.IsNullOrEmpty(target) && string.Equals(_thisPc, target, System.StringComparison.OrdinalIgnoreCase);

        /// <summary>The place in the header is "This PC" already.</summary>
        internal bool NamesThisPc => CoversThisPc(_place);

        internal static string Label(string target) =>
            ScanSet.IsSet(target) && CoversThisPc(target) && Settings.Current.GroupName(target) == null ? Words.Get("This PC") : Words.Label(target);

        readonly TextBlock _where;
        readonly PathText _path = new PathText { Ink = "Text", NameWeight = FontWeights.SemiBold, IsHitTestVisible = false };   // in the header
        readonly System.Windows.Shapes.Path _icon;
        Tank _tank;   // instead of it for a drive in the header

        /// <summary>In the header, the sign without the name, where the room is short.</summary>
        internal bool Brief { set => _path.Visibility = value ? Visibility.Collapsed : Visibility.Visible; }

        /// <summary>The place in the header has another name: what stands before it may say the same now.</summary>
        internal Action Named;

        Border _menuPart;
        Action _home;     // shows all of the place, while a folder in it is shown
        bool _clicked;

        void ShowParts()
        {
            if (_menuPart == null) return;
            _menuPart.Margin = V.Space(_home == null ? 0 : 3, -4, -9, -5);
            _menuPart.Style = _home == null ? null : V.StyleOf("ArrowHalf");
            _menuPart.ToolTip = _home == null ? null : Words.Get("Choose folders and drives");
            if (_home != null) ToolTip = string.Format(Words.Get("Show all of {0}"), _top ?? _label);
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != ButtonMenu.IsOpenProperty) return;
            _path.Ink = (bool)e.NewValue ? "OnPick" : "Text";
            if (_tank != null) _tank.Lit = (bool)e.NewValue;
        }

        protected override void OnMouseLeftButtonUp(System.Windows.Input.MouseButtonEventArgs e)
        {
            _clicked = true;
            base.OnMouseLeftButtonUp(e);
            _clicked = false;
        }

        protected override void OnClick()
        {
            if (_clicked && _home != null && !_menuPart.IsMouseOver) _home();
            else base.OnClick();
        }

        /// <summary>A place inside another, "This PC › C:\", with the way back to all of it.</summary>
        internal void SetInside(string target, string place, Action home)
        {
            SetTarget(target);
            _top = Label(_place = place);
            _home = home;
            ShowLabel();
            ShowParts();
        }

        /// <summary>The name of the place while only a part of it is shown, else null; and all of it again.</summary>
        internal string Whole => _home == null ? null : ScanSet.IsSet(_place) || IsDrive(_place) ? _path.Path : ItemName(_place);
        internal void ShowWhole() => _home?.Invoke();

        static string ItemName(string path) => Core.ServerFolder.ServerOf(path) ?? (System.IO.Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } name ? name : path);

        PathTrail _trail;

        /// <summary>The folders from the place chosen down to the one shown, beside the button in the header.</summary>
        internal PathTrail Trail => _trail ??= new PathTrail();

        const double Usual = 375, Widest = 620;

        /// <summary>In the header, a place that is a folder shows as much of its path as there is room for beside what follows it.</summary>
        internal void Fit(double room) => MaxWidth = Math.Max(Usual, Math.Min(Widest, room));

        internal void UseInHeader()
        {
            MaxWidth = Widest;   // (less where the row it stands in has less)
            if (_header) return;
            MinWidth = 0;
            SetResourceReference(StyleProperty, "Ghost");
            Padding = V.Space(9, 4, 9, 5);
            _header = true;
            var row = (DockPanel)Content;
            row.Children.Insert(0, _tank = new Tank { Margin = V.Space(top: 1, right: 8, bottom: -1) });
            ShowLabel();
            // while a folder in the place is shown, the name goes back to the place, and the arrow alone opens the menu
            row.Children.Remove(_arrow);
            _arrow.Margin = V.Space(top: 1, bottom: -1);   // (on the middle of the letters, like the tank)
            _menuPart = new Border { Child = _arrow, Padding = V.Space(9, 4, 9, 5) };
            DockPanel.SetDock(_menuPart, Dock.Right);
            row.Children.Insert(0, _menuPart);
            ShowParts();
            row.Children.Remove(_where);
            row.Children.Add(_path);
        }
        public LocationButton()
        {
            SetResourceReference(StyleProperty, typeof(Button));
            HorizontalAlignment = HorizontalAlignment.Left;
            VerticalAlignment = VerticalAlignment.Center;
            MaxWidth = 330;
            var row = new DockPanel();
            var icon = V.SignOn(this, "IcFolderOpen", 14);
            icon.Margin = V.Space(right: 8);
            row.Children.Add(_icon = icon);
            var arrow = V.SignOn(this, "IcChevronDown", 9);
            arrow.Margin = V.Space(left: 9);
            DockPanel.SetDock(arrow, Dock.Right);
            row.Children.Add(_arrow = arrow);
            _where = V.Text(Words.Get("Choose locations"), "OwnInk", weight: FontWeights.SemiBold);
            row.Children.Add(_where);
            Content = row;
            SetTarget(null);
            Loaded += (s, e) =>
            {
                DrivesNoted -= ShowLabel;
                DrivesNoted += ShowLabel;
                ShowLabel();
            };
            Unloaded += (s, e) => DrivesNoted -= ShowLabel;
        }

        void ShowLabel()
        {
            string place = _top ?? _label;
            _where.Text = _label;
            _path.Plain = ScanSet.IsSet(_place);
            _path.Path = HeaderLabel(place);
            if (_header)
            {
                bool pc = CoversThisPc(_place) || place == Words.Get("This PC"), drive = pc || IsDrive(place);
                _tank.Visibility = drive ? Visibility.Visible : Visibility.Collapsed;
                _icon.Visibility = drive ? Visibility.Collapsed : Visibility.Visible;
                if (drive) _tank.Share = pc ? _allUsed : Used.TryGetValue(place, out double used) ? used : (double?)null;
                else _icon.Data = Visuals.Icon(ScanSet.IsSet(_place) ? "IcFiles" : "IcFolder");
            }
            if (_header && IsDrive(place) && !DriveLabels.ContainsKey(place)) _ = NameDrive(place);
            if (_header) Named?.Invoke();
        }

        async Task NameDrive(string root)
        {
            if (await NameOf(root) != root && (_top ?? _label) == root) ShowLabel();
        }

        /// <summary>
        /// <see cref="DriveName"/> of a drive that no page may have read yet: only this one is asked for its name, in the
        /// background, as one that wakes slowly must not hold up the window.
        /// </summary>
        internal static async Task<string> NameOf(string root)
        {
            if (!DriveLabels.ContainsKey(root))
                try
                {
                    var drive = await Task.Run(() => VolumeInfo.ForPath(root));
                    if (!DriveLabels.ContainsKey(root)) DriveLabels[root] = drive.DisplayLabelIn(Words.Get);
                    NoteUse(root, drive.TotalBytes, drive.FreeBytes);
                }
                catch { }
            return DriveName(root);
        }

        internal void SetTarget(string target)
        {
            Target = _place = target;
            _top = null;
            _home = null;
            _trail?.Show(new List<(string, string, Action)>());
            SetSummary(string.IsNullOrEmpty(target) ? Words.Get("Choose locations") : Label(target),
                string.IsNullOrEmpty(target) ? Words.Get("Choose folders and drives") : ScanSet.Describe(target) + "\n" + Words.Get("Choose folders and drives"));
            if (_thisPc == null && ScanSet.IsSet(target) && ScanSet.Parts(target).All(ScanSet.IsDriveRoot)) _ = NameOnceDrivesAreRead(target);
        }

        static Task<List<VolumeInfo>> _reading;

        // Several drives shown before any page has read the PC's drives: read them once, in the background (a slow
        // device must not hold up the window), so every drive picked reads "This PC" however the app was opened, never
        // "7 drives" until Home has been visited.
        async Task NameOnceDrivesAreRead(string target)
        {
            _reading ??= Task.Run(DriveWatch.List);
            List<VolumeInfo> drives;
            try { drives = await _reading; }
            catch { return; }
            if (_thisPc == null) NoteLocalDrives(drives);
            if (Target == target && CoversThisPc(target)) SetTarget(target);
        }

        /// <summary>The open folder, which Explore, Largest files, File types and Disk changes share.</summary>
        internal void SetFolder(PathTrail wide = null)
        {
            var state = AppState.I;
            var tree = state.Tree;
            if (tree == null)
            {
                SetTarget(null);
                return;
            }
            int node = state.ExploreRoot;
            if (IsDrive(tree.Target)) NoteUse(tree.Target, tree.VolumeTotalBytes, tree.VolumeFreeBytes);
            if (node == tree.Root) SetTarget(tree.Target);
            else SetInside(tree.GetPath(node), tree.Target, Opening(tree, tree.Root));
            var scan = new System.WeakReference(tree);   // (the window keeps this button when it lets go of the scan)
            Above = () => scan.Target is FileTree held ? Parents(held, node) : NoParents;
            if (node == tree.Root && wide == null) return;
            var way = new List<(string, string, Action)>();
            var nodes = new List<int>();
            for (int at = node; at >= 0 && at != tree.Root; at = tree.Parent[at])
            {
                nodes.Add(at);
                way.Add((tree.ShownName(at), Format.Bytes(tree.MetricOf(at)), Opening(tree, at)));
            }
            // Enlarged charts have no location button before the path.
            if (wide != null)
            {
                nodes.Add(tree.Root);
                way.Add((Label(tree.Target), ScanSet.Describe(tree.Target), Opening(tree, tree.Root)));
            }
            (wide ?? Trail).Show(way, after: wide == null, menu: at => scan.Target is FileTree held && held.IsAlive(nodes[at])
                ? Views.ItemMenu.For(Window.GetWindow(this) as MainWindow, held, new[] { nodes[at] }, keys: false) : null);
        }

        /// <summary>The folders above the one shown, up to the top of the scan, and what opens each.</summary>
        internal System.Func<IEnumerable<(string Path, Action Open)>> Above { get; set; } = () => NoParents;
        static IEnumerable<(string, Action)> NoParents => Enumerable.Empty<(string, Action)>();

        static Action Opening(FileTree tree, int folder)
        {
            var again = AppState.Again(tree, folder);
            return () => AppState.I.Open(again(AppState.I.Tree));
        }

        static IEnumerable<(string, Action)> Parents(FileTree tree, int node)
        {
            while (node != tree.Root && node >= 0 && (node = tree.Parent[node]) >= 0)
            {
                yield return (tree.IsSet && node == tree.Root ? Label(tree.Target) : tree.GetPath(node), Opening(tree, node));
            }
        }

        internal void SetSummary(string label, string tip)
        {
            _label = label;
            ShowLabel();
            ToolTip = tip;
            ShowParts();
            System.Windows.Automation.AutomationProperties.SetName(this,
                label == Words.Get("Choose locations") ? label : string.Format(Words.Get("Choose locations. Current selection: {0}"), label));
        }
    }
}
