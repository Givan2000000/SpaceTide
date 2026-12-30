using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>A menu of the row under the title while it is put together.</summary>
    public sealed class PageMenu
    {
        readonly ItemCollection _items;

        internal PageMenu(ItemCollection items) => _items = items;

        internal ItemCollection Items => _items;

        /// <summary>A command; <paramref name="on"/> given, it is a switch and shows its mark.</summary>
        internal MenuItem Add(string text, Action chosen, string icon = null, bool? on = null, string keys = null, string tip = null, bool enabled = true)
        {
            var item = new MenuItem { Header = text, ToolTip = tip, IsEnabled = enabled, InputGestureText = keys };
            if (on != null)
            {
                item.IsCheckable = true;
                item.IsChecked = on.Value;
            }
            else if (icon != null) item.Icon = V.Icon(icon, 14, V.Res("Text2"));
            if (tip != null && !enabled) ToolTipService.SetShowOnDisabled(item, true);
            item.Click += (s, e) => chosen?.Invoke();
            _items.Add(item);
            return item;
        }

        /// <summary>A line, unless there is nothing above it.</summary>
        internal void Line()
        {
            if (_items.Count > 0 && !(_items[_items.Count - 1] is Separator)) _items.Add(new Separator());
        }

        internal void Heading(string text) => _items.Add(new MenuItem { Header = text, Style = V.StyleOf("MenuHeading") });

        /// <summary>The full scans under the arrow beside Refresh, the first one on Ctrl+F5.  Over them stands what sets them apart from Refresh.</summary>
        internal void AddFullScans(IEnumerable<(string Place, Action Read)> scans)
        {
            bool first = true;
            foreach (var (place, read) in scans)
            {
                if (first) _items.Add(new MenuItem { Style = V.StyleOf("MenuHead"), Header = new TextBlock
                {
                    Style = V.StyleOf("Caption"), Text = Words.Get("Reads everything again, not only what changed. Takes longer."), TextWrapping = TextWrapping.Wrap, MaxWidth = 260
                } });
                string name = ScanSet.IsSet(place) ? LocationButton.Label(place) : Pins.NameOf(place);
                Add(string.Format(Words.Get("Full scan of {0}"), NameText.Shorter(name, 40)).Replace("_", "__"), read,
                    ScanSet.IsSet(place) ? "IcFiles" : ScanSet.IsDriveRoot(place) ? "IcDrive" : "IcFolder", keys: first ? "Ctrl+F5" : null);
                first = false;
            }
        }

        /// <summary>An entry with more behind it.</summary>
        internal PageMenu Sub(string text, string icon = null)
        {
            var item = new MenuItem { Header = text };
            if (icon != null) item.Icon = V.Icon(icon, 14, V.Res("Text2"));
            _items.Add(item);
            return new PageMenu(item.Items);
        }

        internal void AddLineThen(string text, Action chosen, bool on)
        {
            Line();
            Add(text, chosen, on: on);
        }

        /// <summary>One of several, of which one is chosen.</summary>
        internal void Choice(string text, bool chosen, Action choose) => Add(text, choose, on: chosen);

        internal void AddSchedule(MainWindow main) => Add(Words.Get("Scheduled scans…"), () => main.OpenSettings("schedule"), "IcClock");

        /// <summary>What the page lists as a CSV file (nothing of its own, no entry for it), and the whole scan.</summary>
        internal void AddExport(MainWindow main, Action saveView)
        {
            var tree = AppState.I.Tree;
            if (tree == null) return;
            bool done = tree.LiveSession == null;
            var menu = Sub(Words.Get("Export"), "IcDownload");
            void Offer(string text, Action save, string tip) =>
                ToolTipService.SetShowOnDisabled(menu.Add(text, save, tip: done ? tip : Words.Get("Wait for the scan to finish."), enabled: done), true);
            if (saveView != null) Offer(Words.Get("Export current view to CSV…"), saveView, Words.Get("What the list shows, in its order."));
            Offer(Words.Get("Export full scan to CSV…"), () => _ = ExploreView.SaveScan(main), Words.Get("Everything that was scanned, also what your filters hide."));
        }

        /// <summary>The entries of a menu a page already makes, moved here.</summary>
        internal void Take(ItemsControl menu)
        {
            while (menu.Items.Count > 0)
            {
                var item = menu.Items[0];
                menu.Items.RemoveAt(0);
                _items.Add(item);
            }
        }
    }
}
