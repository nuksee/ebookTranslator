using System;

namespace EpubTranslator.Core.Text
{
    /// <summary>Splits a string into leading whitespace, core, and trailing whitespace.</summary>
    public readonly struct WhitespaceSplit
    {
        public WhitespaceSplit(string leading, string core, string trailing)
        {
            Leading = leading;
            Core = core;
            Trailing = trailing;
        }

        public string Leading { get; }
        public string Core { get; }
        public string Trailing { get; }
    }

    public static class Whitespace
    {
        /// <summary>
        /// Separates surrounding whitespace from the meaningful core of a text
        /// node. We translate only the core and re-attach the original leading
        /// and trailing whitespace, which preserves spacing between inline
        /// elements (e.g. "word <em>x</em> word") that a model would otherwise
        /// trim away.
        /// </summary>
        public static WhitespaceSplit Split(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new WhitespaceSplit(string.Empty, string.Empty, string.Empty);
            }

            var start = 0;
            while (start < text.Length && char.IsWhiteSpace(text[start]))
            {
                start++;
            }

            if (start == text.Length)
            {
                // Entirely whitespace.
                return new WhitespaceSplit(text, string.Empty, string.Empty);
            }

            var end = text.Length - 1;
            while (end >= start && char.IsWhiteSpace(text[end]))
            {
                end--;
            }

            var leading = text.Substring(0, start);
            var core = text.Substring(start, end - start + 1);
            var trailing = text.Substring(end + 1);
            return new WhitespaceSplit(leading, core, trailing);
        }

        /// <summary>
        /// True when the text contains at least one letter, i.e. there is
        /// something worth translating. Pure punctuation, digits, or symbols
        /// are skipped to save quota.
        /// </summary>
        public static bool HasLetter(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var c in text)
            {
                if (char.IsLetter(c)) return true;
            }

            return false;
        }
    }
}
