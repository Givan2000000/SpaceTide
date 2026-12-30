using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// What the item picked is: the first lines of a text, else the picture Windows has of it, and what is known of it: how large a
    /// picture is, how long a film, how much is in a folder.  A file that is only in the cloud is not fetched for it.
    /// </summary>
    internal sealed partial class FileLook : DockPanel
    {
        const int LargeSide = 1600, FirstBytes = 16 << 10, Rest = 120, Longest = 10000, MostFacts = 9, Again = 1000, Patience = 400;

        readonly Grid _stage = new Grid { Margin = new Thickness(14, 12, 14, 12) }, _lines = new Grid();
        readonly TextBlock _name = V.Text("", weight: FontWeights.SemiBold);
        readonly KindMix _mix = new KindMix { Height = 32, Margin = new Thickness(14, 12, 14, 0), Visibility = Visibility.Collapsed };   // what the colors of the map stand for
        readonly TextBlock _much = V.Text("", brush: V.Res("Text2"));   // how large it is or what is in it
        readonly ItemIcon _icon = new ItemIcon { Width = 16, LayoutTransform = new ScaleTransform(1.75, 1.75), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 7, 0) };
        readonly DockPanel _who;
        readonly ScrollViewer _facts;
        TextBlock _when;           // its last change
        int _known;                // the lines that stand before it is read
        CancellationTokenSource _drawing;
        Item _wanted;
        string _staged;            // what the picture or the text on show is of
        bool _busy;
        int _chosen, _kept;        // when the last item was chosen, and since when the picture on show is the one before (0: it is not)

        /// <summary>What is looked at.</summary>
        sealed class Item
        {
            internal string Path, Text, Note;
            internal string Real;  // a copy of it, where it is in a ZIP file
            internal ItemSymbol Icon;
            internal bool Plays => !Open && FileTypes.OfPath(Path) is FileCategory.Audio or FileCategory.Video;
            internal bool Open;    // the folder on show, not an item in it
            internal bool Count;   // how much is in the folder is found out with its map
            internal Func<CancellationToken, (FileTree, int)> Map;
            internal bool Drawing, Changed;
            internal bool Unread = true;
            internal bool Alone;   // chosen by itself, not on the way down a list: read at once
            internal int Took = -1;
            internal (long, long, uint) Stamp;
        }

        internal event Action Closing;
        readonly int _side;    // of its pictures, in pixels

        /// <param name="large">Over the whole page: what is known of the item stands beside the picture, not under it.</param>
        internal FileLook(bool large = false)
        {
            _side = large ? LargeSide : 640;
            var close = new Button { Style = V.StyleOf("PaneClose") };
            close.Click += (s, e) => Closing?.Invoke();
            var title = new DockPanel();
            SetDock(close, Dock.Right);
            title.Children.Add(close);
            title.Children.Add(new TextBlock { Text = Words.Get("Preview"), Style = V.StyleOf("PaneTitle") });
            var head = new Border { Style = V.StyleOf("PaneHead"), Child = title };
            _name.TextWrapping = _much.TextWrapping = TextWrapping.Wrap;
            _who = new DockPanel { Margin = new Thickness(14, 12, 14, 0), Children = { _icon, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _name, _much } } } };
            SetDock(_who, Dock.Top);
            _lines.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _lines.ColumnDefinitions.Add(new ColumnDefinition());
            _facts = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new Thickness(14, 0, 14, 14), Content = _lines };
            SetDock(head, Dock.Top);
            SetDock(_facts, large ? Dock.Right : Dock.Bottom);
            if (large) (_facts.Width, _facts.Padding) = (300, new Thickness(0, 12, 14, 14));
            Children.Add(head);
            Children.Add(_who);
            SetDock(_mix, Dock.Top);
            Children.Add(_mix);
            Children.Add(_facts);
            Children.Add(_stage);
            if (!large) SizeChanged += (s, e) => _facts.MaxHeight = Math.Max(120, ActualHeight * .6);
            Unloaded += (s, e) => Stop();
        }

        /// <summary>Nobody sees it any more: nothing is counted or read for it.</summary>
        internal void Stop()
        {
            _drawing?.Cancel();
            _wanted = null;
            LetGo();
        }

        /// <summary>Several items: how large each of them is.</summary>
        internal void Show(string title, string size, Func<CancellationToken, (FileTree, int)> map)
        {
            _drawing?.Cancel();
            var item = Begin(new Item { Path = "", Icon = Several, Map = map }, title, size);
            item.Unread = false;
            if (_stage.Children.Count == 0) Stage(Icon(item));
            _ = Draw(item);
        }
        static ItemSymbol _several;
        static ItemSymbol Several => _several ??= ItemSymbol.Sign("IcFiles", "Accent");

        /// <summary>Nothing.</summary>
        internal void Show(string title, string text)
        {
            Stop();
            _staged = null;
            _mix.Clear();
            _facts.Visibility = _who.Visibility = Visibility.Collapsed;
            var sign = new ContentControl { Style = V.StyleOf("EmptySign") };
            sign.SetResourceReference(TagProperty, "IcFiles");
            Stage(new EmptyState { Children = { sign, V.Text(title, "EmptyTitle"), V.Text(text, "EmptyText") } });
        }

        internal void Show(PanelRow row, bool inFolder)
        {
            bool count = row.IsFolder && row.Drive == null && !row.HasSize, far = FarFolder.FileOf(row.Path) is { } file && file.Length < row.Path.Length;
            string note = Labels.Of(row.Path)?.Note;
            if (_wanted is { Open: false } on && on.Path == row.Path && on.Count == count && on.Note == note)
            {
                // The folder it is in was read again: what is shown stays, and a count goes on.
                if (on.Stamp == row.Stamp) return;
                if (row.Drive == null)
                {
                    (on.Stamp, on.Unread) = (row.Stamp, true);
                    if (!count) _much.Text = row.Size;
                    if (_when != null) _when.Text = row.When;
                    _ = Look();
                    return;
                }
            }
            var held = row.IsFolder ? PlaceFinder.Held(row.Path) : default;
            var item = Begin(new Item { Path = row.Path, Icon = row.Icon, Count = count, Stamp = row.Stamp, Note = note }, row.Name, count && !far ? Words.Get("Counting…") : row.Size);
            if (held.Tree != null) item.Map = _ => held;
            else if (row.IsFolder && row.Drive == null && !far && !row.Entry.IsLink && !row.Entry.IsCloudOnly) item.Map = stop => MapOf(row.Path, stop);
            if (row.Drive is { } drive)
            {
                Fact("Used", string.Format(Words.Get("{0} used of {1}"), Format.Bytes(drive.UsedBytes), Format.Bytes(drive.TotalBytes)));
                Fact("File system", drive.FileSystem);
                item.Unread = false;
                if (_stage.Children.Count == 0) Stage(Gauge(drive));
                if (item.Map != null) _ = Draw(item);
                return;
            }
            _when = Fact("Last change", row.When);
            if (inFolder) Fact("Location", ServerFolder.Said(FileTree.FolderOf(row.Path)));
            Fact("Your note", note);
            _known = _lines.RowDefinitions.Count;
            _ = Look();
        }

        /// <summary>Nothing is picked: the folder on show.</summary>
        internal void Show(string folder, string name, string contents, Func<CancellationToken, (FileTree, int)> map)
        {
            if (_wanted is { Open: true } on && on.Path == folder)
            {
                if (contents == null || _much.Text == contents) return;
                _much.Text = contents;
                on.Map = map;
                _ = Draw(on);
                return;
            }
            Begin(new Item { Path = folder, Icon = ItemSymbol.ForPath(folder, true), Open = true, Map = map }, name, contents);
            Fact("Location", ServerFolder.Said(FileTree.FolderOf(folder)));
            _known = _lines.RowDefinitions.Count;
            _ = Look();
        }

        Item Begin(Item item, string name, string much)
        {
            _drawing?.Cancel();
            if (_staged != item.Path)
            {
                // From one picture to the next: the first one stays until the other is there, so nothing flashes empty between them.
                if (_stage.Children.Count > 0 && _stage.Children[0] is Image && !item.Open && !item.Icon.IsFolder && FileTypes.OfPath(item.Path) == FileCategory.Images)
                {
                    if (_kept == 0) _kept = Environment.TickCount | 1;
                    else TakeLate();
                }
                else Stage(null);
                _mix.Clear();
            }
            int now = Environment.TickCount;
            item.Alone = now - _chosen > 3 * Rest || _chosen == 0;
            _chosen = now;
            _staged = item.Path;
            _when = null;
            (_name.Text, _much.Text, _icon.Symbol) = (name, much ?? "", item.Icon);
            _lines.Children.Clear();
            _lines.RowDefinitions.Clear();
            _facts.Visibility = Visibility.Collapsed;   // (until there is something to say)
            _who.Visibility = Visibility.Visible;
            return _wanted = item;
        }

        TextBlock Fact(string what, string value) => string.IsNullOrWhiteSpace(value) ? null : Line(Words.Get(what), value);

        TextBlock Line(string what, string value)
        {
            var (label, said) = (V.Text(what, brush: V.Res("Text2")), V.Text(value));
            label.Margin = V.Space(0, 2, 14, 2);
            label.MaxWidth = 120;
            said.Margin = V.Space(0, 2, 0, 2);
            label.TextWrapping = said.TextWrapping = TextWrapping.Wrap;
            Grid.SetColumn(said, 1);
            Grid.SetRow(label, _lines.RowDefinitions.Count);
            Grid.SetRow(said, _lines.RowDefinitions.Count);
            _lines.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _lines.Children.Add(label);
            _lines.Children.Add(said);
            _facts.Visibility = Visibility.Visible;
            return said;
        }

        sealed class Found
        {
            internal BitmapSource Picture;
            internal string Text, Marks, Kind;
            internal DateTime Created;
            internal readonly List<(string What, string Value)> More = new List<(string, string)>();
        }

#if TESTS
        internal bool BusyForTest => _busy || _drawing != null;
        internal string BusyWith => (_busy ? "reads " + _wanted?.Path + " " + _wanted?.Unread : "") + (_drawing != null ? " draws" : "");
        internal UIElement StagedForTest => _stage.Children.Count > 0 ? _stage.Children[0] : null;
#endif

        Player Plays => _stage.Children.Count > 0 ? _stage.Children[0] as Player : null;

        /// <summary>Something is about to happen to the file on show: it is closed, if it plays.</summary>
        internal void LetGo() => Plays?.LetGo();

        /// <summary>The picture of the item before has stood long enough beside the name of this one.</summary>
        void TakeLate()
        {
            if (_kept != 0 && Environment.TickCount - _kept >= Patience) Stage(null);
        }

        void Stage(UIElement part)
        {
            LetGo();
            _kept = 0;
            _stage.Children.Clear();
            if (part != null) _stage.Children.Add(part);
        }

        static ItemIcon Icon(Item item) => new ItemIcon { Symbol = item.Icon, Width = 16, LayoutTransform = new ScaleTransform(4, 4), HorizontalAlignment = HorizontalAlignment.Center };

        // One after another, and only what is still picked once the keyboard rests: going down a long list reads nothing.
        // A file that is being written is read again now and then.
        async Task Look()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                while (_wanted is { Unread: true } item)
                {
                    for (int left = item.Took >= 0 ? Math.Max(Again, 4 * item.Took) : item.Alone ? 0 : Rest; left > 0 && item == _wanted; left -= Rest)
                    {
                        await Task.Delay(Math.Min(Rest, left));
                        TakeLate();
                    }
                    if (item != _wanted) continue;
                    item.Unread = false;
                    int began = Environment.TickCount;
                    var reading = Sta(() => Read(item, _side));
                    if (_kept != 0 && await Task.WhenAny(reading, Task.Delay(Patience)) != reading) TakeLate();
                    var found = await Task.WhenAny(reading, Task.Delay(Longest)) == reading ? await reading : new Found();
                    if (item != _wanted) continue;
                    // (a text that still begins as it did stays where it was scrolled to, a map until the next one is drawn)
                    if (Plays?.Busy != true && !(item.Map != null && _stage.Children.Count > 0 && _stage.Children[0] is TreemapChart) && (item.Took < 0 || found.Text == null || found.Text != item.Text))
                    {
                        UIElement still = found.Picture != null ? Picture(found.Picture) : found.Text != null ? Lines(found.Text) : Icon(item);
                        Stage(found.Text == null && item.Plays ? new Player(item.Real ?? item.Path, still) : still);
                    }
                    item.Text = found.Text;
                    item.Took = Environment.TickCount - began;
                    // Only a refresh has previous details. WPF rejects a starting row past the last one even for a count of zero.
                    int previous = _lines.RowDefinitions.Count - _known;
                    if (previous > 0)
                    {
                        _lines.Children.RemoveRange(2 * _known, 2 * previous);
                        _lines.RowDefinitions.RemoveRange(_known, previous);
                    }
                    Fact("Type", found.Kind);
                    foreach (var (what, value) in found.More) Line(what, value);
                    Fact("Created", found.Created == default ? null : found.Created.ToString("G"));
                    Fact("Attributes", found.Marks);
                    if (item.Map != null) _ = Draw(item);
                }
            }
            finally { _busy = false; }
        }

        /// <summary>How full a drive is, as on Overview.</summary>
        static FrameworkElement Gauge(VolumeInfo drive)
        {
            double used = drive.TotalBytes > 0 ? (double)drive.UsedBytes / drive.TotalBytes : 0;
            return new WaterGauge(drive.Letter, used, new TextBlock { Text = used.ToString("P0"), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center })
                { Width = 150, Height = 150, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        static Image Picture(BitmapSource picture) => new Image { Source = picture, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, FlowDirection = FlowDirection.LeftToRight };

        static TextBox Lines(string text) => new TextBox
        {
            IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FlowDirection = FlowDirection.LeftToRight, VerticalContentAlignment = VerticalAlignment.Top, AcceptsReturn = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Resources = { [SystemColors.ControlBrushKey] = Brushes.Transparent },   // (the corner where its two bars meet)
            Text = text,   // (last: which way it runs is known by then)
        };

        const long MostUnpacked = 200 << 20;   // of a ZIP file, for a look at it

        static Found Read(Item item, int side)
        {
            var found = new Found();
            string path = item.Path;
            if (!Core.Scanning.WslSessions.CanRead(path, existingOnly: true)) return found;
            try
            {
                if (FarFolder.FileOf(path) is { } file && file.Length < path.Length)
                {
                    if (item.Icon.IsFolder || (path = item.Real = ZipOut.Real(path, ServerFolder.Is(path) ? MostUnpacked / 20 : MostUnpacked)) == null) return found;
                    found.Text = FirstLines(path);
                    Tell(path, found);
                    if (found.Text == null) found.Picture = Thumbnail(path, side, false);
                    return found;
                }
                string at = Core.Organize.Organizer.Long(path);
                var info = new FileInfo(at);
                var marks = info.Attributes;
                if ((int)marks == -1) return found;
                found.Created = info.CreationTime;
                bool cloud = new Core.Rename.FolderEntry { Attributes = (uint)marks }.IsCloudOnly;
                bool folder = (marks & FileAttributes.Directory) != 0;
                found.Marks = string.Join(", ", new[]
                {
                    (marks & FileAttributes.ReadOnly) != 0 && !folder ? Words.Get("Read-only") : null, (marks & FileAttributes.Hidden) != 0 ? Words.Get("Hidden") : null,
                    (marks & FileAttributes.System) != 0 ? Words.Get("System") : null,
                }.Where(mark => mark != null));
                if (folder) return found;
                if (!cloud)
                {
                    found.Text = FirstLines(at);
                    Tell(path, found);
                }
                if (found.Text == null) found.Picture = Thumbnail(path, side, cloud);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or ExternalException or OverflowException) { }
            return found;
        }

        /// <summary>The beginning of a text; null for a file that is none.</summary>
        static string FirstLines(string path)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bytes = new byte[FirstBytes];
            int got = file.Read(bytes, 0, bytes.Length);
            if (got == 0) return null;
            bool wide = got > 1 && (bytes[0] == 0xFF && bytes[1] == 0xFE || bytes[0] == 0xFE && bytes[1] == 0xFF);
            if (!wide)
                for (int i = 0; i < got; i++)
                    if (bytes[i] < 32 && bytes[i] is not (9 or 10 or 12 or 13 or 27)) return null;
            string text;
            using (var reader = new StreamReader(new MemoryStream(bytes, 0, got), new UTF8Encoding(false, throwOnInvalidBytes: false), true)) text = reader.ReadToEnd();
            if (text.StartsWith("%PDF-", StringComparison.Ordinal) || text.StartsWith("{\\rtf", StringComparison.Ordinal)) return null;   // (what it is written in is nothing to look at)
            // (not Unicode: as this PC's own code page has it)
            if (!wide && text.TrimEnd('\uFFFD').IndexOf('\uFFFD') >= 0) text = Encoding.Default.GetString(bytes, 0, got);
            return text;
        }

        static Task<T> Sta<T>(Func<T> work)
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try { done.SetResult(work()); }
                catch (Exception ex) { done.SetException(ex); }
            }) { IsBackground = true, Name = "File preview" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return done.Task;
        }

        // ------------------------------------------------------------------ the picture Windows has of a file

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(Extent size, int flags, out IntPtr bitmap);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Extent { internal int Width, Height; }

        [StructLayout(LayoutKind.Sequential)]
        struct BitmapHead { internal int Size, Width, Height; internal short Planes, Bits; internal int Packed, Bytes, PerMeterX, PerMeterY, Used, Important; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr context, [MarshalAs(UnmanagedType.LPStruct)] Guid kind, [MarshalAs(UnmanagedType.Interface)] out object item);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr made);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint from, uint lines, byte[] into, ref BitmapHead head, uint colors);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);

        /// <param name="exact">No larger than asked for.</param>
        /// <param name="icon">Where the file has no picture, the icon Windows has for it.</param>
        internal static BitmapSource Thumbnail(string path, int side, bool cloud, bool exact = false, bool icon = false)
        {
            const int BiggerIsFine = 1, OnlyKept = 0x10, OnlyPicture = 8;
            if (!Core.Scanning.WslSessions.CanRead(path, existingOnly: true)) return null;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out object made) != 0) return null;
            var item = (IShellItemImageFactory)made;
            IntPtr bitmap = IntPtr.Zero;
            try
            {
                if (item.GetImage(new Extent { Width = side, Height = side }, (exact ? 0 : BiggerIsFine) | (icon ? 0 : OnlyPicture) | (cloud ? OnlyKept : 0), out bitmap) != 0 || bitmap == IntPtr.Zero) return null;
                return Pixels(bitmap);
            }
            finally
            {
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                Marshal.ReleaseComObject(item);
            }
        }

        // (Windows' own way to a picture for WPF loses what is transparent)
        static BitmapSource Pixels(IntPtr bitmap)
        {
            IntPtr dc = GetDC(IntPtr.Zero);
            try
            {
                var head = new BitmapHead { Size = Marshal.SizeOf<BitmapHead>() };
                if (GetDIBits(dc, bitmap, 0, 0, null, ref head, 0) == 0) return null;
                int width = head.Width, height = Math.Abs(head.Height);
                bool clear = head.Bits == 32;
                head = new BitmapHead { Size = Marshal.SizeOf<BitmapHead>(), Width = width, Height = -height, Planes = 1, Bits = 32 };
                var bytes = new byte[checked(width * height * 4)];
                if (GetDIBits(dc, bitmap, 0, (uint)height, bytes, ref head, 0) == 0) return null;
                if (clear)
                {
                    clear = false;
                    for (int i = 3; i < bytes.Length && !clear; i += 4) clear = bytes[i] != 0;
                }
                var picture = BitmapSource.Create(width, height, 96, 96, clear ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, bytes, width * 4);
                picture.Freeze();
                return picture;
            }
            finally { ReleaseDC(IntPtr.Zero, dc); }
        }

        // ------------------------------------------------------------------ what Windows and its programs know of a file

        [StructLayout(LayoutKind.Sequential)]
        struct Key
        {
            internal Guid Of;
            internal int Id;
            internal Key(string of, int id) => (Of, Id) = (new Guid(of), id);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Value { internal short Kind; readonly short _a, _b, _c; readonly IntPtr _d, _e; }

        [ComImport, Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem2
        {
            void BindToHandler(); void GetParent(); void GetDisplayName(); void GetAttributes(); void Compare();
            [PreserveSig] int GetPropertyStore(int flags, [MarshalAs(UnmanagedType.LPStruct)] Guid kind, out IPropertyStore store);
            void WithCreateObject(); void ForKeys();
            [PreserveSig] int GetPropertyDescriptionList(ref Key which, [MarshalAs(UnmanagedType.LPStruct)] Guid kind, out IPropertyDescriptionList list);
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount(); void GetAt();
            [PreserveSig] int GetValue(ref Key key, out Value value);
        }

        [ComImport, Guid("1f9fc1d0-c39b-4b26-817f-011967d3440e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyDescriptionList
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetAt(int at, [MarshalAs(UnmanagedType.LPStruct)] Guid kind, out IPropertyDescription one);
        }

        [ComImport, Guid("6f79d558-3e96-4549-a1d1-7d75d2288814"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyDescription
        {
            [PreserveSig] int GetPropertyKey(out Key key);
            void GetCanonicalName(); void GetPropertyType();
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [DllImport("propsys.dll")] static extern int PSFormatForDisplayAlloc(ref Key key, ref Value value, int flags, [MarshalAs(UnmanagedType.LPWStr)] out string said);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Value value);

        /// <summary>What File Explorer's own details say of a file: of a picture its size, of a song who sings it, and in the words of
        /// this Windows.  What stands in the list already is left out.</summary>
        static void Tell(string path, Found found)
        {
            const int BestEffort = 0x40;
            var details = new Key("c9944a21-a406-48fe-8225-aec7e24c211b", 8);
            var type = new Key("b725f130-47ef-101a-a5f1-02608c9eebac", 4);   // (of the name, the size, the dates too)
            Guid place = new Guid("e3e0584c-b788-4a5a-bb20-7f5a44c9acdd"), pc = new Guid("28636aa6-953d-11d2-b5d6-00c04fd918d0");
            var made = new Stack<object>();
            try
            {
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem2).GUID, out object shell) != 0) return;
                made.Push(shell);
                var item = (IShellItem2)shell;
                if (item.GetPropertyStore(BestEffort, typeof(IPropertyStore).GUID, out var store) != 0) return;
                made.Push(store);
                string Said(Key key)
                {
                    if (store.GetValue(ref key, out var value) != 0) return null;
                    try { return value.Kind != 0 && PSFormatForDisplayAlloc(ref key, ref value, 0, out string said) == 0 ? said : null; }
                    finally { PropVariantClear(ref value); }
                }
                found.Kind = Said(type);
                // (some versions of Windows say the name a type is registered by, as "ArchiveFolder", and have its words only there)
                if (found.Kind != null)
                    using (var known = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(found.Kind))
                        if (known?.GetValue(null) is string { Length: > 0 } words) found.Kind = words;
                if (item.GetPropertyDescriptionList(ref details, typeof(IPropertyDescriptionList).GUID, out var list) != 0) return;
                made.Push(list);
                list.GetCount(out int count);
                for (int i = 0; i < count && found.More.Count < MostFacts; i++)
                {
                    if (list.GetAt(i, typeof(IPropertyDescription).GUID, out var one) != 0) continue;
                    made.Push(one);
                    if (one.GetPropertyKey(out var key) != 0 || key.Of == type.Of || key.Of == place || key.Of == pc || string.IsNullOrWhiteSpace(Said(key)) || one.GetDisplayName(out string name) != 0) continue;
                    found.More.Add((name, Said(key)));
                }
            }
            finally { foreach (object one in made) Marshal.ReleaseComObject(one); }
        }
    }
}
