using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ClassroomAi.Core.Feedback
{
    /// <summary>Aligns a minimally corrected sentence to immutable learner text. Rejects the entire proposal on unsafe edits.</summary>
    public static class GrammarSentenceEdits
    {
        private static readonly Regex Tokens = new Regex(@"[A-Za-z]+(?:['’][A-Za-z]+)*|\d+(?:[.,]\d+)*|[^\s]", RegexOptions.Compiled);
        private static readonly Regex Protected = new Regex(
            @"\d+(?:[.,]\d+)*|\b(?:I|we|you|he|she|it|they|never|rarely|seldom|always|only|all|none|every|each|must|can|could|would|should|may|might|and|or|but|because|if|unless|before|after|more|less|kg|km|cm|mm|ml)\b|[^a-zA-Z\d\s'’]", RegexOptions.IgnoreCase);
        private static readonly Regex Frame = new Regex(@"^(?:can|could|would|will) you (?:please )?(?:tell|show) me\b|^do you (?:know|remember)\b|^I (?:wonder|know)\b", RegexOptions.IgnoreCase);
        private static readonly Regex FunctionWord = new Regex(@"^(?:a|an|the|to|in|on|at|by|of|for|from|with|about|as|some|any|do|did|does|be|is|are|was|were|am|been|being|have|has|had|that|which|who|whom|whose|where|when|how|what|why|my|mine|your|yours|his|her|hers|their|theirs|our|ours|so|such|than|whether|if|it)$", RegexOptions.IgnoreCase);
        private static readonly HashSet<(string, string)> ConfusableWordPairs = new HashSet<(string, string)>
        {
            ("borrow", "lend"), ("borrowed", "lent"), ("say", "tell"), ("said", "told"),
            ("very", "much"), ("very", "far"), ("if", "whether"), ("because", "why"),
            ("will", "would"), ("can", "could"), ("may", "might"), ("shall", "should"),
            ("another", "other"), ("other", "another"), ("hear", "listen"), ("look", "see")
        };
        private static string Key(string value) => value.Replace('’', '\'').ToLowerInvariant();
        private static string[] Signature(string text) => Protected.Matches(text).Cast<Match>().Select(m => Key(m.Value)).ToArray();

        private static bool IsAllowedSignatureSubstitution(string from, string to) =>
            (from == "can" && to == "could") || (from == "could" && to == "can") ||
            (from == "may" && to == "might") || (from == "should" && to == "would");

        private static bool SignaturesCompatible(string source, string proposal)
        {
            string[] s = Signature(source), p = Signature(proposal);
            if (s.SequenceEqual(p)) return true;
            // Allow single modal backshift (can->could, may->might) with identical remaining signature.
            if (s.Length == p.Length)
            {
                int diffs = 0;
                for (int k = 0; k < s.Length; k++)
                {
                    if (s[k] == p[k]) continue;
                    if (++diffs > 1 || !IsAllowedSignatureSubstitution(s[k], p[k])) return false;
                }
                return diffs == 1;
            }
            // Allow single protected-token drop for specific grammar fixes:
            // "more big" -> "bigger", "if ... or not" -> "whether", "reason because" -> "reason why".
            if (s.Length == p.Length + 1)
            {
                int i = 0, j = 0;
                string skipped = null;
                while (i < s.Length && j < p.Length)
                {
                    if (s[i] == p[j]) { i++; j++; }
                    else if (skipped == null) { skipped = s[i++]; }
                    else return false;
                }
                if (skipped == null && i == s.Length - 1) skipped = s[i];
                if (skipped == "more")
                    return Regex.IsMatch(proposal, @"\b(?:[a-z]{3,}er|better|worse|farther|further)\b", RegexOptions.IgnoreCase);
                if (skipped == "if")
                    return Regex.IsMatch(proposal, @"\bwhether\b", RegexOptions.IgnoreCase);
                if (skipped == "because")
                    return Regex.IsMatch(source, @"\breason\s+because\b", RegexOptions.IgnoreCase) &&
                           Regex.IsMatch(proposal, @"\breason\s+(?:why|that)\b", RegexOptions.IgnoreCase);
                return false;
            }
            // Allow single protected-token insertion for:
            // indirect-speech backshift (will -> would) and dummy object ("find that adj to" -> "find it adj to").
            if (p.Length == s.Length + 1)
            {
                int i = 0, j = 0;
                string inserted = null;
                while (i < s.Length && j < p.Length)
                {
                    if (s[i] == p[j]) { i++; j++; }
                    else if (inserted == null) { inserted = p[j++]; }
                    else return false;
                }
                if (inserted == null && j == p.Length - 1) inserted = p[j];
                if (inserted == "would")
                    return Regex.IsMatch(source, @"\bwill\b", RegexOptions.IgnoreCase);
                if (inserted == "it")
                    return Regex.IsMatch(source, @"\b(?:find|found|make|made|think|thought|feel|felt|consider|considered)\s+that\b", RegexOptions.IgnoreCase);
                return false;
            }
            return false;
        }

        public static IReadOnlyList<GrammarCorrection> Align(string source, string proposal)
        {
            var none = Array.Empty<GrammarCorrection>();
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(proposal) || source.Length > 512 || proposal.Length > 640)
                return none;
            proposal = proposal.Trim();
            if (proposal.Length > 1 && proposal[0] == '"' && proposal.EndsWith("\"") && !source.TrimStart().StartsWith("\""))
                proposal = proposal.Substring(1, proposal.Length - 2);
            if (!SignaturesCompatible(source, proposal) ||
                Key(Frame.Match(source.Trim()).Value) != Key(Frame.Match(proposal).Value)) return none;
            var a = Tokens.Matches(source).Cast<Match>().ToArray();
            var b = Tokens.Matches(proposal).Cast<Match>().ToArray();
            int n = a.Length, m = b.Length;
            if (n == 0 || m == 0) return none;
            var x = a.Select(t => Key(t.Value)).ToArray();
            var y = b.Select(t => Key(t.Value)).ToArray();
            // Minimum edit path. Prefer substitutions over two separate gaps (including adjacent transpositions).
            var cost = new int[n + 1, m + 1];
            for (int i = n; i >= 0; --i)
                for (int j = m; j >= 0; --j)
                    cost[i, j] = i == n ? m - j : j == m ? n - i : x[i] == y[j] ? cost[i + 1, j + 1] :
                        1 + Math.Min(cost[i + 1, j + 1], Math.Min(cost[i + 1, j], cost[i, j + 1]));
            if (cost[0, 0] == 0 || cost[0, 0] > Math.Min(12, Math.Max(2, n / 2))) return none;
            var edits = new List<GrammarCorrection>();
            int lastSourceEnd = 0;
            for (int i = 0, j = 0; i < n || j < m;)
            {
                if (i < n && j < m && x[i] == y[j]) { i++; j++; continue; }
                int start = i, target = j;
                while ((i < n || j < m) && (i == n || j == m || x[i] != y[j]))
                {
                    if (i < n && j < m && cost[i, j] == 1 + cost[i + 1, j + 1]) { i++; j++; }
                    else if (i < n && cost[i, j] == 1 + cost[i + 1, j]) i++;
                    else j++;
                }
                if (i - start > 3 || j - target > 3 || !Plausible(x.Skip(start).Take(i - start).ToArray(), y.Skip(target).Take(j - target).ToArray()))
                    return none;
                // The UI requires nonempty source and replacement spans. Anchor gaps to an unchanged word without overlapping the prior edit.
                if (start == i || target == j)
                {
                    if (start > lastSourceEnd && target > 0 && x[start - 1] == y[target - 1]) { start--; target--; }
                    else if (i < n && j < m) { i++; j++; }
                    else return none;
                }
                lastSourceEnd = i;
                int offset = a[start].Index;
                string original = source.Substring(offset, a[i - 1].Index + a[i - 1].Length - offset);
                string replacement = proposal.Substring(b[target].Index, b[j - 1].Index + b[j - 1].Length - b[target].Index);
                if (source.Contains("’") && !source.Contains("'")) replacement = replacement.Replace('\'', '’');
                var (category, reason) = Explain(original, replacement);
                var edit = GrammarCorrectionValidator.LocateAndNormalize(source, offset, original.Length, original, replacement, category, reason);
                if (edit == null) return none;
                edits.Add(edit);
            }
            string applied = GrammarCorrectionValidator.Apply(source, edits);
            if (!Tokens.Matches(applied).Cast<Match>().Select(t => Key(t.Value)).SequenceEqual(y)) return none;
            foreach (var question in RuleBasedGrammarFeedbackService.EmbeddedQuestionEdits(source))
                if (applied.IndexOf(question.SuggestedFragment, StringComparison.OrdinalIgnoreCase) < 0) return none;
            return edits.AsReadOnly();
        }

        private static bool Plausible(string[] before, string[] after)
        {
            if (before.Length == 1 && after.Length == 1 && ConfusableWordPairs.Contains((before[0], after[0])))
                return true;
            var left = before.Where(w => !FunctionWord.IsMatch(w)).ToArray();
            var right = after.Where(w => !FunctionWord.IsMatch(w)).ToArray();
            if (left.Length == right.Length + 1 && left[0] == "will")
                left = left.Skip(1).ToArray();
            else if (right.Length == left.Length + 1 && right[0] == "will")
                right = right.Skip(1).ToArray();
            else if (left.Length == right.Length + 1 && left[0] == "more" && right.Length >= 1 &&
                     (right[0].EndsWith("er", StringComparison.Ordinal) || RuleBasedGrammarFeedbackService.AreIrregularWordForms(left[1], right[0])))
                left = left.Skip(1).ToArray();
            else if (left.Length == 1 && right.Length == 0 && left[0] == "back")
                return true;
            if (left.Length != right.Length) return false;
            if (left.Length == 2 && left[0] == right[1] && left[1] == right[0]) return true;
            for (int i = 0; i < left.Length; i++)
            {
                string a = left[i], b = right[i];
                if (a == b || ConfusableWordPairs.Contains((a, b)) ||
                    RuleBasedGrammarFeedbackService.AreVerbForms(a, b) || RuleBasedGrammarFeedbackService.AreIrregularWordForms(a, b)) continue;
                if (a.Length < 2 || b.Length < 2) return false;
                if (a.Substring(0, 2) == b.Substring(0, 2) && Math.Abs(a.Length - b.Length) <= 4) continue;
                if (a.Length == b.Length && a.Length >= 4 && (a.Zip(b, (u, v) => u != v).Count(v => v) == 1 || IsSingleTransposition(a, b))) continue;
                return false;
            }
            return true;
        }

        private static bool IsSingleTransposition(string a, string b)
        {
            if (a.Length != b.Length) return false;
            int first = -1;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == b[i]) continue;
                if (first >= 0) return false;
                if (i + 1 >= a.Length || a[i] != b[i + 1] || a[i + 1] != b[i]) return false;
                first = i;
                i++;
            }
            return first >= 0;
        }

        private static (string, string) Explain(string original, string replacement)
        {
            string a = Key(original), b = Key(replacement);
            if (Regex.IsMatch(a, @"^discuss(?:es|ed|ing)? about$") && a == b + " about")
                return ("搭配", "discuss 是及物动词，直接接讨论的内容，不加 about。");
            if (Regex.IsMatch(a, @"\b(?:does|did|do)$") && a.StartsWith(b + " ", StringComparison.Ordinal))
                return ("语序", "间接问句用陈述语序，去掉疑问助动词，注意谓语的时态和人称。");
            if (a.Split(' ').OrderBy(w => w).SequenceEqual(b.Split(' ').OrderBy(w => w)))
                return ("语序", $"调整主语和助动词的位置，改为「{replacement}」。");
            if (Regex.IsMatch(a, @"^(?:at|on|in|by|for|with|to|from)$") && FunctionWord.IsMatch(b))
                return ("介词", $"这里的搭配需要介词「{replacement}」。");
            if (Regex.IsMatch(a, @"^more\s+[a-z]+$") && !b.Contains(" "))
                return ("比较级", $"该形容词/副词的比较级应直接使用「{replacement}」，不用「{original}」。");
            if (a == "who" && b == "whose")
                return ("定语从句", "表示所属关系时，定语从句引导词应使用「whose」。");
            if (Regex.IsMatch(a, @"^will\s+[a-z]+$") && !b.Contains(" "))
                return ("时态", $"在条件或时间状语从句中，通常用一般现在时表示将来，改为「{replacement}」。");
            if (Regex.IsMatch(a, @"^(?:am|is|are|was|were)$") && Regex.IsMatch(b, @"^(?:am|is|are|was|were)$"))
                return ("主谓一致", $"根据主语单复数和时态，be 动词应使用「{replacement}」。");
            if (RuleBasedGrammarFeedbackService.AreVerbForms(a, b))
                return ("动词形式", $"根据主语和句中时态，动词「{original}」应使用「{replacement}」。");
            if (b == a + "s" || a == b + "s" || b == a + "es" || a == b + "es" || RuleBasedGrammarFeedbackService.AreIrregularWordForms(a, b))
                return ("语法", $"注意单复数及主谓一致，此处用「{replacement}」。");
            if (a.IndexOf(' ') < 0 && b.IndexOf(' ') < 0 && a.Length >= 4 && b.Length >= 4 &&
                (IsSingleTransposition(a, b) || (a.Length == b.Length && a.Zip(b, (u, v) => u != v).Count(v => v) == 1)))
                return ("拼写", $"单词「{original}」存在拼写错误，正确拼写应为「{replacement}」。");
            return ("语法", $"此处应将「{original}」改为「{replacement}」。");
        }
    }
}
