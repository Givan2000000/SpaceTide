using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>The pinned folders and drives on one line over the panels of File manager, each a click away; not there while nothing is pinned
    /// or while it is hidden.  Those there is no room for, the last ones, stand in the menu of "…".</summary>
    internal sealed class PinBar : OneLine
    {
        readonly OrderDrag _order;
        readonly UIElement _sign;
        readonly Button _more, _hide;
        (string Path, string Name, Button Button)[] _pins = Array.Empty<(string, string, Button)>();
        string _folder;

        /// <summary>A pin was clicked; with the middle button it opens in a tab behind.</summary>
        internal event Action<string, bool> Chosen;
        internal Func<string, ContextMenu> MenuOf;

        public PinBar()
        {
            _order = new OrderDrag(this, Orientation.Horizontal, MovePin, names: true);
            Gap = 2;
            Background = System.Windows.Media.Brushes.Transparent;   // (the mouse is on it between the pins too)
            ClipToBounds = true;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Once);
            KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Contained);
            var sign = V.Icon("IcPin", 12, V.Res("Muted"));
            sign.Margin = V.Space(left: 1, right: 7);
            _sign = new Border { Child = sign, Background = System.Windows.Media.Brushes.Transparent, ToolTip = Words.Get("Pinned folders") };
            _more = new Button { Style = V.StyleOf("IconButton"), ToolTip = Words.Get("More"), VerticalAlignment = VerticalAlignment.Center };
            _more.Content = V.SignOn(_more, "IcMore", 14);
            _more.Click += (s, e) => ButtonMenu.Toggle(_more, MoreMenu);
            Rest = _more;
            _hide = new Button { Style = V.StyleOf("CloseButton"), ToolTip = Words.Get("Hide pinned folders"), HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Hidden };
            _hide.Click += (s, e) => Show(false);
            MouseEnter += (s, e) => ShowHide();
            MouseLeave += (s, e) => ShowHide();
            IsKeyboardFocusWithinChanged += (s, e) => ShowHide();
            Loaded += (s, e) =>
            {
                Forget();
                Pins.Changed += Fill;
                Labels.Changed += Fill;
                Fill();
            };
            Unloaded += (s, e) => Forget();
        }

        void Forget()
        {
            Pins.Changed -= Fill;
            Labels.Changed -= Fill;
        }

        void ShowHide() => _hide.Visibility = IsMouseOver || IsKeyboardFocusWithin ? Visibility.Visible : Visibility.Hidden;

        MainWindow Main => (MainWindow)Window.GetWindow(this);

        internal void Fill()
        {
            var paths = Settings.Current.CommanderPins ? Pins.All : new List<string>();
            Visibility = paths.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var names = paths.ConvertAll(FilePanel.NameOf);
            Children.Clear();
            Children.Add(_sign);
            _pins = new (string, string, Button)[paths.Count];
            for (int i = 0; i < _pins.Length; i++)
            {
                bool alike = names.FindAll(name => string.Equals(name, names[i], StringComparison.OrdinalIgnoreCase)).Count > 1;
                _pins[i] = (paths[i], names[i], Pin(paths[i], names[i], alike, i));
                _order.Attach(_pins[i].Button, i);
                SetDrop(_pins[i].Button, i);
                Children.Add(_pins[i].Button);
            }
            Children.Add(_more);
            Children.Add(_hide);
            Mark();
        }

        // The gap after a pin moves one place left when we take the pin out.
        void MovePin(int from, int gap)
        {
            if ((uint)from >= _pins.Length || (uint)gap > _pins.Length) return;
            int to = gap > from ? gap - 1 : gap;
            if (to != from) Pins.Move(_pins[from].Path, to - from);
        }

        Button Pin(string path, string name, bool alike, int place)
        {
            bool connected = Pins.Connected(path);
            var text = new TextBlock { Text = name, MaxWidth = 150, TextTrimming = TextTrimming.CharacterEllipsis, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center };
            var icon = new ItemIcon { Symbol = ItemSymbol.ForPath(path, true), Margin = V.Space(right: 4), Opacity = connected ? 1 : .5 };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, text } };
            if (alike && FileTree.FolderOf(path) is { Length: > 0 } above)   // (what tells it from the other of that name)
            {
                var where = V.Text(FilePanel.NameOf(above), brush: V.Res("Muted"));
                where.FlowDirection = FlowDirection.LeftToRight;
                where.Margin = V.Space(left: 6);
                where.MaxWidth = 110;
                where.TextTrimming = TextTrimming.CharacterEllipsis;
                where.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(where);
            }
            string keys = Pins.KeysOf(place);
            var pin = new Button
            {
                Style = V.StyleOf("Bare"), MinHeight = 26, Padding = V.Space(6, 2, 8, 3), Content = row, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = path + (keys == null ? null : " (" + keys + ")") + (connected ? null : "\n" + Words.Alone(Words.Get("not connected"))), ContextMenu = new ContextMenu(),
            };
            pin.SetResourceReference(Control.ForegroundProperty, connected ? "Text" : "Muted");
            AutomationProperties.SetName(pin, name);
            pin.Click += (s, e) => Chosen?.Invoke(path, false);
            pin.MouseDown += (s, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle) return;
                e.Handled = true;
                Chosen?.Invoke(path, true);
            };
            pin.PreviewKeyDown += (s, e) => { if (e.Handled = e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.Control) Pins.Toggle(Main, path); };
            pin.ContextMenuOpening += (s, e) => pin.ContextMenu = MenuFor(path);
            return pin;
        }

        ContextMenu MenuFor(string path)
        {
            // (where its drive is not connected, nothing else can be done with it)
            var menu = Pins.Connected(path) ? MenuOf(path) : new ContextMenu();
            var others = menu.Items.Cast<object>().ToArray();
            menu.Items.Clear();
            var m = new PageMenu(menu.Items);
            int at = Array.FindIndex(_pins, pin => pin.Path == path), left = Reading.FromRight ? 1 : -1;
            bool Fits(int by) => at + by >= 0 && at + by < _pins.Length;
            m.Add(Words.Get("Move left"), () => Pins.Move(path, left), "IcArrowLeft", enabled: Fits(left));
            m.Add(Words.Get("Move right"), () => Pins.Move(path, -left), "IcArrowRight", enabled: Fits(-left));
            m.Line();
            foreach (var item in others) menu.Items.Add(item);
            if (others.Length == 0) Pins.AddTo(m, Main, path);
            return menu;
        }

        ContextMenu MoreMenu()
        {
            var menu = new ContextMenu { MaxWidth = 560 };
            var m = new PageMenu(menu.Items);
            for (int i = 0; i < _pins.Length; i++)
            {
                var (path, name, button) = _pins[i];
                if (!LeavesOut(button)) continue;
                bool drive = ScanSet.IsDriveRoot(path);
                m.Add(name, () => Chosen?.Invoke(path, false), drive ? "IcDrive" : "IcFolder", on: FilePanel.Same(path, _folder) ? true : (bool?)null, keys: Pins.KeysOf(i), tip: path)
                    .Header = MainWindow.Named(name, !Pins.Connected(path) ? Words.Alone(Words.Get("not connected")) : drive ? null : FileTree.FolderOf(path));
            }
            return menu;
        }

        /// <summary>The folder the panel in use shows: its pin is lit.</summary>
        internal void Tell(string folder)
        {
            // (what a drive is called is known once the drives were read)
            if (_pins.Any(pin => ScanSet.IsDriveRoot(pin.Path) && pin.Name != FilePanel.NameOf(pin.Path))) Fill();
            if (folder == _folder) return;
            _folder = folder;
            Mark();
        }

        void Mark()
        {
            foreach (var (path, _, button) in _pins)
                if (FilePanel.Same(path, _folder)) button.SetResourceReference(Control.BackgroundProperty, "Elevated");
                else button.ClearValue(Control.BackgroundProperty);
        }

        /// <summary>The line, out of the way or back; the pins keep their keys and stay in This PC and in the menu of the location.</summary>
        internal void Show(bool shown)
        {
            Settings.Current.CommanderPins = shown;
            Settings.Current.Save();
            Fill();
            if (!shown) Pins.SayHidden(Main);
        }

#if TESTS
        internal bool DropForTest(int from, Button target, bool after) => _order.DropForTest(from, target, after);
        internal Button[] PinsForTest => Array.ConvertAll(_pins, pin => pin.Button);
        internal string[] LeftOutForTest => _pins.Where(pin => LeavesOut(pin.Button)).Select(pin => pin.Path).ToArray();
        internal ContextMenu MenuForTest(string path) => MenuFor(path);
        internal ContextMenu MoreForTest => MoreMenu();
        internal Button HideForTest => _hide;
        internal Button RestForTest => _more;
#endif
    }
}
