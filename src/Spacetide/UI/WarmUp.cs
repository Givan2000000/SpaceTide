using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Spacetide.UI
{
    /// <summary>
    /// A page used for the first time waits while .NET compiles its code: about half of what its first opening costs.
    /// Once the first page is drawn, spare cores compile what opening each page runs (Openings.txt names it), and then the
    /// rest of the code behind the page that is open.  Compiling everything took ten times as long and held memory for tools
    /// that are never opened.
    /// The program has the numbers of the methods the lists name (Build\Trim.cs): looking thousands up by name is slow, and
    /// leaves the garbage collector much to do.
    /// </summary>
    static class WarmUp
    {
        const int SliceMs = 4;
        /// <summary>The start's last steps (a toast, the overlay going, the check for changes) are done first.</summary>
        const int AfterMs = 250;
        static readonly HashSet<Type> _behind = new HashSet<Type>();
        static Task _work = Task.CompletedTask;
        static readonly List<int> _here = new List<int>();     // to be compiled on the window's thread
        static int _taken, _preparing;
        static long _nextBreak;
        static Dispatcher _dispatcher;
        static Stopwatch _clock;

        internal static bool AwaitingInteraction;
        internal static bool Started => _dispatcher != null;
        internal static bool Done { get; private set; }
        /// <summary>Methods compiled ahead, and the window's time it took (for the developer copy's timings).</summary>
        internal static int Compiled { get; private set; }
        internal static long BusyMs => _clock?.ElapsedMilliseconds ?? 0;

        /// <summary>
        /// What a start runs until its first page is there, compiled on spare cores from the moment this is the copy that stays:
        /// Starting.txt (with a place to open) and Overview.txt (without) name it in the order it is needed.  start.jit does the
        /// same from the second start on, with one core.
        /// To be called once .NET has a folder for such lists (see Start).
        /// </summary>
        internal static void PrepareStart(bool withPlace)
        {
            if (Environment.ProcessorCount < 4 || Interlocked.Exchange(ref _preparing, 1) != 0) return;
            Task.Run(() => RuntimeHelpers.RunClassConstructor(typeof(Core.Safety).TypeHandle));   // (it looks up many folders)
            Task.Run(() =>
            {
                try { OnSpareCores(Listed(withPlace ? "Starting" : "Overview")[0]); }
                catch { }   // compiled when it runs
            });
        }

        /// <summary>The same from the program's first moment on, while .NET loads WPF, for the starts that are known to open a window:
        /// a usual one, one from File Explorer, one more window, and what a restart adds to these.</summary>
        internal static void PrepareAtOnce(string[] args)
        {
            if (Environment.ProcessorCount < 4) return;
            bool again = args.Length > 2 && args[args.Length - 2] == Core.Elevation.AfterSwitch;
            int asked = args.Length - (again ? 3 : 1);
            bool more = asked == 2 && args[1] == "--window", withPlace = more || asked == 2 && (args[1] == "--scan" || args[1] == Core.ShellIntegration.FileArg);
#if TESTS
            if (Cli.OpeningsList.Begins()) return;
            if (Array.IndexOf(args, "--reopen-test") >= 0) asked = 0;
            else if (Array.IndexOf(args, "--scan-test") >= 0) withPlace = true;
#endif
            if (asked > 0 && !withPlace) return;
            Task.Run(() =>
            {
                System.Runtime.ProfileOptimization.SetProfileRoot(Core.AppData.Dir);
                if (!more && !again && SingleInstance.IsOpen) return;   // (an open copy shows its own window)
                PrepareWindow();
                PrepareStart(withPlace);
            });
        }

        /// <summary>Compiles a method of this program by its number.</summary>
        static bool Prepare(int method)
        {
            try
            {
                RuntimeHelpers.PrepareMethod(typeof(WarmUp).Module.ModuleHandle.GetRuntimeMethodHandleFromMetadataToken(0x06000000 | method));
                return true;
            }
            catch { return false; }   // compiled when it runs, as before
        }

        /// <summary>In the order given, each by the next core that is free.  More than four get in the way of the window's own
        /// thread.  Returns how many were compiled.</summary>
        static int OnSpareCores(int[] methods)
        {
            int next = -1, compiled = 0;
            Parallel.For(0, Math.Min(4, Environment.ProcessorCount - 2), _ =>
            {
                for (int i; (i = Interlocked.Increment(ref next)) < methods.Length;)
                    if (Prepare(methods[i])) Interlocked.Increment(ref compiled);
            });
            return compiled;
        }

        /// <summary>The numbers of the methods a list names (Build\Trim.cs wrote them): those any thread may compile, then those that
        /// wait for the window's thread.  A Debug build has no lists.</summary>
        internal static int[][] Listed(string list)
        {
            var parts = new[] { new int[0], new int[0] };
            using (var from = typeof(WarmUp).Assembly.GetManifestResourceStream(list))
            {
                if (from == null) return parts;
                int Next()
                {
                    int value = 0, shift = 0, part;
                    do
                    {
                        part = from.ReadByte();
                        value |= (part & 127) << shift;
                        shift += 7;
                    }
                    while (part > 127);
                    return value;
                }
                for (int p = 0; p < parts.Length; p++)
                {
                    parts[p] = new int[Next()];
                    for (int i = 0, method = 0; i < parts[p].Length; i++)
                    {
                        int step = Next();
                        parts[p][i] = method += (step & 1) == 0 ? step >> 1 : -(step >> 1);
                    }
                }
            }
            return parts;
        }

        /// <summary>The static constructor of a method's own class still runs when the method is compiled: such a class waits for the
        /// window's thread.</summary>
        internal static bool Free(MethodBase method) =>
            method.DeclaringType.TypeInitializer == null || (method.DeclaringType.Attributes & TypeAttributes.BeforeFieldInit) != 0;

        // The first visual waits about 50 ms while WPF's rendering system starts. Get that work under way while
        // the window's thread reads the settings and the look. The tier query creates a
        // dispatcher, so use a dedicated thread and shut its dispatcher down on exit:
        // after the first visual, or the system would stop with it and start once more.
        static void PrepareRendering(Action then)
        {
            if (Environment.ProcessorCount < 4) return;
            Task.Factory.StartNew(() =>
            {
                try
                {
                    try { _ = System.Windows.Media.RenderCapability.Tier; }
                    catch { } // Normal window creation remains the fallback.
                    then();
                }
                finally { Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
            }, TaskCreationOptions.LongRunning);
        }

        internal static void PrepareTransfer() => PrepareRendering(CompileTransfer);

        /// <summary>The same for the main window, once; to be told when that is up.</summary>
        internal static ManualResetEventSlim PrepareWindow()
        {
            var up = new ManualResetEventSlim();
            var before = Interlocked.CompareExchange(ref _up, up, null);
            if (before == null) PrepareRendering(up.Wait);
            return before ?? up;
        }
        static ManualResetEventSlim _up;

        static void CompileTransfer()
        {
            void Compile(Type type)
            {
                foreach (var method in Methods(type)) Prepare(method.MetadataToken);
            }
            foreach (var engine in new[] { typeof(Core.Copy.CopyPlan), typeof(Core.Copy.CopyRun),
                typeof(Core.Copy.CopyNative), typeof(Core.VolumeInfo), typeof(Core.AppData), typeof(CopyStatus),
                typeof(Core.Copy.CopyReadAhead) })
            {
                Compile(engine);
                foreach (var type in engine.GetNestedTypes(BindingFlags.NonPublic)) Compile(type);
            }
        }

        internal static void Start(Dispatcher dispatcher)
        {
            if (Started || AwaitingInteraction) return;
            _dispatcher = dispatcher;
            _clock = new Stopwatch();
            _work = Task.Delay(AfterMs).ContinueWith(_ =>
            {
                try
                {
                    // The list of what a start compiles (start.jit, App.OnStartup) ends with the start: it would otherwise
                    // take in all that is compiled here, and the next start would compile it all again, ahead of the window.
                    System.Runtime.ProfileOptimization.StartProfile(null);
#if TESTS
                    Cli.OpeningsList.Started();
#endif
                    // With a folder for such lists .NET no longer runs the static fields of a class while it compiles
                    // something that uses them: they may make WPF objects, which belong to the window's thread.
                    System.Runtime.ProfileOptimization.SetProfileRoot(AppDomain.CurrentDomain.BaseDirectory);
                    var listed = Listed("Openings");
                    Compile(listed[0], listed[1]);
                }
                catch { }   // normal first use compiles it
            }, TaskScheduler.Default);
            _work.ContinueWith(_ => _dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(Step)), TaskScheduler.Default);
        }

        /// <summary>A page is open: what its buttons, menus and lists run is compiled behind it, once.</summary>
        internal static void Behind(System.Windows.FrameworkElement page)
        {
            if (!Started || page == null || !_behind.Add(page.GetType())) return;
            var type = page.GetType();
            _work = Task.WhenAll(_work, Task.Delay(AfterMs)).ContinueWith(_ =>
            {
                try
                {
                    var methods = Core.Scanning.ScanWarmUp.WithNested(type).Concat(Tools(type)).SelectMany(Methods).ToLookup(Free, method => method.MetadataToken);
                    Compile(methods[true].ToArray(), methods[false].ToArray());
                }
                catch { }
            }, TaskScheduler.Default);
            _work.ContinueWith(_ => _dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(Step)), TaskScheduler.Default);
        }

        /// <summary>What a page works with, besides itself.</summary>
        static IEnumerable<Type> Tools(Type page)
        {
            var tools = page == typeof(Views.ExploreView) ? new[] { typeof(Views.SearchView), typeof(Core.NameSearch), typeof(Views.ItemMenu) }
                : page == typeof(Views.RenameView) ? new[] { typeof(Core.Rename.RenameList), typeof(Core.Rename.RenamePlan), typeof(Core.Rename.RenameRun), typeof(Views.FindFilesDialog) }
                : page == typeof(Views.CopyView) ? new[] { typeof(Core.Copy.CopyPlan), typeof(Core.Copy.CopyRun), typeof(Core.Organize.Organizer), typeof(Core.Organize.OrganizeRun), typeof(Controls.QueueList), typeof(Views.FindFilesDialog) }
                : page == typeof(Views.DeleteFilesView) ? new[] { typeof(Core.FastDelete), typeof(Core.ScannedDelete), typeof(Core.FileErasure), typeof(Controls.QueueList), typeof(Views.FindFilesDialog) }
                : page == typeof(Views.DuplicatesView) ? new[] { typeof(Core.Duplicates.DuplicateFinder), typeof(Core.Duplicates.ContentHash), typeof(Core.Duplicates.SimilarFolders) }
                : page == typeof(Views.CleanupView) ? new[] { typeof(Core.Cleanup.CleanupRunner) }
                : page == typeof(Views.RecoverView) ? new[] { typeof(Core.Recover.DeletedSearch), typeof(Core.Recover.DeletedFiles), typeof(Core.Recover.FreeSpace), typeof(Core.Recover.FileChecks) }
                : Type.EmptyTypes;
            return tools.SelectMany(Core.Scanning.ScanWarmUp.WithNested);
        }

        static void Compile(int[] free, int[] waiting)
        {
            // (on a PC without cores to spare everything waits for the window's thread)
            bool spare = Environment.ProcessorCount >= 4;
            lock (_here)
            {
                if (!spare) _here.AddRange(free);
                _here.AddRange(waiting);
            }
            if (spare) Compiled += OnSpareCores(free);
        }

        static void Step()
        {
            _clock.Start();
            var slice = Stopwatch.StartNew();
            try
            {
                while (true)
                {
                    int method;
                    lock (_here)
                    {
                        if (_taken == _here.Count) break;
                        method = _here[_taken++];
                    }
                    if (Prepare(method)) Compiled++;
                    if (slice.ElapsedMilliseconds < SliceMs) continue;
                    // Reposting without a break can starve native window messages (including
                    // accessibility requests) even at ApplicationIdle. Leave the queue empty regularly.
                    if (_clock.ElapsedMilliseconds >= _nextBreak)
                    {
                        _nextBreak = _clock.ElapsedMilliseconds + 16;
                        Task.Delay(1).ContinueWith(_ => _dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                            new Action(Step)), TaskScheduler.Default);
                    }
                    else _dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(Step));
                    return;
                }
                if (_work.IsCompleted) Finish();
            }
            finally
            {
                _clock.Stop();
#if TESTS
                LongestSliceMs = Math.Max(LongestSliceMs, slice.ElapsedMilliseconds);
#endif
            }
        }

        static void Finish()
        {
            bool first = !Done;
            Done = true;
            // Drop the cold compiler pages after the last slice.
            if (first && System.Windows.Application.Current?.MainWindow is MainWindow window &&
                !window.IsClosed && !AppState.I.IsScanning) window.TidyUpLater();
        }

#if TESTS
        /// <summary>The longest one slice held the window.</summary>
        internal static long LongestSliceMs { get; private set; }
#endif

        static IEnumerable<MethodBase> Methods(Type type) => Core.Scanning.ScanWarmUp.Methods(type);
    }
}
