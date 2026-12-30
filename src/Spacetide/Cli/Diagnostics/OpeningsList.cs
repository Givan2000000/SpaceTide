using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime;
using Spacetide.Core.Scanning;
using Spacetide.UI;

namespace Spacetide.Cli
{
    /// <summary>
    /// --reopen-test &lt;report&gt; --page-times --first-steps &lt;folder&gt; --record-openings &lt;Openings.txt&gt;: writes the list of
    /// methods that opening the pages and the first steps in them run, which the program compiles ahead
    /// (<see cref="WarmUp"/>).  .NET itself notes what it compiles meanwhile (ProfileOptimization) in a file of its own,
    /// which is read here.  What the list named before stays, as far as it is still there, so that a run from the Overview
    /// and one from a saved scan add up.
    /// </summary>
    static class OpeningsList
    {
        const string Notes = "openings.jit", MadeInBuild = "Spacetide.UI.TextBlocks";   // (Build\Trim.cs makes its methods, others in each build)

        /// <summary>With this variable set to a file, a start compiles nothing ahead and writes there what it ran, in the order it was
        /// needed: Starting.txt with a folder, Overview.txt with --reopen-test, once with a saved scan and once without.  What the
        /// file names before stays: delete it first to record afresh.</summary>
        const string Recording = "SPACETIDE_RECORD_START";
        internal static bool Records => Environment.GetEnvironmentVariable(Recording) != null;

        /// <summary>The program begins: from here on .NET notes what it compiles, when that is to be recorded.</summary>
        internal static bool Begins()
        {
            if (Records) Note("start.jit");
            return Records;
        }

        internal static void Started()
        {
            if (!(Environment.GetEnvironmentVariable(Recording) is string file)) return;
            const int most = 40;   // names in a line
            var lines = new List<(string Type, List<string> Names)>();
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (string line in File.Exists(file) ? File.ReadAllLines(file) : new string[0])
            {
                int colon = line.IndexOf(':');
                if (colon < 0) continue;
                lines.Add((line.Substring(0, colon), line.Substring(colon + 1).Split(' ').ToList()));
                foreach (string name in lines[lines.Count - 1].Names) known.Add("Spacetide." + line.Substring(0, colon + 1) + name);
            }
            foreach (var method in Read("start.jit"))
            {
                var type = method.DeclaringType;
                while (type.DeclaringType != null && IsMade(type)) type = type.DeclaringType;
                string name = Origin(method);
                if (type.FullName == MadeInBuild) continue;
                if (type.ContainsGenericParameters || name.Length == 0 || type.FullName.StartsWith("Spacetide.Cli", StringComparison.Ordinal) ||
                    !type.FullName.StartsWith("Spacetide.", StringComparison.Ordinal) || !known.Add(type.FullName + ":" + name)) continue;
                string of = type.FullName.Substring("Spacetide.".Length);
                var line = lines.FindLast(l => l.Type == of).Names;
                if (line == null || line.Count == most) lines.Add((of, line = new List<string>()));
                line.Add(name);
            }
            File.WriteAllText(file, string.Join("\n", lines.Select(l => l.Type + ":" + string.Join(" ", l.Names))) + "\n");
        }

        internal static void Begin() => Note(Notes);

        /// <summary>--fixtures: the lists still speak of this program, and the numbers the build wrote for them are those of these methods.
        /// A name that is gone costs nothing but the time it was there to save, so a few may be; with more, record the list again.</summary>
        internal static void Check(Action<bool, string> check)
        {
            Check(check, "Openings", "opening the pages");
            Check(check, "Starting", "a start with a folder");
            Check(check, "Overview", "a start on the Overview");
        }

        static void Check(Action<bool, string> check, string list, string what)
        {
            var methods = Methods(list).ToArray();
            var there = new HashSet<string>(methods.Select(m =>
            {
                var type = m.DeclaringType;
                while (type.DeclaringType != null && IsMade(type)) type = type.DeclaringType;
                return type.FullName.Substring("Spacetide.".Length) + ":" + Origin(m);
            }));
            var named = Listed(list).Where(line => line.Length > 0).SelectMany(line => line.Substring(line.IndexOf(':') + 1).Split(' ').Select(method => line.Substring(0, line.IndexOf(':') + 1) + method)).ToArray();
            var gone = named.Where(name => !there.Contains(name)).ToArray();
            check(named.Length > 1000 && gone.Length * 12 < named.Length,
                $"what {what} runs is known by its names ({named.Length - gone.Length} of {named.Length}{(gone.Length == 0 ? "" : "; gone: " + string.Join(", ", gone.Take(5)))})");
            var parts = methods.ToLookup(WarmUp.Free, method => method.MetadataToken & 0xFFFFFF);
            var numbers = WarmUp.Listed(list);
            var other = new HashSet<int>(numbers[0].Concat(numbers[1]));
            other.SymmetricExceptWith(parts[true].Concat(parts[false]));
            check(new HashSet<int>(numbers[0]).SetEquals(parts[true]) && new HashSet<int>(numbers[1]).SetEquals(parts[false]),
                $"what {what} runs has the numbers of these methods ({numbers[0].Length} and {numbers[1].Length} that wait for the window's thread; by name {parts[true].Count()} and {parts[false].Count()}" +
                $"{string.Concat(other.Take(12).Select(number => typeof(OpeningsList).Module.ResolveMethod(0x06000000 | number)).Select(method => ", " + method.DeclaringType + ":" + method.Name))})");
        }

        internal static void End(string file)
        {
            Note(null);
            var module = typeof(OpeningsList).Module;
            // of the start itself only the pages: the rest is compiled in every start
            var used = Read(Notes).Concat(Read("start.jit").Where(m => m.DeclaringType.FullName.StartsWith("Spacetide.UI.Views.", StringComparison.Ordinal) ||
                m.DeclaringType.FullName.StartsWith("Spacetide.UI.Controls.", StringComparison.Ordinal)));
            var names = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            void Add(string type, string method)
            {
                if (method.Length == 0 || type == MadeInBuild || method == "PageTimes" || method == "FirstSteps" || type.StartsWith("Spacetide.Cli", StringComparison.Ordinal) || !type.StartsWith("Spacetide.", StringComparison.Ordinal)) return;
                type = type.Substring("Spacetide.".Length);
                if (!names.TryGetValue(type, out var of)) names[type] = of = new SortedSet<string>(StringComparer.Ordinal);
                of.Add(method);
            }
            foreach (var method in used.Concat(Methods("Openings")))
            {
                var type = method.DeclaringType;
                while (type.DeclaringType != null && IsMade(type)) type = type.DeclaringType;
                if (!type.ContainsGenericParameters) Add(type.FullName, Origin(method));
            }
            File.WriteAllText(file, string.Join("\n", names.Select(n => n.Key + ":" + string.Join(" ", n.Value))) + "\n");
        }

        /// <summary>The methods a list names: a class a line, then the names of its methods. What .NET makes of a
        /// method's lambdas and waits has no lasting name of its own: it goes with the method.</summary>
        static IEnumerable<MethodBase> Methods(string list)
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
                var type = typeof(OpeningsList).Assembly.GetType("Spacetide." + name, throwOnError: false);
                return (type == null || type.ContainsGenericParameters ? Enumerable.Empty<MethodBase>() : ScanWarmUp.Methods(type).Concat(Made(type))).ToLookup(Origin);
            })).Value;
            return line.Substring(colon + 1).Split(' ').SelectMany(method => of[method]);
        }

        static string[] Listed(string list) => Core.TextPack.Rows(list + ".names");

        /// <summary>The classes .NET made for this one's lambdas and waits.</summary>
        static IEnumerable<MethodBase> Made(Type type) => type.GetNestedTypes(BindingFlags.NonPublic).Where(t => IsMade(t) && !t.ContainsGenericParameters)
            .SelectMany(made => ScanWarmUp.Methods(made).Concat(Made(made)));

        /// <summary>Whether .NET made this class and not a person: &lt;&gt;c, &lt;Open&gt;d__7.  In the build that people run (Build\Trim.cs)
        /// &gt;Open, 2&gt;Open or c12_0, or named like the method it was made for, which no class of a person's can be.</summary>
        static bool IsMade(Type type) => type.Name[0] == '<' || type.IsNested && (type.Name.IndexOf('>') >= 0 || type.Name.Length > 1 && type.Name[0] == 'c' && char.IsDigit(type.Name[1]) ||
            type.DeclaringType.GetMember(type.Name, MemberTypes.Method, BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Length > 0);

        /// <summary>The method a person wrote that this one is, or is a part of.</summary>
        static string Origin(MethodBase method)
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
                return rest == "ctor" || rest == "cctor" ? "." + rest : rest.Length == 0 ? null : rest;   // (IEnumerable<Run>.GetEnumerator names none)
            }
            string of = Named(method.Name);
            var type = method.DeclaringType;
            bool isMade = IsMade(type);
            for (var made = type; of == null && made != null && IsMade(made); made = made.DeclaringType)
                of = Named(made.Name) ?? (made.Name[0] == '<' || made.Name.Length > 1 && made.Name[0] == 'c' && char.IsDigit(made.Name[1]) ? null : made.Name);
            return of ?? (isMade ? "" : method.Name);
        }

        static void Note(string file)
        {
            ProfileOptimization.StartProfile(null);
            if (file == null) return;
            ProfileOptimization.SetProfileRoot(Core.AppData.Dir);
            ProfileOptimization.StartProfile(file);
        }

        /// <summary>The methods of this program in such a file: records with their kind and length first, 2 for a module
        /// (its name after 40 bytes) and 3 for methods, four bytes each with the module's number and the method's.</summary>
        static IEnumerable<MethodBase> Read(string name)
        {
            byte[] data = File.ReadAllBytes(Path.Combine(Core.AppData.Dir, name));
            var here = typeof(OpeningsList).Module;
            int own = -1, modules = 0;
            for (int at = 0, length; at + 4 <= data.Length; at += length)
            {
                int head = BitConverter.ToInt32(data, at), kind = head >> 24;
                length = Math.Max(4, head & 0xFFFFFF);
                if (kind == 2)
                {
                    string module = System.Text.Encoding.ASCII.GetString(data, at + 40, BitConverter.ToUInt16(data, at + 38));
                    if (module == here.Assembly.GetName().Name) own = modules;
                    modules++;
                }
                else if (kind == 3)
                    for (int i = at + 4; i < at + length; i += 4)
                    {
                        int method = BitConverter.ToInt32(data, i);
                        if (method >> 24 != own || (method >> 16 & 0xFF) != 0x40) continue;
                        MethodBase found = null;
                        try { found = here.ResolveMethod(0x06000000 | method & 0xFFFF); } catch { }
                        if (found?.DeclaringType != null) yield return found;
                    }
            }
        }
    }
}
