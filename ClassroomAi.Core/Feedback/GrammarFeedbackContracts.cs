using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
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
        public static bool IsErrorSeverity(string severity)
        {
            return string.Equals(severity?.Trim(), "error", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsNonErrorSeverity(string severity)
        {
            if (string.IsNullOrWhiteSpace(severity)) return false;
            string s = severity.Trim().ToLowerInvariant();
            return s == "style" || s == "polish" || s == "optional" || s == "suggestion" ||
                   s == "minor" || s == "preference" || s == "spoken" || s == "ok" ||
                   s.Contains("风格") || s.Contains("润色") || s.Contains("建议") || s.Contains("可选");
        }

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
            bool isDeletion = suggestedFragment != null && suggestedFragment.Length == 0;
            string suggestion = (suggestedFragment ?? string.Empty).Trim();
            if (source.Length == 0 || original.Length == 0 || (!isDeletion && suggestion.Length == 0))
                return null;
            if (string.Equals(original, suggestion, StringComparison.Ordinal))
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

            if (isDeletion)
            {
                if (source.Remove(resolvedStart, resolvedLength).Trim().Length == 0)
                    return null;

                int end = resolvedStart + resolvedLength;
                bool hasSpaceBefore = resolvedStart > 0 && source[resolvedStart - 1] == ' ';
                bool hasSpaceAfter = end < source.Length && source[end] == ' ';
                if (hasSpaceAfter)
                {
                    resolvedLength++;
                }
                else if (hasSpaceBefore)
                {
                    resolvedStart--;
                    resolvedLength++;
                }
                exactOriginal = source.Substring(resolvedStart, resolvedLength);
            }
            else
            {
                // If a small LLM returned the whole sentence when only 1-3 words actually changed
                // (e.g. "I am agree with you." -> "I agree with you.", or
                // "Can you tell me what is happen with the weather." -> "...what is happening..."),
                // trim identical leading/trailing words to recover the exact minimal diff.
                string trimmedSource = source.Trim();
                bool isLongWholeSentence = trimmedSource.Length >= 25 &&
                                           resolvedLength > trimmedSource.Length * 0.70 &&
                                           CountWords(exactOriginal) >= 6;
                bool isShortWholeSentence = !isLongWholeSentence &&
                                            resolvedLength >= trimmedSource.Length * 0.70 &&
                                            CountWords(exactOriginal) >= 3;

                if (isLongWholeSentence || isShortWholeSentence)
                {
                    if (TryNarrowWholeSentenceCorrection(
                        exactOriginal, suggestion,
                        out int deltaStart, out string narrowedOriginal, out string narrowedSuggestion) &&
                        narrowedOriginal.Length < exactOriginal.Length &&
                        (!isLongWholeSentence || (CountWords(narrowedOriginal) <= 3 && narrowedOriginal.Length <= trimmedSource.Length * 0.45)))
                    {
                        resolvedStart += deltaStart;
                        resolvedLength = narrowedOriginal.Length;
                        exactOriginal = narrowedOriginal;
                        suggestion = narrowedSuggestion;
                    }
                    else if (isLongWholeSentence)
                    {
                        return null;
                    }
                }
            }

            if (IsLikelyFalsePositiveModelCorrection(source, resolvedStart, exactOriginal, suggestion))
                return null;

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

            // Tentatively strip trailing sentence punctuation so we can detect common trailing words
            // (e.g. "... happen with the weather." -> "... happening with the weather?").
            // If no common trailing words exist and the punctuation itself changed, keep the punctuation
            // so genuine end-of-sentence punctuation fixes are not silently dropped.
            int origEnd = original.Length;
            int suggEnd = suggestion.Length;
            bool strippedDifferentPunct = false;
            if (origEnd > origStart && suggEnd > suggStart &&
                IsSentenceEndPunct(original[origEnd - 1]) && IsSentenceEndPunct(suggestion[suggEnd - 1]))
            {
                strippedDifferentPunct = original[origEnd - 1] != suggestion[suggEnd - 1];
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

            if (strippedDifferentPunct && bestOrigEnd == origEnd && bestSuggEnd == suggEnd)
            {
                bestOrigEnd = original.Length;
                bestSuggEnd = suggestion.Length;
            }

            if (bestOrigEnd <= origStart || bestSuggEnd <= suggStart)
                return false;

            int trimmedOrigStart = origStart;
            int trimmedOrigEnd = bestOrigEnd;
            while (trimmedOrigStart < trimmedOrigEnd && char.IsWhiteSpace(original[trimmedOrigStart]))
                trimmedOrigStart++;
            while (trimmedOrigEnd > trimmedOrigStart && char.IsWhiteSpace(original[trimmedOrigEnd - 1]))
                trimmedOrigEnd--;

            string candOrig = original.Substring(trimmedOrigStart, trimmedOrigEnd - trimmedOrigStart);
            string candSugg = suggestion.Substring(suggStart, bestSuggEnd - suggStart).Trim();
            if (candOrig.Length == 0 || candSugg.Length == 0 ||
                string.Equals(candOrig, candSugg, StringComparison.Ordinal))
                return false;

            deltaStart = trimmedOrigStart;
            narrowedOriginal = candOrig;
            narrowedSuggestion = candSugg;
            return true;
        }

        private static bool IsLikelyFalsePositiveModelCorrection(
            string source,
            int resolvedStart,
            string exactOriginal,
            string suggestion)
        {
            // Grammar feedback must retain the learner's polarity and quantities.
            if (RuleBasedGrammarFeedbackService.IsProtectedModelCorrection(source, resolvedStart, exactOriginal.Length, suggestion))
                return true;
            // Compare within the affected clause so correcting a double negative
            // can retain the clause's remaining negation. Exempt question-tag tails
            // (e.g. "He hardly goes out, doesn't he?" -> "does he?") and semi-negative
            // double-negation fixes (e.g. "Unless you don't hurry" -> "Unless you hurry").
            int clauseStart = resolvedStart;
            while (clauseStart > 0 && ".!?;,\r\n".IndexOf(source[clauseStart - 1]) < 0) clauseStart--;
            int clauseEnd = resolvedStart + exactOriginal.Length;
            while (clauseEnd < source.Length && ".!?;,\r\n".IndexOf(source[clauseEnd]) < 0) clauseEnd++;
            string clause = source.Substring(clauseStart, clauseEnd - clauseStart);
            string changedClause = clause.Remove(resolvedStart - clauseStart, exactOriginal.Length)
                .Insert(resolvedStart - clauseStart, suggestion);
            bool isQuestionTagClause = clauseStart > 0 && source[clauseStart - 1] == ',' &&
                (QuestionTagClauseRegex.IsMatch(clause) || QuestionTagClauseRegex.IsMatch(changedClause));
            // Exempt K12 superlative/experience "have never -> have ever" fixes (e.g. "the gentlest man I have never known")
            // and low-degree comparative fixes ("little -> less", "few -> fewer").
            bool isSuperlativeNeverToEver =
                exactOriginal.Equals("never", StringComparison.OrdinalIgnoreCase) &&
                suggestion.Equals("ever", StringComparison.OrdinalIgnoreCase) &&
                Regex.IsMatch(clause, @"\b(?:most|best|worst|first|only|[a-z]{3,}est)\b", RegexOptions.IgnoreCase) &&
                Regex.IsMatch(clause, @"\b(?:have|has|had|['’]ve|['’]d)\b", RegexOptions.IgnoreCase);
            bool isDegreeComparativeFix =
                (exactOriginal.Equals("little", StringComparison.OrdinalIgnoreCase) && suggestion.Equals("less", StringComparison.OrdinalIgnoreCase)) ||
                (exactOriginal.Equals("few", StringComparison.OrdinalIgnoreCase) && suggestion.Equals("fewer", StringComparison.OrdinalIgnoreCase));
            if (!isQuestionTagClause && !isSuperlativeNeverToEver && !isDegreeComparativeFix)
            {
                bool originalHasNegation = NegationRegex.IsMatch(clause) || MisspelledNegationRegex.IsMatch(clause) || SemiNegationRegex.IsMatch(clause);
                bool changedHasNegation = NegationRegex.IsMatch(changedClause) || MisspelledNegationRegex.IsMatch(changedClause) || SemiNegationRegex.IsMatch(changedClause);
                if (originalHasNegation != changedHasNegation) return true;
            }
            bool isOnceUponATimeTypo =
                exactOriginal.Equals("one", StringComparison.OrdinalIgnoreCase) &&
                suggestion.Equals("once", StringComparison.OrdinalIgnoreCase) &&
                source.IndexOf("upon a time", resolvedStart, StringComparison.OrdinalIgnoreCase) >= 0;
            bool isSingleWordQuantitySpellingFix =
                exactOriginal.IndexOf(' ') < 0 &&
                suggestion.IndexOf(' ') < 0 &&
                QuantityRegex.IsMatch(suggestion) &&
                !QuantityRegex.IsMatch(exactOriginal) &&
                !Regex.IsMatch(exactOriginal, @"\d") &&
                IsCloseQuantitySpellingTypo(exactOriginal, suggestion);
            if (!isOnceUponATimeTypo && !isSingleWordQuantitySpellingFix)
            {
                MatchCollection originalQuantities = QuantityRegex.Matches(exactOriginal);
                MatchCollection suggestedQuantities = QuantityRegex.Matches(suggestion);
                if (originalQuantities.Count != suggestedQuantities.Count) return true;
                for (int index = 0; index < originalQuantities.Count; index++)
                    if (!NormalizeQuantityToken(originalQuantities[index].Value)
                            .Equals(NormalizeQuantityToken(suggestedQuantities[index].Value), StringComparison.OrdinalIgnoreCase))
                        return true;
            }

            // 1. Reject invalid "Because ..., so ..." -> "Because ..., therefore ..." substitution
            if (exactOriginal.Equals("so", StringComparison.OrdinalIgnoreCase) &&
                suggestion.Equals("therefore", StringComparison.OrdinalIgnoreCase) &&
                source.IndexOf("because", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            // 2. Reject inverting a grammatically valid embedded indirect-question clause
            // (e.g. "Can you tell me where the library is?" -> "is the library")
            if (resolvedStart > 0)
            {
                string prefix = source.Substring(0, resolvedStart);
                bool hasIndirectIntro =
                    prefix.IndexOf("tell me", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("know", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("wonder", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("ask", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("understand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("remember", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("show me", StringComparison.OrdinalIgnoreCase) >= 0;
                bool hasWhIntro =
                    prefix.IndexOf("where", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("what", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("who", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("when", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("why", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("how", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    prefix.IndexOf("whether", StringComparison.OrdinalIgnoreCase) >= 0;

                if (hasIndirectIntro && hasWhIntro)
                {
                    string[] origWords = exactOriginal.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    string[] suggWords = suggestion.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (origWords.Length >= 2 && origWords.Length == suggWords.Length)
                    {
                        string origLast = origWords[origWords.Length - 1].TrimEnd('?', '.', '!');
                        string suggFirst = suggWords[0];
                        bool isBeOrAux = origLast.Equals("is", StringComparison.OrdinalIgnoreCase) ||
                                         origLast.Equals("are", StringComparison.OrdinalIgnoreCase) ||
                                         origLast.Equals("was", StringComparison.OrdinalIgnoreCase) ||
                                         origLast.Equals("were", StringComparison.OrdinalIgnoreCase) ||
                                         origLast.Equals("am", StringComparison.OrdinalIgnoreCase);
                        if (isBeOrAux && origLast.Equals(suggFirst, StringComparison.OrdinalIgnoreCase))
                        {
                            bool sameSubject = true;
                            for (int i = 0; i < origWords.Length - 1; i++)
                            {
                                if (!origWords[i].Equals(suggWords[i + 1].TrimEnd('?', '.', '!'), StringComparison.OrdinalIgnoreCase))
                                {
                                    sameSubject = false;
                                    break;
                                }
                            }
                            if (sameSubject) return true;
                        }
                    }
                }
            }

            // 3. Reject pedantic expansion of universally standard spoken elliptical greetings
            // (e.g. "Hello, nice to meet you." -> "it is nice to meet you",
            // "Glad to meet you." -> "I am glad to meet you").
            if (IsPedanticSpokenEllipsisExpansion(source, resolvedStart, exactOriginal, suggestion))
                return true;

            return false;
        }

        private static readonly Regex NegationRegex = new Regex(
            @"\b(?:not|no|never|neither|nothing|nobody|nowhere|without|cannot|dunno|dont|doesnt|didnt|cant|wont|isnt|arent|wasnt|werent|hasnt|havent|hadnt|shouldnt|wouldnt|couldnt|mustnt|aint)\b|\b[a-z]+n['’]t\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SemiNegationRegex = new Regex(
            @"\b(?:unless|hardly|seldom|rarely|scarcely|barely|little|few)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex QuestionTagClauseRegex = new Regex(
            @"^\s*(?:is|isn['’]t|are|aren['’]t|was|wasn['’]t|were|weren['’]t|do|don['’]t|does|doesn['’]t|did|didn['’]t|have|haven['’]t|has|hasn['’]t|had|hadn['’]t|will|won['’]t|would|wouldn['’]t|can|can['’]t|could|couldn['’]t|shall|shan['’]t|should|shouldn['’]t|must|mustn['’]t)\s+(?:i|you|he|she|it|we|they|there)\s*\??\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MisspelledNegationRegex = new Regex(
            @"\b(?:(?:ca|do|does|did|is|are|was|were|has|have|had|will|would|could|should|must)n?ot|dosent|dosn['’]?t|doesen['’]?t|doesent|doens['’]?t|doenst|doen['’]?t|doent|didin['’]?t|didint|din['’]t|cann['’]?t|cna['’]?t|cnat|woudn['’]?t|woudnt|coudn['’]?t|coudnt|shoudn['’]?t|shoudnt|wasent|isent|hasent|hadent|mustent|wonnt|donnt|noone|nevr|nevver|nver|nothng|nothig|notihng|nobdy|noboby|nowhre|wihtout|wihout|withot|neiter|niether)\b|\b[a-z]+(?:['’]nt|ns['’]t)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex QuantityRegex = new Regex(
            @"\b(?:\d+(?:\.\d+)?|zero|one|first|two|second|three|third|four|fourth|five|fifth|six|sixth|seven|seventh|eight|eighth|nine|ninth|ten|tenth|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static string NormalizeQuantityToken(string value)
        {
            switch ((value ?? string.Empty).ToLowerInvariant())
            {
                case "one": case "first": return "1";
                case "two": case "second": return "2";
                case "three": case "third": return "3";
                case "four": case "fourth": return "4";
                case "five": case "fifth": return "5";
                case "six": case "sixth": return "6";
                case "seven": case "seventh": return "7";
                case "eight": case "eighth": return "8";
                case "nine": case "ninth": return "9";
                case "ten": case "tenth": return "10";
                default: return value ?? string.Empty;
            }
        }

        private static bool IsCloseQuantitySpellingTypo(string original, string suggestion)
        {
            string a = (original ?? string.Empty).Trim().ToLowerInvariant();
            string b = (suggestion ?? string.Empty).Trim().ToLowerInvariant();
            if (a.Length < 3 || b.Length < 4 || Math.Abs(a.Length - b.Length) > 2)
                return false;
            int[,] dp = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) dp[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) dp[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                    dp[i, j] = Math.Min(
                        Math.Min(dp[i - 1, j] + 1, dp[i, j - 1] + 1),
                        dp[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            int dist = dp[a.Length, b.Length];
            if (dist <= 1) return true;
            if (dist == 2 && a.Length == b.Length)
            {
                // Single adjacent transposition (e.g. "thrid" -> "third", "fisrt" -> "first").
                int first = -1;
                for (int i = 0; i < a.Length; i++)
                {
                    if (a[i] == b[i]) continue;
                    if (first >= 0 || i + 1 >= a.Length || a[i] != b[i + 1] || a[i + 1] != b[i])
                        return false;
                    first = i;
                    i++;
                }
                return first >= 0;
            }
            return false;
        }

        private static readonly string[] EllipticalCopulaPrefixes =
        {
            "it is ", "it's ", "it was ",
            "that is ", "that's ", "that was ",
            "i am ", "i'm "
        };

        private static readonly string[] EllipticalSubjectPrefixes =
        {
            "it ", "that "
        };

        private static readonly string[] EllipticalFeelingAdjectives =
        {
            "nice", "good", "great", "glad", "happy", "lovely",
            "wonderful", "pleased", "delighted", "sorry", "excited"
        };

        private static readonly string[] EllipticalFeelingFollowers =
        {
            "to", "meeting", "seeing", "talking", "hearing", "about"
        };

        private static readonly string[] EllipticalImpersonalVerbs =
        {
            "sounds", "looks", "seems", "feels"
        };

        private static readonly string[] EllipticalStandaloneExpressions =
        {
            "no problem", "no worries", "my pleasure", "same to you",
            "long time no see", "not bad", "pretty good", "very good",
            "all good", "fair enough", "sure thing", "of course",
            "not at all", "never mind", "sounds good", "sounds great",
            "sounds fun", "sounds cool", "sounds nice", "sounds interesting",
            "sounds amazing", "sounds awesome", "makes sense", "got it",
            "good idea", "great idea", "nice try", "good job", "well done"
        };

        private static bool IsPedanticSpokenEllipsisExpansion(
            string source,
            int resolvedStart,
            string exactOriginal,
            string suggestion)
        {
            string normOrig = TrimTrailingPunct(exactOriginal).Trim();
            string normSugg = TrimTrailingPunct(suggestion).Trim();
            if (normOrig.Length == 0 || normSugg.Length <= normOrig.Length)
                return false;

            string clauseFromStart = resolvedStart >= 0 && resolvedStart < source.Length
                ? ExtractClausePrefix(source, resolvedStart)
                : normOrig;

            foreach (string prefix in EllipticalCopulaPrefixes)
            {
                if (normSugg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    string remainder = normSugg.Substring(prefix.Length).TrimStart();
                    if (string.Equals(remainder, normOrig, StringComparison.OrdinalIgnoreCase))
                    {
                        if (MatchesEllipticalFeelingClause(normOrig) ||
                            MatchesEllipticalFeelingClause(clauseFromStart) ||
                            MatchesEllipticalStandalone(normOrig) ||
                            MatchesEllipticalStandalone(clauseFromStart))
                        {
                            return true;
                        }
                    }
                }
            }

            foreach (string prefix in EllipticalSubjectPrefixes)
            {
                if (normSugg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    string remainder = normSugg.Substring(prefix.Length).TrimStart();
                    if (string.Equals(remainder, normOrig, StringComparison.OrdinalIgnoreCase))
                    {
                        if (MatchesEllipticalImpersonalClause(normOrig) ||
                            MatchesEllipticalImpersonalClause(clauseFromStart))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static bool MatchesEllipticalFeelingClause(string phrase)
        {
            string[] words = SplitNormalizedWords(phrase);
            if (words.Length < 2) return false;
            int idx = 0;
            if (words[0] == "so" || words[0] == "very" || words[0] == "really" || words[0] == "always")
            {
                idx = 1;
                if (words.Length < 3) return false;
            }
            return Array.IndexOf(EllipticalFeelingAdjectives, words[idx]) >= 0 &&
                   Array.IndexOf(EllipticalFeelingFollowers, words[idx + 1]) >= 0;
        }

        private static bool MatchesEllipticalImpersonalClause(string phrase)
        {
            string[] words = SplitNormalizedWords(phrase);
            if (words.Length < 2) return false;
            if (Array.IndexOf(EllipticalImpersonalVerbs, words[0]) >= 0)
                return true;
            return words[0] == "makes" && words[1] == "sense";
        }

        private static bool MatchesEllipticalStandalone(string phrase)
        {
            string normalized = string.Join(" ", SplitNormalizedWords(phrase));
            if (normalized.Length == 0) return false;
            foreach (string expr in EllipticalStandaloneExpressions)
            {
                if (normalized.Equals(expr, StringComparison.Ordinal) ||
                    normalized.StartsWith(expr + " ", StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static string ExtractClausePrefix(string source, int start)
        {
            int end = start;
            while (end < source.Length)
            {
                char ch = source[end];
                if (ch == '.' || ch == '!' || ch == '?' || ch == '\n' || ch == '\r' || ch == ';')
                    break;
                end++;
            }
            return source.Substring(start, end - start).Trim();
        }

        private static string TrimTrailingPunct(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            int end = text.Length;
            while (end > 0 && (IsSentenceEndPunct(text[end - 1]) || text[end - 1] == ',' || text[end - 1] == ';' || char.IsWhiteSpace(text[end - 1])))
                end--;
            return text.Substring(0, end);
        }

        private static string[] SplitNormalizedWords(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
            var words = new List<string>();
            int start = -1;
            for (int i = 0; i <= text.Length; i++)
            {
                bool isWordChar = i < text.Length && (char.IsLetter(text[i]) || text[i] == '\'');
                if (isWordChar)
                {
                    if (start < 0) start = i;
                }
                else if (start >= 0)
                {
                    words.Add(text.Substring(start, i - start).ToLowerInvariant());
                    start = -1;
                }
            }
            return words.ToArray();
        }

        private static readonly HashSet<string> StandardSpokenFormulaSet = new HashSet<string>(StringComparer.Ordinal)
        {
            "hello", "hi", "good morning", "good afternoon", "good evening", "good night",
            "goodbye", "good bye", "bye", "see you", "see you soon", "see you later", "see you tomorrow",
            "nice to meet you", "nice to meet you too", "it is nice to meet you", "it's nice to meet you",
            "pleased to meet you", "glad to meet you", "good to see you", "good to see you again",
            "how are you", "how are you today", "how do you do",
            "i'm fine", "i am fine", "i'm fine thank you", "i am fine thank you",
            "thank you", "thank you very much", "thank you so much", "thanks",
            "you're welcome", "you are welcome",
            "excuse me", "pardon me", "i'm sorry", "i am sorry", "sorry",
            "yes", "no", "ok", "okay", "yes please", "no thank you"
        };

        private static readonly string[] LeadingGreetingPrefixes =
        {
            "hello ", "hi ", "good morning ", "good afternoon ", "good evening "
        };

        /// <summary>
        /// Returns true ONLY when <paramref name="text"/> is an exact, error-free standard spoken
        /// greeting or polite conversational formula (e.g., "Hello, nice to meet you.").
        /// Used to prevent pedantic LLM false positives and avoid unnecessary grammar-check latency.
        /// Any spelling mistake or ungrammatical variant returns false and undergoes full review.
        /// </summary>
        public static bool IsStandardSpokenFormula(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string trimmed = text.Trim();
            if (trimmed.Length > 80) return false;
            // Reject if digits or unexpected non-English letters appear so mixed/unusual inputs are still reviewed.
            foreach (char ch in trimmed)
            {
                if (char.IsDigit(ch)) return false;
                if (ch > 127 && ch != '’' && ch != '‘' && ch != '，' && ch != '。' && ch != '！' && ch != '？')
                    return false;
            }

            string normalized = string.Join(" ", SplitNormalizedWords(trimmed.Replace('’', '\'')));
            if (normalized.Length == 0) return false;
            if (StandardSpokenFormulaSet.Contains(normalized))
                return true;

            // Allow a standard greeting followed by another standard formula (e.g. "Hello, nice to meet you."
            // or "Good morning, how are you today?").
            foreach (string greeting in LeadingGreetingPrefixes)
            {
                if (normalized.StartsWith(greeting, StringComparison.Ordinal))
                {
                    string rest = normalized.Substring(greeting.Length);
                    if (StandardSpokenFormulaSet.Contains(rest))
                        return true;
                }
            }

            return false;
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
