using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection.Emit;
using System.Text;

/// <summary>
/// A step of the build (Trim.targets): writes the compiled program anew without what no run reads, and with what is left stored in
/// less room.
///
/// Left out: the names of parameters, marks such as CompilerGenerated on what the compiler made, constants (their value stands
/// where they are used) and the list of properties, except those a page or a text of the program names.
/// Stored in less room: the longer texts (Packed, read by UI\Texts.cs), the pages (UI\PackedPages.cs), names of fields, the names the
/// compiler gave to lambdas and the types it made, methods with the same code, and whole numbers written as fractions.
///
/// What a method does stays as it was, and so do the names of methods and types, which a crash report lists. Of the compiler's own
/// names, "&lt;Save&gt;b__12_3" reads "&gt;Save" there: a lambda in Save.
/// The tables and the code are those of ECMA-335, partitions II and III.
/// </summary>
public class TrimSpaceTide : Microsoft.Build.Utilities.Task
{
    public string Program { get; set; }
    /// <summary>The translations of one language: the texts in its first column are the ones every language has.</summary>
    public string Language { get; set; }
    /// <summary>The developer copy names fields in what it reports.</summary>
    public bool KeepFieldNames { get; set; }

    public override bool Execute()
    {
        byte[] program = File.ReadAllBytes(Program);
        var trimmer = new Trimmer(program);
        if (trimmer.IsTrimmed) return true;
        var texts = File.ReadLines(Language).Select(line => line.Split('\t')[0]).OrderBy(text => text, StringComparer.Ordinal).ToList();
        byte[] trimmed = trimmer.Trim(texts, KeepFieldNames);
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

        const int TypeRef = 1, Type = 2, Field = 4, Method = 6, Param = 8, MemberRef = 10, Mark = 12, Signature = 17, PropertyMap = 21, Property = 23,
            FieldAddress = 29, Resource = 40, Nested = 41, TypeParameter = 42;
        const int InOrOut = 3, Marshalled = 0x2000;   // what calls into Windows read of a parameter
        const int Literal = 0x40;                     // a constant
        internal const int Worth = 16;                         // a text of fewer letters stays as it is: it may be compared in a loop over files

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

        internal byte[] Trim(List<string> texts, bool keepFieldNames)
        {
            foreach (var method in _rows[Method])
                if (method[0] != 0 && !_code.ContainsKey(method[0])) _code.Add(method[0], new Code(this, At((int)method[0])));

            // what a page or a text of the program names is found by its name, and keeps it
            string named = string.Join("\n", _code.Values.SelectMany(code => code.Texts(this)).Distinct()) + "\n" +
                Encoding.GetEncoding(28591).GetString(_resources.Single(resource => resource.Key.EndsWith(".g.resources")).Value);
            // (most names are known to be absent by three letters of theirs that never stand together)
            Func<string, int, int> three = (text, i) => (text[i] & 0xFF) << 16 | (text[i + 1] & 0xFF) << 8 | text[i + 2] & 0xFF;
            var together = new System.Collections.BitArray(1 << 24);
            for (int i = 2; i < named.Length; i++) together[three(named, i - 2)] = true;
            Func<uint, bool> isNamed = at =>
            {
                string name = Name(at);
                for (int i = 2; i < name.Length; i++) if (!together[three(name, i - 2)]) return false;
                return named.IndexOf(name, StringComparison.Ordinal) >= 0;
            };
            var enums = new HashSet<int>();
            for (int type = 0; type < _rows[Type].Count; type++)
                if ((_rows[Type][type][3] & 3) == 1 && Name(_rows[TypeRef][(int)(_rows[Type][type][3] >> 2) - 1][1]) == "Enum") enums.UnionWith(Members(Type, type, 4, Field));

            // parameters: those with a flag that calls into Windows need stay
            Drop(Param, row => (_rows[Param][row][0] & (InOrOut | Marshalled)) == 0);
            _rows[Mark].RemoveAll(row => Marks.Contains(MarkName(row[1])));
            Drop(Property, row => !isNamed(_rows[Property][row][1]) && Name(_rows[Property][row][1]) != "Item");
            RenameMade();
            if (!keepFieldNames) RenameFields(field => enums.Contains(field) || isNamed(_rows[Field][field][1]));
            uint[] fields = Drop(Field, field => (_rows[Field][field][0] & Literal) != 0 && !enums.Contains(field));
            foreach (var code in _code.Values)
            {
                code.Each(Field, row => fields[row]);
                code.Shorten();
            }
            PackTexts(texts);
            for (int i = 0; i < _resources.Count; i++)
                if (_resources[i].Key.EndsWith(".g.resources")) _resources[i] = new KeyValuePair<string, byte[]>(_resources[i].Key, Pages(_resources[i].Value));
            return Assemble();
        }

        /// <summary>The rows of another table that belong to a row: from the one it names to the one the next row names.</summary>
        IEnumerable<int> Members(int table, int row, int column, int other)
        {
            int first = (int)_rows[table][row][column] - 1, end = row + 1 < _rows[table].Count ? (int)_rows[table][row + 1][column] - 1 : _rows[other].Count;
            return Enumerable.Range(first, end - first);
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
                    _rows[pair.Key] = _rows[pair.Key].OrderBy(row => row[column]).ToList();   // (these tables are looked up by halving)
                }
            }
            _rows[dropped] = kept;
            return place;
        }

        // ---- names

        /// <summary>What the compiler calls "&lt;Save&gt;b__12_3" becomes "&gt;Save", or "2&gt;Save" for one more with the same parameters:
        /// kept as one name with "Save", which ends it. "&lt;Save&gt;g__Ask|12_4" becomes "Save.Ask", the class of what a lambda uses
        /// "c12_3", and what an asynchronous "Save" runs as "Save". Types with type parameters stay: the code asks for them by name.</summary>
        void RenameMade()
        {
            var open = Open();
            var methods = _rows[Method];
            for (int type = 0; type < _rows[Type].Count; type++)
            {
                if (open.Contains(type)) continue;
                var taken = new HashSet<string>(Members(Type, type, 5, Method).Select(method => Name(methods[method][3]) + "|" + Blob(methods[method][4])));
                foreach (int method in Members(Type, type, 5, Method))
                {
                    string made = MadeName(Name(methods[method][3]));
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
        /// "&lt;&lt;Save&gt;b__3&gt;d" ">Save". Null for a name of another kind. (UI\WarmUp.cs reads these names.)</summary>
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
            HashSet<uint> own = new HashSet<uint>();
            for (int type = 0; type < _rows[Type].Count; type++)
            {
                string name = Name(_rows[Type][type][1]);
                if (name != "Words" && name != "Texts" || Name(_rows[Type][type][2]) != "Spacetide.UI") continue;
                foreach (int method in Members(Type, type, 5, Method))
                {
                    uint token = (uint)(Method << 24 | method + 1);
                    string called = Name(_rows[Method][method][3]);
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
            foreach (string text in codes.SelectMany(code => code.Texts(this)))
                if (text.Length >= Worth && !places.ContainsKey(text)) places.Add(text, places.Count);
            foreach (var code in codes) code.Read(this, read, places);
            _texts = Packed.Pack(places.OrderBy(pair => pair.Value).Select(pair => pair.Key).ToList(), texts.Count);
            int english = _resources.FindIndex(resource => resource.Key == "Languages.en");
            _resources[english] = new KeyValuePair<string, byte[]>("Texts", _texts);
            _rows[Resource][english][2] = Named("Texts");
        }

        internal string Text(uint token)
        {
            var text = Blob("#US", (int)(token & 0xFFFFFF));
            var letters = new char[text.Count / 2];   // (as they are: Encoding.Unicode changes half of a pair that stands alone)
            Buffer.BlockCopy(_file, text.Offset, letters, 0, letters.Length * 2);
            return new string(letters);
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
            int from = _streams[heap].Offset + at, first = _file[from];
            return first < 0x80 ? new ArraySegment<byte>(_file, from + 1, first)
                : first < 0xC0 ? new ArraySegment<byte>(_file, from + 2, (first & 0x3F) << 8 | _file[from + 1])
                : new ArraySegment<byte>(_file, from + 4, (first & 0x1F) << 24 | _file[from + 1] << 16 | _file[from + 2] << 8 | _file[from + 3]);
        }

        string Blob(uint at)
        {
            var blob = Blob("#Blob", (int)at);
            return Convert.ToBase64String(_file, blob.Offset, blob.Count);
        }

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

        /// <summary>The names still used, one that ends another inside it.</summary>
        byte[] Names(Dictionary<uint, uint> places)
        {
            var heap = new MemoryStream();
            heap.WriteByte(0);
            string last = "";
            uint start = 0;
            foreach (var name in Used('s').Distinct().Select(at => new { At = at, Text = Name(at), Turned = new string(Name(at).Reverse().ToArray()) })
                .OrderByDescending(name => name.Turned, StringComparer.Ordinal))
            {
                if (name.Text.Length > 0 && !last.EndsWith(name.Text, StringComparison.Ordinal))
                {
                    start = (uint)heap.Length;
                    byte[] text = Encoding.UTF8.GetBytes(last = name.Text);
                    heap.Write(text, 0, text.Length);
                    heap.WriteByte(0);
                }
                places[name.At] = name.Text.Length == 0 ? 0 : start + (uint)(Encoding.UTF8.GetByteCount(last) - Encoding.UTF8.GetByteCount(name.Text));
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
                int from = _streams["#Blob"].Offset + (int)at;
                places[at] = (uint)heap.Length;
                heap.Write(_file, from, blob.Offset + blob.Count - from);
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
        sealed class Step
        {
            internal int Op, At;        // At is its place in the code
            internal byte[] Data;
            internal Step[] To;         // where a jump goes; null is the end of the code
            internal uint Token { get { return BitConverter.ToUInt32(Data, 0); } set { Data = BitConverter.GetBytes(value); } }
            internal bool Jumps { get { return Op >= 0x38 && Op <= 0x44 || Op == Leave; } }
        }

        sealed class Guard { internal int Kind; internal Step From, To, Handler, HandlerTo, Filter; internal uint Caught; }

        const int LoadText = 0x72, LoadNumber = 0x20, LoadFraction4 = 0x22, LoadFraction8 = 0x23, ToFraction4 = 0x6B, ToFraction8 = 0x6C, Call = 0x28,
            Jump = 0x38, Switch = 0x45, Leave = 0xDD;
        static readonly Dictionary<int, OperandType> Ops = typeof(OpCodes).GetFields().Select(field => (OpCode)field.GetValue(null))
            .ToDictionary(op => op.Value & 0xFFFF, op => op.OperandType);

        readonly int _depth;
        readonly bool _cleared;
        readonly uint _variables;
        List<Step> _steps = new List<Step>();
        readonly List<Guard> _guards = new List<Guard>();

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

        /// <summary>The rows of a table the code names.</summary>
        internal void Each(int table, Func<uint, uint> now)
        {
            foreach (var step in _steps)
            {
                var kind = Ops[step.Op];
                if ((kind == OperandType.InlineField || kind == OperandType.InlineTok) && step.Token >> 24 == table)
                    step.Token = (uint)table << 24 | now(step.Token & 0xFFFFFF);
            }
        }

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

        /// <summary>A whole number written as a fraction takes 9 bytes. As a whole number that is then turned into one it takes 2 or 3,
        /// and the runtime does that when it compiles the method.</summary>
        internal void Shorten()
        {
            var steps = new List<Step>(_steps.Count);
            foreach (var step in _steps)
            {
                steps.Add(step);
                if (step.Op != LoadFraction8 && step.Op != LoadFraction4) continue;
                bool wide = step.Op == LoadFraction8;
                double value = wide ? BitConverter.ToDouble(step.Data, 0) : BitConverter.ToSingle(step.Data, 0);
                if (!(Math.Abs(value) < (wide ? int.MaxValue : 128)) || value != (int)value || value == 0 && 1 / value < 0) continue;
                Become(step, Number((int)value));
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
                foreach (var text in texts) Become(text, Number(places[program.Text(text.Token)]));
                call.Token = at;
            }
        }

        /// <summary>The other longer texts are read from the pack.</summary>
        internal void Read(Trimmer program, uint read, Dictionary<string, int> places)
        {
            var steps = new List<Step>(_steps.Count);
            foreach (var step in _steps)
            {
                steps.Add(step);
                int place;
                if (step.Op != LoadText) continue;
                string text = program.Text(step.Token);
                if (text.Length < Trimmer.Worth || !places.TryGetValue(text, out place)) continue;
                Become(step, Number(place));
                steps.Add(new Step { Op = Call, Data = BitConverter.GetBytes(read) });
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
            int shorts = Enumerable.Range(1, 255).Where(one => all.Count + 1 - one <= (256 - one) * 256)
                .OrderByDescending(one => all.Take(one - 1).Sum(sign => used[sign])).First();
            var numbers = new Dictionary<int, int>();
            foreach (int sign in all) numbers.Add(sign, numbers.Count + 1);   // (0 stands before a letter)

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
