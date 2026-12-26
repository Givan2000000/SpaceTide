namespace Spacetide.Core
{
    /// <summary>
    /// How many of the items File Explorer put on the clipboard are folders, in File Explorer's own words. Beside the
    /// paths it puts its own entry for each item ("Shell IDList Array"), and an entry of an item on a drive says whether
    /// the item was a folder or a file when File Explorer listed it. Nothing is read from a drive, so a selection of a
    /// million items, or of items on a sleeping drive or a server, is told at once. An entry of another kind (an item of a
    /// search, a library or a phone) leaves the count unknown, and the selection is then called items.
    /// </summary>
    internal static unsafe class PickedKinds
    {
        internal const string Format = "Shell IDList Array";

        /// <summary>How many of the <paramref name="items"/> picked are folders, or -1 when File Explorer's list does not
        /// say it for each of them (or lists another number of items). The list comes from another program: every
        /// length and place in it is checked before it is read.</summary>
        internal static int Folders(byte* data, long size, int items)
        {
            // The list: how many items, then where each entry starts - first the folder they are in, then each item,
            // which is a chain of parts ending in an empty one. Each part is its length (two bytes, itself included),
            // its kind and what the kind holds.
            if (data == null || items <= 0 || size < 8 || Word(data, 0) != (uint)items || size < 4L * (items + 2)) return -1;
            int folders = 0;
            for (int n = 1; n <= items; n++)
            {
                long at = Word(data, 4L + 4L * n), last = -1;
                for (int parts = 0; ; parts++)
                {
                    if (at + 2 > size || parts > 1024) return -1;
                    int length = data[at] | data[at + 1] << 8;
                    if (length == 0) break;
                    if (length < 3 || at + length > size) return -1;
                    last = at;
                    at += length;
                }
                if (last < 0) return -1;
                // An item on a drive: 0x30 with 1 for a folder, or 2 for a file (4 and 8 say how its name is kept).
                int kind = data[last + 2];
                bool folder = (kind & 1) != 0, file = (kind & 2) != 0;
                if ((kind & 0x70) != 0x30 || folder == file) return -1;
                if (folder) folders++;
            }
            return folders;
        }

        static uint Word(byte* data, long at) => (uint)(data[at] | data[at + 1] << 8 | data[at + 2] << 16 | data[at + 3] << 24);
    }
}
