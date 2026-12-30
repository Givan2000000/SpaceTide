using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Organize;

namespace Spacetide.UI.Views
{
    /// <summary>Asks for the name of a new folder or an empty file and makes it.</summary>
    internal static class NewFolderDialog
    {
        /// <param name="taken">Whether the folder has something of that name, as far as it is known.</param>
        /// <param name="then">Told its name, once it is there.</param>
        /// <param name="ending">What the name of a new file ends in at first; null for a folder.</param>
        internal static void Ask(MainWindow main, string folder, Func<string, bool> taken, Action<string> then, string ending = null, string shortcut = null)
        {
            if (shortcut != null) ending = ".lnk";
            bool file = ending != null;
            string title = Words.Get(shortcut != null ? "Create shortcut" : file ? "New file" : "New folder");
            NameBox box = null;
            bool busy = false;
            string Name() => shortcut != null && !Shortcut.Is(box.Name.Text) ? box.Name.Text + ending : box.Name.Text;
            void Look()
            {
                if (busy) return;
                string bad = Organizer.BadName(box.Name.Text);
                if (bad == null && shortcut != null) bad = Organizer.BadName(Name());
                box.Say(bad == null ? folder : CopyStatus.Sentence(bad), bad != null);
                box.Rename.IsEnabled = bad == null;
            }
            box = new NameBox(main, title, Words.Get("Name"), Look, async (s, e) =>
            {
                string name = Name(), path = FileTree.Join(folder, name);
                long size = file ? 0 : -1;
                void Write(string at)
                {
                    if (shortcut != null) size = Shortcut.Create(at, shortcut);
                    else if (file) NewKinds.Write(at);
                    else Directory.CreateDirectory(at);
                }
                busy = true;
                box.Name.IsEnabled = box.Rename.IsEnabled = false;
                // (everyone may add folders to C:\, but no files)
                string locked = ServerFolder.Is(folder) ? null : await PasteHere.Locked(folder, file ? null : new[] { folder }, false);
                string failed = await Task.Run(() =>
                {
                    if (locked != null) return Cannot(path) ?? Taken(path);
                    string why = Make(path, Write);
                    if (why == null) Actions.NoteMade(path, size);
                    return why;
                });
                busy = false;
                if (failed == null)
                {
                    if (box.Window.IsLoaded) box.Window.Close();
                    if (locked != null)
                    {
                        if (PasteHere.Room(main, folder, locked) is not { } room) return;
                        failed = await Task.Run(() => Make(FileTree.Join(room, name), Write));
                        if (failed != null)
                        {
                            await Task.Run(() => ZipOut.Drop(room));
                            main.Toast(failed, kind: NoteKind.Failure);
                            return;
                        }
                        await PasteHere.Settle(main, room, folder, locked, "Create", names => then(names[0]));
                        return;
                    }
                    then(name);
                    main.PassUndo();
                    main.RefreshAfterFileChanges(new[] { path });
                    return;
                }
                if (!box.Window.IsLoaded) { main.Toast(failed, kind: NoteKind.Failure); return; }
                box.Name.IsEnabled = true;
                Look();
                box.Say(failed, true);
                box.Name.Focus();
                box.Name.SelectAll();
            }, Words.Get("Create"));
            box.Window.Loaded += (s, e) =>
            {
                string first = shortcut == null ? title : FileTree.NameIn(shortcut);
                string name = first;
                for (int i = 2; taken(name + ending); i++) name = first + " (" + i + ")";
                box.Name.Text = name + ending;
                box.Name.Focus();
                box.Name.Select(0, name.Length);
            };
            box.Show();
        }

        /// <summary>Makes something new, a folder or a file; else says why not.</summary>
        internal static string Make(string path, Action<string> make)
        {
            if (ServerFolder.Is(path))
                try
                {
                    ServerFolder.MakeFolder(path);
                    return null;
                }
                catch (IOException ex) { return CopyStatus.Sentence(ex.Message); }
            if ((Cannot(path) ?? Taken(path)) is { } why) return why;
            try
            {
                make(Organizer.Long(path));
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return CopyStatus.Sentence(ex.Message); }
        }

        /// <summary>Why nothing new may come there, or null.  (Into the folders of programs it may, as a copied file may.)</summary>
        internal static string Cannot(string path) =>
            AppData.IsHeld(path) ? Words.Get("Recover is searching that drive. Choose a different destination or finish recovery first.") :
            Safety.CannotRenameFile(path) is { } kept ? RenameView.Kept(kept) : null;

        static string Taken(string path) => Organizer.There(Organizer.Long(path)) ? Words.Sentence(Words.Get("this name is taken")) : null;
    }
}
