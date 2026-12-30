using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.UI;

namespace Spacetide.Cli
{
    /// <summary>
    /// --render out.mp4 --film script.txt [--film-scale 2] [--film-slow 4] [--film-pointer 1.4] [--film-rate 60]: films the page that
    /// --render sets up, while a script uses it with a pointer and keys of its own.  Used for the moving pictures of the README and
    /// the website, on a desktop nobody sees (Walk: neither the person's pointer nor their clipboard is touched).
    /// --film-slow slows this program's clocks down, so that every picture of an animation is drawn: only for made-up data, never
    /// where the film shows how long real work takes.
    /// The script has one command a line: roll, cut, wait ms, move target ms, click, double, right, press, release, type words,
    /// key Ctrl+Z, wheel notches, still name, mark name, names,
    /// look theme, clean seconds (Cleanup with what is marked; nothing is deleted), colors.  A target is a name or a text on the screen, or x,y in the window.
    /// </summary>
    static class Film
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32.dll")] static extern IntPtr VirtualAlloc(IntPtr at, UIntPtr bytes, uint kind, uint protect);
        [DllImport("kernel32.dll")] static extern bool VirtualProtect(IntPtr at, UIntPtr bytes, uint protect, out uint was);
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long now);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] keys);
        [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] keys);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint which);
        [DllImport("user32.dll")] static extern IntPtr GetCapture();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Box box);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr window, ref Spot at);
        [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }

        static Window _window;
        static Stopwatch _watch;
        static readonly List<(double At, TaskCompletionSource<bool> Done)> Waiting = new List<(double, TaskCompletionSource<bool>)>();
        static Point _pointer, _from, _to;
        static double _leftAt, _arriveAt, _scale, _pointerSize, _pressedAt = -10;
        static bool _held, _rolling;
        static double _started;
        static int _frames, _doubled, _width, _height;
        static readonly Stopwatch _taking = new Stopwatch();
        static double _rate;
        static BlockingCollection<byte[]> _pictures;
        static readonly ConcurrentBag<byte[]> Spare = new ConcurrentBag<byte[]>();
        static readonly List<string> Track = new List<string>();
        static string _output;

        static double Now => _watch.Elapsed.TotalSeconds;

        /// <summary>This program's clocks run so many times slower (a power of two).</summary>
        internal static void SlowDown(int times)
        {
            byte shift = 0;
            while (1 << shift < times) shift++;
            if (shift == 0) return;
            QueryPerformanceCounter(out long counter);
            IntPtr system = GetModuleHandle("ntdll.dll"), real = GetProcAddress(system, "NtQueryPerformanceCounter");
            var code = new List<byte> { 0x53, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x89, 0xCB, 0x31, 0xD2, 0x48, 0xB8 };
            code.AddRange(BitConverter.GetBytes(real.ToInt64()));
            code.AddRange(new byte[] { 0xFF, 0xD0, 0x48, 0x8B, 0x03, 0x48, 0xBA });
            code.AddRange(BitConverter.GetBytes(counter));
            code.AddRange(new byte[] { 0x48, 0x29, 0xD0, 0x48, 0xC1, 0xF8, shift, 0x48, 0x01, 0xD0, 0x48, 0x89, 0x03, 0xB8, 1, 0, 0, 0, 0x48, 0x83, 0xC4, 0x20, 0x5B, 0xC3 });
            Instead("kernel32.dll", "QueryPerformanceCounter", code.ToArray());
            var ticks = new List<byte> { 0xB9, 0x20, 0x03, 0xFE, 0x7F, 0x48, 0x8B, 0x01, 0xB9, 0x04, 0x00, 0xFE, 0x7F, 0x8B, 0x09, 0x48, 0x0F, 0xAF, 0xC1, 0x48, 0xC1, 0xE8, 0x18, 0x48, 0xBA };
            ticks.AddRange(BitConverter.GetBytes(GetTickCount64()));
            ticks.AddRange(new byte[] { 0x48, 0x29, 0xD0, 0x48, 0xC1, 0xF8, shift, 0x48, 0x01, 0xD0, 0xC3 });
            foreach (string module in new[] { "kernel32.dll", "kernelbase.dll" })
            {
                Instead(module, "GetTickCount", ticks.ToArray());
                Instead(module, "GetTickCount64", ticks.ToArray());
            }
        }

        static void Instead(string module, string function, byte[] code)
        {
            IntPtr real = GetProcAddress(GetModuleHandle(module), function), made = VirtualAlloc(IntPtr.Zero, (UIntPtr)4096, 0x3000, 0x40);
            Marshal.Copy(code, 0, made, code.Length);
            var jump = new byte[] { 0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0xFF, 0xE0 };
            BitConverter.GetBytes(made.ToInt64()).CopyTo(jump, 2);
            if (!VirtualProtect(real, (UIntPtr)jump.Length, 0x40, out uint was)) throw new InvalidOperationException(function + " could not be replaced");
            Marshal.Copy(jump, 0, real, jump.Length);
            VirtualProtect(real, (UIntPtr)jump.Length, was, out _);
        }

        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
        [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(int thread);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformationW(IntPtr of, int what, StringBuilder name, int bytes, out int needed);

        /// <summary>Whether this program runs on a desktop of its own, which nobody sees.</summary>
        static bool OwnDesktop()
        {
            var name = new StringBuilder(256);
            return GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()), 2, name, 2 * name.Capacity, out _) && !name.ToString().Equals("Default", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// A frame of the window for each picture.  WPF by itself makes the next frame when the last one was on the screen, and
        /// while the screen is off that is four times a second.
        /// </summary>
        static void KeepTime(Dispatcher window, Func<bool> ended)
        {
            const BindingFlags inside = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext");
            object context = window.Invoke(() => type.GetMethod("From", inside).Invoke(null, new object[] { window }));
            var frame = type.GetMethod("RenderMessageHandler", inside);
            timeBeginPeriod(1);   // (a Sleep of 1 ms takes no longer)
            for (double due = Now; !ended(); due = Math.Max(due + 1 / _rate, Now))
            {
                while (Now < due) Thread.Sleep(1);
                window.Invoke(() => { if (!ended()) frame.Invoke(context, new object[] { null }); }, DispatcherPriority.Render);
            }
            timeEndPeriod(1);
        }

        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int milliseconds);
        [DllImport("winmm.dll")] static extern int timeEndPeriod(int milliseconds);

        internal static async Task Run(Window window, string script, string output, Func<string, string> option)
        {
            // (Windows keeps menus on the screen: beside a window that is off it they would be missing in the film)
            if (OwnDesktop()) (window.Left, window.Top) = (40, 40);
            double Number(string name, double usual) => double.TryParse(option(name), NumberStyles.Float, CultureInfo.InvariantCulture, out double given) ? given : usual;
            _window = window;
            _output = output;
            _scale = Number("--film-scale", 1);
            _rate = Number("--film-rate", 60);
            _pointerSize = Number("--film-pointer", 1.25);
            _width = (int)(window.ActualWidth * _scale) & ~1;
            _height = (int)(window.ActualHeight * _scale) & ~1;
            Walk.PointerOfMessages();
            // (Windows tells a window at once that a pointer it does not see has left)
            Instead("user32.dll", "TrackMouseEvent", new byte[] { 0xB8, 1, 0, 0, 0, 0xC3 });
            SlowDown((int)Number("--film-slow", 1));
            _watch = Stopwatch.StartNew();
            _pointer = _from = _to = new Point(window.ActualWidth * 0.62, window.ActualHeight * 0.55);
            string encode = option("--film-encode") ?? "-c:v libx264rgb -preset ultrafast -qp 0";
            var ffmpeg = Process.Start(new ProcessStartInfo("ffmpeg", string.Format(CultureInfo.InvariantCulture,
                "-v error -y -f rawvideo -pix_fmt bgra -s {0}x{1} -r {2} -i - {3} \"{4}\"", _width, _height, _rate, encode, output))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true });
            _pictures = new BlockingCollection<byte[]>(24);
            var writing = Task.Run(() =>
            {
                byte[] last = null;
                foreach (var picture in _pictures.GetConsumingEnumerable())
                {
                    if (picture != last && last != null) Spare.Add(last);
                    ffmpeg.StandardInput.BaseStream.Write(picture, 0, picture.Length);
                    last = picture;
                }
                ffmpeg.StandardInput.Close();
            });
            EventHandler each = (s, e) => Each();
            CompositionTarget.Rendering += each;
            bool ended = false;
            new Thread(() => KeepTime(window.Dispatcher, () => ended)) { IsBackground = true }.Start();
            var log = new StringBuilder();
            try
            {
                foreach (string line in File.ReadAllLines(script).Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#'))
                {
                    int cut = line.IndexOf(' ');
                    await Do(cut < 0 ? line : line.Substring(0, cut), cut < 0 ? "" : line.Substring(cut + 1).Trim(), log);
                }
            }
            catch (Exception ex) { log.AppendLine(ex.ToString()); }
            CompositionTarget.Rendering -= each;
            ended = true;
            _pictures.CompleteAdding();
            await writing;
            log.AppendLine(ffmpeg.StandardError.ReadToEnd());
            ffmpeg.WaitForExit();
            log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} pictures {1}x{2}, {3} shown twice, {4:0} ms to take one", _frames, _width, _height, _doubled,
                _taking.Elapsed.TotalMilliseconds / Math.Max(1, _frames - _doubled)));
            File.WriteAllText(output + ".log.txt", log.ToString());
            File.WriteAllLines(output + ".track.txt", Track);
        }

        static Task Until(double at)
        {
            var done = new TaskCompletionSource<bool>();
            Waiting.Add((at, done));
            return done.Task;
        }

        static Task Wait(double seconds) => Until(Now + seconds);

        /// <summary>Before each picture of the window: the pointer goes on, what waited for this moment goes on, and the picture is taken.</summary>
        static void Each()
        {
            double now = Now;
            if (_pointer != _to)
            {
                double way = _arriveAt <= _leftAt ? 1 : Math.Min(1, (now - _leftAt) / (_arriveAt - _leftAt));
                double eased = way < 0.5 ? 4 * way * way * way : 1 - Math.Pow(-2 * way + 2, 3) / 2;
                var along = _to - _from;
                // (a hand draws a slight curve)
                double bend = Math.Sin(eased * Math.PI) * Math.Min(26, along.Length * 0.05);
                var side = along.Length < 1 ? new Vector() : new Vector(-along.Y, along.X) / along.Length * bend;
                _pointer = way >= 1 ? _to : _from + along * eased + side;
                Send(0x200, _held ? 1 : 0);
            }
            foreach (var due in Waiting.Where(w => w.At <= now).ToList())
            {
                Waiting.Remove(due);
                due.Done.SetResult(true);
            }
            if (!_rolling) return;
            byte[] picture = null;
            while (_started + _frames / _rate <= now)
            {
                if (picture == null)
                {
                    _taking.Start();
                    picture = Take();
                    _taking.Stop();
                }
                else _doubled++;
                _pictures.Add(picture);
                Track.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1:0.0} {2:0.0} {3}", _frames, _pointer.X, _pointer.Y, _held ? 1 : 0));
                _frames++;
            }
        }

        static List<(HwndSource Source, IntPtr Handle, Rect Area)> Windows()
        {
            var sources = PresentationSource.CurrentSources.OfType<HwndSource>().Where(s => s.RootVisual is UIElement { IsVisible: true }).ToDictionary(s => s.Handle);
            var windows = new List<(HwndSource, IntPtr, Rect)>();
            for (IntPtr h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2))   // from the front to the back
                if (sources.TryGetValue(h, out var source) && IsWindowVisible(h) /* (a menu is made in a corner, then put in its place) */ && GetWindowRect(h, out var box))
                    windows.Add((source, h, new Rect(box.Left, box.Top, box.Right - box.Left, box.Bottom - box.Top)));
            return windows;
        }

        static readonly Dictionary<HwndSource, RenderTargetBitmap> Sheets = new Dictionary<HwndSource, RenderTargetBitmap>();
        static readonly DrawingVisual Board = new DrawingVisual();
        static RenderTargetBitmap _whole;
        static readonly Geometry Arrow = Geometry.Parse("M0,0 L0,17.2 L4.1,13.6 L6.9,19.9 L9.6,18.7 L6.8,12.5 L12.2,12 Z");

        static readonly HashSet<string> Never = new HashSet<string>();   // parts by name that no picture shows, whenever they come

        static BitmapSource Picture()
        {
            if (Never.Count > 0) foreach (var (part, _) in Shown().Where(s => Never.Contains(s.Part.Name)).ToList()) part.Opacity = 0;
            _window.UpdateLayout();
            var place = _window.PointToScreen(new Point());
            if (_whole == null) _whole = new RenderTargetBitmap(_width, _height, 96 * _scale, 96 * _scale, PixelFormats.Pbgra32);
            else _whole.Clear();
            using (var dc = Board.RenderOpen())
            {
                bool lowest = true;
                foreach (var (source, _, area) in Enumerable.Reverse(Windows()))
                {
                    if (lowest && source.RootVisual == _window && area.TopLeft == place)   // (at once: a sheet of its own takes as long again)
                    {
                        _whole.Render(_window);
                        lowest = false;
                        continue;
                    }
                    lowest = false;
                    int w = (int)Math.Ceiling(area.Width * _scale), h = (int)Math.Ceiling(area.Height * _scale);
                    if (w <= 0 || h <= 0) continue;
                    if (!Sheets.TryGetValue(source, out var sheet) || sheet.PixelWidth != w || sheet.PixelHeight != h)
                        Sheets[source] = sheet = new RenderTargetBitmap(w, h, 96 * _scale, 96 * _scale, PixelFormats.Pbgra32);
                    else sheet.Clear();
                    sheet.Render(source.RootVisual);
                    dc.DrawImage(sheet, new Rect(area.X - place.X, area.Y - place.Y, area.Width, area.Height));
                }
                if (_pointerSize > 0)
                {
                    double since = Now - _pressedAt;
                    if (since < 0.45)
                        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(200 * (1 - since / 0.45)), 255, 255, 255)), 2 * _pointerSize), _pointer, 6 + 40 * since, 6 + 40 * since);
                    dc.PushTransform(new TranslateTransform(_pointer.X, _pointer.Y));
                    dc.PushTransform(new ScaleTransform(_pointerSize * (_held ? 0.9 : 1), _pointerSize * (_held ? 0.9 : 1)));
                    dc.PushTransform(new TranslateTransform(0.8, 1.6));
                    dc.PushOpacity(0.35);
                    dc.DrawGeometry(Brushes.Black, new Pen(Brushes.Black, 2.2) { LineJoin = PenLineJoin.Round }, Arrow);
                    dc.Pop();
                    dc.Pop();
                    dc.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 1.3) { LineJoin = PenLineJoin.Round }, Arrow);
                    dc.Pop();
                    dc.Pop();
                }
            }
            _whole.Render(Board);
            return _whole;
        }

        static byte[] Take()
        {
            var picture = Picture();
            if (!Spare.TryTake(out var bytes)) bytes = new byte[_width * _height * 4];
            picture.CopyPixels(bytes, _width * 4, 0);
            return bytes;
        }

        static void Send(int message, int keys, int high = 0)
        {
            var screen = _window.PointToScreen(_pointer);
            var windows = Windows();
            IntPtr to = GetCapture();
            if (to == IntPtr.Zero) to = windows.FirstOrDefault(w => w.Area.Contains(screen)).Handle;
            if (to == IntPtr.Zero) return;
            var spot = new Spot { X = (int)Math.Round(screen.X), Y = (int)Math.Round(screen.Y) };
            if (message != 0x20A) ScreenToClient(to, ref spot);   // (the wheel's place is the screen's)
            PostMessage(to, message, (IntPtr)(keys | high << 16), (IntPtr)((spot.Y << 16) | (spot.X & 0xFFFF)));
        }

        static async Task Go(string target, double seconds)
        {
            var at = Find(target);
            if (at == null) throw new InvalidOperationException("Not on the screen: " + target + ". What is: " + string.Join(" | ", Shown().SelectMany(s => s.Names).Where(n => !string.IsNullOrEmpty(n)).Distinct()));
            _from = _pointer;
            _to = at.Value;
            _leftAt = Now;
            _arriveAt = Now + seconds;
            await Until(_arriveAt + 0.03);
        }

        static Point? Find(string target)
        {
            var parts = target.Split(',');
            if (parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
                return new Point(x, y);
            foreach (var (e, names) in Shown())
                if (names.Contains(target)) return _window.PointFromScreen(e.PointToScreen(new Point(e.ActualWidth / 2, e.ActualHeight / 2)));
            return null;
        }

        static IEnumerable<(FrameworkElement Part, string[] Names)> Shown() =>
            from window in Windows()
            from part in Below(window.Source.RootVisual)
            let e = part as FrameworkElement
            where e != null && e.IsVisible && e.ActualWidth >= 1
            select (e, new[] { e.Name, AutomationProperties.GetName(e), AutomationProperties.GetAutomationId(e), (e as TextBlock)?.Text, (e as AccessText)?.Text, (e as ContentControl)?.Content as string });

        /// <summary>The themes with their colors, for the website's page of them.</summary>
        static IEnumerable<string> Colors()
        {
            foreach (bool light in new[] { false, true })
                foreach (var look in Theme.Looks(light))
                    yield return look.Name + "\t" + light + "\t" + look.Shape + "\t" + look.Corner.ToString(CultureInfo.InvariantCulture) + "\t" + string.Join("\t",
                        typeof(Theme.Palette).GetFields().Where(f => f.FieldType == typeof(uint)).Select(f => f.Name + "=" + ((uint)f.GetValue(look)).ToString("X8")))
                        + "\tKinds=" + string.Join(",", look.Kinds.Select(c => c.ToString("X8"))) + "\tBranches=" + string.Join(",", look.Branches.Select(c => c.ToString("X8")));
        }

        static IEnumerable<DependencyObject> Below(DependencyObject part)
        {
            yield return part;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
                foreach (var one in Below(VisualTreeHelper.GetChild(part, i))) yield return one;
        }

        static async Task Press(int down, int up, int key, int times = 1)
        {
            for (int i = 0; i < times; i++)
            {
                Send(i == 1 ? down + 2 : down, key);   // (a second press soon after is a double click's own message)
                _held = true;
                _pressedAt = Now;
                await Wait(0.07);
                Send(up, 0);
                _held = false;
                await Wait(times > 1 ? 0.06 : 0.02);
            }
        }

        static async Task Do(string what, string with, StringBuilder log)
        {
            double Seconds(string text, double usual) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) ? ms / 1000 : usual;
            switch (what)
            {
                case "roll": _started = Now - _frames / _rate; _rolling = true; break;
                case "cut": _rolling = false; break;
                case "wait": await Wait(Seconds(with, 0.5)); break;
                case "at": await Until(_started + Seconds(with, 0)); break;   // (since roll)
                case "move":
                {
                    int cut = with.LastIndexOf(' ');
                    double time = cut > 0 ? Seconds(with.Substring(cut + 1), -1) : -1;
                    await Go(time < 0 ? with : with.Substring(0, cut), time < 0 ? 0.6 : time);
                    break;
                }
                case "click": if (with.Length > 0) { await Go(with, 0.6); await Wait(0.12); } await Press(0x201, 0x202, 1); break;
                case "double": if (with.Length > 0) { await Go(with, 0.6); await Wait(0.12); } await Press(0x201, 0x202, 1, 2); break;
                case "right": if (with.Length > 0) { await Go(with, 0.6); await Wait(0.12); } await Press(0x204, 0x205, 2); break;
                case "press": Send(0x201, 1); _held = true; _pressedAt = Now; await Wait(0.05); break;
                case "release": Send(0x202, 0); _held = false; await Wait(0.05); break;
                case "wheel": Send(0x20A, 0, (int)(Seconds(with, 0.001) * 1000) * 120); break;
                case "type":
                {
                    var hand = new Random(with.Length);
                    foreach (char c in with)
                    {
                        if (Keyboard.FocusedElement is UIElement box)
                            box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, box, c.ToString())) { RoutedEvent = TextCompositionManager.TextInputEvent });
                        await Wait(0.055 + hand.NextDouble() * 0.06 + (c == ' ' ? 0.05 : 0));
                    }
                    break;
                }
                case "hide": foreach (var (e, names) in Shown().Where(s => s.Names.Contains(with)).ToList()) e.Visibility = Visibility.Collapsed; break;   // (what a setting would leave out)
                case "never": Never.Add(with); break;
                case "erase": Spacetide.UI.Actions.EraseInFilm(); break;
                case "key":
                {
                    var gesture = with.Split('+');
                    var names = new Dictionary<string, int> { ["Ctrl"] = 0x11, ["Shift"] = 0x10, ["Alt"] = 0x12 };
                    IntPtr to = ((HwndSource)PresentationSource.FromVisual(Keyboard.FocusedElement as Visual ?? _window)).Handle;
                    var held = gesture.Take(gesture.Length - 1).Select(g => names[g]).ToList();
                    int key = KeyInterop.VirtualKeyFromKey((Key)new KeyConverter().ConvertFromString(gesture.Last()));
                    var keys = new byte[256];   // (posted keys alone do not hold Ctrl or Shift down)
                    GetKeyboardState(keys);
                    foreach (int k in held) { keys[k] = 0x80; PostMessage(to, 0x100, (IntPtr)k, (IntPtr)1); }
                    SetKeyboardState(keys);
                    PostMessage(to, 0x100, (IntPtr)key, (IntPtr)1);
                    await Wait(0.06);
                    foreach (int k in held) keys[k] = 0;
                    SetKeyboardState(keys);
                    PostMessage(to, 0x101, (IntPtr)key, (IntPtr)1);
                    foreach (int k in held) PostMessage(to, 0x101, (IntPtr)k, (IntPtr)1);
                    await Wait(0.03);
                    break;
                }
                case "still":
                {
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(Picture()));
                    using var to = File.Create(Path.Combine(Path.GetDirectoryName(_output), with + ".png"));
                    png.Save(to);
                    break;
                }
                case "look":
                {
                    bool light = Theme.Looks(true).Any(l => l.Name == with);
                    Settings.Current.Theme = light ? ThemeMode.Light : ThemeMode.Dark;
                    if (light) Settings.Current.LightTheme = Theme.LightName = with; else Settings.Current.DarkTheme = Theme.DarkName = with;
                    if (Theme.Apply(Settings.Current.Theme)) ((MainWindow)_window).Recolor();
                    break;
                }
                case "boxes":
                {
                    var map = Below(_window).OfType<UI.Controls.TreemapChart>().First(c => c.IsVisible && c.HasData);
                    File.WriteAllLines(Path.Combine(Path.GetDirectoryName(_output), with + ".tsv"), map.BoxesForFilm(_window.PointFromScreen(map.PointToScreen(new Point()))));
                    break;
                }
                case "colors": File.WriteAllLines(Path.Combine(Path.GetDirectoryName(_output), "colors.txt"), Colors()); break;
                case "clean": await ((MainWindow)_window).GetView<UI.Views.CleanupView>("clean").FilmCleaning(Seconds(with, 6), Wait); break;
                case "names":
                    foreach (var (e, called) in Shown())
                    {
                        var at = _window.PointFromScreen(e.PointToScreen(new Point(e.ActualWidth / 2, e.ActualHeight / 2)));
                        string all = string.Join(" / ", called.Where(n => !string.IsNullOrEmpty(n)).Distinct());
                        if (all.Length > 0) log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:0},{1:0} {2:0}x{3:0} {4} {5}", at.X, at.Y, e.ActualWidth, e.ActualHeight, e.GetType().Name, all));
                    }
                    break;
                case "mark": log.AppendLine(string.Format(CultureInfo.InvariantCulture, "mark {0} {1:0.000}", with, _frames / _rate)); break;
                default: throw new InvalidOperationException("No such command: " + what);
            }
        }
    }
}
