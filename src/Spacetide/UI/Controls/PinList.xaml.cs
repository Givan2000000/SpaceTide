using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>The pinned folders over the list of folders; not there while nothing is pinned, or while it is hidden.</summary>
    public partial class PinList : UserControl
    {
        sealed class Pin : INotifyPropertyChanged
        {
            public string Path { get; set; }
            public string Name { get; set; }
            public string Place { get; private set; }
            /// <summary>The folder in the scan that is open, as the list of folders has it; null where it is not part of it.</summary>
            public TreeRow Row { get; private set; }
            public ItemSymbol Icon => Row?.Icon ?? ItemSymbol.ForPath(Path, true);
            /// <summary>Its drive is not connected: the sign is fainter and the name muted, which can still be read in every look.</summary>
            public bool Away => Row == null && !Pins.Connected(Path);

            internal void Refresh(FileTree tree, int scope, bool alike, Func<int, uint?> colors)
            {
                int node = tree?.FindByPath(Path) ?? -1;
                Row = node < 0 || !tree.IsAlive(node) ? null : new TreeRow { Node = node, Depth = 1, Colors = colors };
                Row?.Refresh(tree, scope);
                // where it is, for one that is elsewhere or shares its name with another
                Place = ScanSet.IsDriveRoot(Path) || Row != null && !alike ? null : "   " + FileTree.FolderOf(Path);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
            }

            public event PropertyChangedEventHandler PropertyChanged;
        }

        Pin[] _pins = Array.Empty<Pin>();

        public PinList()
        {
            InitializeComponent();
            Loaded += (s, e) =>
            {
                Pins.Changed -= Fill;
                Pins.Changed += Fill;
                Fill();
            };
            Unloaded += (s, e) => Pins.Changed -= Fill;
        }

        void Fill()
        {
            var s = Settings.Current;
            bool shown = s.PinsShown && s.Pinned.Count > 0;
            Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            _pins = shown && s.PinsOpen ? s.Pinned.Select(path => new Pin { Path = path, Name = Pins.NameOf(path) }).ToArray() : Array.Empty<Pin>();
            Refresh();
            List.ItemsSource = _pins;
            Scroll.Visibility = s.PinsOpen ? Visibility.Visible : Visibility.Collapsed;
            Arrow.RenderTransform = s.PinsOpen ? null : new System.Windows.Media.RotateTransform(Reading.FromRight ? 90 : -90, 5, 5);
            int keys = Math.Min(s.Pinned.Count, 9);
            Keys.Text = keys == 1 ? Pins.KeysOf(0) : Pins.KeysOf(0) + " – " + Pins.KeysOf(Math.Max(0, keys - 1));
        }

        /// <summary>Their sizes follow the scan that is open and what the list measures.</summary>
        /// <summary>The colors the items have on the chart beside the list, which its pins have too.</summary>
        internal Func<int, uint?> Colors;

        internal void Refresh()
        {
            var scope = ExploreScope.I;
            foreach (var pin in _pins)
                pin.Refresh(scope.Tree, scope.ExploreRoot, _pins.Count(p => string.Equals(p.Name, pin.Name, StringComparison.OrdinalIgnoreCase)) > 1, Colors);
        }

        void Head_Click(object sender, RoutedEventArgs e)
        {
            Settings.Current.PinsOpen = !Settings.Current.PinsOpen;
            Settings.Current.Save();
            Fill();
        }

        /// <summary>The list, out of the way or back; the pins stay in the location menu and keep their keys.</summary>
        internal void Show(bool shown)
        {
            Settings.Current.PinsShown = shown;
            Settings.Current.Save();
            Fill();
            if (!shown) Pins.SayHidden(Main);
        }

        void Hide_Click(object sender, RoutedEventArgs e) => Show(false);

        static Pin Of(object sender) => (Pin)((FrameworkElement)sender).DataContext;
        MainWindow Main => (MainWindow)Window.GetWindow(this);

        int _presses;     // of the mouse: 2 for the second of a double click, 0 for a key
        bool _inside;     // the first click was on a pin inside the scan

        void Pin_MouseDown(object sender, MouseButtonEventArgs e) => _presses = e.ClickCount;

        // The first click opens the pin at once, and the second shows only it.  A pin outside the scan is that already: it was opened
        // as a location of its own.
        void Pin_Click(object sender, RoutedEventArgs e)
        {
            int presses = _presses;
            _presses = 0;
            string path = Of(sender).Path;
            if (presses < 2)
            {
                _inside = Pins.InScan(path) >= 0;
                Pins.Open(Main, path);
            }
            else if (presses == 2 && _inside) Pins.Open(Main, path, only: true);
        }

        /// <summary>Ctrl+D as in the list of folders.</summary>
        void Pin_KeyDown(object sender, KeyEventArgs e)
        {
            _presses = 0;
            if (e.Handled = e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.Control) Pins.Toggle(Main, Of(sender).Path);
        }

        void Pin_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var pin = Of(sender);
            int at = Array.IndexOf(_pins, pin);
            void Own(PageMenu m)
            {
                m.Add(Words.Get("Move up"), () => Pins.Move(pin.Path, -1), "IcArrowUp", enabled: at > 0);
                m.Add(Words.Get("Move down"), () => Pins.Move(pin.Path, 1), "IcArrowDown", enabled: at < _pins.Length - 1);
                m.Line();
            }
            ContextMenu menu;
            if (pin.Row != null) menu = Views.ItemMenu.For(Main, ExploreScope.I.Tree, new[] { pin.Row.Node }, Own, keys: false, map: true);
            else
            {
                menu = new ContextMenu();
                var m = new PageMenu(menu.Items);
                Own(m);
                m.Add(Views.ItemMenu.ShowOnly(pin.Path), () => Pins.Open(Main, pin.Path, only: true), "IcFolderOpen");
                m.Add(Words.Get("Open in File Explorer"), () => Actions.ShowInExplorer(pin.Path), "IcOpenExternal");
                PathCopy.Add(menu, this, () => new[] { pin.Path }, shortcuts: false, canIgnore: false);
                Pins.AddTo(m, Main, pin.Path);
            }
            ((Button)sender).ContextMenu = menu;
        }
    }
}
