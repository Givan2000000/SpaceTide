using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Spacetide.Core;

namespace Spacetide.UI
{
    // Back and Forward go along where one was, in the order things were done: the page, and the folder and location open there.
    // What one click does is one step, also where it opens a folder on another page.
    public sealed partial class AppState
    {
        struct Place
        {
            internal string Page;
            internal int Folder, Root;   // -1: of another scan, or gone since
        }

        const int Longest = 256;
        readonly List<Place> _back = new List<Place>(), _forward = new List<Place>();
        bool _sameStep;

        /// <summary>The page on show.</summary>
        internal string Page { get; set; } = "";

        /// <summary>The pages that show the open folder.  On the others it can change unseen, and that alone is no step.</summary>
        internal static bool ShowsFolder(string page) => page is "explore" or "files" or "types" or "changes";

        Place Here => new Place { Page = Page, Folder = Folder, Root = ExploreRoot };

        bool Known(Place place) => Tree != null && place.Folder >= 0 && place.Folder < Tree.Count && Tree.IsAlive(place.Folder);

        bool IsHere(Place place) => place.Page == Page && (!ShowsFolder(Page) || !Known(place) || place.Folder == Folder && place.Root == ExploreRoot);

        /// <summary>The page or the folder on show is about to be left.</summary>
        internal void Leave()
        {
            if (_sameStep || Page.Length == 0) return;
            _sameStep = true;
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() => _sameStep = false));
            if (_back.Count == Longest) _back.RemoveAt(0);
            _back.Add(Here);
            _forward.Clear();
        }

        int Last(List<Place> way)
        {
            int at = way.Count - 1;
            while (at >= 0 && IsHere(way[at])) at--;
            return at;
        }

        public bool CanGoBack => Last(_back) >= 0;
        internal bool CanGoForward => Last(_forward) >= 0;

        /// <summary>The page Back leads to; null when there is none.</summary>
        internal string PageBack => Last(_back) is int at && at >= 0 ? _back[at].Page : null;

        /// <summary>Opens the folder of the place before (or after) this one, and names its page, for the window to show.</summary>
        internal string GoBack() => Go(_back, _forward);
        internal string GoForward() => Go(_forward, _back);

        string Go(List<Place> from, List<Place> to)
        {
            int at = Last(from);
            if (at < 0) return null;
            var place = from[at];
            from.RemoveRange(at, from.Count - at);
            to.Add(Here);
            if (Known(place))
            {
                bool location = place.Root != ExploreRoot && place.Root >= 0 && Tree.IsAlive(place.Root) && Tree.IsAncestorOrSelf(place.Root, place.Folder);
                if (location) ExploreRoot = place.Root;
                if (place.Folder != Folder) Navigate(place.Folder, false);
                else if (location)
                {
                    NavigationVersion++;
                    FolderChanged?.Invoke();
                }
                if (Selected >= 0 && !Tree.IsAncestorOrSelf(Folder, Selected)) Select(Folder);   // (what is chosen is on show)
            }
            return place.Page;
        }

        /// <summary>Another scan or location: the pages stay on the way, their folders do not.</summary>
        void ForgetFolders()
        {
            foreach (var way in new[] { _back, _forward })
                for (int i = 0; i < way.Count; i++) way[i] = new Place { Page = way[i].Page, Folder = -1, Root = -1 };
        }

        bool KnowsFolders => _back.Concat(_forward).Any(Known);

        /// <summary>The scan was read again: the same folders in the new one, given their paths before.</summary>
        void FollowFolders(FileTree before, FileTree now)
        {
            var found = new Dictionary<int, int>();
            int In(int node)
            {
                if (node < 0 || node >= before.Count) return -1;
                if (found.TryGetValue(node, out int known)) return known;
                string path = before.GetPath(node);
                return found[node] = path == before.RootPath ? now.Root : now.FindByPath(path);
            }
            foreach (var way in new[] { _back, _forward })
                for (int i = 0; i < way.Count; i++) way[i] = new Place { Page = way[i].Page, Folder = In(way[i].Folder), Root = In(way[i].Root) };
        }
    }
}
