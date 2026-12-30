using System;
using System.Collections.Generic;

namespace Spacetide.Core.Duplicates
{
    // Results in installed programs and game libraries may be identical but needed at every path.
    internal sealed class DuplicateSafety
    {
        readonly Dictionary<string, bool> _folders = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        readonly uint _drives;
        readonly (string Folder, bool Program)[] _recent = new (string, bool)[256];

        internal DuplicateSafety(IEnumerable<string> programFolders)
        {
            foreach (string path in programFolders)
            {
                if (string.IsNullOrEmpty(path)) continue;
                string folder = ScanSet.IsDriveRoot(path) ? path.Substring(0, 2) + "\\" : path.TrimEnd('\\');
                _folders[folder] = true;
                _drives |= Drive(folder);
            }
        }

        // Only a plain drive letter can rule out all the program folders at once.
        static uint Drive(string path)
        {
            if (path.Length < 3 || path[1] != ':' || path[2] != '\\') return 0;
            int letter = (path[0] | 32) - 'a';
            return (uint)letter < 26 ? 1u << letter : 0;
        }

        internal bool ProgramFile(FileTree tree, DupFile file)
        {
            if (FileTypes.Of(tree, file.Node) == FileCategory.Apps) return true;
            uint drive = Drive(file.Path);
            if (drive != 0 && (drive & _drives) == 0) return false;
            // Files in the same folder often arrive together. The parent picks a slot, never
            // the answer: check the whole folder name before saving a substring and a lookup.
            int slot = tree.Parent[file.Node] & (_recent.Length - 1);
            var (folder, program) = _recent[slot];
            if (folder != null && folder.Length == file.Path.LastIndexOf('\\') &&
                string.CompareOrdinal(folder, 0, file.Path, 0, folder.Length) == 0) return program;
            folder = FileTree.FolderOf(file.Path);
            program = InProgramFolder(folder);
            _recent[slot] = (folder, program);
            return program;
        }

        bool InProgramFolder(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (_folders.TryGetValue(path, out bool program)) return program;
            return _folders[path] = InProgramFolder(FileTree.Above(path));
        }
    }
}
