using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The filters of a search are words in its box (size:>1gb, video:).  Here they are chosen from menus and said in plain words.
    public partial class SearchView
    {
        /// <summary>A filter offered with a click: its words, and what it writes into the box.</summary>
        internal readonly struct Offer
        {
            internal readonly string Name, Token;
            internal readonly NameSearch.TermKind Of;
            internal readonly FileCategory Kind;

            internal Offer(NameSearch.TermKind of, string token, string name, FileCategory kind = FileCategory.Other) => (Of, Token, Name, Kind) = (of, token, name, kind);
        }

        internal static readonly (FileCategory Kind, string Token)[] KindTokens =
        {
            (FileCategory.Video, "video:"), (FileCategory.Audio, "audio:"), (FileCategory.Images, "pic:"), (FileCategory.Documents, "doc:"),
            (FileCategory.Archives, "zip:"), (FileCategory.Apps, "exe:"), (FileCategory.Code, "code:"),
        };

        internal static IEnumerable<Offer> Kinds() =>
            KindTokens.Select(kind => new Offer(NameSearch.TermKind.Category, kind.Token, Words.Get(FileTypes.ShortName(kind.Kind)), kind.Kind));

        internal static readonly Offer FilesOnly = new Offer(NameSearch.TermKind.Files, "file:", Words.Get("Files only"));
        static readonly Offer FoldersOnly = new Offer(NameSearch.TermKind.Folders, "folder:", Words.Get("Folders only"));

        internal static IEnumerable<Offer> Sizes()
        {
            Offer More(string token, long bytes) => new Offer(NameSearch.TermKind.Size, "size:>" + token, string.Format(Words.Get("More than {0}"), Format.Limit(bytes)));
            yield return More("100mb", 100L << 20);
            yield return More("1gb", 1L << 30);
            yield return More("10gb", 10L << 30);
            yield return new Offer(NameSearch.TermKind.Size, "size:<1mb", string.Format(Words.Get("Less than {0}"), Format.Limit(1L << 20)));
            yield return new Offer(NameSearch.TermKind.Size, "size:empty", Words.Get("Empty"));
        }

        internal static IEnumerable<Offer> Times() => new[]
        {
            ("today", "Today"), ("7days", "Last 7 days"), ("30days", "Last 30 days"), ("<1year", "Older than 1 year"), ("<3years", "Older than 3 years"),
        }.Select(time => new Offer(NameSearch.TermKind.Date, "date:" + time.Item1, Words.Get(time.Item2)));

        static IEnumerable<Offer> Attributes() => new[]
        {
            ("is:hidden", "Hidden"), ("is:readonly", "Read-only"), ("is:system", "System"), ("is:compressed", "Compressed"),
            ("is:encrypted", "Encrypted"), ("is:offline", "Online only"), ("is:sparse", "Sparse"), ("is:noext", "No extension"),
        }.Select(mark => new Offer(mark.Item1 == "is:noext" ? NameSearch.TermKind.NoExtension : NameSearch.TermKind.Attribute, mark.Item1, Words.Get(mark.Item2)));

        void FillFilters(ItemCollection items)
        {
            var menu = new PageMenu(items);
            var written = Written();
            menu.Heading(Words.Get("Show only"));
            void Group(string name, IEnumerable<Offer> offers)
            {
                var group = menu.Sub(Words.Get(name));
                foreach (var offer in offers)
                {
                    if (offer.Token == KindTokens[0].Token) group.Line();
                    group.Choice(offer.Name, written.Any(filter => Same(filter, offer.Token)), () => Choose(offer));
                }
            }
            Group("Kind", Kinds().Prepend(FoldersOnly).Prepend(FilesOnly));
            Group("Size", Sizes());
            Group("Last change", Times());
            Group("File attributes", Attributes());
        }

        static bool Same(NameSearch.Written filter, string token) => string.Equals(filter.Text, token, StringComparison.OrdinalIgnoreCase);

        /// <summary>The filters in the box: before an expression, where it is one.</summary>
        internal static List<NameSearch.Written> Written(SearchBox box)
        {
            string text = box.Text;
            if (box.ReadQuery().IsRegex) text = box.RegexEnabled ? "" : text.Substring(0, NameSearch.ExpressionAt(text));
            return NameSearch.Filters(text);
        }

        List<NameSearch.Written> Written() => Written(_box);

        /// <summary>The filter that a word may stand for: "video" or "hidden", in English or as the menus say it, and "1gb".</summary>
        internal static Offer? Meant(string word)
        {
            if (word.Length < 3 || word.IndexOfAny(new[] { ':', '"', '*', '?', '\\', '/', '|', '!' }) >= 0) return null;
            bool letters = char.IsLetter(word[0]);
            if (!letters && !char.IsLetter(word[word.Length - 1])) return null;   // (a number is part of a name)
            foreach (string way in letters ? new[] { word + ":", "is:" + word, "date:" + word } : new[] { "size:" + word })
                if (NameSearch.Filters(way) is { Count: 1 } read && read[0].Any is { Length: 1 } one && one[0].Text == null) return new Offer(one[0].Kind, way, InWords(read[0]));
            if (letters && word.Length > 3)
                foreach (var offer in Kinds().Append(FilesOnly).Append(FoldersOnly).Concat(Attributes()))
                    if (offer.Name.StartsWith(word, StringComparison.CurrentCultureIgnoreCase)) return offer;
            return null;
        }

        /// <summary>Whether two filters answer the same question, so that one chosen takes the place of the other: a file has one kind, and a
        /// folder has none.</summary>
        static bool Alike(NameSearch.TermKind a, NameSearch.TermKind b)
        {
            static bool SaysWhat(NameSearch.TermKind kind) => kind is NameSearch.TermKind.Files or NameSearch.TermKind.Folders or NameSearch.TermKind.Category
                or NameSearch.TermKind.Ext or NameSearch.TermKind.NoExtension;
            return a == b || SaysWhat(a) && SaysWhat(b);
        }

        /// <summary>Writes a filter into the box, in the place of those it would contradict; the same one again takes it out.</summary>
        internal void Choose(Offer offer)
        {
            var alike = Written().FindAll(filter => filter.Any.All(term => Alike(term.Kind, offer.Of) && !term.Not));
            var on = alike.Find(filter => Same(filter, offer.Token));
            string text = _box.RegexEnabled ? Asked() : _box.Text.TrimEnd();
            if (on != null) text = Without(text, on);
            else if (alike.Count > 0)
            {
                for (int i = alike.Count - 1; i > 0; i--) text = Without(text, alike[i]);
                var first = alike[0];
                // (video:trip asks for a word in the name too, which stays)
                string name = first.Any.Length == 1 && first.Any[0].Text != null ? first.Text.Substring(first.Text.IndexOf(':') + 1) : "";
                text = text.Remove(first.Start, first.Length).Insert(first.Start, offer.Token + (name.Length > 0 && !offer.Token.EndsWith(":") ? " " : "") + name);
            }
            else text = _box.ReadQuery().IsRegex ? offer.Token + " " + text.TrimStart() : (text + " " + offer.Token).TrimStart();
            _box.RegexEnabled = false;   // (an expression stands /between slashes/ behind the filters)
            Write(text);
        }

        // (looked up again: what is in front of it in the box may be longer than when its chip was made)
        void Remove(NameSearch.Written filter)
        {
            if (Written().Find(now => now.Text == filter.Text) is NameSearch.Written found) Write(Without(_box.Text, found));
        }

        /// <summary>The words without the filter, and without the space it leaves.</summary>
        static string Without(string text, NameSearch.Written filter)
        {
            text = text.Remove(filter.Start, filter.Length);
            int at = filter.Start;
            return at >= text.Length ? text.TrimEnd() : text[at] == ' ' && (at == 0 || text[at - 1] == ' ') ? text.Remove(at, 1) : text;
        }

        /// <summary>Puts a search into the box and makes it at once.</summary>
        internal void Write(string text)
        {
            _box.Text = text.TrimStart();
            _box.CaretIndex = _box.Text.Length;
            Run();
        }

        void ShowFilters(NameSearch.Query q)
        {
            var filters = q.IsEmpty ? new List<NameSearch.Written>() : Written();
            Filters.On = filters.Count;
            ActiveFilters.Show(() =>
            {
                string text = _box.Text;
                foreach (var filter in Enumerable.Reverse(Written())) text = Without(text, filter);
                Write(text.TrimEnd());
            }, filters.Select(filter => (InWords(filter), (Action)(() => Remove(filter)), filter.Text)).ToArray());
        }

        /// <summary>A filter in plain words; one that has none stays as it was typed.</summary>
        static string InWords(NameSearch.Written filter)
        {
            var terms = filter.Any;
            var first = terms[0];
            if (terms.Length > 1)
                return terms.All(term => term.Kind == NameSearch.TermKind.Category && !term.Not && term.Text == null)
                    ? string.Join(", ", terms.Select(term => Words.Get(FileTypes.ShortName(term.Category)))) : filter.Text;
            if (first.Not || first.Text != null && first.Kind != NameSearch.TermKind.Path) return filter.Text;
            string name = Kinds().Concat(Sizes()).Concat(Times()).Concat(Attributes()).FirstOrDefault(offer => Same(filter, offer.Token)).Name;
            if (name != null) return first.Kind == NameSearch.TermKind.Date ? Words.Get("Last change") + ": " + name : name;
            switch (first.Kind)
            {
                case NameSearch.TermKind.Files: return Words.Get("Files only");
                case NameSearch.TermKind.Folders: return Words.Get("Folders only");
                case NameSearch.TermKind.Category: return Words.Get(FileTypes.ShortName(first.Category));
                case NameSearch.TermKind.Ext: return Words.Get("Type") + ": " + string.Join(", ", first.Exts);
                case NameSearch.TermKind.Size:
                    string value = filter.Text.Substring(filter.Text.IndexOf(':') + 1);
                    string Say(string words, long bytes) => string.Format(Words.Get(words), Format.Limit(bytes));
                    if (first.Min == first.Max) return first.Max == 0 ? Words.Get("Empty") : Say("Exactly {0}", first.Min);
                    if (first.Max == long.MaxValue) return value.StartsWith(">") && !value.StartsWith(">=") ? Say("More than {0}", first.Min - 1) : Say("At least {0}", first.Min);
                    if (first.Min == 0) return value.StartsWith("<") && !value.StartsWith("<=") ? Say("Less than {0}", first.Max + 1) : Say("At most {0}", first.Max);
                    return Words.Get("Size") + ": " + Format.Limit(first.Min) + " – " + Format.Limit(first.Max);
                default: return filter.Text;
            }
        }
    }
}
