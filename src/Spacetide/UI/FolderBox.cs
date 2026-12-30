using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>
    /// A box that asks where files are to go. A folder or drive dropped on it, or copied and pasted there, gives its path, and a file that of
    /// the folder it is in. A box takes only text by itself.
    /// </summary>
    static class FolderBox
    {
        static readonly DependencyProperty IsOne = DependencyProperty.RegisterAttached("IsFolderBox", typeof(bool), typeof(FolderBox), new PropertyMetadata(false));
        static (object Data, bool Folder) _looked;   // (asked for once: the pointer moves many times)

        internal static void TakesPaths(TextBox box)
        {
            box.SetValue(IsOne, true);
            bool Takes(DragEventArgs e) => box.IsEnabled && !box.IsReadOnly && One(e.Data) != null;
            // (the box itself has refused them by now, and with that it kept them from the page around it)
            void Over(object sender, DragEventArgs e)
            {
                if (Takes(e)) Say(e);
                else if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Handled = false;
            }
            box.AddHandler(DragDrop.DragEnterEvent, new DragEventHandler(Over), handledEventsToo: true);
            box.AddHandler(DragDrop.DragOverEvent, new DragEventHandler(Over), handledEventsToo: true);
            box.AddHandler(DragDrop.DropEvent, new DragEventHandler((s, e) =>
            {
                e.Handled = !e.Data.GetDataPresent(DataFormats.FileDrop) || Takes(e);
                if (Takes(e)) Fill(box, One(e.Data));
            }), handledEventsToo: true);

            CommandManager.AddPreviewCanExecuteHandler(box, (s, e) =>
            {
                if (e.Command != ApplicationCommands.Paste || Copied() == null) return;
                e.CanExecute = e.Handled = true;
            });
            CommandManager.AddPreviewExecutedHandler(box, (s, e) =>
            {
                if (e.Command != ApplicationCommands.Paste || Copied() is not { } path) return;
                e.Handled = true;
                Fill(box, path);
            });
            // a path copied with quotes round it, or as the address of a file
            DataObject.AddPastingHandler(box, (s, e) =>
            {
                if (e.SourceDataObject.GetData(DataFormats.UnicodeText) is string text && ScanSet.PathsIn(text, whole: true) is { Length: 1 } path && path[0] != text)
                    e.DataObject = new DataObject(DataFormats.UnicodeText, path[0]);
            });
        }

        /// <summary>The key is for the box with the keyboard: one file or folder is copied. More of them are for the page.</summary>
        internal static bool TakesPaste(Key key, ModifierKeys mods) =>
            key == Key.V && mods == ModifierKeys.Control && Keyboard.FocusedElement is TextBox box && (bool)box.GetValue(IsOne) && Copied() != null;

        static string Copied() => V.ClipboardPaths(typing: true) is { Length: 1 } paths ? paths[0] : null;

        /// <summary>The one file or folder that is dragged; null for several, or anything else.</summary>
        internal static string One(IDataObject data) => data.GetDataPresent(DataFormats.FileDrop) && DropPointer.Paths(data) is { Length: 1 } paths ? paths[0] : null;

        /// <summary>One folder or drive is dragged, and nothing else.</summary>
        internal static bool IsFolder(IDataObject data)
        {
            if (!ReferenceEquals(_looked.Data, data)) _looked = (data, One(data) is { } path && !Wsl.ReadOnly(path) && (FileDrop.Folders(data, 1) == 1 || Directory.Exists(path)));
            return _looked.Folder;
        }

        internal static void Say(DragEventArgs e) => DropPointer.Say(e, MainWindow.Offered(e, DragDropEffects.Link), Words.Get("Use as destination"));

        internal static async void Fill(TextBox box, string path)
        {
            if (Wsl.ReadOnly(path)) return;
            string folder = await Task.Run(() =>
            {
                if (!File.Exists(Organizer.Long(path))) return path;
                if (!Shortcut.Is(path) || Shortcut.TargetOf(path) is not string target) return FileTree.Above(path);
                if (Wsl.ReadOnly(target)) return null;
                return Directory.Exists(target) ? target : FileTree.Above(path);
            });
            if (folder == null) return;
            if (!box.IsEnabled || box.IsReadOnly) return;
            box.Text = folder;
            box.CaretIndex = folder.Length;
        }
    }
}
