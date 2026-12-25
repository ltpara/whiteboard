using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace ClassroomAi.Wpf
{
    internal static class TutorDictionaryLookup
    {
        private static readonly Regex Words = new Regex(@"[A-Za-z]+(?:['’][A-Za-z]+)?", RegexOptions.Compiled);

        public static TutorDictionaryEntry LookupWord(string word, string sourceText, int wordStartIndex,
            Func<string, TutorDictionaryEntry> lookup)
        {
            string key = (word ?? string.Empty).Trim().Trim('\'');
            if (!string.Equals(key, "lives", StringComparison.OrdinalIgnoreCase)) return lookup(word);

            TutorDictionaryEntry verb = lookup("live");
            TutorDictionaryEntry noun = lookup("life");
            if (verb == null || noun == null) return verb ?? noun;

            string lemma = ResolveLivesLemma(sourceText, wordStartIndex, lookup);
            if (lemma == "live") return verb;
            if (lemma == "life") return noun;

            // Without reliable context, retain both readings instead of selecting an unrelated meaning.
            return new TutorDictionaryEntry
            {
                Word = "lives",
                Phonetic = "lɪvz/ · /laɪvz",
                Translation = "live（动词）：" + verb.Translation + "\nlife（复数）：" + noun.Translation,
                Definition = "live: " + verb.Definition + "\nlife: " + noun.Definition
            };
        }

        private static string ResolveLivesLemma(string sourceText, int wordStartIndex,
            Func<string, TutorDictionaryEntry> lookup)
        {
            if (string.IsNullOrWhiteSpace(sourceText)) return null;
            Match[] tokens = Words.Matches(sourceText).Cast<Match>().ToArray();
            int[] occurrences = Enumerable.Range(0, tokens.Length)
                .Where(i => string.Equals(tokens[i].Value, "lives", StringComparison.OrdinalIgnoreCase) &&
                    (wordStartIndex < 0 || tokens[i].Index == wordStartIndex)).ToArray();
            if (occurrences.Length != 1) return null;

            int index = occurrences[0];
            string before = Neighbor(tokens, index, -1, sourceText);
            string after = Neighbor(tokens, index, 1, sourceText);
            if (IsOneOf(before, "my", "your", "his", "her", "its", "our", "their", "the", "these", "those",
                    "many", "several", "some", "few", "both", "all", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten") ||
                before.EndsWith("'s", StringComparison.Ordinal) || before.EndsWith("’s", StringComparison.Ordinal) ||
                IsOneOf(after, "are", "were", "have", "aren't", "weren't", "of"))
                return "life";

            if (IsOneOf(before, "he", "she", "it", "who", "someone", "somebody", "everyone", "everybody", "nobody"))
                return "live";

            // Recognize a simple singular subject such as "my sister" or "the boy".
            string determiner = index > 1 ? Neighbor(tokens, index - 1, -1, sourceText) : string.Empty;
            if (IsOneOf(determiner, "my", "your", "his", "her", "its", "our", "their", "the", "a", "an", "this", "that", "each", "every") &&
                IsOneOf(after, "here", "there", "in", "at", "with", "near", "alone", "abroad"))
            {
                TutorDictionaryEntry subject = lookup(before);
                if (string.Equals(subject?.Word, before, StringComparison.OrdinalIgnoreCase) &&
                    (subject.Definition ?? string.Empty).StartsWith("n.", StringComparison.OrdinalIgnoreCase))
                    return "live";
            }
            return null;
        }

        private static string Neighbor(Match[] tokens, int index, int direction, string sourceText)
        {
            int other = index + direction;
            if (other < 0 || other >= tokens.Length) return string.Empty;
            Match left = tokens[Math.Min(index, other)];
            Match right = tokens[Math.Max(index, other)];
            string gap = sourceText.Substring(left.Index + left.Length, right.Index - left.Index - left.Length);
            // Do not borrow evidence from another sentence or clause.
            if (gap.Any(c => !char.IsWhiteSpace(c))) return string.Empty;
            return tokens[other].Value.ToLowerInvariant();
        }

        private static bool IsOneOf(string value, params string[] candidates) => Array.IndexOf(candidates, value) >= 0;
    }
}
