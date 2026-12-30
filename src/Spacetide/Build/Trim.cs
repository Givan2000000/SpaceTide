using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;

/// <summary>
/// A step of the build (Trim.targets): writes the compiled program anew without what no run reads, and with what is left stored in
/// less room.
///
/// Left out: the names of parameters, marks such as CompilerGenerated on what the compiler made, constants (their value stands
/// where they are used), the lists of properties and events, except those a page or a text of the program names, and the methods
/// nothing reaches.
/// Stored in less room: the numbers signatures give the types of Windows and .NET, the longer texts (Packed, read by UI\Texts.cs), the pages (UI\PackedPages.cs), names of fields, the names the
/// compiler gave to lambdas and the types it made, methods with the same code, and numeric constants.
/// Less to do for .NET: a property that only reads or writes a field is read and written where it is used, and what a start and the pages
/// run is listed by the numbers of the methods (UI\WarmUp.cs).
///
/// What a method does stays as it was, and so do the names of methods and types, which a crash report lists. Of the compiler's own
/// names, "&lt;Save&gt;b__12_3" reads "&gt;Save" there: a lambda in Save.
/// The tables and the code are those of ECMA-335, partitions II and III.
/// </summary>
public class TrimSpaceTide : Microsoft.Build.Utilities.Task
{
    public string Program { get; set; }
    /// <summary>The English texts in the order they were packed with their translations (Languages\Pack.cs), a line each.</summary>
    public string Texts { get; set; }
    /// <summary>The developer copy names fields in what it reports.</summary>
    public bool KeepFieldNames { get; set; }
    /// <summary>What a start and opening the pages run (UI\Starting.txt, UI\Overview.txt, UI\Openings.txt).</summary>
    public Microsoft.Build.Framework.ITaskItem[] Lists { get; set; }

    public override bool Execute()
    {
        byte[] program = File.ReadAllBytes(Program);
        var trimmer = new Trimmer(program);
        if (trimmer.IsTrimmed) return true;
        var texts = File.ReadAllLines(Texts).ToList();
        var lists = Lists.ToDictionary(list => Path.GetFileNameWithoutExtension(list.ItemSpec), list => File.ReadAllLines(list.ItemSpec));
        byte[] trimmed = trimmer.Trim(texts, lists, KeepFieldNames);
        File.WriteAllBytes(Program, trimmed);
        Log.LogMessage(Microsoft.Build.Framework.MessageImportance.High, "  Trimmed {0:N0} bytes, {1:N0} left", program.Length - trimmed.Length, trimmed.Length);
        return true;
    }

    sealed class Trimmer
    {
        static readonly HashSet<string> Marks = new HashSet<string>(new[]
        {
            "CompilerGenerated", "DebuggerHidden", "DebuggerNonUserCode", "DebuggerStepThrough", "DebuggerBrowsable", "GeneratedCode", "EditorBrowsable",
            "AsyncStateMachine", "IteratorStateMachine", "TupleElementNames", "Extension", "IsReadOnly", "ParamArray"
        }.Select(name => name + "Attribute"));

        const int TypeRef = 1, Type = 2, Field = 4, Method = 6, Param = 8, MemberRef = 10, Mark = 12, Signature = 17, EventMap = 18, Event = 20, PropertyMap = 21,
            Property = 23, Accessor = 24, MethodImpl = 25, MadeType = 27, FieldAddress = 29, Resource = 40, Nested = 41, TypeParameter = 42, MadeMethod = 43, Limit = 44;
        const int InOrOut = 3, Marshalled = 0x2000;   // what calls into Windows read of a parameter
        const int Literal = 0x40;                     // a constant
        internal const int Worth = 16;  // shorter texts can occur in loops over files, so only pack selected ones

        // The columns of each table: 2 or 4 bytes, s a name, g a GUID, b a blob, #n a row of table n, and a letter for a row of one of several tables.
        static readonly Dictionary<int, string> Layout = new Dictionary<int, string>
        {
            { 0, "2 s g g g" }, { 1, "R s s" }, { 2, "4 s s T #4 #6" }, { 4, "2 s b" }, { 6, "4 2 2 s b #8" }, { 8, "2 2 s" }, { 9, "#2 T" },
            { 10, "P s b" }, { 11, "2 C b" }, { 12, "A K b" }, { 13, "F b" }, { 14, "2 D b" }, { 15, "2 4 #2" }, { 16, "4 #4" }, { 17, "b" },
            { 18, "#2 #20" }, { 20, "2 s T" }, { 21, "#2 #23" }, { 23, "2 s b" }, { 24, "2 #6 S" }, { 25, "#2 M M" }, { 26, "s" }, { 27, "b" },
            { 28, "2 W s #26" }, { 29, "4 #4" }, { 32, "4 2 2 2 2 4 b s s" }, { 35, "2 2 2 2 4 b s s b" }, { 40, "4 4 s I" }, { 41, "#2 #2" },
            { 42, "2 2 G s" }, { 43, "M b" }, { 44, "#42 T" }
        };

        static readonly Dictionary<char, int[]> Several = new Dictionary<char, int[]>
        {
            { 'T', new[] { 2, 1, 27 } }, { 'C', new[] { 4, 8, 23 } }, { 'F', new[] { 4, 8 } }, { 'D', new[] { 2, 6, 32 } }, { 'P', new[] { 2, 1, 26, 6, 27 } },
            { 'S', new[] { 20, 23 } }, { 'M', new[] { 6, 10 } }, { 'W', new[] { 4, 6 } }, { 'I', new[] { 38, 35, 39 } }, { 'K', new[] { -1, -1, 6, 10, -1 } },
            { 'R', new[] { 0, 26, 35, 1 } }, { 'G', new[] { 2, 6 } },
            { 'A', new[] { 6, 4, 1, 2, 8, 9, 10, 0, 14, 23, 20, 17, 26, 27, 32, 35, 38, 39, 40, 42, 44, 43 } }
        };

        readonly byte[] _file;
        readonly int _optional, _sections, _sectionCount, _clr, _root;
        readonly Dictionary<string, ArraySegment<byte>> _streams = new Dictionary<string, ArraySegment<byte>>();
        readonly List<uint[]>[] _rows = new List<uint[]>[64];
        readonly List<string> _newNames = new List<string>();   // (a name with this bit set is one of these, not a place in the file)
        const uint New = 0x40000000;
        readonly List<byte[]> _newBlobs = new List<byte[]>();   // (the same for what is in the blob heap)
        readonly Dictionary<uint, Code> _code = new Dictionary<uint, Code>();
        readonly List<KeyValuePair<string, byte[]>> _resources = new List<KeyValuePair<string, byte[]>>();
        byte[] _texts;

        internal Trimmer(byte[] file)
        {
            _file = file;
            int header = Get4(0x3C);
            _sectionCount = Get2(header + 6);
            _optional = header + 24;
            _sections = _optional + Get2(header + 20);
            if (Get2(_optional) != 0x10B) throw new InvalidDataException("Expected a program for any processor.");
            _clr = At(Get4(Directory(14)));
            _root = At(Get4(_clr + 8));
            ReadTables();
            int resources = At(Get4(_clr + 24));
            foreach (var row in _rows[Resource])
                _resources.Add(new KeyValuePair<string, byte[]>(Name(row[2]), Part(resources + (int)row[0] + 4, Get4(resources + (int)row[0]))));
        }

        internal byte[] File { get { return _file; } }
        internal bool IsTrimmed { get { return _resources.Any(resource => resource.Key == "Texts"); } }

        internal byte[] Trim(List<string> texts, Dictionary<string, string[]> lists, bool keepFieldNames)
        {
            foreach (var method in _rows[Method])
                if (method[0] != 0 && !_code.ContainsKey(method[0])) _code.Add(method[0], new Code(this, At((int)method[0])));
            var origins = Origins();   // (by the names they have in the source)

            // what a page or a text of the program names is found by its name, and keeps it
            string named = string.Join("\n", _code.Values.SelectMany(code => code.Texts(this)).Distinct()) + "\n" +
                Encoding.GetEncoding(28591).GetString(_resources.Single(resource => resource.Key.EndsWith(".g.resources")).Value);
            // (most names are known to be absent by three letters of theirs that never stand together)
            Func<string, int, int> three = (text, i) => (text[i] & 0xFF) << 16 | (text[i + 1] & 0xFF) << 8 | text[i + 2] & 0xFF;
            var together = new System.Collections.BitArray(1 << 24);
            for (int i = 2; i < named.Length; i++) together[three(named, i - 2)] = true;
            Func<string, bool> isNamed = name =>
            {
                for (int i = 2; i < name.Length; i++) if (!together[three(name, i - 2)]) return false;
                return named.IndexOf(name, StringComparison.Ordinal) >= 0;
            };
            var enums = new HashSet<int>();
            for (int type = 0; type < _rows[Type].Count; type++)
                if ((_rows[Type][type][3] & 3) == 1 && Name(_rows[TypeRef][(int)(_rows[Type][type][3] >> 2) - 1][1]) == "Enum") enums.UnionWith(Members(Type, type, 4, Field));

            ReadDirectly();
            DropUnreached(isNamed);
            // parameters: those with a flag that calls into Windows need stay
            Drop(Param, row => (_rows[Param][row][0] & (InOrOut | Marshalled)) == 0);
            _rows[Mark].RemoveAll(row => Marks.Contains(MarkName(row[1])));
            Drop(Property, row => !isNamed(Name(_rows[Property][row][1])) && Name(_rows[Property][row][1]) != "Item");
            Drop(Event, row => !isNamed(Name(_rows[Event][row][1])));
            // A type left with none of them no longer needs a range in the map.
            _rows[PropertyMap] = _rows[PropertyMap].Where((map, i) => Members(PropertyMap, i, 1, Property).Any()).ToList();
            _rows[EventMap] = _rows[EventMap].Where((map, i) => Members(EventMap, i, 1, Event).Any()).ToList();
            RenameMade();
            if (!keepFieldNames) RenameFields(field => enums.Contains(field) || isNamed(Name(_rows[Field][field][1])));
            uint[] fields = Drop(Field, field => (_rows[Field][field][0] & Literal) != 0 && !enums.Contains(field));
            foreach (var code in _code.Values)
            {
                code.Each(Field, row => fields[row]);
                code.Shorten();
            }
            PackTexts(texts);
            ShortLocals();
            NumberTypes();
            for (int i = 0; i < _resources.Count; i++)
                if (_resources[i].Key.EndsWith(".g.resources")) _resources[i] = new KeyValuePair<string, byte[]>(_resources[i].Key, Pages(_resources[i].Value));
            foreach (var list in lists)
            {
                _rows[Resource].Add(new uint[] { 0, _rows[Resource][0][1], Named(list.Key), 0 });
                _resources.Add(new KeyValuePair<string, byte[]>(list.Key, Numbers(list.Value, origins)));
            }
            return Assemble();
        }

        /// <summary>The rows of another table that belong to a row: from the one it names to the one the next row names.</summary>
        IEnumerable<int> Members(int table, int row, int column, int other)
        {
            int first = (int)_rows[table][row][column] - 1, end = row + 1 < _rows[table].Count ? (int)_rows[table][row + 1][column] - 1 : _rows[other].Count;
            return Enumerable.Range(first, end - first);
        }

        // The tables looked up by halving, and the column they are in order of. Of these only a type parameter is named by number too.
        static readonly Dictionary<int, int> InOrder = new Dictionary<int, int> { { 11, 1 }, { Mark, 0 }, { 13, 0 }, { 14, 1 }, { Accessor, 2 }, { 28, 1 }, { TypeParameter, 2 } };

        void Sort(int table, int column)
        {
            int key;
            if (!InOrder.TryGetValue(table, out key) || key != column) return;
            var before = _rows[table];
            _rows[table] = before.OrderBy(row => row[column]).ToList();
            if (table != TypeParameter || before.SequenceEqual(_rows[table])) return;
            foreach (var row in _rows[Limit]) row[0] = (uint)_rows[table].IndexOf(before[(int)row[0] - 1]) + 1;
            _rows[Limit] = _rows[Limit].OrderBy(row => row[0]).ToList();
            uint tag = (uint)Array.IndexOf(Several['A'], TypeParameter);
            foreach (var row in _rows[Mark].Where(row => (row[0] & 31) == tag)) row[0] = (uint)_rows[table].IndexOf(before[(int)(row[0] >> 5) - 1]) + 1 << 5 | tag;
            Sort(Mark, 0);
        }

        /// <summary>Takes rows out of a table, and out of the others what was said about them. Returns the new number of each row.</summary>
        uint[] Drop(int dropped, Func<int, bool> goes)
        {
            var place = new uint[_rows[dropped].Count + 2];
            var kept = new List<uint[]>();
            for (int i = 0; i < _rows[dropped].Count; i++)
            {
                place[i + 1] = (uint)kept.Count + 1;
                if (goes(i)) _rows[dropped][i] = null; else kept.Add(_rows[dropped][i]);
            }
            place[place.Length - 1] = (uint)kept.Count + 1;
            foreach (var pair in Layout.Where(pair => _rows[pair.Key] != null && pair.Key != dropped))
            {
                var columns = pair.Value.Split(' ');
                for (int c = 0; c < columns.Length; c++)
                {
                    int column = c, tag, bits, mask;
                    if (columns[c] == "#" + dropped)
                    {
                        foreach (var row in _rows[pair.Key]) row[column] = place[row[column]];
                        continue;
                    }
                    int[] tables;
                    if (!Several.TryGetValue(columns[c][0], out tables) || (tag = Array.IndexOf(tables, dropped)) < 0) continue;
                    bits = Bits(tables);
                    mask = (1 << bits) - 1;
                    _rows[pair.Key].RemoveAll(row => (row[column] & mask) == tag && _rows[dropped][(int)(row[column] >> bits) - 1] == null);
                    foreach (var row in _rows[pair.Key].Where(row => (row[column] & mask) == tag)) row[column] = place[row[column] >> bits] << bits | (uint)tag;
                    Sort(pair.Key, column);
                }
            }
            _rows[dropped] = kept;
            return place;
        }

        // ---- methods nothing reaches

        /// <summary>Leaves out the methods no code gets to: the half of an event that takes a handler off again where none ever is, and
        /// what only the tests use. What the runtime or a page can call without the code naming it stays: virtual methods, constructors,
        /// and all that a page or a text of the program names.</summary>
        void DropUnreached(Func<string, bool> isNamed)
        {
            var methods = _rows[Method];
            var reached = new bool[methods.Count];
            var next = new Queue<int>();
            Action<int> reach = method => { if (!reached[method]) { reached[method] = true; next.Enqueue(method); } };
            // a type with type parameters is named by a signature, and its methods by their names in it
            var open = Open();
            var inOpen = open.SelectMany(type => Members(Type, type, 5, Method)).ToLookup(method => Name(methods[method][3]));
            Action<uint> follow = token =>
            {
                int row = (int)(token & 0xFFFFFF) - 1;
                if (token >> 24 == MadeMethod)
                {
                    uint made = _rows[MadeMethod][row][0];
                    token = (made & 1) == 0 ? Method : (uint)MemberRef;
                    row = (int)(made >> 1) - 1;
                }
                else token >>= 24;
                if (token == Method) reach(row);
                else if (token == MemberRef) foreach (int method in inOpen[Name(_rows[MemberRef][row][1])]) reach(method);
            };
            for (int type = 0; type < _rows[Type].Count; type++)
            {
                string owner = Name(_rows[Type][type][1]);
                bool stays = owner == "Hosted" || owner == "Words" || owner == "Texts";   // (started by the launcher, or what PackTexts calls)
                foreach (int method in Members(Type, type, 5, Method))
                {
                    string name = Name(methods[method][3]);
                    if (stays || (methods[method][2] & Virtual) != 0 || name == ".cctor" || name == ".ctor" || isNamed(name) ||
                        (name.StartsWith("Get") || name.StartsWith("Set")) && isNamed(name.Substring(3))) reach(method);
                }
            }
            foreach (var row in _rows[Accessor])
            {
                string name = Name(_rows[(row[2] & 1) == 1 ? Property : Event][(int)(row[2] >> 1) - 1][1]);
                if (isNamed(name) || name == "Item") reach((int)row[1] - 1);
            }
            foreach (var row in _rows[Mark]) follow((row[1] & 7) == 2 ? (uint)Method << 24 | row[1] >> 3 : (uint)MemberRef << 24 | row[1] >> 3);
            int entry = Get4(_clr + 20);
            if (entry != 0) follow((uint)entry);
            while (next.Count > 0)
            {
                uint at = methods[next.Dequeue()][0];
                if (at != 0) foreach (uint token in _code[at].Tokens()) if (token >> 24 == Method || token >> 24 == MemberRef || token >> 24 == MadeMethod) follow(token);
            }

            var codes = new HashSet<uint>(methods.Where((method, i) => reached[i]).Select(method => method[0]));
            foreach (uint at in _code.Keys.Where(at => !codes.Contains(at)).ToList()) _code.Remove(at);
            // first what belongs to them and is named by number itself
            var used = new HashSet<uint>(_code.Values.SelectMany(code => code.Tokens()).Where(token => token >> 24 == MadeMethod).Select(token => token & 0xFFFFFF));
            uint[] making = Drop(MadeMethod, row => !used.Contains((uint)row + 1));
            var parameters = new HashSet<int>(Enumerable.Range(0, methods.Count).Where(method => !reached[method]).SelectMany(method => Members(Method, method, 5, Param)));
            Drop(Param, parameters.Contains);
            Func<uint, bool> ofGone = row => (_rows[TypeParameter][(int)row][2] & 1) == 1 && !reached[(_rows[TypeParameter][(int)row][2] >> 1) - 1];
            _rows[Limit].RemoveAll(row => ofGone(row[0] - 1));
            Drop(TypeParameter, row => ofGone((uint)row));
            _rows[Accessor].RemoveAll(row => !reached[row[1] - 1]);
            uint[] place = Drop(Method, method => !reached[method]);
            if (entry != 0) Set4(_clr + 20, (int)((uint)Method << 24 | place[entry & 0xFFFFFF]));
            foreach (var code in _code.Values)
            {
                code.Each(Method, row => place[row]);
                code.Each(MadeMethod, row => making[row]);
            }
        }
        const int Virtual = 0x40, Static = 0x10;

        // ---- properties that only read or write a field

        const int Inlined = 0x100, Internal = 3, Protected = 4, ReadOnly = 0x20;

        /// <summary>Where the code calls a method that only reads or writes a field, or returns a small number, it does that itself.
        /// What has no caller left goes with the methods nothing reaches.</summary>
        void ReadDirectly()
        {
            var open = Open();
            for (int changed = -1; changed != 0; )   // (one property may only read another)
            {
                var direct = new Dictionary<uint, Code.Step>();
                for (int type = 0; type < _rows[Type].Count; type++)
                {
                    // (an object that may live elsewhere, as streams may, is read by a call of the runtime's)
                    uint above = _rows[Type][type][3];
                    while (above != 0 && (above & 3) == 0) above = _rows[Type][(int)(above >> 2) - 1][3];
                    if (open.Contains(type) || (above & 3) == 1 && Name(_rows[TypeRef][(int)(above >> 2) - 1][1]).EndsWith("Stream", StringComparison.Ordinal)) continue;
                    bool starts = Starts(type);
                    foreach (int method in Members(Type, type, 5, Method))
                    {
                        var row = _rows[Method][method];
                        if (row[0] == 0 || (row[1] & ~Inlined) != 0 || (row[2] & Virtual) != 0) continue;
                        var only = _code[row[0]].Only((row[2] & Static) != 0, Content(row[4])[1]);
                        // a static constructor that has to run first runs with a static field too, but not with a number or a structure's field
                        if (only != null && !(starts && (only.Data.Length == 0 || (row[2] & Static) == 0))) direct.Add((uint)(Method << 24 | method + 1), only);
                    }
                }
                changed = _code.Values.Sum(code => code.ReadDirectly(direct, (field, written) =>
                {
                    var row = _rows[Field][(int)(field & 0xFFFFFF) - 1];
                    uint seen = row[0] & 7;
                    if (seen < Internal) row[0] += Internal - seen; else if (seen == Protected) row[0]++;
                    if (written) row[0] &= ~(uint)ReadOnly;   // (set by an object's initializer only)
                }));
            }
        }

        /// <summary>Whether the static constructor of a class has to run before anything of the class is used.</summary>
        bool Starts(int type)
        {
            return (_rows[Type][type][0] & (uint)TypeAttributes.BeforeFieldInit) == 0 && Members(Type, type, 5, Method).Any(method => Name(_rows[Method][method][3]) == ".cctor");
        }

        // ---- what is compiled ahead

        /// <summary>The methods by the class and the name a person gave them, as the lists have them: "UI.MainWindow:OnLoaded". What the
        /// compiler made of a method's lambdas and waits goes with the method. (Cli\Diagnostics\OpeningsList.cs finds them while the program runs.)</summary>
        ILookup<string, KeyValuePair<uint[], bool>> Origins()
        {
            const string program = "Spacetide.";
            var open = Open();
            var generic = new HashSet<uint>(_rows[TypeParameter].Where(row => (row[2] & 1) == 1).Select(row => (row[2] >> 1) - 1));
            var within = _rows[Nested].ToDictionary(row => (int)row[0] - 1, row => (int)row[1] - 1);
            var found = new List<KeyValuePair<string, KeyValuePair<uint[], bool>>>();
            for (int type = 0; type < _rows[Type].Count; type++)
            {
                if (open.Contains(type)) continue;
                int owner = type;
                string of = null, name;
                for (; (name = Name(_rows[Type][owner][1]))[0] == '<' && within.ContainsKey(owner); owner = within[owner]) of = of ?? Origin(name);
                bool made = owner != type, starts = Starts(type);
                for (; within.ContainsKey(owner); name = Name(_rows[Type][owner][1]) + "+" + name) owner = within[owner];
                name = Name(_rows[Type][owner][2]) + "." + name;
                if (!name.StartsWith(program, StringComparison.Ordinal)) continue;
                foreach (int method in Members(Type, type, 5, Method))
                {
                    var row = _rows[Method][method];
                    string called = Name(row[3]);
                    if (row[0] != 0 && !generic.Contains((uint)method)) found.Add(new KeyValuePair<string, KeyValuePair<uint[], bool>>(
                        name.Substring(program.Length) + ":" + (Origin(called) ?? of ?? (made ? "" : called)), new KeyValuePair<uint[], bool>(row, starts)));
                }
            }
            return found.ToLookup(pair => pair.Key, pair => pair.Value);
        }

        /// <summary>"Save" of "&lt;Save&gt;b__12_3", "&lt;Save&gt;d__12" and "&lt;&lt;Save&gt;b__3&gt;d". Null for a name that tells of no method.</summary>
        static string Origin(string name)
        {
            string rest = name.TrimStart('<');
            int end = rest.IndexOf('>');
            return rest.Length < name.Length && end > 0 ? rest.Substring(0, end) : null;
        }

        /// <summary>The numbers of the methods a list names, in its order: first those any thread may compile, then those whose class has a
        /// static constructor that would run with it. Before each part stands how many, and each number is how far it is from the one before.</summary>
        byte[] Numbers(string[] list, ILookup<string, KeyValuePair<uint[], bool>> origins)
        {
            var place = new Dictionary<uint[], int>();
            foreach (var row in _rows[Method]) place.Add(row, place.Count + 1);
            var methods = list.Where(line => line.Contains(':')).SelectMany(line => line.Substring(line.IndexOf(':') + 1).Split(' ')
                .SelectMany(name => origins[line.Substring(0, line.IndexOf(':') + 1) + name])).Where(method => place.ContainsKey(method.Key)).ToList();
            var numbers = new MemoryStream();
            Action<int> put = number =>
            {
                for (; number > 127; number >>= 7) numbers.WriteByte((byte)(number | 128));
                numbers.WriteByte((byte)number);
            };
            foreach (bool waits in new[] { false, true })
            {
                int[] part = methods.Where(method => method.Value == waits).Select(method => place[method.Key]).ToArray();
                put(part.Length);
                for (int i = 0, before = 0; i < part.Length; before = part[i++]) put(part[i] < before ? before - part[i] << 1 | 1 : part[i] - before << 1);
            }
            return numbers.ToArray();
        }

        // ---- names

        /// <summary>What the compiler calls "&lt;Save&gt;b__12_3" becomes "&gt;Save", or "2&gt;Save" for one more with the same parameters:
        /// kept as one name with "Save", which ends it. "&lt;Save&gt;g__Ask|12_4" becomes "Save.Ask", the class of what a lambda uses
        /// "c12_3", and what an asynchronous "Save" runs as "Save". Types with type parameters stay: the code asks for them by name.</summary>
        void RenameMade()
        {
            var open = Open();
            var methods = _rows[Method];
            var mapped = new HashSet<uint>((_rows[MethodImpl] ?? new List<uint[]>()).Select(row => row[1]));
            for (int type = 0; type < _rows[Type].Count; type++)
            {
                if (open.Contains(type)) continue;
                string owner = Name(_rows[Type][type][1]);
                bool iterator = owner[0] == '<' && owner.Contains(">d__");
                var taken = new HashSet<string>(Members(Type, type, 5, Method).Select(method => Name(methods[method][3]) + "|" + Blob(methods[method][4])));
                foreach (int method in Members(Type, type, 5, Method))
                {
                    string full = Name(methods[method][3]), made = MadeName(full);
                    // An iterator implements these private methods by an explicit row, even without the long interface name.
                    if (iterator && (methods[method][2] & 7) == 1 && mapped.Contains((uint)(method + 1) << 1) &&
                        (full.StartsWith("System.Collections.Generic.IEnumerable<", StringComparison.Ordinal) ||
                         full.StartsWith("System.Collections.Generic.IEnumerator<", StringComparison.Ordinal)))
                        made = full.Substring(full.LastIndexOf('.') + 1);
                    if (made == null) continue;
                    string name = made;
                    for (int i = 2; !taken.Add(name + "|" + Blob(methods[method][4])); i++) name = i + (made[0] == '>' ? "" : ">") + made;
                    methods[method][3] = Named(name);
                }
            }
            var within = _rows[Nested].ToDictionary(row => (int)row[0] - 1, row => row[1]);
            var types = new HashSet<string>();
            foreach (int type in within.Keys.OrderBy(type => type))
            {
                if (open.Contains(type)) continue;
                string name = Name(_rows[Type][type][1]), made = name.StartsWith("<>c__DisplayClass") ? "c" + name.Substring(17) : MadeName(name);
                if (made == null) continue;
                RenameFields(type, field => false);
                name = made;
                for (int i = 2; !types.Add(within[type] + "|" + name); i++) name = i + (made[0] == '>' ? "" : ">") + made;
                _rows[Type][type][1] = Named(name);
            }
        }

        /// <summary>"&gt;Save" of "&lt;Save&gt;b__12_3" and "&gt;Save.Ask" of "&lt;Save&gt;g__Ask|12_4"; "Save" of "&lt;Save&gt;d__12", and of
        /// "&lt;&lt;Save&gt;b__3&gt;d" ">Save". Null for a name of another kind. (Cli\Diagnostics\OpeningsList.cs reads these names.)</summary>
        static string MadeName(string name)
        {
            int end = name.LastIndexOf('>');
            if (name[0] != '<' || end < 2 || end + 1 == name.Length) return null;
            string about = name.Substring(1, end - 1);
            if (name[end + 1] == 'd') return about[0] == '<' ? MadeName(about) : about;
            about = about.TrimStart('.');   // (a constructor's own name is the runtime's)
            if (name[end + 1] == 'b') return ">" + about;
            return name[end + 1] == 'g' ? ">" + about + "." + name.Substring(end + 4).Split('|')[0] : null;
        }

        /// <summary>The types with type parameters.</summary>
        HashSet<int> Open() { return new HashSet<int>(_rows[TypeParameter].Where(row => (row[2] & 1) == 0).Select(row => (int)(row[2] >> 1) - 1)); }

        void RenameFields(Func<int, bool> stays)
        {
            var open = Open();
            for (int type = 0; type < _rows[Type].Count; type++)
                if (!open.Contains(type)) RenameFields(type, stays);
        }

        /// <summary>Fields take the names of methods, which are in the file anyway. No run reads them, but two in one type may
        /// not have the same.</summary>
        void RenameFields(int type, Func<int, bool> stays)
        {
            if (_shared == null) _shared = _rows[Method].Select(row => row[3]).GroupBy(Name).Select(same => same.First()).ToArray();
            var fields = Members(Type, type, 4, Field).ToLookup(stays);
            var taken = new HashSet<string>(fields[true].Select(field => Name(_rows[Field][field][1])));
            int next = 0;
            foreach (int field in fields[false])
            {
                while (taken.Contains(Name(_shared[next]))) next++;
                _rows[Field][field][1] = _shared[next++];
            }
        }
        uint[] _shared;

        uint Named(string name) { _newNames.Add(name); return New + (uint)_newNames.Count - 1; }

        string Name(uint at)
        {
            if (at >= New) return _newNames[(int)(at - New)];
            int from = _streams["#Strings"].Offset + (int)at;
            return Encoding.UTF8.GetString(_file, from, Array.IndexOf(_file, (byte)0, from) - from);
        }

        string MarkName(uint constructor)
        {
            if ((constructor & 7) != 3) return "";   // (one the program declares itself)
            uint parent = _rows[MemberRef][(int)(constructor >> 3) - 1][0];
            return (parent & 7) == 1 ? Name(_rows[TypeRef][(int)(parent >> 3) - 1][1]) : "";
        }

        // ---- texts

        /// <summary>Longer texts are read from the pack. Words.Get("a text") becomes Words.At(its place), which knows the
        /// translation by the same place.</summary>
        void PackTexts(List<string> texts)
        {
            uint get = 0, at = 0, read = 0;
            var own = new HashSet<uint>();
            var pages = new HashSet<uint>();
            for (int type = 0; type < _rows[Type].Count; type++)
            {
                string name = Name(_rows[Type][type][1]);
                string space = Name(_rows[Type][type][2]);
                bool ui = space.StartsWith("Spacetide.UI", StringComparison.Ordinal);
                foreach (int method in Members(Type, type, 5, Method))
                {
                    uint token = (uint)(Method << 24 | method + 1);
                    string called = Name(_rows[Method][method][3]);
                    if (ui || called == ".cctor") pages.Add(_rows[Method][method][0]);
                    if (space != "Spacetide.UI") continue;
                    if (name == "Words" && called == "Get") get = token;
                    else if (name == "Words" && called == "At") at = token;
                    else if (name == "Texts" && called == "Get") read = token;
                    if (name == "Texts") own.Add(_rows[Method][method][0]);
                }
            }
            if (get == 0 || at == 0 || read == 0) throw new InvalidDataException("Words.Get, Words.At or Texts.Get is missing.");
            var places = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string text in texts) places.Add(text, places.Count);
            var codes = _code.Where(pair => !own.Contains(pair.Key)).Select(pair => pair.Value).ToList();
            foreach (var code in codes) code.Look(this, get, at, places);
            // A second lookup can cost more than a short literal saves. Only take these
            // from the interface or static initializers, with a single use in the code.
            var uses = codes.SelectMany(code => code.Texts(this)).ToLookup(text => text, StringComparer.Ordinal);
            var shortTexts = new HashSet<string>(_code.Where(pair => pages.Contains(pair.Key) && !own.Contains(pair.Key))
                .SelectMany(pair => pair.Value.Texts(this)).Where(text => text.Length >= 7 && text.Length < Worth && uses[text].Count() == 1),
                StringComparer.Ordinal);
            foreach (var row in uses)
                if ((row.Key.Length >= Worth || shortTexts.Contains(row.Key)) && !places.ContainsKey(row.Key)) places.Add(row.Key, places.Count);
            foreach (var code in codes) code.Read(this, read, places, shortTexts);
            _texts = Packed.Pack(places.OrderBy(pair => pair.Value).Select(pair => pair.Key).ToList(), texts.Count);
            int english = _resources.FindIndex(resource => resource.Key == "Languages.en");
            _resources[english] = new KeyValuePair<string, byte[]>("Texts", _texts);
            _rows[Resource][english][2] = Named("Texts");
        }

        // For each group of 256 labels, add one method such as
        // At256(int i) => Words.At(256 + i). The call sites can use a signed
        // byte from -128 to 127. Appending keeps existing metadata tokens valid.
        readonly Dictionary<long, uint> _blocks = new Dictionary<long, uint>();
        uint _lastBody;

        internal uint TextBlock(uint reader, int offset)
        {
            long key = (long)reader << 32 | (uint)offset;
            uint token;
            if (_blocks.TryGetValue(key, out token)) return token;
            if (_blocks.Count == 0)
            {
                // A static class alongside Texts, with the same namespace and base type.
                var texts = _rows[Type].Single(row => Name(row[1]) == "Texts" && Name(row[2]) == "Spacetide.UI");
                const TypeAttributes flags = TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit;
                _rows[Type].Add(new uint[] { (uint)flags, Named("TextBlocks"), texts[2], texts[3],
                    (uint)_rows[Field].Count + 1, (uint)_rows[Method].Count + 1 });
                _lastBody = _code.Keys.Max();
            }
            var target = _rows[Method][(int)(reader & 0xFFFFFF) - 1];
            _code.Add(++_lastBody, new Code(reader, offset));
            _rows[Method].Add(new uint[] { _lastBody, (uint)MethodImplAttributes.AggressiveInlining,
                target[2], Named(Name(target[3]) + offset), target[4], (uint)_rows[Param].Count + 1 });
            token = (uint)(Method << 24 | _rows[Method].Count);
            _blocks.Add(key, token);
            return token;
        }

        internal string Text(uint token)
        {
            var text = Blob("#US", (int)(token & 0xFFFFFF));
            var letters = new char[text.Count / 2];   // (as they are: Encoding.Unicode changes half of a pair that stands alone)
            Buffer.BlockCopy(_file, text.Offset, letters, 0, letters.Length * 2);
            return new string(letters);
        }

        // ldloc.0 to ldloc.3 and stloc.0 to stloc.3 take one byte instead of two. A local
        // signature can belong to several bodies. Move the busiest slots in all of them together.
        void ShortLocals()
        {
            var shared = new HashSet<uint>(Used('b').GroupBy(at => at).Where(group => group.Skip(1).Any()).Select(group => group.Key));
            foreach (var bodies in _code.Values.Where(code => code.Locals != 0).GroupBy(code => code.Locals))
            {
                uint at = _rows[Signature][(int)(bodies.Key & 0xFFFFFF) - 1][0];
                if (shared.Contains(at)) continue;
                var blob = Blob("#Blob", (int)at);
                if (blob.Count < 7 || _file[blob.Offset] != 7) continue;
                int first = blob.Offset + 2, count = _file[first - 1];
                if (count <= 4 || count >= 128) continue;
                var hits = new int[count];
                foreach (var body in bodies) body.VisitLocals(hits, false);
                // Disjoint swaps give the same mapping in either direction.
                var map = Enumerable.Range(0, count).ToArray();
                foreach (int hot in Enumerable.Range(4, count - 4).OrderByDescending(i => hits[i]).Take(4))
                {
                    int cold = 0;
                    for (int i = 1; i < 4; i++) if (hits[map[i]] < hits[map[cold]]) cold = i;
                    if (hits[hot] <= hits[map[cold]]) break;
                    map[cold] = hot;
                    map[hot] = cold;
                }
                if (map.Take(4).All(i => i < 4)) continue;
                var starts = new int[count + 1];
                int next = first;
                for (int i = 0; i < count; i++)
                {
                    starts[i] = next;
                    if (!LocalType(ref next)) { next = 0; break; }
                }
                if (next != blob.Offset + blob.Count) continue;
                starts[count] = next;
                var arranged = map.SelectMany(i => Part(starts[i], starts[i + 1] - starts[i])).ToArray();
                Buffer.BlockCopy(arranged, 0, _file, first, arranged.Length);
                foreach (var body in bodies) body.VisitLocals(map, true);
            }
        }

        // A primitive, pointer, vector, named type or generic instance. Leave other signatures alone.
        bool LocalType(ref int next)
        {
            int type = _file[next++];
            if (type == 0x0F || type == 0x10 || type == 0x1D || type == 0x45) return LocalType(ref next);
            if (type == 0x11 || type == 0x12 || type == 0x13 || type == 0x1E)
            {
                int first = _file[next];
                next += first < 128 ? 1 : first < 192 ? 2 : 4;
                return true;
            }
            if (type != 0x15) return type > 0 && type <= 14 || type == 0x18 || type == 0x19 || type == 0x1C;
            if (!LocalType(ref next) || _file[next] >= 128) return false;
            for (int left = _file[next++]; left > 0; left--) if (!LocalType(ref next)) return false;
            return true;
        }

        // ---- the numbers of types

        // where a table has a signature
        static readonly Dictionary<int, int> Signatures = new Dictionary<int, int>
            { { Field, 2 }, { Method, 4 }, { MemberRef, 2 }, { Signature, 0 }, { Property, 2 }, { MadeType, 0 }, { MadeMethod, 1 } };

        /// <summary>In a signature the first 31 types of other libraries take one byte, the others two. Their table may have any order: the
        /// ones signatures name most come first.</summary>
        void NumberTypes()
        {
            var uses = new int[_rows[TypeRef].Count + 1];
            var signatures = Signatures.Where(pair => _rows[pair.Key] != null).SelectMany(pair => _rows[pair.Key].Select(row => new { Table = pair.Key, Row = row, Column = pair.Value })).ToList();
            foreach (var one in signatures.GroupBy(one => (one.Table == MadeType) + Blob(one.Row[one.Column])).Select(same => same.First()))
                new TypeNumbers(Content(one.Row[one.Column]), number => { if ((number & 3) == 1) uses[number >> 2]++; return number; }).All(one.Table == MadeType);
            int[] order = Enumerable.Range(1, uses.Length - 1).OrderByDescending(row => uses[row]).ThenBy(row => row).ToArray();
            var place = new uint[uses.Length];
            for (int i = 0; i < order.Length; i++) place[order[i]] = (uint)i + 1;
            _rows[TypeRef] = order.Select(row => _rows[TypeRef][row - 1]).ToList();
            foreach (var pair in Layout.Where(pair => _rows[pair.Key] != null))
            {
                var columns = pair.Value.Split(' ');
                for (int c = 0; c < columns.Length; c++)
                {
                    int[] tables;
                    int column = c, tag;
                    if (!Several.TryGetValue(columns[c][0], out tables) || (tag = Array.IndexOf(tables, TypeRef)) < 0) continue;
                    int bits = Bits(tables), mask = (1 << bits) - 1;
                    foreach (var row in _rows[pair.Key].Where(row => (row[column] & mask) == tag && row[column] != tag)) row[column] = place[row[column] >> bits] << bits | (uint)tag;
                    Sort(pair.Key, column);
                }
            }
            foreach (var code in _code.Values) code.Each(TypeRef, row => place[row]);
            var made = new Dictionary<string, uint>(StringComparer.Ordinal);
            foreach (var one in signatures)
            {
                string key = (one.Table == MadeType) + Blob(one.Row[one.Column]);
                uint at;
                if (!made.TryGetValue(key, out at))
                    made.Add(key, at = Made(new TypeNumbers(Content(one.Row[one.Column]), number => (number & 3) == 1 ? place[number >> 2] << 2 | 1 : number).All(one.Table == MadeType)));
                one.Row[one.Column] = at;
            }
        }

        /// <summary>Reads a signature (ECMA-335, II.23.2) and writes it with other numbers for the types it names.</summary>
        sealed class TypeNumbers
        {
            readonly byte[] _from;
            readonly Func<uint, uint> _now;
            readonly MemoryStream _to = new MemoryStream();
            int _at;

            internal TypeNumbers(byte[] from, Func<uint, uint> now) { _from = from; _now = now; }

            internal byte[] All(bool type)
            {
                if (type) Type(); else Members();
                if (_at != _from.Length) throw new InvalidDataException("An unexpected signature: " + BitConverter.ToString(_from));
                return _to.ToArray();
            }

            int Take() { byte next = _from[_at++]; _to.WriteByte(next); return next; }

            uint Read()
            {
                int first = _from[_at++];
                if (first < 0x80) return (uint)first;
                if (first < 0xC0) return (uint)((first & 0x3F) << 8 | _from[_at++]);
                uint number = (uint)((first & 0x1F) << 24 | _from[_at] << 16 | _from[_at + 1] << 8 | _from[_at + 2]);
                _at += 3;
                return number;
            }

            int Number() { uint number = Read(); Length(_to, number); return (int)number; }
            void Named() { Length(_to, _now(Read())); }

            void Members()
            {
                int kind = Take();
                if (kind == 6) { Type(); return; }                                             // a field
                if (kind == 7 || kind == 10) { for (int left = Number(); left > 0; left--) Type(); return; }   // variables, what a method is made with
                if ((kind & 0x10) != 0) Number();
                for (int left = Number() + 1; left > 0; left--) Type();                         // what comes back, then the parameters
            }

            void Type()
            {
                int type = Take();
                if (type == 0x0F || type == 0x10 || type == 0x1D || type == 0x41 || type == 0x45) Type();   // of another type
                else if (type == 0x1F || type == 0x20) { Named(); Type(); }
                else if (type == 0x11 || type == 0x12) Named();
                else if (type == 0x13 || type == 0x1E) Number();                                // one of the type parameters
                else if (type == 0x15) { Take(); Named(); for (int left = Number(); left > 0; left--) Type(); }
                else if (type == 0x1B) Members();
                else if (type == 0x14)
                {
                    Type(); Number();
                    for (int part = 0; part < 2; part++) for (int left = Number(); left > 0; left--) Number();
                }
                else if (!(type > 0 && type <= 0x0E || type == 0x16 || type == 0x18 || type == 0x19 || type == 0x1C))
                    throw new InvalidDataException("An unexpected type in a signature: " + type);
            }
        }

        /// <summary>A number the way the blob heap has them: in one, two or four bytes.</summary>
        static void Length(Stream to, uint number)
        {
            if (number >= 0x4000) { to.WriteByte((byte)(0xC0 | number >> 24)); to.WriteByte((byte)(number >> 16)); }
            if (number >= 0x80) to.WriteByte((byte)((number >= 0x4000 ? 0u : 0x80u) | number >> 8));
            to.WriteByte((byte)number);
        }

        // ---- pages

        /// <summary>The pages packed in small groups for UI\PackedPages.cs to read.</summary>
        static byte[] Pages(byte[] resources)
        {
            var made = new MemoryStream();
            var write = new BinaryWriter(made);
            const string reader = "Spacetide.UI.PackedPages, SpaceTide";
            // the head every file of resources has: it names the class that reads the rest
            write.Write(System.Resources.ResourceManager.MagicNumber);
            write.Write(System.Resources.ResourceManager.HeaderVersionNumber);
            write.Write(2 * (reader.Length + 1));
            write.Write(reader);
            write.Write(reader);
            var pages = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            using (var all = new System.Resources.ResourceReader(new MemoryStream(resources)))
                foreach (System.Collections.DictionaryEntry page in all)
                {
                    var plain = new MemoryStream();
                    ((Stream)page.Value).CopyTo(plain);
                    pages.Add((string)page.Key, plain.ToArray());
                }
            // Pages use much of the same vocabulary. Compress neighbours together,
            // keeping each block small enough to open on demand.
            write.Write(pages.Count);
            // Keep the main window, the file tools and the less frequent pages
            // in separate groups so opening one doesn't inflate unrelated pages.
            var opening = new[] { "app.baml", "ui/theme/theme.baml", "ui/theme/icons.baml", "ui/theme/taskindicators.baml",
                "ui/mainwindow.baml", "ui/controls/locationprogress.baml", "ui/controls/waitingtasks.baml", "ui/views/homeview.baml", "ui/controls/pinlist.baml" };
            var tools = new[] { "ui/views/exploreview.baml", "ui/controls/queuelist.baml", "ui/controls/foldersteps.baml", "ui/views/copyview.baml", "ui/views/deletefilesview.baml" };
            var groups = pages.GroupBy(page => Array.IndexOf(opening, page.Key) >= 0 ? opening :
                Array.IndexOf(tools, page.Key) >= 0 ? tools : null);
            foreach (var group in groups)
            {
                var ordered = group.OrderBy(page => group.Key == null ? page.Value.Length : Array.IndexOf(group.Key, page.Key)).ToArray();
                for (int first = 0; first < ordered.Length;)
                {
                    int end = first + 1, length = ordered[first].Value.Length;
                    // Keep a group's uncompressed buffer off the large object heap.
                    while (end < ordered.Length && length + ordered[end].Value.Length <= 80 * 1024)
                        length += ordered[end++].Value.Length;
                    write.Write(end - first);
                    var packed = new MemoryStream();
                    using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, true))
                        for (int i = first; i < end; i++)
                        {
                            write.Write(ordered[i].Key);
                            var page = ordered[i].Value;
                            write.Write(page.Length);
                            deflate.Write(page, 0, page.Length);
                        }
                    write.Write((int)packed.Length);
                    write.Write(packed.ToArray());
                    first = end;
                }
            }
            return made.ToArray();
        }

        // ---- the file around them

        /// <summary>The program's section written anew: its head, the code, the tables, the resources, and what stood after them.</summary>
        byte[] Assemble()
        {
            int section = Enumerable.Range(0, _sectionCount).First(i => Inside(i, Get4(Directory(14))));
            int header = _sections + 40 * section, start = Get4(header + 12), raw = Get4(header + 20), size = Get4(header + 16);
            int code = (int)_code.Keys.Min(), rest = Get4(_clr + 24) + Get4(_clr + 28);
            var made = new MemoryStream();
            made.Write(_file, raw, code - start);

            var texts = new MemoryStream();   // (those still in the code)
            texts.WriteByte(0);
            var kept = new Dictionary<uint, uint>();
            foreach (var one in _code.Values)
                one.EachText(token =>
                {
                    uint place;
                    if (kept.TryGetValue(token, out place)) return place;
                    kept.Add(token, place = 0x70000000 | (uint)texts.Length);
                    var text = Blob("#US", (int)(token & 0xFFFFFF));
                    int from = _streams["#US"].Offset + (int)(token & 0xFFFFFF);
                    texts.Write(_file, from, text.Offset + text.Count - from);
                    return place;
                });
            var places = WriteCode(made, start);
            foreach (var method in _rows[Method]) if (method[0] != 0) method[0] = places[method[0]];
            Align(made, 4);

            var resources = new MemoryStream();
            var write = new BinaryWriter(resources);
            for (int i = 0; i < _resources.Count; i++)
            {
                Align(resources, 8);
                _rows[Resource][i][0] = (uint)resources.Length;
                write.Write(_resources[i].Value.Length);
                write.Write(_resources[i].Value);
            }

            // the addresses of data in this section are the only ones in the tables; the tables keep their length whatever these are
            int root = start + (int)made.Length, tables = Tables(texts.ToArray()).Length, end = start + size;
            int resourcesAt = root + tables + 7 & ~7, done = resourcesAt + (int)resources.Length;
            int gain = rest - done & ~15;   // (what has to begin at a multiple of 8 still does)
            foreach (var row in _rows[FieldAddress] ?? new List<uint[]>()) if (row[0] >= rest && row[0] < end) row[0] -= (uint)gain;
            made.Write(Tables(texts.ToArray()), 0, tables);
            made.SetLength(resourcesAt - start);
            made.Position = made.Length;
            resources.WriteTo(made);

            // the addresses in the file, before anything moves
            Action<int> move = at => { int value = Get4(at); if (value >= rest && value < end) Set4(at, value - gain); };
            int imports = Get4(Directory(1)), debug = Get4(Directory(6)), debugSize = Get4(Directory(6) + 4), relocations = Get4(Directory(5));
            for (int at = At(imports); Get4(at + 12) != 0; at += 20)
            {
                foreach (int list in new[] { Get4(at), Get4(at + 16) })
                    for (int entry = At(list); Get4(entry) != 0; entry += 4) move(entry);
                move(at); move(at + 12); move(at + 16);
            }
            for (int at = debug == 0 ? 0 : At(debug), last = at + debugSize; at < last; at += 28)
            {
                if (Get4(at + 20) == 0) continue;
                move(at + 20);
                Set4(at + 24, Get4(at + 24) - gain);
            }
            // (one address in the code before the runtime starts, and a place without one after it)
            if (relocations != 0)
            {
                int at = At(relocations);
                if (Get4(at + 4) != 12 || Get2(at + 10) != 0) throw new InvalidDataException("More addresses in the program than expected.");
                int address = Get4(at) + (Get2(at + 8) & 0xFFF) - gain;
                Set4(at, address & ~0xFFF);
                _file[at + 8] = (byte)address;
                _file[at + 9] = (byte)(_file[at + 9] & 0xF0 | address >> 8 & 0xF);
            }
            foreach (int directory in new[] { 1, 6 }) move(Directory(directory));
            foreach (int entry in new[] { 32, 40, 48, 56, 64 }) move(_clr + entry);
            move(_optional + 16);   // where the program begins
            Set4(_clr + 8, root);
            Set4(_clr + 12, tables);
            Set4(_clr + 24, resourcesAt);
            Set4(_clr + 28, (int)resources.Length);
            int alignment = Get4(_optional + 36), length = rest - gain - start;
            made.SetLength(length);
            made.Position = length;
            made.Write(_file, rest - start + raw, end - rest);
            // zeros at the end are there without being stored
            int stored = (int)made.Length;
            byte[] all = made.GetBuffer();
            while (all[stored - 1] == 0) stored--;
            stored = (stored + alignment - 1) / alignment * alignment;
            int less = size - stored;
            Set4(_optional + 4, Get4(_optional + 4) - less);
            Set4(header + 16, stored);   // (its size in memory stays, so that the sections after it do not move there)
            for (int i = 0; i < _sectionCount; i++)
                if (Get4(_sections + 40 * i + 20) > raw) Set4(_sections + 40 * i + 20, Get4(_sections + 40 * i + 20) - less);
            Buffer.BlockCopy(_file, raw, all, 0, code - start);   // (its head again, now with the new addresses)

            made.SetLength(Math.Max(stored, (int)made.Length));
            var file = new MemoryStream();
            file.Write(_file, 0, raw);
            file.Write(made.ToArray(), 0, stored);
            file.Write(_file, raw + size, _file.Length - raw - size);
            return file.ToArray();
        }

        /// <summary>The code, that of methods with the same code once. What has to begin at a multiple of 4 does not always end at one:
        /// a short method that fits is taken from further on to fill the gap.</summary>
        Dictionary<uint, uint> WriteCode(MemoryStream to, int start)
        {
            var same = new Dictionary<string, uint>(StringComparer.Ordinal);
            var places = new Dictionary<uint, uint>();
            var waiting = new LinkedList<KeyValuePair<uint, byte[]>>(_code.OrderBy(pair => pair.Key).Select(pair => new KeyValuePair<uint, byte[]>(pair.Key, pair.Value.Write())));
            while (waiting.Count > 0)
            {
                var next = waiting.First;
                int gap = (int)(-to.Length & 3);
                if (gap > 0 && (next.Value.Value[0] & 3) == 3)
                {
                    int looked = 0;
                    for (var one = next.Next; one != null && looked < 60; one = one.Next, looked++)
                        if ((one.Value.Value[0] & 3) == 2 && (one.Value.Value.Length & 3) == gap) { next = one; break; }
                }
                waiting.Remove(next);
                byte[] body = next.Value.Value;
                string content = Convert.ToBase64String(body);
                uint place;
                if (!same.TryGetValue(content, out place))
                {
                    if ((body[0] & 3) == 3) Align(to, 4);
                    same.Add(content, place = (uint)(start + to.Length));
                    to.Write(body, 0, body.Length);
                }
                places.Add(next.Value.Key, place);
            }
            return places;
        }

        static void Align(MemoryStream to, int size) { while (to.Length % size != 0) to.WriteByte(0); }

        int Directory(int index) { return _optional + 96 + 8 * index; }

        bool Inside(int section, int address)
        {
            int at = _sections + 40 * section, start = Get4(at + 12);
            return address >= start && address < start + Math.Max(Get4(at + 8), Get4(at + 16));
        }

        int At(int address)
        {
            int at = _sections + 40 * Enumerable.Range(0, _sectionCount).First(i => Inside(i, address));
            return address - Get4(at + 12) + Get4(at + 20);
        }

        int Get2(int at) { return BitConverter.ToUInt16(_file, at); }
        int Get4(int at) { return BitConverter.ToInt32(_file, at); }
        void Set4(int at, int value) { Buffer.BlockCopy(BitConverter.GetBytes(value), 0, _file, at, 4); }
        byte[] Part(int at, int length) { var part = new byte[length]; Buffer.BlockCopy(_file, at, part, 0, length); return part; }

        // ---- the tables

        static int Bits(int[] tables) { return (int)Math.Ceiling(Math.Log(tables.Length, 2)); }

        /// <summary>How many bytes each column of a table takes: 4 where the heap or the table it points at is too long for 2.</summary>
        static int[] Widths(string layout, Func<int, int> count, int heaps)
        {
            return layout.Split(' ').Select(column =>
            {
                char kind = column[0];
                if (kind == '2' || kind == '4') return kind - '0';
                if (kind == 's') return (heaps & 1) != 0 ? 4 : 2;
                if (kind == 'g') return (heaps & 2) != 0 ? 4 : 2;
                if (kind == 'b') return (heaps & 4) != 0 ? 4 : 2;
                if (kind == '#') return count(int.Parse(column.Substring(1))) > 0xFFFF ? 4 : 2;
                int[] tables = Several[kind];
                return tables.Max(table => table < 0 ? 0 : count(table)) >= 1 << (16 - Bits(tables)) ? 4 : 2;
            }).ToArray();
        }

        void ReadTables()
        {
            int at = _root + 16 + Get4(_root + 12), streams = Get2(at + 2);
            at += 4;
            for (int i = 0; i < streams; i++)
            {
                int from = Get4(at), size = Get4(at + 4), end = Array.IndexOf(_file, (byte)0, at + 8);
                _streams.Add(Encoding.ASCII.GetString(_file, at + 8, end - at - 8), new ArraySegment<byte>(_file, _root + from, size));
                at += 8 + (end - at - 8) / 4 * 4 + 4;
            }
            at = _streams["#~"].Offset;
            int heaps = _file[at + 6];
            long present = BitConverter.ToInt64(_file, at + 8);
            var counts = new int[64];
            int next = at + 24;
            for (int i = 0; i < 64; i++)
                if ((present >> i & 1) != 0) { counts[i] = Get4(next); next += 4; }
            for (int i = 0; i < 64; i++)
            {
                if (counts[i] == 0) continue;
                if (!Layout.ContainsKey(i)) throw new InvalidDataException("An unexpected table in the program: " + i);
                int[] widths = Widths(Layout[i], table => counts[table], heaps);
                _rows[i] = new List<uint[]>(counts[i]);
                for (int row = 0; row < counts[i]; row++)
                {
                    var values = new uint[widths.Length];
                    for (int c = 0; c < values.Length; next += widths[c++]) values[c] = widths[c] == 2 ? (uint)Get2(next) : (uint)Get4(next);
                    _rows[i].Add(values);
                }
            }
        }

        /// <summary>Where the content of a blob is in the file; its length stands before it.</summary>
        ArraySegment<byte> Blob(string heap, int at)
        {
            if (at >= New) return new ArraySegment<byte>(_newBlobs[at - (int)New]);
            int from = _streams[heap].Offset + at, first = _file[from];
            return first < 0x80 ? new ArraySegment<byte>(_file, from + 1, first)
                : first < 0xC0 ? new ArraySegment<byte>(_file, from + 2, (first & 0x3F) << 8 | _file[from + 1])
                : new ArraySegment<byte>(_file, from + 4, (first & 0x1F) << 24 | _file[from + 1] << 16 | _file[from + 2] << 8 | _file[from + 3]);
        }

        string Blob(uint at)
        {
            var blob = Blob("#Blob", (int)at);
            return Convert.ToBase64String(blob.Array, blob.Offset, blob.Count);
        }

        byte[] Content(uint at) { return Blob("#Blob", (int)at).ToArray(); }
        uint Made(byte[] blob) { _newBlobs.Add(blob); return New + (uint)_newBlobs.Count - 1; }

        IEnumerable<uint> Used(char kind)
        {
            foreach (var pair in Layout.Where(pair => _rows[pair.Key] != null))
            {
                var columns = pair.Value.Split(' ');
                for (int c = 0; c < columns.Length; c++)
                    if (columns[c][0] == kind)
                        foreach (var row in _rows[pair.Key]) yield return row[c];
            }
        }

        /// <summary>Share endings, then write the names in first-use order like the signatures below.</summary>
        byte[] Names(Dictionary<uint, uint> places)
        {
            var names = Used('s').Distinct().Select(at => new { At = at, Text = Name(at) }).ToArray();
            var whole = new Dictionary<string, string>(StringComparer.Ordinal);
            string last = "";
            foreach (string text in names.Select(name => name.Text).Distinct()
                .OrderByDescending(text => new string(text.Reverse().ToArray()), StringComparer.Ordinal))
            {
                if (!last.EndsWith(text, StringComparison.Ordinal)) last = text;
                whole.Add(text, last);
            }

            var heap = new MemoryStream();
            heap.WriteByte(0);
            foreach (var group in names.GroupBy(name => whole[name.Text]))
            {
                byte[] text = Encoding.UTF8.GetBytes(group.Key);
                heap.Write(text, 0, text.Length);
                foreach (var name in group)
                    places[name.At] = name.Text.Length == 0 ? 0 : (uint)(heap.Length - Encoding.UTF8.GetByteCount(name.Text));
                heap.WriteByte(0);
            }
            return heap.ToArray();
        }

        byte[] Blobs(Dictionary<uint, uint> places)
        {
            var heap = new MemoryStream();
            heap.WriteByte(0);
            places[0] = 0;
            // Keep signatures beside the ones referenced by adjacent rows.
            // The tables and their offsets compress better in first-use order.
            foreach (uint at in Used('b').Distinct().Where(at => at != 0))
            {
                var blob = Blob("#Blob", (int)at);
                places[at] = (uint)heap.Length;
                Length(heap, (uint)blob.Count);
                heap.Write(blob.Array, blob.Offset, blob.Count);
            }
            return heap.ToArray();
        }

        byte[] Tables(byte[] texts)
        {
            Dictionary<uint, uint> names = new Dictionary<uint, uint>(), blobs = new Dictionary<uint, uint>();
            var guids = _streams["#GUID"];
            var heaps = new Dictionary<string, byte[]> { { "#Strings", Names(names) }, { "#Blob", Blobs(blobs) }, { "#US", texts }, { "#GUID", Part(guids.Offset, guids.Count) } };
            int sizes = (heaps["#Strings"].Length > 0xFFFF ? 1 : 0) | (heaps["#Blob"].Length > 0xFFFF ? 4 : 0);
            var table = new MemoryStream();
            var write = new BinaryWriter(table);
            write.Write(_file, _streams["#~"].Offset, 6);
            write.Write((byte)sizes);
            write.Write(_file[_streams["#~"].Offset + 7]);
            write.Write(Enumerable.Range(0, 64).Where(Any).Aggregate(0L, (all, i) => all | 1L << i));
            write.Write(_file, _streams["#~"].Offset + 16, 8);   // which of them are in order
            foreach (int i in Enumerable.Range(0, 64).Where(Any)) write.Write(_rows[i].Count);
            foreach (int i in Enumerable.Range(0, 64).Where(Any))
            {
                int[] widths = Widths(Layout[i], other => Any(other) ? _rows[other].Count : 0, sizes);
                string kinds = string.Concat(Layout[i].Split(' ').Select(column => column[0]));
                foreach (var row in _rows[i])
                    for (int c = 0; c < row.Length; c++)
                    {
                        uint value = kinds[c] == 's' ? names[row[c]] : kinds[c] == 'b' ? blobs[row[c]] : row[c];
                        if (widths[c] == 2) write.Write(checked((ushort)value)); else write.Write(value);
                    }
            }
            heaps["#~"] = table.ToArray();

            // the head: the version, then where each part begins
            int head = 16 + Get4(_root + 12) + 4 + _streams.Keys.Sum(name => 8 + name.Length / 4 * 4 + 4);
            var root = new MemoryStream();
            write = new BinaryWriter(root);
            write.Write(_file, _root, 16 + Get4(_root + 12) + 4);
            foreach (string name in _streams.Keys)
            {
                write.Write(head);
                int size = (heaps[name].Length + 3) / 4 * 4;
                write.Write(size);
                write.Write(Encoding.ASCII.GetBytes(name.PadRight(name.Length / 4 * 4 + 4, '\0')));
                head += size;
            }
            foreach (string name in _streams.Keys)
            {
                write.Write(heaps[name]);
                write.Write(new byte[(4 - heaps[name].Length % 4) % 4]);
            }
            return root.ToArray();
        }

        bool Any(int table) { return _rows[table] != null && _rows[table].Count > 0; }
    }

    /// <summary>The code of a method as a list of steps that know each other, so that steps can be put in and taken out.</summary>
    sealed class Code
    {
        internal sealed class Step
        {
            internal int Op, At;        // At is its place in the code
            internal byte[] Data;
            internal Step[] To;         // where a jump goes; null is the end of the code
            internal uint Token { get { return BitConverter.ToUInt32(Data, 0); } set { Data = BitConverter.GetBytes(value); } }
            internal bool Jumps { get { return Op >= 0x38 && Op <= 0x44 || Op == Leave; } }
        }

        sealed class Guard { internal int Kind; internal Step From, To, Handler, HandlerTo, Filter; internal uint Caught; }

        const int LoadText = 0x72, LoadNumber = 0x20, LoadFraction4 = 0x22, LoadFraction8 = 0x23, ToByte = 0xD2, ToFraction4 = 0x6B, ToFraction8 = 0x6C, Call = 0x28,
            Jump = 0x38, Switch = 0x45, Leave = 0xDD;
        static readonly Dictionary<int, OperandType> Ops = typeof(OpCodes).GetFields().Select(field => (OpCode)field.GetValue(null))
            .ToDictionary(op => op.Value & 0xFFFF, op => op.OperandType);

        readonly int _depth;
        readonly bool _cleared;
        readonly uint _variables;
        List<Step> _steps = new List<Step>();
        readonly List<Guard> _guards = new List<Guard>();

        // string ReadBlock(int i) => reader(i + offset). The signature and
        // visibility come from the reader, with AggressiveInlining for the call.
        internal Code(uint reader, int offset)
        {
            _depth = 2;
            _steps.Add(new Step { Op = 0x02, Data = new byte[0] });     // ldarg.0
            _steps.Add(Number(offset));
            _steps.Add(new Step { Op = 0x58, Data = new byte[0] });     // add
            _steps.Add(new Step { Op = Call, Data = BitConverter.GetBytes(reader) });
            _steps.Add(new Step { Op = 0x2A, Data = new byte[0] });     // ret
        }

        internal Code(Trimmer program, int at)
        {
            var file = program.File;
            int length, from;
            if ((file[at] & 3) == 2) { length = file[at] >> 2; from = at + 1; _depth = 8; }
            else
            {
                _cleared = (file[at] & 0x10) != 0;
                _depth = BitConverter.ToUInt16(file, at + 2);
                length = BitConverter.ToInt32(file, at + 4);
                _variables = BitConverter.ToUInt32(file, at + 8);
                from = at + 12;
            }
            var steps = new Dictionary<int, Step>();
            var goals = new List<KeyValuePair<Step, int[]>>();
            for (int next = from; next < from + length;)
            {
                var step = new Step { Op = file[next], At = next - from };
                steps.Add(step.At, step);
                _steps.Add(step);
                next++;
                if (step.Op == 0xFE) step.Op = 0xFE00 | file[next++];
                int size;
                switch (Ops[step.Op])
                {
                    case OperandType.InlineNone: size = 0; break;
                    case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: size = 1; break;
                    case OperandType.InlineVar: size = 2; break;
                    case OperandType.InlineI8: case OperandType.InlineR: size = 8; break;
                    case OperandType.InlineSwitch: size = 4 + 4 * BitConverter.ToInt32(file, next); break;
                    default: size = 4; break;
                }
                step.Data = new byte[size];
                Buffer.BlockCopy(file, next, step.Data, 0, size);
                next += size;
                int here = next - from;
                if (Ops[step.Op] == OperandType.ShortInlineBrTarget)
                {
                    goals.Add(new KeyValuePair<Step, int[]>(step, new[] { here + (sbyte)step.Data[0] }));
                    step.Op = step.Op == Leave + 1 ? Leave : step.Op - 0x2B + Jump;
                }
                else if (Ops[step.Op] == OperandType.InlineBrTarget) goals.Add(new KeyValuePair<Step, int[]>(step, new[] { here + BitConverter.ToInt32(step.Data, 0) }));
                else if (step.Op == Switch) goals.Add(new KeyValuePair<Step, int[]>(step, Enumerable.Range(1, size / 4 - 1).Select(i => here + BitConverter.ToInt32(step.Data, 4 * i)).ToArray()));
            }
            Func<int, Step> find = place => place == length ? null : steps[place];
            foreach (var goal in goals) goal.Key.To = goal.Value.Select(find).ToArray();
            if ((file[at] & 3) == 2 || (file[at] & 8) == 0) return;
            for (int part = from + length + 3 & ~3; ; )
            {
                bool wide = (file[part] & 0x40) != 0, more = (file[part] & 0x80) != 0;
                int size = wide ? BitConverter.ToInt32(file, part) >> 8 : file[part + 1], one = wide ? 24 : 12;
                for (int i = 0; i < (size - 4) / one; i++)
                {
                    int g = part + 4 + i * one;
                    int[] n = wide ? Enumerable.Range(0, 5).Select(k => BitConverter.ToInt32(file, g + 4 * k)).ToArray()
                        : new int[] { BitConverter.ToUInt16(file, g), BitConverter.ToUInt16(file, g + 2), file[g + 4], BitConverter.ToUInt16(file, g + 5), file[g + 7] };
                    uint last = BitConverter.ToUInt32(file, g + one - 4);
                    _guards.Add(new Guard { Kind = n[0], From = find(n[1]), To = find(n[1] + n[2]), Handler = find(n[3]), HandlerTo = find(n[3] + n[4]),
                        Filter = n[0] == 1 ? find((int)last) : null, Caught = n[0] == 1 ? 0 : last });
                }
                if (!more) return;
                part += size + 3 & ~3;
            }
        }

        internal uint Locals { get { return _variables; } }

        internal void VisitLocals(int[] slots, bool move)
        {
            foreach (var step in _steps)
            {
                int op = step.Op;
                // With fewer than 128 slots even a long-form index has a zero high byte.
                if (op >= 0xFE0C && op <= 0xFE0E)
                {
                    if (move) step.Data[0] = (byte)slots[step.Data[0]];
                    continue;
                }
                bool small = op >= 6 && op <= 13;
                if (!small && (op < 0x11 || op > 0x13)) continue;
                int index = small ? (op - 6) & 3 : step.Data[0];
                if (!move) { if (op != 0x12) slots[index]++; continue; }
                int to = slots[index];
                if (to == index) continue;
                if (op == 0x12) { step.Data[0] = (byte)to; continue; }
                bool load = op < 10 || op == 0x11;
                step.Op = to < 4 ? (load ? 6 : 10) + to : load ? 0x11 : 0x13;
                step.Data = to < 4 ? new byte[0] : new[] { (byte)to };
            }
        }

        /// <summary>The rows of a table the code names.</summary>
        internal void Each(int table, Func<uint, uint> now)
        {
            foreach (var step in _steps)
            {
                if (Names(step) && step.Token >> 24 == table) step.Token = (uint)table << 24 | now(step.Token & 0xFFFFFF);
            }
            foreach (var guard in _guards) if (guard.Caught >> 24 == table) guard.Caught = (uint)table << 24 | now(guard.Caught & 0xFFFFFF);
        }

        static bool Names(Step step)
        {
            var kind = Ops[step.Op];
            return kind == OperandType.InlineField || kind == OperandType.InlineMethod || kind == OperandType.InlineType || kind == OperandType.InlineTok || kind == OperandType.InlineSig;
        }

        internal IEnumerable<uint> Tokens() { return _steps.Where(Names).Select(step => step.Token); }

        internal void EachText(Func<uint, uint> now) { foreach (var step in _steps) if (step.Op == LoadText) step.Token = now(step.Token); }

        internal IEnumerable<string> Texts(Trimmer program) { return _steps.Where(step => step.Op == LoadText).Select(step => program.Text(step.Token)); }

        static Step Number(int value)
        {
            if (value >= -1 && value <= 8) return new Step { Op = 0x16 + value, Data = new byte[0] };
            if (value == (sbyte)value) return new Step { Op = 0x1F, Data = new[] { (byte)value } };
            return new Step { Op = LoadNumber, Data = BitConverter.GetBytes(value) };
        }

        /// <summary>A step in the place of another: jumps to that one go to it.</summary>
        static void Become(Step step, Step other) { step.Op = other.Op; step.Data = other.Data; }

        const int ReadField = 0x7B, WriteField = 0x7D, ReadStatic = 0x7E, WriteStatic = 0x80, CallVirtual = 0x6F, Return = 0x2A, Constrained = 0xFE16, Tail = 0xFE14;

        /// <summary>The one step of a method that only reads or writes a field of the program, or returns a small number. Null for any other.</summary>
        internal Step Only(bool isStatic, int given)
        {
            int loaded = isStatic ? given : given + 1;   // (the object, then what the method is given)
            if (given > 1 || _steps.Count != loaded + 2 || _guards.Count > 0 || _steps[loaded + 1].Op != Return) return null;
            for (int i = 0; i < loaded; i++) if (_steps[i].Op != 0x02 + i) return null;
            var only = _steps[loaded];
            bool number = isStatic && given == 0 && only.Op >= 0x14 && only.Op <= 0x1E;
            bool field = only.Op == (given == 0 ? isStatic ? ReadStatic : ReadField : isStatic ? WriteStatic : WriteField) && only.Token >> 24 == 4;
            return number || field ? only : null;
        }

        /// <summary>Puts such steps in the place of calls. Returns how many.</summary>
        internal int ReadDirectly(Dictionary<uint, Step> direct, Action<uint, bool> uses)
        {
            int changed = 0, before = 0;
            foreach (var step in _steps)
            {
                Step only;
                if ((step.Op == Call || step.Op == CallVirtual) && before != Constrained && before != Tail && direct.TryGetValue(step.Token, out only))
                {
                    Become(step, only);
                    if (only.Data.Length > 0) uses(only.Token, only.Op == WriteField || only.Op == WriteStatic);
                    changed++;
                }
                before = step.Op;
            }
            return changed;
        }

        /// <summary>Load a smaller constant when the runtime can convert it back exactly as it compiles the method.</summary>
        internal void Shorten()
        {
            var steps = new List<Step>(_steps.Count);
            foreach (var step in _steps)
            {
                steps.Add(step);
                if (step.Op == LoadNumber && step.Token >= 128 && step.Token <= byte.MaxValue)
                {
                    // The short instruction loads a signed byte. Keep just its low eight bits.
                    Become(step, Number((sbyte)step.Token));
                    steps.Add(new Step { Op = ToByte, Data = new byte[0] });
                    continue;
                }
                if (step.Op != LoadFraction8 && step.Op != LoadFraction4) continue;
                bool wide = step.Op == LoadFraction8;
                double value = wide ? BitConverter.ToDouble(step.Data, 0) : BitConverter.ToSingle(step.Data, 0);
                if (value == 0 && 1 / value < 0) continue;   // keep negative zero
                if (Math.Abs(value) < (wide ? int.MaxValue : 128) && value == (int)value)
                    Become(step, Number((int)value));
                else if (wide && (double)(float)value == value)
                    Become(step, new Step { Op = LoadFraction4, Data = BitConverter.GetBytes((float)value) });
                else continue;
                steps.Add(new Step { Op = wide ? ToFraction8 : ToFraction4, Data = new byte[0] });
            }
            _steps = steps;
        }

        /// <summary>Texts that go straight into Words.Get, also those of a choice between two, become their places for Words.At.</summary>
        internal void Look(Trimmer program, uint get, uint at, Dictionary<string, int> places)
        {
            if (!_steps.Any(step => step.Op == Call && step.Token == get)) return;
            var jumps = _steps.Where(step => step.To != null).SelectMany(step => step.To.Distinct().Where(to => to != null), (step, to) => new { step, to })
                .ToLookup(jump => jump.to, jump => jump.step);
            var index = new Dictionary<Step, int>();
            for (int i = 0; i < _steps.Count; i++) index.Add(_steps[i], i);
            foreach (var call in _steps.Where(step => step.Op == Call && step.Token == get).ToList())
            {
                var texts = new List<Step>();
                var ends = new Stack<Step>();
                ends.Push(call);
                bool only = true;
                while (only && ends.Count > 0)
                {
                    var end = ends.Pop();
                    var before = _steps[index[end] - 1];
                    if (before.Op == LoadText && places.ContainsKey(program.Text(before.Token))) texts.Add(before);
                    else only = before.Op == Jump;
                    foreach (var jump in jumps[end]) { only &= jump.Op == Jump; ends.Push(jump); }
                }
                if (!only) continue;
                // A shared call reached from different branches needs the full index.
                if (texts.Count == 1 && !jumps.Contains(call))
                    call.Token = Label(program, texts[0], places[program.Text(texts[0].Token)], at);
                else
                {
                    foreach (var text in texts) Become(text, Number(places[program.Text(text.Token)]));
                    call.Token = at;
                }
            }
        }

        static uint Label(Trimmer program, Step step, int index, uint reader)
        {
            int offset = (index + 128) & ~255;
            Become(step, Number(index - offset));
            return offset == 0 ? reader : program.TextBlock(reader, offset);
        }

        /// <summary>Read the other selected texts from the pack, leaving short loop constants in place.</summary>
        internal void Read(Trimmer program, uint read, Dictionary<string, int> places, HashSet<string> shortTexts)
        {
            var steps = new List<Step>(_steps.Count);
            foreach (var step in _steps)
            {
                steps.Add(step);
                int place;
                if (step.Op != LoadText) continue;
                string text = program.Text(step.Token);
                if ((text.Length < Trimmer.Worth && !shortTexts.Contains(text)) || !places.TryGetValue(text, out place)) continue;
                uint reader = Label(program, step, place, read);
                steps.Add(new Step { Op = Call, Data = BitConverter.GetBytes(reader) });
            }
            _steps = steps;
        }

        /// <summary>The method as the file holds it: its head, the code with every jump as short as it can be, and the guarded parts.</summary>
        internal byte[] Write()
        {
            var far = new HashSet<Step>();
            int length;
            Func<Step, int> place = null;
            for (bool grew = true; ; )
            {
                length = 0;
                foreach (var step in _steps)
                {
                    step.At = length;
                    length += (step.Op > 0xFF ? 2 : 1) + (!step.Jumps ? step.Data.Length : far.Contains(step) ? 4 : 1);
                }
                int all = length;
                place = step => step == null ? all : step.At;
                if (!grew) break;
                grew = false;
                foreach (var step in _steps)
                    if (step.Jumps && !far.Contains(step) && place(step.To[0]) - step.At - 2 != (sbyte)(place(step.To[0]) - step.At - 2)) grew |= far.Add(step);
            }

            var made = new MemoryStream();
            var write = new BinaryWriter(made);
            if (length < 64 && _depth <= 8 && _variables == 0 && _guards.Count == 0) write.Write((byte)(length << 2 | 2));
            else
            {
                write.Write((ushort)(0x3003 | (_cleared ? 0x10 : 0) | (_guards.Count > 0 ? 8 : 0)));
                write.Write((ushort)_depth);
                write.Write(length);
                write.Write(_variables);
            }
            foreach (var step in _steps)
            {
                bool near = step.Jumps && !far.Contains(step);
                if (step.Op > 0xFF) write.Write((byte)0xFE);
                write.Write((byte)(!near ? step.Op : step.Op == Leave ? Leave + 1 : step.Op - Jump + 0x2B));
                if (near) write.Write((sbyte)(place(step.To[0]) - step.At - 2));
                else if (step.Jumps) write.Write(place(step.To[0]) - step.At - 5);
                else if (step.Op == Switch)
                {
                    write.Write(step.To.Length);
                    foreach (var to in step.To) write.Write(place(to) - step.At - 5 - 4 * step.To.Length);
                }
                else write.Write(step.Data);
            }
            if (_guards.Count == 0) return made.ToArray();
            while (made.Length % 4 != 0) write.Write((byte)0);
            Func<Guard, int[]> places = guard => new[] { place(guard.From), place(guard.To) - place(guard.From), place(guard.Handler), place(guard.HandlerTo) - place(guard.Handler) };
            bool small = _guards.Count < 21 && _guards.Select(places).All(at => at[0] <= 0xFFFF && at[1] <= 0xFF && at[2] <= 0xFFFF && at[3] <= 0xFF);
            write.Write(small ? 1 | 12 * _guards.Count + 4 << 8 : 0x41 | 24 * _guards.Count + 4 << 8);
            foreach (var guard in _guards)
            {
                int[] at = places(guard);
                if (small)
                {
                    write.Write((ushort)guard.Kind);
                    write.Write((ushort)at[0]); write.Write((byte)at[1]);
                    write.Write((ushort)at[2]); write.Write((byte)at[3]);
                }
                else
                {
                    write.Write(guard.Kind);
                    foreach (int value in at) write.Write(value);
                }
                write.Write(guard.Kind == 1 ? (uint)place(guard.Filter) : guard.Caught);
            }
            return made.ToArray();
        }
    }

    /// <summary>The other half of UI\Texts.cs. The two neighbors most often seen together become one sign, again and again, until no two
    /// are together often enough to be worth one. The signs used most take one byte, the others two.</summary>
    static class Packed
    {
        const int Often = 4;

        // After the one-byte signs, every remaining prefix has 256 two-byte codes. Zero marks a letter.
        static int ShortLimit(int count)
        {
            return Enumerable.Range(1, 255).Last(one => count + 1 - one <= (256 - one) * 256);
        }

        internal static byte[] Pack(List<string> texts, int translated)
        {
            // a letter is its own sign, a pair of signs one of those after the letters
            var pairs = new List<int[]>();
            var rows = texts.Select(text => text.Select(letter => (int)letter).ToArray()).ToArray();
            var counts = new Dictionary<long, int>();
            var where = new Dictionary<long, HashSet<int>>();
            var order = new SortedSet<long>();   // (how often a pair is there, then the pair, in one number: a sign takes 20 bits)
            Func<long, long> ranked = pair => (long)counts[pair] << 40 | pair;
            var changed = new HashSet<long>();
            Action<int, int[], int> count = (row, signs, by) =>
            {
                for (int i = 1; i < signs.Length; i++)
                {
                    long pair = (long)signs[i - 1] << 20 | (uint)signs[i];
                    int now;
                    counts.TryGetValue(pair, out now);
                    if (changed.Add(pair) && now >= Often) order.Remove(ranked(pair));
                    counts[pair] = now + by;
                    if (by < 0) continue;
                    HashSet<int> places;
                    if (!where.TryGetValue(pair, out places)) where.Add(pair, places = new HashSet<int>());
                    places.Add(row);
                }
            };
            Action settle = () =>
            {
                foreach (long pair in changed) if (counts[pair] >= Often) order.Add(ranked(pair));
                changed.Clear();
            };
            for (int row = 0; row < rows.Length; row++) count(row, rows[row], 1);
            settle();
            while (order.Count > 0)
            {
                long best = order.Max & (1L << 40) - 1;
                int first = (int)(best >> 20), second = (int)best & 0xFFFFF, sign = 0x10000 + pairs.Count;
                pairs.Add(new[] { first, second });
                foreach (int row in where[best].OrderBy(row => row))
                {
                    int[] signs = rows[row];
                    var now = new List<int>(signs.Length);
                    for (int i = 0; i < signs.Length; i++)
                        if (i + 1 < signs.Length && signs[i] == first && signs[i + 1] == second) { now.Add(sign); i++; }
                        else now.Add(signs[i]);
                    if (now.Count == signs.Length) continue;
                    count(row, signs, -1);
                    count(row, rows[row] = now.ToArray(), 1);
                }
                settle();
            }

            var used = new Dictionary<int, int>();
            foreach (int sign in rows.SelectMany(row => row).Concat(pairs.SelectMany(pair => pair)))
            {
                int times;
                used.TryGetValue(sign, out times);
                used[sign] = times + 1;
            }
            var all = used.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).Select(pair => pair.Key).ToList();
            int shorts = ShortLimit(all.Count);
            var numbers = new Dictionary<int, int>();
            foreach (int sign in all) numbers.Add(sign, numbers.Count + 1);   // (0 stands before a letter)

            // The first pass can miss overlapping pairs. Once the size of each sign
            // is known, choose the shortest encoding of each text, working backwards.
            var words = all.Where(sign => sign < 0x10000).ToDictionary(sign => sign, sign => ((char)sign).ToString());
            for (int i = 0; i < pairs.Count; i++) words.Add(0x10000 + i, words[pairs[i][0]] + words[pairs[i][1]]);
            var starting = all.ToLookup(sign => words[sign][0]);
            for (int row = 0; row < rows.Length; row++)
            {
                string text = texts[row];
                var cost = new int[text.Length + 1];
                var take = new int[text.Length];
                for (int i = text.Length - 1; i >= 0; i--)
                {
                    cost[i] = int.MaxValue;
                    foreach (int sign in starting[text[i]])
                    {
                        string word = words[sign];
                        int next = i + word.Length;
                        if (next > text.Length) continue;
                        int bytes = (numbers[sign] < shorts ? 1 : 2) + cost[next];
                        if (bytes >= cost[i] || string.CompareOrdinal(text, i, word, 0, word.Length) != 0) continue;
                        cost[i] = bytes;
                        take[i] = sign;
                    }
                }
                var chosen = new List<int>();
                for (int i = 0; i < text.Length; i += words[take[i]].Length) chosen.Add(take[i]);
                rows[row] = chosen.ToArray();
            }

            // The shortest encodings can leave whole pairs unused. Each pair refers only to earlier
            // signs, so one backward pass keeps all the definitions needed by the finished rows.
            var needed = new HashSet<int>(rows.SelectMany(row => row));
            for (int i = pairs.Count - 1; i >= 0; i--)
                if (needed.Contains(0x10000 + i)) needed.UnionWith(pairs[i]);
            all.RemoveAll(sign => !needed.Contains(sign));
            shorts = ShortLimit(all.Count);
            for (int i = 0; i < all.Count; i++) numbers[all[i]] = i + 1;

            var made = new MemoryStream();
            var write = new BinaryWriter(made);
            Action<BinaryWriter, int> put = (to, sign) =>
            {
                int number = numbers[sign], far = number - shorts;
                if (far >= 0) to.Write((byte)(shorts + (far >> 8)));
                to.Write((byte)(far >= 0 ? far : number));
            };
            write.Write((byte)shorts);
            write.Write((ushort)all.Count);
            write.Write((ushort)texts.Count);
            write.Write((ushort)translated);
            foreach (int sign in all)
                if (sign < 0x10000) { write.Write((byte)0); write.Write((ushort)sign); }
                else foreach (int part in pairs[sign - 0x10000]) put(write, part);
            foreach (var row in rows)
            {
                var text = new MemoryStream();
                var letters = new BinaryWriter(text);
                foreach (int sign in row) put(letters, sign);
                if (text.Length >= 255) { write.Write((byte)255); write.Write((ushort)text.Length); } else write.Write((byte)text.Length);
                write.Write(text.ToArray());
            }
            return made.ToArray();
        }
    }
}
