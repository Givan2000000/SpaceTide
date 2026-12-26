using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>One shared shape and live theme brush per kind, resolved only when a row is displayed.</summary>
    public sealed class ItemSymbol
    {
        internal readonly Geometry Shape;
        internal readonly Brush Fill;
        internal readonly string Ink;
        internal readonly bool IsFolder, IsTool;   // (a tool's icon has a canvas of 24 units, an item's one of 16)

        ItemSymbol(string key, string colour)
        {
            IsFolder = key == "ItemFolder";
            IsTool = key.StartsWith("Ic", StringComparison.Ordinal);
            Shape = Visuals.Icon(key);
            Fill = Theme.Live(colour);
            Ink = colour;
        }

        // The symbols belong to the window's thread.  Without this .NET makes them wherever a method that uses them is
        // compiled, on a worker of WarmUp too, and the program cannot start then.
        static ItemSymbol() { }

        static readonly ItemSymbol[] Files = new ItemSymbol[(int)FileCategory.Folder];
        static readonly ItemSymbol[] Filled = new ItemSymbol[(int)FileCategory.Folder];
        static readonly Dictionary<int, ItemSymbol> Boxes = new Dictionary<int, ItemSymbol>();
        static readonly ItemSymbol Locations = new ItemSymbol("ItemLocations", "Accent");
        static readonly ItemSymbol Drive = new ItemSymbol("ItemDrive", "Text2");
        static readonly ItemSymbol Linux = new ItemSymbol("IcTerminal", "Text2");
        static readonly ItemSymbol Folder = new ItemSymbol("ItemFolder", "FolderIcon");
        static readonly ItemSymbol Metadata = new ItemSymbol("ItemFolder", "MetaIcon");
        static readonly ItemSymbol Link = new ItemSymbol("ItemLink", "Text2");
        internal static readonly ItemSymbol HardLink = new ItemSymbol("ItemLink", "Accent");
        internal static readonly ItemSymbol SharedName = Link;
        internal static readonly ItemSymbol FreeSpace = new ItemSymbol("ItemDrive", "Success");
        internal static readonly ItemSymbol Unaccounted = new ItemSymbol("ItemDrive", "Warning");
        static readonly ItemSymbol Denied = new ItemSymbol("ItemAlert", "Warning");
        /// <summary>Every match of a search, taken as one.</summary>
        internal static readonly ItemSymbol Results = new ItemSymbol("IcSearch", "Accent");

        /// <summary>A folder in the colour of what fills it, or in the one colour of every folder, as the user likes it.</summary>
        static ItemSymbol FolderOf(FileTree tree, int node, FileCategory? contents)
        {
            var kind = Settings.Current.FolderColors == FolderColoring.Contents ? contents ?? FolderKinds.ForItem(tree, node) : FileCategory.Folder;
            return Of(kind);
        }

        static ItemSymbol Of(FileCategory kind) => kind == FileCategory.Folder ? Folder : Filled[(int)kind] ??= new ItemSymbol("ItemFolder", "ItemInk" + kind);

        /// <summary>A folder in the color that its box in a map has.</summary>
        internal static ItemSymbol InBoxColor(int place) => Boxes.TryGetValue(place, out var known) ? known : Boxes[place] = new ItemSymbol("ItemFolder", "ItemInkBox" + place);

        /// <summary>A folder that holds mostly this kind of file, for a sample.</summary>
        internal static ItemSymbol FolderFilledWith(FileCategory kind) => Of(Settings.Current.FolderColors == FolderColoring.Contents ? kind : FileCategory.Folder);

        /// <summary>A sign that is not a file's or a folder's, in a colour of the theme.</summary>
        internal static ItemSymbol Sign(string icon, string colour) => new ItemSymbol(icon, colour);

        internal static ItemSymbol File(FileCategory category) =>
            Files[(int)category] ??= new ItemSymbol("Item" + category, "ItemInk" + category);

        /// <summary>For an item known only by its path, which no scan holds. No path: a list of locations.</summary>
        internal static ItemSymbol ForPath(string path, bool folder) => path == null ? Locations :
            !folder ? File(FileTypes.OfName(FileTree.NameIn(path))) : RootOf(path) ?? Folder;

        /// <summary>A whole drive or Linux distribution; null for a folder in one.</summary>
        static ItemSymbol RootOf(string path) => ScanSet.IsDriveRoot(path) ? Drive : Wsl.TryParse(path, out _, out string inside) && inside.Trim('/').Length == 0 ? Linux : null;

        internal static ItemSymbol For(FileTree tree, int node, string name, FileCategory? contents = null)
        {
            if (tree.Has(node, NodeFlags.Junction)) return Link;
            var kind = FileTypes.Of(tree, node);
            if (kind != FileCategory.Folder) return File(kind);
            if (tree.Has(node, NodeFlags.Denied)) return Denied;
            if (tree.Has(node, NodeFlags.Metadata)) return Metadata;
            if (node == tree.Root && tree.IsSet) return Locations;
            if (node == tree.Root) return RootOf(tree.RootPath) ?? FolderOf(tree, node, contents);
            return (tree.IsSet && tree.Parent[node] == tree.Root ? RootOf(name) : null) ?? FolderOf(tree, node, contents);
        }
    }

    /// <summary>What a row is: a drive, a folder, a kind of file; as an icon, a plain shape of its colour, or not shown.</summary>
    public sealed class ItemIcon : FrameworkElement
    {
        public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(nameof(Symbol),
            typeof(ItemSymbol), typeof(ItemIcon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) =>
            {
                if (e.NewValue is ItemSymbol now && now.Ink != (e.OldValue as ItemSymbol)?.Ink) ((ItemIcon)d).SetResourceReference(FillProperty, now.Ink);
            }));
        public ItemSymbol Symbol { get => (ItemSymbol)GetValue(SymbolProperty); set => SetValue(SymbolProperty, value); }

        // (its colour where it stands: a chosen row has some in one of its own)
        static readonly DependencyProperty FillProperty = DependencyProperty.Register("Fill", typeof(Brush), typeof(ItemIcon),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public ItemIcon()
        {
            HorizontalAlignment = HorizontalAlignment.Left;
            VerticalAlignment = VerticalAlignment.Center;
            FlowDirection = FlowDirection.LeftToRight;
        }

        protected override Size MeasureOverride(Size available) => new Size(Settings.Current.ItemMarks == ItemMarks.None ? 0 : 18, 16);

        protected override void OnRender(DrawingContext dc)
        {
            if (Symbol is ItemSymbol symbol) Draw(dc, symbol, (Brush)GetValue(FillProperty) ?? symbol.Fill, Settings.Current.ItemMarks);
        }

        static readonly Transform ToolScale = Frozen(new ScaleTransform(16 / 24d, 16 / 24d)), OnBadge = Frozen(new MatrixTransform(0.62, 0, 0, 0.62, 3.04, 3.04));
        static readonly Geometry Diamond = Geometry.Parse("M8,2L14,8L8,14L2,8Z"), SmallDiamond = Geometry.Parse("M8,3L13,8L8,13L3,8Z");
        static Transform Frozen(Transform transform) { transform.Freeze(); return transform; }

        internal static void Draw(DrawingContext dc, ItemSymbol symbol, Brush fill, ItemMarks marks)
        {
            if (symbol.IsTool)
            {
                dc.PushTransform(ToolScale);
                dc.DrawGeometry(fill, null, symbol.Shape);
                dc.Pop();
            }
            else if (marks == ItemMarks.Icons) dc.DrawGeometry(fill, null, symbol.Shape);
            else if (marks == ItemMarks.Badges)
            {
                dc.DrawRoundedRectangle(fill, null, new Rect(0, 0, 16, 16), 4, 4);
                dc.PushTransform(OnBadge);
                dc.DrawGeometry(fill is SolidColorBrush under && Theme.DarkInkOn(under.Color) ? Brushes.Black : Brushes.White, null, symbol.Shape);
                dc.Pop();
            }
            else if (marks == ItemMarks.Diamonds) dc.DrawGeometry(symbol.IsFolder ? null : fill, symbol.IsFolder ? new Pen(fill, 1.8) : null, symbol.IsFolder ? SmallDiamond : Diamond);
            else if (marks == ItemMarks.Dots && symbol.IsFolder) dc.DrawEllipse(null, new Pen(fill, 2), new Point(8, 8), 4, 4);
            else if (marks == ItemMarks.Dots) dc.DrawEllipse(fill, null, new Point(8, 8), 3.5, 3.5);
            // a file is one tile, a folder four of them
            else if (marks == ItemMarks.Tiles && symbol.IsFolder)
                foreach (var at in new[] { new Point(2, 2), new Point(8.5, 2), new Point(2, 8.5), new Point(8.5, 8.5) })
                    dc.DrawRectangle(fill, null, new Rect(at, new Size(5.5, 5.5)));
            else if (marks == ItemMarks.Tiles) dc.DrawRectangle(fill, null, new Rect(2, 2, 12, 12));
        }
    }
}
