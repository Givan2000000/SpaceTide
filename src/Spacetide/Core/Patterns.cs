using System;
using System.Text.RegularExpressions;

namespace Spacetide.Core
{
    /// <summary>
    /// What the places a regular expression is typed have in common - Search, Rename's Replace, the name filters: the
    /// pattern made once, with a time limit, and when it cannot be used, why not in words a person can act on.  .NET
    /// says "parsing "(" - Not enough )'s."; this says which bracket is missing and how to write the character itself.
    /// </summary>
    public static class Patterns
    {
        internal const int MatchMilliseconds = 250;

        internal static bool Unwrap(ref string pattern)
        {
            if (pattern.Length <= 2 || pattern[0] != '/' || pattern[pattern.Length - 1] != '/') return false;
            pattern = pattern.Substring(1, pattern.Length - 2);
            return true;
        }

        /// <summary>The pattern, or null with the reason in <paramref name="problem"/>.  The time limit is for one
        /// name: a pattern that tries every way to split a long name must not hold everything up.  <paramref name="say"/>
        /// puts the reason into the reader's language (the UI passes its word list in); without it the reason is in English.</summary>
        public static Regex Make(string pattern, bool matchCase, int milliseconds, out string problem, Func<string, string> say = null)
        {
            problem = null;
            try { return new Regex(pattern, (matchCase ? RegexOptions.None : RegexOptions.IgnoreCase) | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(milliseconds)); }
            catch (ArgumentException ex)
            {
                problem = Explain(ex.Message, pattern, say);
                return null;
            }
        }

        /// <summary>
        /// .NET's reason a pattern cannot be used, in plain words.  Its messages are matched by their English text; on
        /// a Windows that has them in another language they are shown as they are, without the "parsing ..." in front.
        /// </summary>
        internal static string Explain(string message, string pattern, Func<string, string> say = null)
        {
            string Say(string english) => say == null ? english : say(english);
            string m = Regex.Replace(message ?? "", "^parsing \".*\" - ", "", RegexOptions.Singleline).Trim();
            pattern = pattern ?? "";
            bool Says(string start) => m.StartsWith(start, StringComparison.Ordinal);
            if (Says("Not enough )")) return Say("A ( is never closed: a ) must end what it holds. For a bracket itself, write \\(.");
            if (Says("Too many )")) return Say("A ) has no ( before it. For a bracket itself, write \\).");
            if (Says("Unterminated []")) return Say("A [ is never closed: a ] must end the letters it offers. For a square bracket itself, write \\[.");
            if (Says("Quantifier {x,y} following nothing"))
                return pattern.Length > 0 && "*+?".IndexOf(pattern[0]) >= 0
                    ? string.Format(Say("A pattern cannot start with {0}: it repeats what comes before it. Any text is .* - names that end in .mp4 are \\.mp4$."), pattern[0])
                    : Say("A *, + or ? has nothing before it to repeat. For the character itself, write \\*, \\+ or \\?.");
            if (Says("Nested quantifier")) return Say("Two repeats follow each other, such as ** or +*. For the character itself, write \\* or \\+.");
            if (Says("Illegal \\ at end of pattern")) return Say("The pattern ends in a \\ with nothing after it.");
            if (Says("Reference to undefined group number"))
                return string.Format(Say("\\{0} refers to a ( ) group the pattern does not have."), m.Substring("Reference to undefined group number".Length).Trim().TrimEnd('.'));
            if (Says("Reference to undefined group name")) return Say("\\k<...> refers to a named group the pattern does not have.");
            if (Says("Unrecognized escape sequence"))
            {
                string escape = m.Substring("Unrecognized escape sequence".Length).Trim().TrimEnd('.');
                return string.Format(Say("{0} has no meaning in a pattern. For the character itself, leave out the \\."), escape);
            }
            if (m.IndexOf("range in reverse order", StringComparison.Ordinal) >= 0) return Say("A range in [ ] runs backwards, such as [z-a]: write it the other way around, [a-z].");
            if (Says("Unrecognized grouping construct")) return Say("(? starts a kind of group the pattern does not know. For a ? after a bracket itself, write (\\?.");
            if (Says("Illegal {x,y} with x > y")) return Say("In {n,m} the first number is larger than the second.");
            return m.Length > 0 ? m : message;
        }
    }
}
