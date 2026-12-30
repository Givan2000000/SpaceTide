using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>What becomes of files dragged from one panel to another.</summary>
    internal enum DropWay { Ask, Copy, Move }

    /// <summary>What shows, while files are dragged over a list, where they would go.</summary>
    internal sealed class DropMark
    {
        (object Data, string[] Paths) _dropped;   // (asked for once: the pointer moves many times)
        ((string Folder, DragDropEffects Allowed, DragDropKeyStates Keys, DropWay? Way) Of, DragDropEffects Fate) _answered;   // (each of many thousand files is looked at for it)
        Border _shade;
        int? _scrolledAt;

        /// <summary>The part files would be dropped on looks as under the pointer.</summary>
        internal void On(Border part)
        {
            if (part == _shade) return;
            _shade?.ClearValue(Border.BackgroundProperty);
            _shade = part;
            part?.SetResourceReference(Border.BackgroundProperty, "HoverOverlay");
        }

        /// <summary>The same for a row of a list, or a button.</summary>
        internal void On(Control part) => On((part?.Template?.FindName("Bd", part) ?? part?.Template?.FindName("Veil", part)) as Border);

        /// <summary>What would become of the files under the pointer in this folder; null for a place that takes none.</summary>
        /// <param name="way">What was chosen for them in Settings; without it, copied to another drive and moved on the same one.</param>
        internal DragDropEffects Fate(DragEventArgs e, string folder, out string[] paths, DropWay? way = null)
        {
            // (told while they are dragged: when they are dropped, no button is held anymore)
            if ((e.KeyStates & (DragDropKeyStates.LeftMouseButton | DragDropKeyStates.RightMouseButton)) is var button && button != 0) Asks = button == DragDropKeyStates.RightMouseButton;
            if (!ReferenceEquals(_dropped.Data, e.Data)) (_dropped, _answered) = ((e.Data, FileDrag.Own?.Paths ?? FileDrop.Read(e.Data) ?? Array.Empty<string>()), default);
            paths = _dropped.Paths;
            Chooses = false;
            if (folder == null) return DragDropEffects.None;
            var allowed = ServerFolder.Is(folder) ? e.AllowedEffects & DragDropEffects.Copy : e.AllowedEffects;
            var held = e.KeyStates & (DragDropKeyStates.ControlKey | DragDropKeyStates.ShiftKey);
            var of = (folder, allowed, held, way);
            if (_answered.Of != of)
            {
                var fate = ExploreView.Fate(paths, folder, allowed, (held & DragDropKeyStates.ControlKey) != 0, (held & DragDropKeyStates.ShiftKey) != 0);
                // (what is there already stays as it is, and what cannot be moved is copied)
                if (held == 0 && fate != DragDropEffects.None && way is DropWay.Copy or DropWay.Move &&
                    ExploreView.Fate(paths, folder, allowed, way == DropWay.Copy, way == DropWay.Move) is var chosen && chosen != DragDropEffects.None) fate = chosen;
                _answered = (of, fate);
            }
            Chooses = way == DropWay.Ask && (allowed & DragDropEffects.Move) != 0 && held == 0 && !Asks && _answered.Fate != DragDropEffects.None;
            return _answered.Fate == DragDropEffects.None && Asks ? ExploreView.Fate(paths, folder, allowed, true, false) : _answered.Fate;
        }

        /// <summary>They are dragged with the right button: what is to become of them is asked when they are dropped, as in File Explorer.</summary>
        internal bool Asks { get; private set; }

        /// <summary>From one panel to another without a key held: whether they are copied or moved is asked when they are dropped.</summary>
        internal bool Chooses { get; private set; }

        /// <summary>Asks it; closed without an answer, nothing is done.</summary>
        internal static void Choose(MainWindow main, string[] paths, int folders, string folder, string name, DragDropEffects allowed, Action<bool> chosen)
        {
            var window = Dialogs.NewWindow(main, string.Format(Words.Get("Copy or move to {0}"), NameText.Shorter(name, 40)));
            bool? move = null;
            var keep = new CheckBox { Content = Words.Get("Remember my choice"), ToolTip = Words.Get("You can change this in Settings."), VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(right: 20) };
            Button Answer(string text, bool moves)
            {
                var button = V.Button(Words.Get(text), (s, e) =>
                {
                    move = moves;
                    window.Close();
                }, moves ? null : "Primary");
                button.MinWidth = 90;
                button.IsEnabled = ExploreView.Fate(paths, folder, allowed, !moves, moves) != DragDropEffects.None;
                return button;
            }
            var copy = Answer("Copy", false);
            copy.IsDefault = true;
            bool one = paths.Length == 1;
            var sign = new ItemIcon { Symbol = one ? ItemSymbol.ForPath(paths[0], folders == 1) : ItemSymbol.Sign("IcFiles", "Text2"), Width = 16, Margin = V.Space(right: 8), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(sign, Dock.Left);
            var what = new DockPanel { Children = { sign, new NameText { NameOfItem = one ? FileTree.NameIn(paths[0]) : ToolList.Items(paths.Length, folders) } } };
            var where = new NameText { NameOfItem = folder, Ink = "Text2", Margin = V.Space(24, 4) };
            window.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) window.Close(); };
            window.Loaded += (s, e) => copy.Focus();
            Dialogs.Fill(window, 400, new UIElement[] { what, where }, new[] { Answer("Move", true), copy }, keep);
            Dialogs.ShowModal(window);
            if (move is not { } moved) return;
            if (keep.IsChecked == true)
            {
                Settings.Current.CommanderDrop = moved ? DropWay.Move : DropWay.Copy;
                Settings.Current.Save();
            }
            chosen(moved);
        }

        /// <param name="name">Of the folder they were dropped on.</param>
        /// <param name="chosen">Is told whether they are to be moved.</param>
        internal static void Ask(string[] paths, string folder, string name, DragDropEffects allowed, Action<bool> chosen)
        {
            var menu = new ContextMenu();
            var page = new PageMenu(menu.Items);
            bool taken = false;
            void Take(bool move)
            {
                taken = true;
                if (move) LetGo(paths);   // (held open they cannot be moved)
                chosen(move);
            }
            void Offer(string text, string icon, bool move) => page.Add(string.Format(Words.Get(text), NameText.Shorter(name, 40)).Replace("_", "__"), () => Take(move), icon,
                enabled: ExploreView.Fate(paths, folder, allowed, !move, move) != DragDropEffects.None);
            Offer("Copy to {0}", "IcCopy", false);
            Offer("Move to {0}", "IcFolderOpen", true);
            page.Line();
            page.Add(Words.Get("Cancel"), null);
            menu.Closed += (s, e) =>
            {
                if (Asked == menu) Asked = null;   // A previous popup can finish closing after the next has opened.
                // (a menu tells what was chosen in it after it has closed)
                menu.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { if (!taken) LetGo(paths); }));
            };
            Asked = menu;
            menu.IsOpen = true;
        }

        /// <summary>The question on show.</summary>
        internal static ContextMenu Asked { get; private set; }

        /// <summary>They were dropped.</summary>
        internal void Over()
        {
            On(null as Border);
            _dropped = default;
            _answered = default;
            Asks = Chooses = false;
        }

        // ------------------------------------------------------------------ files that are there for the drop alone

        sealed class Holding : List<FileStream>, IDisposable
        {
            internal string[] Paths;
            public void Dispose() { foreach (var file in this) file.Dispose(); }
        }
        static Holding _held;
        const int MostHeld = 2000;

        /// <summary>Archive programs unpack what is dragged out of them into the folder for temporary files, and delete it there as soon as it was
        /// dropped.  Held open, it stays until it is copied.</summary>
        internal static void Hold(string[] paths)
        {
            _held?.Dispose();
            _held = null;
            string temporary = Path.GetTempPath();
            if (paths.Length == 0 || !paths.All(path => PathScope.IsUnder(path, temporary))) return;
            _held = new Holding { Paths = paths };
            try
            {
                foreach (string file in paths.SelectMany(path => Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories) : new[] { path }).Take(MostHeld))
                    _held.Add(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // (the copy says what is wrong with it)
        }

        static void LetGo(string[] paths) => Held(paths)?.Dispose();

        /// <summary>What is held of these files, to be let go of by who copies them; null for none.</summary>
        internal static IDisposable Held(string[] paths)
        {
            var held = _held?.Paths == paths ? _held : null;
            if (held != null) _held = null;
            return held;
        }

        /// <summary>A list longer than its place goes on while the files are held at its edge.</summary>
        internal void ScrollNearEdge(ListView list, DragEventArgs e)
        {
            const double edge = 22;   // (the names of the columns stand above the rows)
            double y = e.GetPosition(list).Y;
            int way = y < edge * 2 ? -1 : y > list.ActualHeight - edge ? 1 : 0;
            if (way == 0) return;
            int now = Environment.TickCount;
            if (_scrolledAt is int last && unchecked((uint)(now - last)) < 60) return;
            _scrolledAt = now;
            if (GridColumns.ScrollOf(list) is not { } scroll) return;
            if (way < 0) scroll.LineUp();
            else scroll.LineDown();
        }
    }
}
