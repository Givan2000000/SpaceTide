using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace Spacetide.Core.Recover
{
    /// <summary>A Word, Excel, PowerPoint or OpenDocument file is a ZIP archive: which of its entries is what, and the first words in one.</summary>
    static class DocumentParts
    {
        internal enum Kind { Text, Sheet, Slide, Picture, Other }

        const int MostRead = 1 << 20, MostLines = 6, MostLetters = 100;

        internal static bool Knows(string name) =>
            FileChecks.Extension(name).ToLowerInvariant() is "docx" or "docm" or "dotx" or "xlsx" or "xlsm" or "pptx" or "pptm" or "odt" or "ods" or "odp";

        /// <summary>What an entry is; a sheet and a slide have their number in the name.</summary>
        internal static (Kind Kind, int Number) Of(string entry)
        {
            string name = entry.ToLowerInvariant();
            int Number(string before) => name.StartsWith(before, StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal) &&
                int.TryParse(name.Substring(before.Length, name.Length - before.Length - 4), out int number) ? number : -1;
            if (name is "word/document.xml" or "content.xml" or "xl/sharedstrings.xml") return (Kind.Text, 0);
            if (Number("xl/worksheets/sheet") is int sheet && sheet >= 0) return (Kind.Sheet, sheet);
            if (Number("ppt/slides/slide") is int slide && slide >= 0) return (Kind.Slide, slide);
            return (name.Contains("/media/") || name.StartsWith("pictures/", StringComparison.Ordinal) ? Kind.Picture : Kind.Other, 0);
        }

        /// <summary>The first lines of a part, short enough for a tip; null: it holds no words. A sheet's are in a part of their own.</summary>
        internal static string Words(Stream part, Stream strings)
        {
            var shared = strings == null ? null : Lines(strings, null).ToList();
            return Short(part == null ? null : Lines(part, shared));
        }

        internal static string Short(IEnumerable<string> lines)
        {
            string words = string.Join("\n", (lines ?? Enumerable.Empty<string>()).Select(line => line.Trim()).Where(line => line.Length > 0).Take(MostLines)
                .Select(line => line.Length <= MostLetters ? line : line.Substring(0, MostLetters) + "…"));
            return words.Length > 0 ? words : null;
        }

        /// <summary>The words of a part, line by line, as far as it can be read. A small file can unpack to a very large one: only its beginning is.</summary>
        static IEnumerable<string> Lines(Stream part, List<string> strings)
        {
            var start = new byte[MostRead];
            int length;
            using (part)
                try { length = FileChecks.ReadUpTo(part, start, MostRead); }
                catch (InvalidDataException) { yield break; }
            using var xml = XmlReader.Create(new MemoryStream(start, 0, length), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            string value = "";
            bool More()
            {
                try
                {
                    if (!xml.Read()) return false;
                    if (xml.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace) value = xml.Value;     // (long ones are only read here)
                    return true;
                }
                catch (XmlException) { return false; }
            }
            var line = new StringBuilder();
            // (no more of a line than a tip can show: a small file can name a long text many thousand times)
            void Add(string words) => line.Append(words, 0, Math.Max(0, Math.Min(words.Length, 4 * MostLetters - line.Length)));
            string inside = "";
            bool named = false;                 // the cell names one of the strings by its number
            while (More())
            {
                string name = xml.LocalName;
                if (xml.NodeType == XmlNodeType.Element)
                {
                    if (name == "c")
                    {
                        named = xml.GetAttribute("t") == "s";
                        if (line.Length > 0) Add(" · ");
                    }
                    else if (name is "tab" or "br" or "line-break" or "s") Add(" ");
                    if (!xml.IsEmptyElement) inside = name;
                }
                // Word, Excel and PowerPoint write words into "t" and a cell's value into "v", OpenDocument right into its paragraphs.
                else if (xml.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace)
                {
                    if (inside == "v" && named) Add(int.TryParse(value, out int number) && number >= 0 && number < strings?.Count ? strings[number] : "…");
                    else if (inside is "v" or "t" or "p" or "h" or "span" or "a") Add(value);
                }
                else if (xml.NodeType == XmlNodeType.EndElement)
                {
                    inside = name is "span" or "a" ? "p" : "";
                    if (!(name is "p" or "h" or "row" or "si")) continue;
                    yield return line.ToString();
                    line.Clear();
                }
            }
            if (line.Length > 0) yield return line.ToString();
        }
    }
}
