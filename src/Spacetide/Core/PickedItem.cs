namespace Spacetide.Core
{
    /// <summary>A file or folder picked for a tool (Copy / Move, Delete), as the tool's list shows it.</summary>
    internal interface IPickedItem
    {
        string Path { get; }
        string Name { get; }
        bool IsFolder { get; }
        /// <summary>The size, a folder's with everything in it; -1 while it is not known.</summary>
        long Bytes { get; }
        /// <summary>The files in a folder, 1 for a file; -1 while it is not known.</summary>
        long FileCount { get; }
        /// <summary>The last change, as a file time; 0 while it is not known.</summary>
        long Modified { get; }
        /// <summary>What is in it, in words: "3 files, 1 subfolder".</summary>
        string Contents { get; }
    }

    /// <summary>One that stands in a tool's own list, where it can be looked for again.</summary>
    internal interface IListedItem : IPickedItem
    {
        /// <summary>It is not there any more: it stays in the list, marked, and nothing is done with it.</summary>
        bool Gone { get; }
        /// <summary>The same item, marked so.</summary>
        IListedItem AsGone();
    }
}
