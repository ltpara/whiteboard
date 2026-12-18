using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Feedback
{
    public sealed class GrammarFeedbackRequest
    {
        public string OriginalText { get; }
        public string ConversationContext { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }

        public GrammarFeedbackRequest(string originalText, string conversationContext,
            Guid sessionId = default(Guid), Guid turnId = default(Guid))
        {
            OriginalText = originalText ?? string.Empty;
            ConversationContext = conversationContext ?? string.Empty;
            SessionId = sessionId == Guid.Empty ? Guid.NewGuid() : sessionId;
            TurnId = turnId == Guid.Empty ? Guid.NewGuid() : turnId;
        }
    }

    public sealed class GrammarCorrection
    {
        public int StartIndex { get; }
        public int Length { get; }
        public string OriginalFragment { get; }
        public string SuggestedFragment { get; }
        public string Category { get; }
        public string Explanation { get; }

        public GrammarCorrection(int startIndex, int length, string originalFragment,
            string suggestedFragment, string category, string explanation)
        {
            if (startIndex < 0) throw new ArgumentOutOfRangeException(nameof(startIndex));
            if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
            StartIndex = startIndex;
            Length = length;
            OriginalFragment = originalFragment ?? string.Empty;
            SuggestedFragment = suggestedFragment ?? string.Empty;
            Category = category ?? string.Empty;
            Explanation = explanation ?? string.Empty;
        }
    }

    public sealed class GrammarFeedbackResult
    {
        private readonly GrammarCorrection[] _corrections;

        public string OriginalText { get; }
        public IReadOnlyList<GrammarCorrection> Corrections => Array.AsReadOnly(_corrections);
        public string CorrectedText { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public TimeSpan Elapsed { get; }

        public GrammarFeedbackResult(GrammarFeedbackRequest request, IEnumerable<GrammarCorrection> corrections,
            string correctedText, TimeSpan elapsed)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            OriginalText = request.OriginalText;
            _corrections = corrections == null ? Array.Empty<GrammarCorrection>() : new List<GrammarCorrection>(corrections).ToArray();
            CorrectedText = correctedText ?? request.OriginalText;
            SessionId = request.SessionId;
            TurnId = request.TurnId;
            Elapsed = elapsed;
        }
    }

    public interface IGrammarFeedbackService
    {
        Task<GrammarFeedbackResult> ReviewAsync(GrammarFeedbackRequest request, CancellationToken cancellationToken);
    }

    public static class GrammarCorrectionValidator
    {
        public static string NormalizeCategory(string category)
        {
            if (string.IsNullOrWhiteSpace(category)) return "语法";
            string raw = category.Trim();
            string lower = raw.ToLowerInvariant();
            if (raw.Contains("单复数") || lower.Contains("plural") || lower.Contains("singular") || lower == "number")
                return "单复数";
            if (raw.Contains("时态") || raw.Contains("过去") || raw.Contains("现在") || lower.Contains("tense") || lower.Contains("past"))
                return "时态";
            if (raw.Contains("介词") || lower.Contains("prep"))
                return "介词";
            if (raw.Contains("主谓") || raw.Contains("三单") || lower.Contains("agreement") || lower.Contains("subject-verb"))
                return "主谓一致";
            if (raw.Contains("冠词") || lower.Contains("article"))
                return "冠词";
            if (raw.Contains("搭配") || lower.Contains("collocation"))
                return "搭配";
            return raw;
        }

        /// <summary>
        /// Resolves a model-supplied grammar correction against <paramref name="originalText"/>.
        /// If the hinted startIndex/length is missing or off by a few characters, locates the
        /// closest matching occurrence of <paramref name="originalFragment"/> automatically.
        /// </summary>
        public static GrammarCorrection LocateAndNormalize(
            string originalText,
            int hintedStartIndex,
            int hintedLength,
            string originalFragment,
            string suggestedFragment,
            string category,
            string explanation)
        {
            string source = originalText ?? string.Empty;
            string original = (originalFragment ?? string.Empty).Trim();
            string suggestion = (suggestedFragment ?? string.Empty).Trim();
            if (source.Length == 0 || original.Length == 0 || suggestion.Length == 0)
                return null;
            if (string.Equals(original, suggestion, StringComparison.OrdinalIgnoreCase))
                return null;

            int resolvedStart = -1;
            int resolvedLength = original.Length;

            if (hintedStartIndex >= 0 && hintedLength > 0 &&
                hintedStartIndex <= source.Length &&
                hintedLength <= source.Length - hintedStartIndex)
            {
                string hintedSlice = source.Substring(hintedStartIndex, hintedLength);
                if (string.Equals(hintedSlice, original, StringComparison.Ordinal))
                {
                    resolvedStart = hintedStartIndex;
                    resolvedLength = hintedLength;
                }
                else if (string.Equals(hintedSlice, original, StringComparison.OrdinalIgnoreCase))
                {
                    resolvedStart = hintedStartIndex;
                    resolvedLength = hintedLength;
                }
            }

            if (resolvedStart < 0)
            {
                resolvedStart = FindBestMatchIndex(source, original, hintedStartIndex);
                if (resolvedStart < 0) return null;
                resolvedLength = original.Length;
            }

            string exactOriginal = source.Substring(resolvedStart, resolvedLength);
            if (string.Equals(exactOriginal, suggestion, StringComparison.Ordinal))
                return null;

            // If a small LLM returned the whole sentence when only 1-3 words actually changed
            // (e.g. "Can you tell me what is happen with the weather." -> "...what is happening..."),
            // trim identical leading/trailing words to recover the exact minimal diff instead of dropping it.
            string trimmedSource = source.Trim();
            if (trimmedSource.Length >= 25 &&
                resolvedLength > trimmedSource.Length * 0.70 &&
                CountWords(exactOriginal) >= 6)
            {
                if (TryNarrowWholeSentenceCorrection(
                    exactOriginal, suggestion,
                    out int deltaStart, out string narrowedOriginal, out string narrowedSuggestion) &&
                    CountWords(narrowedOriginal) <= 3 &&
                    narrowedOriginal.Length <= trimmedSource.Length * 0.45)
                {
                    resolvedStart += deltaStart;
                    resolvedLength = narrowedOriginal.Length;
                    exactOriginal = narrowedOriginal;
                    suggestion = narrowedSuggestion;
                }
                else
                {
                    return null;
                }
            }

            // Preserve leading capitalization if the original fragment starts a sentence and model lowercased it.
            if (exactOriginal.Length > 0 && char.IsUpper(exactOriginal[0]) &&
                suggestion.Length > 0 && char.IsLower(suggestion[0]) &&
                (resolvedStart == 0 || IsSentenceBoundaryBefore(source, resolvedStart)))
            {
                suggestion = char.ToUpperInvariant(suggestion[0]) + suggestion.Substring(1);
            }

            return new GrammarCorrection(
                resolvedStart,
                resolvedLength,
                exactOriginal,
                suggestion,
                NormalizeCategory(category),
                (explanation ?? string.Empty).Trim());
        }

        public static IReadOnlyList<GrammarCorrection> Merge(
            string originalText,
            IEnumerable<GrammarCorrection> primary,
            IEnumerable<GrammarCorrection> secondary)
        {
            var combined = new List<GrammarCorrection>();
            if (primary != null) combined.AddRange(primary);
            if (secondary != null) combined.AddRange(secondary);
            return KeepMatchingRanges(originalText, combined);
        }

        public static IReadOnlyList<GrammarCorrection> KeepMatchingRanges(
            string originalText, IEnumerable<GrammarCorrection> corrections)
        {
            string source = originalText ?? string.Empty;
            if (corrections == null) return Array.Empty<GrammarCorrection>();

            var valid = new List<GrammarCorrection>();
            foreach (GrammarCorrection correction in corrections)
            {
                if (correction == null || correction.StartIndex > source.Length ||
                    correction.Length > source.Length - correction.StartIndex)
                    continue;

                string fragment = source.Substring(correction.StartIndex, correction.Length);
                if (!string.Equals(fragment, correction.OriginalFragment, StringComparison.Ordinal))
                    continue;

                bool overlaps = false;
                foreach (GrammarCorrection accepted in valid)
                {
                    int acceptedEnd = accepted.StartIndex + accepted.Length;
                    int candidateEnd = correction.StartIndex + correction.Length;
                    if (correction.StartIndex < acceptedEnd && accepted.StartIndex < candidateEnd)
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (!overlaps) valid.Add(correction);
            }

            valid.Sort((left, right) =>
            {
                int cmp = left.StartIndex.CompareTo(right.StartIndex);
                return cmp != 0 ? cmp : left.Length.CompareTo(right.Length);
            });
            return valid.AsReadOnly();
        }

        public static string Apply(string originalText, IEnumerable<GrammarCorrection> corrections)
        {
            string source = originalText ?? string.Empty;
            IReadOnlyList<GrammarCorrection> valid = KeepMatchingRanges(source, corrections);
            string result = source;
            for (int index = valid.Count - 1; index >= 0; index--)
            {
                GrammarCorrection correction = valid[index];
                result = result.Remove(correction.StartIndex, correction.Length)
                    .Insert(correction.StartIndex, correction.SuggestedFragment);
            }

            return result;
        }

        private static int FindBestMatchIndex(string source, string needle, int hintedStartIndex)
        {
            int bestWhole = -1;
            int bestWholeDist = int.MaxValue;
            int bestAny = -1;
            int bestAnyDist = int.MaxValue;

            int searchFrom = 0;
            while (searchFrom <= source.Length - needle.Length)
            {
                int idx = source.IndexOf(needle, searchFrom, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) break;

                int dist = hintedStartIndex >= 0 ? Math.Abs(idx - hintedStartIndex) : idx;
                if (IsWholeBoundary(source, idx, needle.Length))
                {
                    if (dist < bestWholeDist)
                    {
                        bestWhole = idx;
                        bestWholeDist = dist;
                    }
                }
                else if (dist < bestAnyDist)
                {
                    bestAny = idx;
                    bestAnyDist = dist;
                }

                searchFrom = idx + 1;
            }

            return bestWhole >= 0 ? bestWhole : bestAny;
        }

        private static bool IsWholeBoundary(string text, int start, int length)
        {
            int end = start + length;
            bool leftOk = start == 0 || !char.IsLetterOrDigit(text[start - 1]);
            bool rightOk = end == text.Length || !char.IsLetterOrDigit(text[end]);
            return leftOk && rightOk;
        }

        private static bool TryNarrowWholeSentenceCorrection(
            string original,
            string suggestion,
            out int deltaStart,
            out string narrowedOriginal,
            out string narrowedSuggestion)
        {
            deltaStart = 0;
            narrowedOriginal = original;
            narrowedSuggestion = suggestion;
            if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(suggestion))
                return false;

            // Trim common word-aligned prefix
            int origStart = 0;
            int suggStart = 0;
            int minLen = Math.Min(original.Length, suggestion.Length);
            int lastSpaceBoundary = 0;
            int idx = 0;
            while (idx < minLen && original[idx] == suggestion[idx])
            {
                if (char.IsWhiteSpace(original[idx]))
                    lastSpaceBoundary = idx + 1;
                idx++;
            }
            origStart = lastSpaceBoundary;
            suggStart = lastSpaceBoundary;

            // Trim trailing sentence punctuation difference (e.g. '.' vs '?') so we can compare trailing words cleanly
            int origEnd = original.Length;
            int suggEnd = suggestion.Length;
            if (origEnd > origStart && suggEnd > suggStart &&
                IsSentenceEndPunct(original[origEnd - 1]) && IsSentenceEndPunct(suggestion[suggEnd - 1]))
            {
                origEnd--;
                suggEnd--;
            }

            // Trim common word-aligned suffix
            int origTail = origEnd;
            int suggTail = suggEnd;
            int bestOrigEnd = origEnd;
            int bestSuggEnd = suggEnd;
            while (origTail > origStart && suggTail > suggStart &&
                   original[origTail - 1] == suggestion[suggTail - 1])
            {
                origTail--;
                suggTail--;
                if (char.IsWhiteSpace(original[origTail]))
                {
                    bestOrigEnd = origTail;
                    bestSuggEnd = suggTail;
                }
            }

            if (bestOrigEnd <= origStart || bestSuggEnd <= suggStart)
                return false;

            string candOrig = original.Substring(origStart, bestOrigEnd - origStart).Trim();
            string candSugg = suggestion.Substring(suggStart, bestSuggEnd - suggStart).Trim();
            if (candOrig.Length == 0 || candSugg.Length == 0 ||
                string.Equals(candOrig, candSugg, StringComparison.Ordinal))
                return false;

            int leadingTrim = original.IndexOf(candOrig, origStart, StringComparison.Ordinal);
            if (leadingTrim < 0) return false;

            deltaStart = leadingTrim;
            narrowedOriginal = candOrig;
            narrowedSuggestion = candSugg;
            return true;
        }

        private static bool IsSentenceEndPunct(char c) =>
            c == '.' || c == '?' || c == '!' || c == '。' || c == '？' || c == '！';

        private static int CountWords(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            int count = 0;
            bool inWord = false;
            foreach (char ch in text)
            {
                if (char.IsLetterOrDigit(ch) || ch == '\'')
                {
                    if (!inWord) { count++; inWord = true; }
                }
                else
                {
                    inWord = false;
                }
            }
            return count;
        }

        private static bool IsSentenceBoundaryBefore(string text, int index)
        {
            int cursor = index - 1;
            while (cursor >= 0 && char.IsWhiteSpace(text[cursor])) cursor--;
            if (cursor < 0) return true;
            char ch = text[cursor];
            return ch == '.' || ch == '!' || ch == '?' || ch == '\n';
        }
    }
}
