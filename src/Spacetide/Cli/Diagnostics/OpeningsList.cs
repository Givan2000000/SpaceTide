using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime;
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
        const string Notes = "openings.jit";

        /// <summary>With this variable set to a file, a start with a folder compiles nothing ahead and writes there what it ran:
        /// Starting.txt, in the order it was needed.</summary>
        internal const string Recording = "SPACETIDE_RECORD_START";

        internal static void Started()
        {
            if (!(Environment.GetEnvironmentVariable(Recording) is string file)) return;
            const int most = 40;   // names in a line: each is one core's work at a time
            var lines = new List<(string Type, List<string> Names)>();
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var method in Read("start.jit"))
            {
                var type = method.DeclaringType;
                while (type.DeclaringType != null && WarmUp.IsMade(type)) type = type.DeclaringType;
                string name = WarmUp.Origin(method);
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

        /// <summary>--fixtures: the list still speaks of this program.  A name that is gone costs nothing but the time it was there
        /// to save, so a few may be; with more, record the list again.</summary>
        internal static void Check(Action<bool, string> check)
        {
            Check(check, "Openings", "opening the pages");
            Check(check, "Starting", "a start");
        }

        static void Check(Action<bool, string> check, string list, string what)
        {
            var there = new HashSet<string>(WarmUp.Openings(list).Select(m =>
            {
                var type = m.DeclaringType;
                while (type.DeclaringType != null && WarmUp.IsMade(type)) type = type.DeclaringType;
                return type.FullName.Substring("Spacetide.".Length) + ":" + WarmUp.Origin(m);
            }));
            var named = WarmUp.Listed(list).Where(line => line.Length > 0).SelectMany(line => line.Substring(line.IndexOf(':') + 1).Split(' ').Select(method => line.Substring(0, line.IndexOf(':') + 1) + method)).ToArray();
            var gone = named.Where(name => !there.Contains(name)).ToArray();
            check(named.Length > 1000 && gone.Length * 12 < named.Length,
                $"what {what} runs is known by its names ({named.Length - gone.Length} of {named.Length}{(gone.Length == 0 ? "" : "; gone: " + string.Join(", ", gone.Take(5)))})");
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
                if (method.Length == 0 || method == "PageTimes" || method == "FirstSteps" || type.StartsWith("Spacetide.Cli", StringComparison.Ordinal) || !type.StartsWith("Spacetide.", StringComparison.Ordinal)) return;
                type = type.Substring("Spacetide.".Length);
                if (!names.TryGetValue(type, out var of)) names[type] = of = new SortedSet<string>(StringComparer.Ordinal);
                of.Add(method);
            }
            foreach (var method in used.Concat(WarmUp.Openings()))
            {
                var type = method.DeclaringType;
                while (type.DeclaringType != null && WarmUp.IsMade(type)) type = type.DeclaringType;
                if (!type.ContainsGenericParameters) Add(type.FullName, WarmUp.Origin(method));
            }
            File.WriteAllText(file, string.Join("\n", names.Select(n => n.Key + ":" + string.Join(" ", n.Value))) + "\n");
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
