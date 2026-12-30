using System;

namespace Spacetide.Core
{
    internal static partial class FileErasure
    {
        /// <summary>A Delete list keeps the exact path that was reviewed even if the scan changes. Files next to one
        /// another can share a long folder name. A lookup with a whole path still finds the same entry, by ordinal text.</summary>
        internal readonly struct ListedPath : IEquatable<ListedPath>
        {
            readonly string _folder;
            readonly int _hash;
            internal readonly string Text;   // the file name when the folder is shared, otherwise the whole path

            ListedPath(string path, string folder)
            {
                _folder = folder;
                _hash = folder == null ? 0 : path.GetHashCode();
                Text = folder == null ? path : path.Substring(folder.Length + 1);
            }

            public static implicit operator ListedPath(string path) => new ListedPath(path, null);
            internal int SharedCharacters => _folder?.Length ?? 0;
            internal char First => (_folder ?? Text)[0];
            internal string Full => _folder == null ? Text : _folder + "\\" + Text;
            internal string Name => _folder == null ? System.IO.Path.GetFileName(Text) : Text;
            internal string Folder => _folder ?? FileTree.FolderOf(Text);

            // One worker's last folder. Keep a short path whole, and split only when the folder repeats.
            internal ListedPath Share(ref string folder)
            {
                int end = Text.LastIndexOf('\\');
                if (end < 24) return this;
                if (folder != null && folder.Length == end && string.CompareOrdinal(Text, 0, folder, 0, end) == 0)
                    return new ListedPath(Text, folder);
                folder = Text.Substring(0, end);
                return this;
            }

            // A block of the map often comes from one folder. Resolve its path once, then look up
            // each leaf exactly as FindByPath would. A scan can also start at the item itself.
            internal int FindIn(FileTree tree, ref string folder, ref int parent)
            {
                if (_folder == null) return tree.FindByPath(Text);
                if (_folder != folder)
                {
                    folder = _folder;
                    parent = tree.FindByPath(folder);
                }
                return parent >= 0 && Text.Length != 0 && Text.IndexOf('/') < 0
                    ? tree.FindChild(parent, Text) : tree.FindByPath(Full);
            }

            public override int GetHashCode() => _folder == null ? Text?.GetHashCode() ?? 0 : _hash;
            public override bool Equals(object obj) => obj is ListedPath other && Equals(other);

            public bool Equals(ListedPath other)
            {
                if (_folder == null) return other._folder == null ? Text == other.Text : other.Matches(Text);
                return other._folder == null ? Matches(other.Text) : _folder == other._folder && Text == other.Text;
            }

            bool Matches(string path) => path != null && path.Length == _folder.Length + 1 + Text.Length &&
                path[_folder.Length] == '\\' && string.CompareOrdinal(path, 0, _folder, 0, _folder.Length) == 0 &&
                string.CompareOrdinal(path, _folder.Length + 1, Text, 0, Text.Length) == 0;
        }
    }
}
