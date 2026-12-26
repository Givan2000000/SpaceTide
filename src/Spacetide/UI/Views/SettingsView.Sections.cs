using System;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        Settings _builtSettings;
        int _revision, _formats;
        Core.ShellIntegration.MenuState _scanShortcuts;
        PasteMode _transferShortcuts;
        bool _legacyTransfers, _pasteStartupDisabled;
        bool PasteCommandsCurrent =>
            _transferShortcuts == ExplorerPaste.Status && _legacyTransfers == Core.ShellIntegration.HasLegacyTransfers &&
            _pasteStartupDisabled == (ExplorerPaste.Enabled(_transferShortcuts) && ExplorerPaste.StartupDisabled);
        bool CurrentControls => ReferenceEquals(S, _builtSettings) && _revision == S.Revision && _formats == Core.Region.Changes;

        void Build()
        {
            foreach (var c in _categories) Discard(c);
            SetSearchMode();
        }

        bool CanReuse(Category c) => c.Group != null && c.Reusable &&
            (c.Key != "scanning" || _workersShown == ScanWorkers()) &&
            (c.Key != "schedule" || S.Schedule.IsOff) &&
            (c.Key != "charts" || EditorKind() == _shownEditor) &&
            (c.Key != "general" || _scanShortcuts == Core.ShellIntegration.ScanStatus) &&
            (c.Key != "transfers" || PasteCommandsCurrent);

        void Discard(Category c)
        {
            if (c.Group == null) return;
            c.Slot.Child = null;
            c.Group = null;
            c.SearchTitle = c.GroupCount = null;
            c.Cards.Clear();
            if (c.Key == "charts") _refreshChartEditor = null;
            if (c.Key == "text") _zoomShown = null;
            if (c.Key == "explore") { _filterState = null; _clearFilters = null; }
            if (c.Key == "ignore" && _ignoreList != null)
            {
                _ignoreList.ItemsSource = null;   // (its rows are not kept)
                _ignoreList = null;
            }
            if (c.Key == "data") ForgetUsage();
        }

        void PrepareSection(Category c)
        {
            if (!CanReuse(c))
            {
                Make(c);
                if (c.Key == "data") UpdateUsage();
            }
            if (_searched && c.SearchTitle == null) c.Group.Children.Insert(0, c.SearchTitle = GroupHeading(c));
            if (c.SearchTitle != null) Show(c.SearchTitle, _searched);
            _cards.AddRange(c.Cards);
        }

        void Make(Category c)
        {
            Discard(c);
            c.Group = new StackPanel();
            _building = c;
            c.Add(c.Group);
            _building = null;
        }

        /// <summary>The keyboard is in the search box: what a search needs of each section is made one at a time while nothing
        /// else is to be done, so that the first letter does not wait for all of them.</summary>
        void BuildAhead()
        {
            int build = _builds, at = 0;
            void Next()
            {
                while (at < _categories.Length && (!_categories[at].Reusable || _categories[at].Group != null)) at++;
                if (at == _categories.Length || build != _builds || !CurrentControls || !IsLoaded) return;
                Make(_categories[at++]);
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(Next));
            }
            if (!_searched) Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(Next));
        }

        void SetSearchMode()
        {
            _builds++;
            _searched = Searching;
            bool current = CurrentControls;
            foreach (var c in _categories)
            {
                if (!current) Discard(c);
                Show(c.Slot, false);
            }
            _builtSettings = S;
            _revision = S.Revision;
            _formats = Core.Region.Changes;
            _cards.Clear();
            ForgetPreview();
            _title.Text = _where.Text = _searched ? Words.Get("Search results") : Shown.Name;
            _summary.Text = Words.Get("Changes save automatically.");
            if (_searched)
            {
                foreach (var c in _categories) PrepareSection(c);
                _shownGroups = 0;
                Filter();
                QueueRemainingGroups();
                return;
            }

            _marking++;
            if (_nothing != null) Show(_nothing, false);
            var shown = Shown;
            PrepareSection(shown);
            PlacePreview();
            foreach (var c in _categories)
                foreach (var card in c.Cards)
                    foreach (var (row, _) in card.Rows)
                        Mark(row, null, false);
            foreach (var card in shown.Cards)
            {
                Show(card.Card, true);
                foreach (var (row, line) in card.Rows)
                {
                    Show(row, true);
                    if (line != null) Show(line, true);
                }
            }
            Reveal(shown, true);
            SyncNav();
            QueueViewport();
        }

        static void Reveal(Category c, bool visible)
        {
            if (visible && c.Slot.Child != c.Group) c.Slot.Child = c.Group;
            Show(c.Slot, visible);
        }
    }
}
