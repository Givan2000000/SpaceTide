using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Scanning
{
    /// <summary>
    /// .NET compiles a method when it first runs, so the first Fast scan in a process compiled its code on the way: on a
    /// drive of two million records a fifth of the scan's own work.  So the first Fast scan, as it starts, has its code
    /// compiled on spare cores while it opens the drive and reads it.  A standard scan lists folders on eight threads from
    /// its first moment: compiling beside them slowed a small folder's listing more than its tree gained, so it compiles
    /// its code on the way, as before.
    /// </summary>
    static class ScanWarmUp
    {
#if NATIVE_PASTE
        internal static void Start() { }   // compiled ahead of time
#else
        /// <summary>A Fast scan's code in the order compiled: what it runs last first (the tree, its order and its totals),
        /// and last the builder its readers fill, as they compile that themselves at once.</summary>
        static readonly Type[] Types = { typeof(FileTree), typeof(CompactLongs), typeof(CompactFlags), typeof(CompactLengths),
            typeof(CompactFileIds), typeof(DirIndex), typeof(DirIntMap), typeof(ParallelSort), typeof(NativeArena),
            typeof(NativeArenaLayout), typeof(IgnoredPaths), typeof(NtfsMftScanner), typeof(MftState), typeof(LiveRecords),
            typeof(UsnJournal), typeof(TreeBuilder) };
        static Task _compiling;

        /// <summary>A Fast scan starts: its code is compiled on spare cores, unless that is done or under way.</summary>
        internal static void Start()
        {
            if (Environment.ProcessorCount < 4) return;
            lock (Types) _compiling ??= Task.Run(Compile);
        }

        /// <summary>In the order given, each method as soon as it is found.</summary>
        static void Compile()
        {
            try
            {
                var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount - 2) };
                Parallel.ForEach(Types.SelectMany(WithNested).SelectMany(Methods), options, method =>
                {
                    try { RuntimeHelpers.PrepareMethod(method.MethodHandle); }
                    catch { } // compiled when it first runs, as before
                });
            }
            catch { } // the same
        }

        internal static IEnumerable<Type> WithNested(Type type) =>
            new[] { type }.Concat(type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).SelectMany(WithNested));

        /// <summary>The methods of a type that can be compiled ahead: no abstract or generic ones, and no calls into Windows
        /// (which would load their DLLs).</summary>
        internal static IEnumerable<MethodBase> Methods(Type type)
        {
            const BindingFlags declared = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static |
                                          BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var method in type.GetConstructors(declared).Cast<MethodBase>().Concat(type.GetMethods(declared)))
                if (!method.IsAbstract && !method.ContainsGenericParameters &&
                    (method.Attributes & MethodAttributes.PinvokeImpl) == 0 &&
                    (method.GetMethodImplementationFlags() & (MethodImplAttributes.InternalCall | MethodImplAttributes.Runtime)) == 0)
                    yield return method;
        }
#endif
    }
}
