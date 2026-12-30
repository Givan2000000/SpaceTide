#if TESTS
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    // For the films of a made-up drive: the question is the real one, and what is confirmed only leaves the list.  Nothing on a
    // drive is looked at or touched.
    public static partial class Actions
    {
        /// <summary>The made-up drive of the film; null outside of one.</summary>
        internal static VolumeInfo Film;

        /// <summary>What Shift+Del does to what is chosen in Explore.</summary>
        internal static void EraseInFilm() => ((MainWindow)Application.Current.MainWindow).ExploreForFilm.EraseChosen();

        static async void RemoveInFilm(Window owner, MainWindow main, FileTree t, FileTree shown, List<int> nodes, System.Action after, bool permanent)
        {
            var going = new Going
            {
                Tree = t, Nodes = nodes, Paths = nodes.Select(t.GetPath).ToArray(), Workers = 1, Drive = Film, Folders = nodes.Count(t.IsDir),
                Files = nodes.Sum(node => t.IsDir(node) ? t.Files[node] : 1), Bytes = nodes.Sum(node => t.Alloc[node]),
            };
            if (!Asked(owner, going, shown, new DeleteChoice(permanent ? FileErasure.Method.Delete : FileErasure.Method.Recycle))) return;
            Film.FreeBytes += going.Bytes;
            t.VolumeFreeBytes += going.Bytes;
            t.RemoveMany(nodes);
            S.NotifyDataChanged();
            await S.TakeOff(going.Paths.ToList());
            after?.Invoke();
        }
    }

    public partial class MainWindow
    {
        internal Views.ExploreView ExploreForFilm => (Views.ExploreView)InUse;
    }
}

namespace Spacetide.UI.Views
{
    internal partial class CopyView
    {
        /// <summary>"from>to": a real folder in the list, for a film of a real copy of made-up files.</summary>
        void TakeForFilm(string both)
        {
            string[] parts = both.Split('>');
            Add(new Item(parts[0], true, -1));
            Picked.Refresh();
            To.Text = parts[1];
        }
    }

    public partial class ExploreView
    {
        internal void EraseChosen()
        {
            if (Chosen(out var tree) is { Count: > 0 } nodes) Dispatcher.BeginInvoke(new System.Action(() => Actions.DeletePermanently(Owner, tree, nodes)));
        }
    }
}
#endif
