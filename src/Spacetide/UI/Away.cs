using System;
using System.IO;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    /// <summary>What happened to a location that is not there, in the same words wherever a pin of it is clicked or its folder is on show:
    /// its drive is not connected, or the folder is gone.</summary>
    internal sealed class Away
    {
        /// <summary>Its drive, or its share, does not answer.</summary>
        internal readonly bool Drive;
        /// <summary>The drive is there and the folder is not.  With neither, Windows keeps it closed: a locked drive, a share without access.</summary>
        internal readonly bool Gone;
        /// <summary>On another computer: Windows does not tell when that is back.</summary>
        internal readonly bool Far;
        readonly string _path, _root;
        readonly bool _changes;   // a stick or a card: another one can have its letter now

        Away(string path, string root, bool? answers)
        {
            (_path, _root) = (path, root);
            uint kind = Native.GetDriveTypeW(root.TrimEnd('\\') + "\\");
            (Drive, Gone, Far, _changes) = (answers == false, answers == true, kind == 4 || root.StartsWith(@"\\", StringComparison.Ordinal), kind == 2);
        }

        /// <summary>Null where the location is there.  This asks its drive, which may take a while: never the window's own thread.</summary>
        internal static Away Of(string path)
        {
            if (string.IsNullOrEmpty(path) || ServerFolder.Is(path) || Wsl.ReadOnly(path) || Directory.Exists(path) || FarFolder.FileOf(path) == path && File.Exists(path)) return null;
            return Actions.DriveOf(path) is { } root ? new Away(path, root, Answers(root)) : null;
        }

        /// <summary>Null for a drive that is there and says no.</summary>
        static bool? Answers(string root)
        {
            try
            {
                File.GetAttributes(root);
                return true;
            }
            catch (UnauthorizedAccessException) { return null; }
            // (locked by BitLocker, whose number has nothing in these bits, or with nothing on it that Windows can read)
            catch (IOException ex) { return (ex.HResult & 0xFFFF) is 0 or 1005 ? null : false; }
        }

        /// <param name="whole">With the path of a folder that is gone, where nothing beside it shows that.</param>
        internal string Title(bool whole) => Drive ? string.Format(Words.Get("{0} is not connected."), LocationButton.DriveName(_root).TrimEnd('\\'))
            : string.Format(Words.Get(Gone ? "{0} no longer exists." : "Could not open {0}"), whole ? _path : FilePanel.NameOf(_path));

        /// <param name="waits">For a panel, which shows the folder as soon as its drive is back.</param>
        internal string Why(bool waits) =>
            Gone ? _changes ? string.Format(Words.Get("The folder was moved, renamed or deleted, or {0} is another drive now."), _root.TrimEnd('\\')) : Words.Get("The folder was moved, renamed or deleted.")
            : !Drive || Wsl.IsBridgePath(_path) ? ""
            : Words.Get(Far ? "The other computer may be off or out of reach."
                : waits ? "The drive was unplugged, ejected or turned off. Connect it and this location opens here automatically." : "The drive was unplugged, ejected or turned off.");
    }
}
