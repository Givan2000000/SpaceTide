using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
#if !NATIVE_PASTE
using System.Windows.Markup;
#endif

namespace Spacetide.UI
{
    /// <summary>Only labels and messages go through this lookup. Paths, queries and saved identifiers stay literal.</summary>
    internal static class Words
    {
        internal static readonly (string Label, string Code)[] Languages =
        {
            ("English", "en"), ("English (Canada)", "en-CA"), ("English (UK)", "en-GB"), ("العربية", "ar"), ("Deutsch", "de"), ("Español", "es"),
            ("Français", "fr"), ("Français (Canada)", "fr-CA"), ("हिन्दी", "hi"), ("Bahasa Indonesia", "id"), ("Italiano", "it"),
            ("日本語", "ja"), ("한국어", "ko"), ("Português (Brasil)", "pt"), ("Português (Portugal)", "pt-PT"), ("Русский", "ru"),
            ("简体中文", "zh"), ("繁體中文", "zh-Hant"), ("বাংলা", "bn"), ("Български", "bg"), ("Čeština", "cs"), ("Dansk", "da"), ("Ελληνικά", "el"), ("فارسی", "fa"),
            ("עברית", "he"), ("Hrvatski", "hr"), ("Magyar", "hu"), ("Bahasa Melayu", "ms"), ("Nederlands", "nl"), ("Norsk", "nb"), ("Polski", "pl"), ("Română", "ro"),
            ("Slovenčina", "sk"), ("Srpski", "sr"), ("Suomi", "fi"), ("Svenska", "sv"),
            ("ไทย", "th"), ("Türkçe", "tr"), ("Українська", "uk"), ("اردو", "ur"), ("Tiếng Việt", "vi")
        };

        // read while the window is being made: the texts of the language in the order of its file, and each by its English text
        static Task<string[]> _rows;
        static Task<Dictionary<string, string>> _labels;
        internal static bool Translated => _labels != null;
        /// <summary>The language this run shows, as <see cref="Initialize"/> chose it ("en", "de", ...).</summary>
        internal static string Code { get; private set; } = "en";

        internal static string Preference(string code)
        {
            foreach (var language in Languages)
                if (string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase)) return language.Code;
            return "";
        }

        internal static string Resolve(string preference, CultureInfo display, CultureInfo installed)
        {
            string code = Preference(preference);
            if (code != "") return code;
            var windows = display == CultureInfo.InvariantCulture ? installed : display;
            return Nearest(windows);
        }

        /// <summary>What comes closest to the language of Windows: its region (fr-CA), its script (zh-TW, zh-Hant), the language, or one its readers know.</summary>
        static string Nearest(CultureInfo windows)
        {
            string language = windows.TwoLetterISOLanguageName, region = windows.Name.Length == 5 ? windows.Name.Substring(3) : "";
            string known = language switch
            {
                "en" => region is "" or "US" or "PH" or "CA" ? "" : "en-GB",
                "pt" => region is "" or "BR" ? "" : "pt-PT",
                "no" or "nn" => "nb",
                "bs" => "hr",
                _ => ""
            };
            string code = Preference(known);
            for (var culture = windows; code == "" && culture.Name.Length > 0; culture = culture.Parent) code = Preference(culture.Name);
            return code == "" ? "en" : code;
        }

        /// <summary>The language a regional one belongs to, whose texts it has where it says nothing of its own ("fr-CA": "fr"); null for a
        /// whole language, and for English, which the program is written in.</summary>
        static string Whole(string code) => code.Length == 5 && code[2] == '-' && code[0] != 'e' ? code.Substring(0, 2) : null;

        // Capture the choice once per launch, before WPF creates the window or its controls. Regional
        // number and date formats remain independent of the language used for the interface.
        internal static void Initialize(string preference)
        {
            string code = Resolve(preference, CultureInfo.CurrentUICulture, CultureInfo.InstalledUICulture);
            _rows = code == "en" ? null : Task.Run(() => Rows(code));
            _labels = code == "en" ? null : Task.Run(() => Read(code, _rows));
            Code = code;
            Core.Region.TextsFromRight = FromRight(code);
        }

        /// <summary>A language read from right to left: its pages are laid out that way (Reading).</summary>
        internal static bool FromRight(string code) => code is "ar" or "fa" or "he" or "ur";

        internal static Dictionary<string, string> Read(string code) => Read(code, Task.Run(() => Fresh(code)));

        static Dictionary<string, string> Read(string code, Task<string[]> rows)
        {
            string[] keys = English(), translated = rows.Result;
            if (translated.Length != keys.Length) throw new InvalidDataException("Not every label is in " + code);
            var labels = new Dictionary<string, string>(keys.Length, StringComparer.Ordinal);
            for (int i = 0; i < keys.Length; i++) labels.Add(keys[i], translated[i].Length == 0 ? keys[i] : translated[i]);
            return labels;
        }

#if NATIVE_PASTE
        static string[] English() => Rows("en");

        static string[] Fresh(string code) => Rows(code);

        static string[] Rows(string code)
        {
            var rows = Core.TextPack.Rows("Languages." + code);
            string whole = Whole(code);
            if (whole == null) return rows;   // (an empty row stands for the English text)
            var texts = Core.TextPack.Rows("Languages." + whole);
            for (int i = 0; i < texts.Length; i++)
                if (rows[i].Length == 0) rows[i] = texts[i];
            return rows;
        }
#else
        internal static string[] English() => Texts.Translated() ?? Core.TextPack.Rows("Languages.en");

        static string[] Fresh(string code) => code == "en" ? English() : Core.Translation.Fresh(code, Whole(code), English);

        static string[] Rows(string code) => Core.Translation.Rows(code, Whole(code), English);

        /// <summary>Reads the language of a setting ahead, for the next start.</summary>
        internal static void Prepare(string preference)
        {
            string code = Resolve(preference, CultureInfo.CurrentUICulture, CultureInfo.InstalledUICulture);
            if (code != "en") Core.Translation.Prepare(code, Whole(code), English);
        }
#endif

        /// <summary>How long ago, as <see cref="Core.Format.Age(long)"/> says it, in the chosen language.</summary>
        internal static string Age(long time) => Core.Format.Age(time, _labels == null ? null : Get);

#if !NATIVE_PASTE
        /// <summary>A scan's name: the one its group was given, else as <see cref="Core.ScanSet.Label(string)"/> gives it, in the chosen language.</summary>
        internal static string Label(string target) => Settings.Current?.GroupName(target) ?? Core.ScanSet.Label(target, _labels == null ? null : Get);
#endif

        /// <summary>A part of a sentence that stands by itself: with a capital.  A name it begins with stays as it is written
        /// ("report.txt", "iTunes", "ext:").</summary>
        internal static string Alone(string text) => AloneIn(Code, text);

        internal static string AloneIn(string code, string text)
        {
            if (string.IsNullOrEmpty(text) || !char.IsLower(text[0]) || text.Length > 1 && char.IsUpper(text[1])) return text;
            for (int i = 1; i < text.Length && text[i] != ' ' && text[i] != '\n'; i++)
                if (text[i] == ':' || text[i] == '\\' || text[i] == '.' && i + 1 < text.Length && text[i + 1] != ' ' && text[i + 1] != '\n') return text;
            // (the capital of the language on screen, not of the region Windows is set to)
            char first = code != "tr" ? char.ToUpperInvariant(text[0]) : text[0] == 'i' ? '\u0130' : text[0] == '\u0131' ? 'I' : char.ToUpperInvariant(text[0]);
            return first + text.Substring(1);
        }

        /// <summary>A reason, or a few words, as the sentence it is where it stands by itself: with a capital, and the full stop of the
        /// language.  Each line on its own; one that begins with a path stays as it is.</summary>
        internal static string Sentence(string text) => SentenceIn(Code, text);

        internal static string SentenceIn(string code, string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            int line = text.IndexOf('\n');
            if (line >= 0) return SentenceIn(code, text.Substring(0, line).TrimEnd('\r')) + "\n" + SentenceIn(code, text.Substring(line + 1));
            if (text.StartsWith("\\\\", StringComparison.Ordinal) || text.Length > 2 && text[1] == ':' && text[2] == '\\') return text;
            // (no stop after a sign that ends it already, nor after a path, where it would read as part of the name)
            bool ended = ".!?\u2026:;\u3002\uFF01\uFF1F\u0964\u06D4\u061F".IndexOf(text[text.Length - 1]) >= 0 ||
                text.IndexOf('\\', text.LastIndexOf(' ') + 1) >= 0 ||
                // A file name can contain spaces. A reason following the path starts a new clause.
                text.LastIndexOf('\\') > text.LastIndexOf(": ", StringComparison.Ordinal);
            return AloneIn(code, text) + (ended ? "" : code switch { "zh" or "zh-Hant" or "ja" => "\u3002", "hi" or "bn" => "\u0964", "ur" => "\u06D4", "th" => "", _ => "." });
        }

        /// <summary>A sentence that goes on: without its full stop, whichever sign the language ends one with.</summary>
        internal static string Unended(string text) => text.TrimEnd('.', '\u3002', '\u0964', '\u06D4');

        /// <summary>A number stays on one line with the word after it: "4 h", "3 files".</summary>
        internal static string Unbroken(string text)
        {
            var signs = text.ToCharArray();
            for (int i = 1; i < signs.Length - 1; i++)
                if (signs[i] == ' ' && char.IsDigit(signs[i - 1]) && char.IsLetter(signs[i + 1])) signs[i] = '\u00A0';
            return new string(signs);
        }

        /// <summary>The first sentence or line of a note, which says what it is about, and the rest of it.  (A short word with a point,
        /// as in "Dr. Jones", ends none.)</summary>
        internal static (string First, string More) Parted(string text)
        {
            for (int i = 0; i < text.Length - 1; i++)
            {
                char sign = text[i], next = text[i + 1];
                if (sign == '\n') return (text.Substring(0, i), text.Substring(i + 1));
                bool ends = sign == '\u3002' || next == ' ' && (sign == '\u0964' || sign == '\u06D4' ||
                    (sign == '.' || sign == '!') && i + 2 < text.Length && !char.IsLower(text[i + 2]) && !char.IsDigit(text[i + 2]) && i >= 4 && text.IndexOf(' ', i - 4, 4) < 0);
                if (ends) return (sign == '!' ? text.Substring(0, i + 1) : text.Substring(0, i), text.Substring(i + 1).Trim());
            }
            return (text, "");
        }

#if TESTS
        /// <summary>--pseudo-words: each label the language files have shows as ⟦English⟧, so text without the marks is
        /// text that never reaches them.</summary>
        internal static bool Pseudo;
#endif

        /// <summary>What F5 is called in the texts, where the keys chosen have another use for it; null for F5.</summary>
        internal static string Refreshing;

        internal static string Get(string english)
        {
            return Keyed(Look(english));
        }

        /// <summary>A text with F5 under the name it goes by now; Ctrl+F5 stays as it is.</summary>
        internal static string Keyed(string text)
        {
            if (Refreshing == null || text == null) return text;
            // (no Regex: the paste helper has this file too, and would grow by a third of a megabyte)
            for (int at = 0; (at = text.IndexOf("F5", at, StringComparison.Ordinal)) >= 0; at += 2)
            {
                if (at > 0 && text[at - 1] == '+') continue;
                text = text.Substring(0, at) + Refreshing + text.Substring(at + 2);
                at += Refreshing.Length - 2;
            }
            return text;
        }

        /// <summary>The word behind a number, as the language counts.  Where two to four have a form of their own, it stands behind the one for
        /// one ("файл|файла"); the text for many is that for five ("файлов").</summary>
        /// <param name="of">Behind "of", as in "3 of 12 files": the case may be another there.</param>
        internal static string Counted(long count, string one, string many, bool of = false) => CountedIn(Code, Getting, count, one, many, of);

        static readonly Func<string, string> Getting = Get;

        internal static string CountedIn(string code, Func<string, string> get, long count, string one, string many, bool of = false)
        {
            int form = Form(code, count);
            // (the form for two is the genitive of one in Russian, Serbian and Croatian; the others have that of many for all but one)
            if (of) form = code switch { "ru" => form == 0 ? 1 : 2, "sr" or "hr" => form == 0 ? 1 : form, "uk" or "pl" or "cs" or "sk" => count == 1 ? 0 : 2, _ => form };
            if (form == 2) return (code == "ro" ? "de " : "") + get(many);   // ("19 fișiere, 20 de fișiere")
            string word = get(one);
            int bar = word.IndexOf('|');
            return form == 0 ? bar < 0 ? word : word.Substring(0, bar) : bar < 0 ? get(many) : word.Substring(bar + 1);
        }

        /// <summary>Which form a number takes, by the plural rules of Unicode: 0 that of one, 1 that of two, 2 that of five.</summary>
        internal static int Form(string code, long count)
        {
            long ten = count % 10, hundred = count % 100;
            bool few = ten >= 2 && ten <= 4 && (hundred < 12 || hundred > 14);
            return code switch
            {
                "ru" or "uk" or "sr" or "hr" => ten == 1 && hundred != 11 ? 0 : few ? 1 : 2,
                "pl" => count == 1 ? 0 : few ? 1 : 2,
                "cs" or "sk" => count == 1 ? 0 : count >= 2 && count <= 4 ? 1 : 2,
                "ro" => count == 1 ? 0 : count == 0 || hundred >= 1 && hundred <= 19 ? 1 : 2,
                _ => count == 1 ? 0 : 2
            };
        }

        static string Look(string english)
        {
            if (_labels == null || english == null || !_labels.Result.TryGetValue(english, out string label)) return english;
#if TESTS
            if (Pseudo) return "\u27E6" + english + "\u27E7";
#endif
            return label;
        }

#if !NATIVE_PASTE
        /// <summary>The same for a text written in the code: the build that people run knows it by its place (Build\Trim.cs).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string At(int text)
        {
            string label = _rows == null ? "" : _rows.Result[text];
            if (label.Length == 0) label = Texts.Get(text);
#if TESTS
            if (Pseudo) label = "\u27E6" + Texts.Get(text) + "\u27E7";
#endif
            return Keyed(label);
        }
#endif
    }

#if !NATIVE_PASTE
    [MarkupExtensionReturnType(typeof(string))]
    public sealed class TrExtension : MarkupExtension
    {
        readonly string _english;
        public TrExtension(string english) => _english = english;
        public override object ProvideValue(IServiceProvider serviceProvider) => Words.Get(_english);
    }
#endif
}
