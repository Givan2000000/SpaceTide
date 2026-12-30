using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>What a list or chart shows lies in these folders: a path can be told from there.</summary>
    internal interface IInFolders
    {
        IEnumerable<string> OpenFolders { get; }
    }

    /// <summary>A path the pointer rests on: all of it, or from the folder that is open (Settings).</summary>
    internal static class HoverPath
    {
        static bool FromFolder => Settings.Current.PathsOnHover == PathsOnHover.FromFolder;

        /// <param name="on">Where it is shown: the folders open there count, else the open scan.</param>
        internal static string Say(string path, DependencyObject on)
        {
            if (!FromFolder || !IsPath(path)) return path;
            string from = null;
            foreach (string folder in Open(on))
                if (PathScope.IsUnder(path, folder) && (from == null || folder.Length > from.Length)) from = folder;
            int start = from == null ? 0 : from.TrimEnd('\\').Length + 1;
            return path.Length > start ? path.Substring(start) : path;
        }

        static bool IsPath(string text) => text?.Length > 3 && (text[1] == ':' && text[2] == '\\' || text.StartsWith(@"\\", StringComparison.Ordinal));

        static IEnumerable<string> Open(DependencyObject on)
        {
            for (; on != null; on = on is Visual ? VisualTreeHelper.GetParent(on) : LogicalTreeHelper.GetParent(on))
                if (on is IInFolders place) return place.OpenFolders;
            // (of several locations at once, which one it is in is part of the path)
            return AppState.I.Tree is { IsSet: false } tree ? new[] { tree.RootPath } : Array.Empty<string>();
        }

        /// <summary>A tip is about to open: each path in it is put as it is wanted, and back once it has closed.</summary>
        internal static void Opening(FrameworkElement of)
        {
            if (!FromFolder || of.ToolTip is not string tip) return;
            var lines = tip.Split('\n');
            for (int i = 0; i < lines.Length; i++) lines[i] = Say(lines[i], of);
            string shown = string.Join("\n", lines);
            if (shown == tip) return;
            of.SetCurrentValue(FrameworkElement.ToolTipProperty, shown);
            ToolTipEventHandler closed = null;
            closed = (sender, e) =>
            {
                of.ToolTipClosing -= closed;
                if (Equals(of.ToolTip, shown)) of.SetCurrentValue(FrameworkElement.ToolTipProperty, tip);   // (unless its row stands for another file by now)
            };
            of.ToolTipClosing += closed;
        }
    }
}
