using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>What a tile shows of its file: the picture Windows has of it, and the sign of its kind until that is there or where there
    /// is none.  The pictures come from a few threads beside the window; one that has been scrolled past is not asked for any more.</summary>
    public sealed class TilePicture : ItemIcon
    {
        public static readonly DependencyProperty OfProperty = DependencyProperty.Register("Of", typeof(object), typeof(TilePicture),
            new PropertyMetadata(null, (d, e) => ((TilePicture)d).Ask()));

        public object Of { get => GetValue(OfProperty); set => SetValue(OfProperty, value); }

        static readonly DependencyPropertyKey HasPictureKey = DependencyProperty.RegisterReadOnly(nameof(HasPicture), typeof(bool), typeof(TilePicture), new PropertyMetadata(false));
        public static readonly DependencyProperty HasPictureProperty = HasPictureKey.DependencyProperty;
        public bool HasPicture => (bool)GetValue(HasPictureProperty);

        /// <summary>The picture fills the whole tile, cut where it is longer.</summary>
        public bool Fills { get; set; }

        const int Workers = 4, Idle = 3000;     // (ms after which a worker ends)
        const long Most = 24 << 20;             // of pictures kept once they are out of sight

        // (one of each file, with the side it was asked for)
        static readonly Dictionary<string, LinkedListNode<(string Key, int Side, BitmapSource Picture)>> Kept = new Dictionary<string, LinkedListNode<(string, int, BitmapSource)>>();
        static readonly LinkedList<(string Key, int Side, BitmapSource Picture)> Last = new LinkedList<(string, int, BitmapSource)>();   // the one shown last is the first
        static long _bytes;
        // Those there was no more room for: they are there as long as a tile shows them.  Looked through once there are so many.
        static readonly Dictionary<string, (int Side, WeakReference<BitmapSource> Picture)> InSight = new Dictionary<string, (int, WeakReference<BitmapSource>)>();
        static int _many = 200;
        static readonly Queue<(TilePicture Tile, string Wanted, string Key, string Path, int Side, bool Cloud)> Asked = new Queue<(TilePicture, string, string, string, int, bool)>();
        static int _workers, _waiting;

        volatile string _wants;
        BitmapSource _picture;
        BitmapSource Picture
        {
            set
            {
                _picture = value;
                if (Fills) SetValue(HasPictureKey, value != null);
            }
        }

        public TilePicture()
        {
            HorizontalAlignment = HorizontalAlignment.Stretch;
            VerticalAlignment = VerticalAlignment.Stretch;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            SizeChanged += (s, e) => { if (_wants == null && _picture == null) Ask(); };
        }

        protected override Size MeasureOverride(Size room) => new Size();

        static bool HasOwnIcon(string path) => Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".lnk" or ".ico" or ".cur" or ".scr" or ".url";

#if TESTS
        internal BitmapSource PictureForTest => _picture;
#endif

        /// <summary>It has a tile's width: what it shows then stands on the name under it.</summary>
        bool Stands => !Fills && double.IsNaN(Width);

        const double NameRoom = 26;   // (the name over the foot of a tile that is filled)

        void Ask()
        {
            _wants = null;
            Picture = null;
            InvalidateVisual();
            if (GetValue(OfProperty) is not PanelRow { IsFolder: false, Drive: null } row || Math.Min(ActualWidth, ActualHeight) is var side && side < 24) return;
            int pixels = (int)Math.Ceiling(side * (Fills ? 1.5 : 1) * VisualTreeHelper.GetDpi(this).DpiScaleX);   // (one that is cut has to be larger)
            string path = row.Path, key = row.Stamp + "|" + path;
            if (!Kept.TryGetValue(key, out var kept) && InSight.TryGetValue(key, out var seen))
            {
                InSight.Remove(key);
                if (seen.Picture.TryGetTarget(out var still)) kept = Keep(key, seen.Side, still);
            }
            if (kept != null)
            {
                Last.Remove(kept);
                Last.AddFirst(kept);
                // (a larger one does as well; one that is a little too small stands there until the right one has come)
                if (kept.Value.Side * 2 >= pixels) Picture = kept.Value.Picture;
                if (kept.Value.Side >= pixels) return;
            }
            string wanted = _wants = pixels + "|" + key;
            lock (Asked)
            {
                Asked.Enqueue((this, wanted, key, path, pixels, row.Entry.IsCloudOnly));
                if (_waiting > 0) Monitor.Pulse(Asked);
                else if (_workers < Workers)
                {
                    _workers++;
                    var worker = new Thread(Work) { IsBackground = true, Name = "Thumbnails", Priority = ThreadPriority.BelowNormal };
                    worker.SetApartmentState(ApartmentState.STA);
                    worker.Start();
                }
            }
        }

        static void Work()
        {
            while (true)
            {
                (TilePicture Tile, string Wanted, string Key, string Path, int Side, bool Cloud) next;
                lock (Asked)
                {
                    while (Asked.Count == 0)
                    {
                        _waiting++;
                        bool woken = Monitor.Wait(Asked, Idle);
                        _waiting--;
                        if (woken || Asked.Count > 0) continue;
                        _workers--;
                        return;
                    }
                    next = Asked.Dequeue();
                }
                if (next.Tile._wants != next.Wanted) continue;
                BitmapSource picture = null;
                try { picture = FileLook.Thumbnail(next.Path, next.Side, next.Cloud, exact: true, icon: HasOwnIcon(next.Path)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Runtime.InteropServices.ExternalException or OverflowException or InvalidCastException) { }
                next.Tile.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => next.Tile.Came(next.Wanted, next.Key, next.Side, picture)));
            }
        }

        void Came(string wanted, string key, int side, BitmapSource picture)
        {
            if (!Kept.TryGetValue(key, out var kept)) Keep(key, side, picture);
            else if (kept.Value.Side < side)
            {
                picture ??= kept.Value.Picture;   // (there is none that is larger)
                LetGo(kept);
                Keep(key, side, picture);
            }
            if (_wants != wanted) return;
            _wants = null;
            if (picture == null) return;   // (a smaller one that stands there stays)
            Picture = picture;
            InvalidateVisual();
        }

        /// <summary>Kept as the one shown last; those shown longest ago make room for it.</summary>
        static LinkedListNode<(string Key, int Side, BitmapSource Picture)> Keep(string key, int side, BitmapSource picture)
        {
            var kept = Kept[key] = Last.AddFirst((key, side, picture));
            _bytes += Cost(picture);
            while (_bytes > Most && Last.Count > 1)
            {
                var old = Last.Last;
                LetGo(old);
                if (old.Value.Picture != null) InSight[old.Value.Key] = (old.Value.Side, new WeakReference<BitmapSource>(old.Value.Picture));
            }
            if (InSight.Count < _many) return kept;
            foreach (string gone in InSight.Where(one => !one.Value.Picture.TryGetTarget(out _)).Select(one => one.Key).ToList()) InSight.Remove(gone);
            _many = 200 + 2 * InSight.Count;
            return kept;
        }

        static void LetGo(LinkedListNode<(string Key, int Side, BitmapSource Picture)> kept)
        {
            Last.Remove(kept);
            Kept.Remove(kept.Value.Key);
            _bytes -= Cost(kept.Value.Picture);
        }

        static long Cost(BitmapSource picture) => 200 + (picture == null ? 0 : 4L * picture.PixelWidth * picture.PixelHeight);

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth, height = ActualHeight;
            var row = GetValue(OfProperty) as PanelRow;
            if (Fills && _picture == null) height = Math.Max(24, height - NameRoom);
            if (_picture is { } filling && Fills)
            {
                double fit = Math.Max(width / filling.PixelWidth, height / filling.PixelHeight), wide = filling.PixelWidth * fit, high = filling.PixelHeight * fit;
                if (Math.Max(wide, high) > 3 * Math.Min(width, height)) (wide, high) = (wide * Math.Min(width, height) / Math.Max(wide, high), high * Math.Min(width, height) / Math.Max(wide, high));   // (a strip is shown whole)
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height)));
                dc.DrawImage(filling, new Rect((width - wide) / 2, (height - high) / 2, wide, high));
                dc.Pop();
            }
            else if (row?.Drive is { TotalBytes: > 0 } drive && Math.Min(width, Stands ? height - 4 : height) is var tank && tank > 24)
            {
                tank = Math.Round(Math.Min(96, tank - 2));
                dc.PushTransform(new TranslateTransform(Math.Round((width - tank) / 2), Math.Round((height - tank) / 2)));
                WaterGauge.Paint(dc, new Size(tank, tank), Math.Min(8, tank / 7), (double)drive.UsedBytes / drive.TotalBytes, drive.Letter);
                dc.Pop();
            }
            else if (_picture is { } picture)
            {
                double scale = VisualTreeHelper.GetDpi(this).DpiScaleX, wide = picture.PixelWidth / scale, high = picture.PixelHeight / scale, fit = Math.Min(1, Math.Min(width / wide, height / high));
                (wide, high) = (Math.Round(wide * fit), Math.Round(high * fit));
                dc.DrawImage(picture, new Rect(Math.Round((width - wide) / 2), Math.Round((height - high) / (Stands ? 1 : 2)), wide, high));
            }
            else if (Symbol is { } symbol && Math.Min(width, height) is var side && side > 0)
            {
                double size = side <= 24 ? 16 : Math.Min(64, Math.Round(side * (row?.IsPlace == true ? .8 : .6)));
                dc.PushTransform(new MatrixTransform(size / 16, 0, 0, size / 16, Math.Round((width - size) / 2), Math.Round((height - size) / (Stands ? 1.25 : 2))));
                Draw(dc, symbol, Fill, Settings.Current.ItemMarks is var marks && marks == ItemMarks.None ? ItemMarks.Icons : marks);
                dc.Pop();
            }
        }
    }
}
