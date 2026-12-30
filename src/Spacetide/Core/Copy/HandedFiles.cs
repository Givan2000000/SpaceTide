using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Copy
{
    /// <summary>What the program that pastes is to copy or move, in files it reads: a selection can be longer than a command
    /// line. They stay open, so that nothing changes them, until it has ended.</summary>
    internal sealed class HandedFiles : IDisposable
    {
        internal const string RestOption = "/Rest:", LeftOption = "/Left:";
        /// <summary>What the name of the pipe starts with through which the program says what it left (<see cref="LeftOption"/>).</summary>
        internal const string Pipe = @"\\.\pipe\SpaceTide-";

        readonly FileStream _list, _rest;
        readonly List<SafeFileHandle> _folders = new List<SafeFileHandle>();

        /// <param name="rest">What a run did before this one, which takes the rest.</param>
        internal HandedFiles(IEnumerable<string> paths, CopyPlan.Earlier rest = null)
        {
            var text = new StringBuilder("\uFEFF");
            foreach (string path in paths) text.Append('"').Append(path).Append("\"\r\n");   // (in quotes: a name can end with a space)
            _list = Written(CopyPlan.Raw(text.ToString()));
            try
            {
                if (rest != null) _rest = Written(rest.Saved());
                Hold(paths);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal string List => _list.Name;

        // The folders the items are in keep their names too, so that a path still leads to the item that was picked.
        void Hold(IEnumerable<string> paths)
        {
            const uint list = 1;
            const int most = 1000;
            var held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string last = null;
            foreach (string path in paths)
            {
                string folder = Path.GetDirectoryName(path.TrimEnd('\\'));
                if (folder == null || folder == last || !held.Add(last = folder)) continue;
                if (held.Count > most) return;
                var handle = Native.CreateFileW(Organize.Organizer.Long(folder), list, FileShareReadWrite, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                if (handle.IsInvalid) handle.Dispose();
                else _folders.Add(handle);
            }
        }
        const uint FileShareReadWrite = 3;

        /// <summary>The order for the program that pastes.</summary>
        internal string Order(string folder, bool move) => (move ? "move " : "copy ") + ShellIntegration.QuoteArg("*" + _list.Name) + " " +
            ShellIntegration.QuoteArg(folder) + (_rest == null ? "" : " " + ShellIntegration.QuoteArg(RestOption + _rest.Name));

        static FileStream Written(byte[] bytes)
        {
            string name = Path.Combine(Path.GetTempPath(), "SpaceTide-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllBytes(name, bytes);
            var file = new FileStream(name, FileMode.Open, FileAccess.Read, FileShare.Read);
            var read = new byte[bytes.Length];
            int got = 0;
            for (int n; got < read.Length && (n = file.Read(read, got, read.Length - got)) > 0;) got += n;
            if (file.Length == bytes.Length && got == bytes.Length && read.SequenceEqual(bytes)) return file;
            file.Dispose();
            throw new IOException("An item changed. Select it again.");
        }

        public void Dispose()
        {
            foreach (var folder in _folders) folder.Dispose();
            foreach (var file in new[] { _list, _rest })
            {
                if (file == null) continue;
                file.Dispose();
                try { File.Delete(file.Name); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            }
        }
    }
}
