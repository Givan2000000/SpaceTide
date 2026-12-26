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
            ("English", "en"), ("العربية", "ar"), ("Deutsch", "de"), ("Español", "es"),
            ("Français", "fr"), ("हिन्दी", "hi"), ("Bahasa Indonesia", "id"), ("Italiano", "it"),
            ("日本語", "ja"), ("한국어", "ko"), ("Português (Brasil)", "pt"), ("Русский", "ru"),
            ("简体中文", "zh"), ("বাংলা", "bn"), ("Čeština", "cs"), ("فارسی", "fa"),
            ("Bahasa Melayu", "ms"), ("Nederlands", "nl"), ("Polski", "pl"), ("Svenska", "sv"),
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
            code = Preference(windows.TwoLetterISOLanguageName);
            return code == "" ? "en" : code;
        }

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
        internal static bool FromRight(string code) => code == "ar" || code == "fa" || code == "ur";

        internal static Dictionary<string, string> Read(string code) => Read(code, Task.Run(() => Rows(code)));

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
#else
        static string[] English() => Texts.Translated() ?? Rows("en");
#endif

        static string[] Rows(string code)
        {
            using var pack = typeof(Words).Assembly.GetManifestResourceStream("Languages." + code);
            return Core.TextPack.Read(pack).Split('\n');
        }

        /// <summary>How long ago, as <see cref="Core.Format.Age(long)"/> says it, in the chosen language.</summary>
        internal static string Age(long time) => Core.Format.Age(time, _labels == null ? null : Get);

        /// <summary>A scan's name, as <see cref="Core.ScanSet.Label(string)"/> gives it, in the chosen language.</summary>
        internal static string Label(string target) => Core.ScanSet.Label(target, _labels == null ? null : Get);

        /// <summary>A part of a sentence that stands by itself.</summary>
        internal static string Alone(string text) => string.IsNullOrEmpty(text) ? text : char.ToUpper(text[0]) + text.Substring(1);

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
