using System;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    // A map of something else than how much space things take: its page gives the colors, and says how much a box is of.
    public sealed partial class TreemapChart
    {
        /// <summary>Which of the treemaps it is: that of Disk usage, or the map of another page, with colors, shading and light of its own.</summary>
        internal ChartKind Chart = ChartKind.Treemap;
        internal ChartAppearance Look => Settings.Current.Appearance(Chart);

        internal sealed class OwnLook
        {
            /// <summary>The color of every entry, by its place in <see cref="Colors"/>; null: the usual ones.</summary>
            internal byte[] GroupOf;
            /// <summary>Asked for each time the map is laid out: they are of the look the window has then.</summary>
            internal Func<uint[]> Colors;
            /// <summary>What a file or folder comes to, and what small items of one color come to together.</summary>
            internal Func<int, string> Says;
            internal Func<int, long, string> SaysOfSmall;
        }

        /// <summary>Belongs to the tree on show: both are given together.</summary>
        internal OwnLook Own { get; private set; }
        bool Painted => Own?.GroupOf != null;
        uint[] _ownColors = Array.Empty<uint>();

        internal void SetData(FileTree tree, int root, OwnLook own)
        {
            if (own != Own) _dirty = true;
            Own = own;
            if (Painted) _ownColors = own.Colors();
            SetData(tree, root);
        }

        string SaidOwn(Rc rc) => rc.Node >= 0 ? Own.Says(rc.Node) : Own.SaysOfSmall(Painted ? rc.Group : -1, SizeOf(rc));

#if TESTS
        internal FileTree TreeForTest => _tree;
        internal int RootForTest => _root;
#endif
    }
}
