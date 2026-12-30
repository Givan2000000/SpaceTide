using System;
using System.Collections.Generic;

namespace Spacetide.UI
{
    internal enum PanelNavigation { None, Tree, Columns }

    // What Commander shows, and where its panels were.
    public sealed partial class Settings
    {
        // Where the panels stand and what each has of the room, as PanelRoom says it.  Each panel, in that order: the tab on show, then
        // the folder of every tab; ">" and "|" are in no path.  This PC is the empty one.
        internal string CommanderLayout = "", CommanderTabs = "";
        internal int CommanderActive;
        internal bool CommanderHidden, CommanderTyping, CommanderDetails = true, CommanderInks, CommanderCounts, CommanderPins = true, CommanderBars = true;
        internal PanelNavigation CommanderNavigation;
        internal Controls.PanelView CommanderFolderView = Controls.PanelView.Details;
        internal string CommanderSort = "name";
        internal bool CommanderDown;
        internal string CommanderColumnOrder => ColumnWidths.TryGetValue("commander.columns", out string order) ? order : "";
        internal string CommanderColumnWidths => ColumnWidths.TryGetValue("commander", out string widths) ? widths : "";
        const Controls.PanelView UsualPlaces = Controls.PanelView.Thumbnails;
        internal Controls.PanelView CommanderPlaces = UsualPlaces;    // how the drives are listed
        internal string CommanderPlacesKey = "name";    // and what they are sorted by
        internal bool CommanderPlacesDown;
        internal bool CommanderDetailsOff;    // neither open nor as a tab at the edge
        internal bool CommanderSame;    // a new panel opens the folder of the one in use, not This PC
        internal bool CommanderFoldersOnly;    // the folder columns show no files
        internal bool CommanderOneClick;    // a folder opens with one click, not with two
        internal DropWay CommanderDrop;    // files dragged from one panel to another
        internal const double UsualTree = 200;
        internal double CommanderTree = UsualTree;    // the width of the folder tree beside a list
        // Panels kept under a name: of each its name, its layout, which one was in use, and its tabs; "<" is in none of them.
        internal string CommanderSets = "";

        void ReadCommander(Dictionary<string, string> map)
        {
            CommanderLayout = map.TryGetValue("CommanderLayout", out string layout) ? layout : "";
            CommanderTabs = map.TryGetValue("CommanderTabs", out string tabs) ? tabs : "";
            CommanderActive = Math.Max(0, Int(map, "CommanderActive", 0));
            CommanderHidden = Bool(map, "CommanderHidden", false);
            CommanderTyping = Bool(map, "CommanderTyping", false);
            CommanderDetails = Bool(map, "CommanderDetails", true);
            CommanderDetailsOff = Bool(map, "CommanderDetailsOff", false);
            CommanderInks = Bool(map, "CommanderInks", false);
            CommanderCounts = Bool(map, "CommanderCounts", false);
            CommanderBars = Bool(map, "CommanderBars", true);
            CommanderPins = Bool(map, "CommanderPins", true);
            CommanderNavigation = Choice(map, "CommanderNavigation", PanelNavigation.None);
            CommanderFolderView = Choice(map, "CommanderFolderView", Controls.PanelView.Details);
            CommanderSort = map.TryGetValue("CommanderSort", out string key) && key is "size" or "changed" or "type" ? key : "name";
            CommanderDown = Bool(map, "CommanderDown", false);
            CommanderPlaces = Choice(map, "CommanderPlaces", UsualPlaces);
            CommanderPlacesKey = map.TryGetValue("CommanderPlacesKey", out string places) && places == "size" ? places : "name";
            CommanderPlacesDown = Bool(map, "CommanderPlacesDown", false);
            CommanderSame = Bool(map, "CommanderSame", false);
            CommanderFoldersOnly = Bool(map, "CommanderFoldersOnly", false);
            CommanderOneClick = Bool(map, "CommanderOneClick", false);
            CommanderDrop = Choice(map, "CommanderDrop", DropWay.Ask);
            CommanderTree = Math.Max(80, Int(map, "CommanderTree", (int)UsualTree));
            CommanderSets = map.TryGetValue("CommanderSets", out string sets) ? sets : "";
        }

        void WriteCommander(Action<string, object> w)
        {
            if (CommanderLayout.Length > 0) w("CommanderLayout", CommanderLayout);
            if (CommanderTabs.Length > 0) w("CommanderTabs", CommanderTabs);
            if (CommanderActive > 0) w("CommanderActive", CommanderActive);
            if (CommanderHidden) w("CommanderHidden", CommanderHidden);
            if (CommanderTyping) w("CommanderTyping", CommanderTyping);
            if (!CommanderDetails) w("CommanderDetails", CommanderDetails);
            if (CommanderDetailsOff) w("CommanderDetailsOff", CommanderDetailsOff);
            if (CommanderInks) w("CommanderInks", CommanderInks);
            if (CommanderCounts) w("CommanderCounts", CommanderCounts);
            if (!CommanderBars) w("CommanderBars", CommanderBars);
            if (!CommanderPins) w("CommanderPins", CommanderPins);
            if (CommanderNavigation != PanelNavigation.None) w("CommanderNavigation", CommanderNavigation);
            if (CommanderFolderView != Controls.PanelView.Details) w("CommanderFolderView", CommanderFolderView);
            if (CommanderSort != "name") w("CommanderSort", CommanderSort);
            if (CommanderDown) w("CommanderDown", CommanderDown);
            if (CommanderPlaces != UsualPlaces) w("CommanderPlaces", CommanderPlaces);
            if (CommanderPlacesKey != "name") w("CommanderPlacesKey", CommanderPlacesKey);
            if (CommanderPlacesDown) w("CommanderPlacesDown", CommanderPlacesDown);
            if (CommanderSame) w("CommanderSame", CommanderSame);
            if (CommanderFoldersOnly) w("CommanderFoldersOnly", CommanderFoldersOnly);
            if (CommanderOneClick) w("CommanderOneClick", CommanderOneClick);
            if (CommanderDrop != DropWay.Ask) w("CommanderDrop", CommanderDrop);
            if (CommanderTree != UsualTree) w("CommanderTree", CommanderTree);
            if (CommanderSets.Length > 0) w("CommanderSets", CommanderSets);
        }
    }
}
