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
        internal Geometry Given { get; private set; }   // what a person put on a folder
        internal readonly bool IsFolder, IsTool;   // (a tool's icon has a canvas of 24 units, an item's one of 16)
        internal readonly uint? Color;   // not one of the theme's

        ItemSymbol(string key, string colour)
        {
            IsFolder = key == "ItemFolder";
            IsTool = key.StartsWith("Ic", StringComparison.Ordinal);
            Shape = Visuals.Icon(key);
            Fill = Theme.Live(colour);
            Ink = colour;
        }

        ItemSymbol(ItemSymbol of, uint color)
        {
            (Shape, Given, IsFolder, IsTool, Color, Ink) = (of.Shape, of.Given, of.IsFolder, of.IsTool, color, "ItemInkOwn");
            Fill = Theme.Solid(Theme.OnCard(color));
        }

        static readonly Dictionary<(ItemSymbol, uint), ItemSymbol> Colored = new Dictionary<(ItemSymbol, uint), ItemSymbol>();
        static Theme.Palette _coloredFor;

        /// <summary>Files can match the chart. Folder icons keep the folder color rule, even when the chart changes.</summary>
        internal static ItemSymbol In(Func<int, uint?> colors, int node, ItemSymbol sign)
        {
            if (colors == null || node < 0 || sign.IsFolder || Settings.Current.FolderColors == FolderColoring.One ||
                !sign.Ink.StartsWith("ItemInk", StringComparison.Ordinal) || colors(node) is not uint color) return sign;
            return Tinted(sign, color);
        }

        static ItemSymbol Tinted(ItemSymbol sign, uint color)
        {
            if (_coloredFor != Theme.Look) Colored.Clear();
            _coloredFor = Theme.Look;
            return Colored.TryGetValue((sign, color), out var known) ? known : Colored[(sign, color)] = new ItemSymbol(sign, color);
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
            return Settings.Current.FolderColors switch
            {
                FolderColoring.One => Folder,
                FolderColoring.Count => Of(FolderKinds.ForItem(tree, node, byCount: true)),
                _ => Of(contents ?? FolderKinds.ForItem(tree, node)),
            };
        }

        static ItemSymbol Of(FileCategory kind)
        {
            if (kind == FileCategory.Folder) return Folder;
            uint own = Settings.Current.FolderInks[(int)kind];
            if (own != 0) return Tinted(Folder, own);
            return kind == FileCategory.Other ? Folder : Filled[(int)kind] ??= new ItemSymbol("ItemFolder", "ItemInk" + kind);
        }

        /// <summary>A folder in the color that its box in a map has.</summary>
        internal static ItemSymbol InBoxColor(int place) => Boxes.TryGetValue(place, out var known) ? known : Boxes[place] = new ItemSymbol("ItemFolder", "ItemInkBox" + place);

        static readonly ItemSymbol[] Dots = new ItemSymbol[Labels.Colors.Length];
        static readonly Dictionary<int, ItemSymbol> Signed = new Dictionary<int, ItemSymbol>();
        /// <summary>The color of a label.</summary>
        internal static ItemSymbol Label(int color) => Dots[color] ??= new ItemSymbol("ItemFolder", color == 0 ? "Text2" : "Label" + color);
        /// <summary>A folder in the color of its label, with the sign it was given.</summary>
        internal static ItemSymbol Labelled(Labels.Mark mark)
        {
            if (mark == null || mark.Color == 0 && mark.Sign == 0) return Folder;
            int key = mark.Color * 100 + mark.Sign;
            return Signed.TryGetValue(key, out var known) ? known : Signed[key] = new ItemSymbol("ItemFolder", mark.Color == 0 ? "FolderIcon" : "Label" + mark.Color)
                { Given = mark.Sign == 0 ? null : Visuals.Icon("Item" + (FileCategory)mark.Sign) };
        }

        static readonly Dictionary<string, ItemSymbol> Owned = new Dictionary<string, ItemSymbol>();
        /// <summary>A folder Windows made for a person, with the sign of what is in it.</summary>
        internal static ItemSymbol Own(string sign, string colour) => Owned.TryGetValue(sign, out var known) ? known : Owned[sign] = new ItemSymbol("ItemFolder", colour) { Given = Visuals.Icon(sign) };

        static readonly ItemSymbol[] Papers = new ItemSymbol[3];
        /// <summary>A file by its kind, and of documents a PDF file, a table and slides by a sign of their own.</summary>
        static ItemSymbol File(FileCategory kind, string name)
        {
            if (kind != FileCategory.Documents) return File(kind);
            int paper = name.Substring(name.LastIndexOf('.') + 1).ToLowerInvariant() switch
            {
                "pdf" => 0, "xls" or "xlsx" or "xlsm" or "xlsb" or "ods" or "csv" or "tsv" => 1, "ppt" or "pptx" or "pps" or "ppsx" or "odp" => 2, _ => -1,
            };
            return paper < 0 ? File(kind) : Papers[paper] ??= new ItemSymbol(paper == 0 ? "ItemPdf" : paper == 1 ? "ItemTable" : "ItemSlides", "ItemInkDocuments");
        }

        /// <summary>A folder that holds mostly this kind of file, for a sample.</summary>
        internal static ItemSymbol FolderFilledWith(FileCategory kind) => Settings.Current.FolderColors == FolderColoring.One ? Folder : Of(kind);

        /// <summary>A sign that is not a file's or a folder's, in a colour of the theme.</summary>
        internal static ItemSymbol Sign(string icon, string colour) => new ItemSymbol(icon, colour);

        internal static ItemSymbol File(FileCategory category) =>
            Files[(int)category] ??= new ItemSymbol("Item" + category, "ItemInk" + category);

        /// <summary>For an item known only by its path, which no scan holds. No path: a list of locations.</summary>
        internal static ItemSymbol ForPath(string path, bool folder) => path == null ? Locations :
            !folder ? FileTree.NameIn(path) is var name ? File(FileTypes.OfName(name), name) : null : RootOf(path) ?? Labelled(Labels.Of(path));

        /// <summary>A whole drive or Linux distribution; null for a folder in one.</summary>
        static ItemSymbol RootOf(string path) => ScanSet.IsDriveRoot(path) ? Drive : Wsl.TryParse(path, out _, out string inside) && inside.Trim('/').Length == 0 ? Linux : null;

        internal static ItemSymbol For(FileTree tree, int node, string name, FileCategory? contents = null)
        {
            if (tree.Has(node, NodeFlags.Junction)) return Link;
            var kind = FileTypes.Of(tree, node);
            if (kind != FileCategory.Folder) return File(kind, name);
            if (tree.Has(node, NodeFlags.Denied)) return Denied;
            if (tree.Has(node, NodeFlags.Metadata)) return Metadata;
            if (node == tree.Root && tree.IsSet) return Locations;
            if (node == tree.Root) return RootOf(tree.RootPath) ?? FolderOf(tree, node, contents);
            return (tree.IsSet && tree.Parent[node] == tree.Root ? RootOf(name) : null) ?? FolderOf(tree, node, contents);
        }
    }

    /// <summary>What a row is: a drive, a folder, a kind of file; as an icon, a plain shape of its colour, or not shown.</summary>
    public class ItemIcon : FrameworkElement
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
            if (Symbol is ItemSymbol symbol) Draw(dc, symbol, Fill, Settings.Current.ItemMarks);
        }

        // (a color that is not the theme's has two forms: the resource it asks for is empty, but not in a chosen row)
        private protected Brush Fill => Symbol.Color is uint own ? GetValue(FillProperty) is SolidColorBrush { Color: { A: > 0 } } ? Theme.Solid(Theme.OnPicked(own)) : Symbol.Fill
            : (Brush)GetValue(FillProperty) ?? Symbol.Fill;

        static readonly Transform ToolScale = Frozen(new ScaleTransform(16 / 24d, 16 / 24d)), OnBadge = Frozen(new MatrixTransform(0.62, 0, 0, 0.62, 3.04, 3.04)), OnFolder = Frozen(new MatrixTransform(0.5, 0, 0, 0.5, 4, 5.25));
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
            else if (marks == ItemMarks.Icons)
            {
                dc.DrawGeometry(fill, null, symbol.Shape);
                if (symbol.Given == null) return;
                dc.PushTransform(OnFolder);
                dc.DrawGeometry(fill is SolidColorBrush under && Theme.DarkInkOn(under.Color) ? Brushes.Black : Brushes.White, null, symbol.Given);
                dc.Pop();
            }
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
