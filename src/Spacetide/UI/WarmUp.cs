using System;
using System.Collections.Concurrent;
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
    /// </summary>
    static class WarmUp
    {
        const int SliceMs = 4;
        /// <summary>The start's last steps (a toast, the overlay going, the check for changes) are done first.</summary>
        const int AfterMs = 250;
        static readonly HashSet<Type> _behind = new HashSet<Type>();
        static Task _work = Task.CompletedTask;
        static readonly Queue<MethodBase> _here = new Queue<MethodBase>();     // to be compiled on the window's thread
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
        /// What a start runs until its list is there, compiled on spare cores from the moment this is the copy that stays:
        /// Starting.txt names it in the order it is needed.  start.jit does the same from the second start on, with one core.
        /// More than four get in the way of the window's own thread.  To be called once .NET has a folder for such lists (see Start).
        /// </summary>
        internal static void PrepareStart()
        {
            if (Environment.ProcessorCount < 4) return;
            Task.Run(() => RuntimeHelpers.RunClassConstructor(typeof(Core.Safety).TypeHandle));   // (it looks up many folders)
            Task.Run(() =>
            {
                try
                {
                    var known = new ConcurrentDictionary<string, Lazy<ILookup<string, MethodBase>>>();
                    Parallel.ForEach(Partitioner.Create(Listed("Starting"), EnumerablePartitionerOptions.NoBuffering),
                        new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount - 2) }, line =>
                        {
                            foreach (var method in Named(line, known))
                                if (Free(method)) Prepare(method);
                        });
                }
                catch { }   // compiled when it runs
            });
        }

        static bool Prepare(MethodBase method)
        {
            try
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
                return true;
            }
            catch { return false; }   // compiled when it runs, as before
        }

        /// <summary>The static constructor of a method's own class still runs when the method is compiled: such a class waits for the
        /// window's thread.</summary>
        static bool Free(MethodBase method) =>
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

        /// <summary>The same for the main window; to be told when that is up.</summary>
        internal static ManualResetEventSlim PrepareWindow()
        {
            var up = new ManualResetEventSlim();
            PrepareRendering(up.Wait);
            return up;
        }

        static void CompileTransfer()
        {
            void Compile(Type type)
            {
                foreach (var method in Methods(type)) Prepare(method);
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
                    // With a folder for such lists .NET no longer runs the static fields of a class while it compiles
                    // something that uses them: they may make WPF objects, which belong to the window's thread.
                    System.Runtime.ProfileOptimization.SetProfileRoot(AppDomain.CurrentDomain.BaseDirectory);
                    Compile(Openings());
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
                try { Compile(Core.Scanning.ScanWarmUp.WithNested(type).Concat(Tools(type)).SelectMany(Methods)); }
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

        static void Compile(IEnumerable<MethodBase> methods)
        {
            // (on a PC without cores to spare everything waits for the window's thread)
            var all = methods.ToLookup(method => Environment.ProcessorCount >= 4 && Free(method));
            lock (_here) foreach (var method in all[false]) _here.Enqueue(method);
            int compiled = 0;
            Parallel.ForEach(all[true], new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount - 2)) }, method =>
            {
                if (Prepare(method)) Interlocked.Increment(ref compiled);
            });
            Compiled += compiled;
        }

        static void Step()
        {
            _clock.Start();
            var slice = Stopwatch.StartNew();
            try
            {
                while (true)
                {
                    MethodBase method;
                    lock (_here)
                    {
                        if (_here.Count == 0) break;
                        method = _here.Dequeue();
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

        /// <summary>The methods Openings.txt names: a class a line, then the names of its methods. What .NET makes of a
        /// method's lambdas and waits has no lasting name of its own: it goes with the method.</summary>
        internal static IEnumerable<MethodBase> Openings(string list = "Openings")
        {
            var known = new ConcurrentDictionary<string, Lazy<ILookup<string, MethodBase>>>();
            return Listed(list).SelectMany(line => Named(line, known));
        }

        /// <summary>The methods one line names.  A class with many has several lines in Starting.txt: it is looked through once.</summary>
        static IEnumerable<MethodBase> Named(string line, ConcurrentDictionary<string, Lazy<ILookup<string, MethodBase>>> known)
        {
            int colon = line.IndexOf(':');
            if (colon < 0) return Enumerable.Empty<MethodBase>();
            var of = known.GetOrAdd(line.Substring(0, colon), name => new Lazy<ILookup<string, MethodBase>>(() =>
            {
                var type = typeof(WarmUp).Assembly.GetType("Spacetide." + name, throwOnError: false);
                return (type == null || type.ContainsGenericParameters ? Enumerable.Empty<MethodBase>() : Methods(type).Concat(Made(type))).ToLookup(Origin);
            })).Value;
            return line.Substring(colon + 1).Split(' ').SelectMany(method => of[method]);
        }

        internal static string[] Listed(string list = "Openings")
        {
            using var pack = typeof(WarmUp).Assembly.GetManifestResourceStream(list);
            return Core.TextPack.Read(pack).Split('\n');
        }

        /// <summary>The classes .NET made for this one's lambdas and waits.</summary>
        static IEnumerable<MethodBase> Made(Type type) => type.GetNestedTypes(BindingFlags.NonPublic).Where(t => IsMade(t) && !t.ContainsGenericParameters)
            .SelectMany(made => Methods(made).Concat(Made(made)));

        /// <summary>Whether .NET made this class and not a person: &lt;&gt;c, &lt;Open&gt;d__7.  In the build that people run (Build\Trim.cs)
        /// &gt;Open, 2&gt;Open or c12_0, or named like the method it was made for, which no class of a person's can be.</summary>
        internal static bool IsMade(Type type) => type.Name[0] == '<' || type.IsNested && (type.Name.IndexOf('>') >= 0 || type.Name.Length > 1 && type.Name[0] == 'c' && char.IsDigit(type.Name[1]) ||
            type.DeclaringType.GetMember(type.Name, MemberTypes.Method, BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Length > 0);

        /// <summary>The method a person wrote that this one is, or is a part of.</summary>
        internal static string Origin(MethodBase method)
        {
            // <Open>b__3_0, <Open>d__7, <<Open>b__3_0>d; the class that holds lambdas is <>c and names none
            string Named(string name)
            {
                string rest = name.TrimStart('<');
                if (rest.Length < name.Length) return rest.IndexOf('>') is int end && end > 0 ? rest.Substring(0, end) : null;
                // >Open, 2>Open, >Open.Ask; >ctor in a constructor
                int mark = name.IndexOf('>');
                if (mark < 0) return null;
                rest = name.Substring(mark + 1).Split('.')[0];
                return rest == "ctor" || rest == "cctor" ? "." + rest : rest;
            }
            string of = Named(method.Name);
            var type = method.DeclaringType;
            bool isMade = IsMade(type);
            for (var made = type; of == null && made != null && IsMade(made); made = made.DeclaringType)
                of = Named(made.Name) ?? (made.Name[0] == '<' || made.Name.Length > 1 && made.Name[0] == 'c' && char.IsDigit(made.Name[1]) ? null : made.Name);
            return of ?? (isMade ? "" : method.Name);
        }

        static IEnumerable<MethodBase> Methods(Type type) => Core.Scanning.ScanWarmUp.Methods(type);
    }
}
