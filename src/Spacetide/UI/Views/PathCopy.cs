using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    // Resolve only the selected rows, and only when a path command runs.
    internal static class PathCopy
    {
        internal enum Form { Full, Quoted, Name, Parent }

        // Drive and share roots have no parent. Keep them intact, including the drive separator.
        static string Part(string path, bool parent)
        {
            try
            {
                var trimmed = path.TrimEnd('\\', '/');
                var root = Path.GetPathRoot(path);
                if (trimmed.Length <= root.Length) return path;
                string part = parent ? Path.GetDirectoryName(trimmed) : Path.GetFileName(trimmed);
                return string.IsNullOrEmpty(part) ? path : part;
            }
            // Offline scans and recovery results can include paths Windows cannot parse.
            catch (ArgumentException) { return path; }
            catch (NotSupportedException) { return path; }
            catch (PathTooLongException) { return path; }
        }

        internal static string Format(IEnumerable<string> paths, Form form)
        {
            var valid = paths.Where(p => !string.IsNullOrEmpty(p));
            switch (form)
            {
                case Form.Quoted: valid = valid.Select(p => "\"" + ServerFolder.Said(p) + "\""); break;
                case Form.Name: valid = valid.Select(p => Part(p, false)); break;
                case Form.Parent:
                    valid = valid.Select(p => ServerFolder.Said(Part(p, true)))
                        .Distinct(StringComparer.OrdinalIgnoreCase);
                    break;
                default: valid = valid.Select(ServerFolder.Said); break;
            }
            return string.Join(Environment.NewLine, valid);
        }

        static void Copy(FrameworkElement owner, Func<IEnumerable<string>> paths, Form form)
        {
            var text = Format(paths(), form);
            if (text.Length != 0) Actions.CopyPath(text, Window.GetWindow(owner));
        }

        /// <summary>Ctrl+C and Ctrl+Shift+C of a list.</summary>
        /// <param name="files">The rows are files and folders on the disk: Ctrl+C takes them themselves, as in File Explorer.  Else their paths alone.</param>
        internal static void Keys(ListBox list, Func<IEnumerable<string>> paths, bool files = false)
        {
            list.KeyDown += (s, e) =>
            {
                if (e.Key != Key.C || Keyboard.FocusedElement is TextBoxBase) return;
                var mods = Keyboard.Modifiers;
                if (mods != ModifierKeys.Control && mods != (ModifierKeys.Control | ModifierKeys.Shift)) return;
                e.Handled = true;
                if (mods == ModifierKeys.Control && files) Actions.CopyFiles(paths(), Window.GetWindow(list));
                else Copy(list, paths, mods == ModifierKeys.Control ? Form.Full : Form.Quoted);
            };
        }

        /// <summary>The files and folders themselves; to be put before their paths.</summary>
        /// <param name="keys">Ctrl+C of the list the menu belongs to does the same.</param>
        internal static void AddFiles(PageMenu menu, FrameworkElement owner, Func<IEnumerable<string>> paths, bool keys = false) =>
            menu.Add(Words.Get("Copy"), () => Actions.CopyFiles(paths(), Window.GetWindow(owner)), "IcFiles", keys: keys ? "Ctrl+C" : null,
                tip: Words.Get("To paste in File Explorer or another program with Ctrl+V."));

        internal static MenuItem Add(ItemsControl menu, FrameworkElement owner, Func<IEnumerable<string>> paths,
            string label = null, bool shortcuts = true, Action ignored = null, bool canIgnore = true, bool formats = true, bool filesCopied = false)
        {
            var copy = new MenuItem { Header = label ?? Words.Get("Copy path"), Icon = V.Icon("IcCopy", 14, V.Res("Text2")) };
            if (shortcuts && !filesCopied && !menu.Items.OfType<MenuItem>().Any(item => item.InputGestureText == "Ctrl+C")) copy.InputGestureText = "Ctrl+C";   // (else it is the files')
            copy.Click += (s, e) => Copy(owner, paths, Form.Full);
            menu.Items.Add(copy);
            if (formats) AddFormats(menu, owner, paths, shortcuts);
            if (canIgnore) AddIgnore(menu, paths, ignored);
            return copy;
        }

        static void AddFormats(ItemsControl menu, FrameworkElement owner, Func<IEnumerable<string>> paths, bool shortcuts)
        {
            var formats = new MenuItem { Header = Words.Get("Copy as"), Icon = V.Icon("IcCopy", 14, V.Res("Text2")) };
            void AddForm(string title, Form form)
            {
                var item = new MenuItem { Header = title, Icon = V.Icon(form == Form.Parent ? "IcFolder" : form == Form.Name ? "IcLabel" : "IcText", 14, V.Res("Text2")) };
                if (shortcuts && form == Form.Quoted) item.InputGestureText = "Ctrl+Shift+C";
                item.Click += (s, e) => Copy(owner, paths, form);
                formats.Items.Add(item);
            }
            AddForm(Words.Get("Quoted paths"), Form.Quoted);
            AddForm(Words.Get("Names only"), Form.Name);
            AddForm(Words.Get("Containing folders"), Form.Parent);
            menu.Items.Add(formats);
        }

        internal static void AddIgnore(ItemsControl menu, Func<IEnumerable<string>> paths, Action ignored = null, string title = null)
        {
            var item = new MenuItem { Header = title ?? Words.Get("Add to ignore list"), Icon = V.Icon("IcFilter", 14, V.Res("Text2")) };
            item.Click += (s, e) =>
            {
                if (Application.Current.MainWindow is MainWindow main && main.Ignore(paths())) ignored?.Invoke();
            };
            menu.Items.Add(item);
        }

        internal static void Attach<T>(ListBox list, Func<T, string> path, Action remove = null, Action ignored = null)
        {
            IEnumerable<string> Paths() => list.SelectedItems.OfType<T>().Select(path);
            Keys(list, Paths);
            var menu = list.ContextMenu = new ContextMenu();
            if (remove != null) menu.Items.Add(ToolList.RemoveItem(remove));
            var open = new PageMenu(menu.Items).Add(Words.Get("Open in File Explorer"), () => Actions.ShowInExplorer(Paths().First()), "IcOpenExternal");
            var copy = Add(menu, list, Paths, ignored: ignored);
            list.ContextMenuOpening += (s, e) =>
            {
                if (e.Handled || !ToolList.PickRowAt(list, e) || remove == null && !Paths().Any(p => !string.IsNullOrEmpty(p)))
                {
                    e.Handled = true;
                    return;
                }
                bool one = list.SelectedItems.Count == 1;
                open.IsEnabled = one && !string.IsNullOrEmpty(Paths().First());
                copy.Header = one ? Words.Get("Copy path") : Words.Get("Copy paths");
            };
        }
    }
}
