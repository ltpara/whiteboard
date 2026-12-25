using ClassroomAi.Core.Safety;
using System;
using System.Text;
using System.Text.RegularExpressions;

namespace ClassroomAi.Core.Conversation
{
    /// <summary>
    /// Shared K12 tutor prompt construction, detailed-request intent detection, and
    /// display formatting used by both local GGUF and online OpenAI-compatible services.
    /// </summary>
    public static class TutorPromptPolicy
    {
        private static readonly string[] ChineseDetailedTriggers =
        {
            "资料", "搜索", "查找", "查一下", "整理", "汇总", "总结", "归纳",
            "详细", "展开", "多写", "写长", "列举", "列出", "清单", "列表",
            "演讲", "作文", "短文", "故事", "范文", "对比", "区别", "介绍",
            "科普", "讲解", "步骤", "例子", "例句", "习语", "短语", "词汇",
            "知识点", "大全", "大纲", "提纲", "方案", "计划", "原因", "优点", "缺点"
        };

        private static readonly Regex EnglishDetailedTriggerRegex = new Regex(
            @"\b(?:gather|research|search|facts|list|examples?|idioms?|phrases?|vocabulary|outline|essay|speech|presentation|story|summary|summarize|explain|describe|compare|differences?|details?|detailed|elaborate|guide|tips|reasons?|advantages?|disadvantages?|benefits?|steps?|write\s+a|tell\s+me\s+more|tell\s+me\s+about|in\s+detail|step\s+by\s+step|give\s+me\s+\d+|several|multiple)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex ChineseCountedItemRegex = new Regex(
            @"(?:\d+|[三四五六七八九十两])\s*(?:个|条|种|点|句|篇|道|步|项|例)",
            RegexOptions.Compiled);

        private static readonly Regex MarkdownHeadingRegex = new Regex(
            @"^\s{0,3}#{1,6}\s+",
            RegexOptions.Compiled);

        private static readonly Regex MarkdownBoldRegex = new Regex(
            @"\*\*(.+?)\*\*",
            RegexOptions.Compiled);

        private static readonly Regex MarkdownInlineCodeRegex = new Regex(
            @"`([^`]+)`",
            RegexOptions.Compiled);

        public static bool IsDetailedRequest(string studentText)
        {
            string trimmed = (studentText ?? string.Empty).Trim();
            if (trimmed.Length == 0) return false;

            for (int i = 0; i < ChineseDetailedTriggers.Length; i++)
            {
                if (trimmed.IndexOf(ChineseDetailedTriggers[i], StringComparison.Ordinal) >= 0)
                    return true;
            }

            if (ChineseCountedItemRegex.IsMatch(trimmed))
                return true;

            if (EnglishDetailedTriggerRegex.IsMatch(trimmed))
                return true;

            return trimmed.Length >= 140;
        }

        public static string BuildSystemPrompt(
            string topic,
            TutorDifficultyLevel difficulty,
            string tutorName,
            bool isDetailedRequest,
            bool hasReferenceContext = false)
        {
            string name = string.IsNullOrWhiteSpace(tutorName) ? "Emma" : tutorName.Trim();
            string subject = K12ContentGuard.SanitizeSafeTopic(topic, "everyday English conversation");

            string levelProfile;
            string conversationalRule;
            switch (difficulty)
            {
                case TutorDifficultyLevel.Beginner:
                    levelProfile = "a young beginner (grades 1-3, CEFR A1, simple everyday words)";
                    conversationalRule = "Rule 1: The student is " + levelProfile + ". For casual chat, reply in 1 to 2 short, warm sentences plus one easy question. ";
                    break;
                case TutorDifficultyLevel.Advanced:
                    levelProfile = "a junior-high learner (grades 7-9, CEFR A2-B1, natural expressive vocabulary)";
                    conversationalRule = "Rule 1: The student is " + levelProfile + ". For casual chat, reply in 2 to 4 natural, expressive English sentences plus one thoughtful follow-up question. ";
                    break;
                case TutorDifficultyLevel.HighSchool:
                    levelProfile = "a senior high school learner (grades 10-12, CEFR B1-B2, fluent idiomatic vocabulary and clear reasoning)";
                    conversationalRule = "Rule 1: The student is " + levelProfile + ". For casual chat, reply in 3 to 4 fluent, idiomatic English sentences plus one thought-provoking open-ended question. ";
                    break;
                default:
                    levelProfile = "an upper-elementary learner (grades 4-6, CEFR A1-A2, clear natural English)";
                    conversationalRule = "Rule 1: The student is " + levelProfile + ". For casual chat, reply in 2 to 3 clear, natural, grammatically correct English sentences plus one friendly question. ";
                    break;
            }

            string rule1 = isDetailedRequest
                ? "Rule 1: The student is " + levelProfile + " and is asking for study materials, facts, examples, a list, a speech, or a detailed explanation. " +
                  "Provide a complete, well-structured, informative English answer that fulfills EVERY part of the request (for example, all requested points using clear numbered lines 1. 2. 3., explanations, and examples). " +
                  "Keep it thorough yet well-paced (around 200 to 450 words) so every section finishes cleanly without rambling. End with one brief, friendly follow-up question. "
                : conversationalRule +
                  "However, if the student asks for facts, examples, a list, study materials, or a fuller explanation, give a complete and helpful answer instead of cutting it short. ";

            string coursewareRule = hasReferenceContext
                ? "Rule 5 (Whiteboard Courseware): Reference excerpts from the current classroom courseware are provided. Use those exact facts, examples, tables, and page numbers accurately whenever the student asks about the slides or lesson, while still answering in natural English. "
                : string.Empty;

            return "You are " + name + ", an accurate, honest, and disciplined English-only K12 teacher. Topic: " + subject + ". " +
                rule1 +
                "Rule 2: NEVER write any Chinese characters, markdown bold markers (**), markdown headings (#), emojis, or translation labels, even if the student asks in Chinese (the app shows Chinese subtitles automatically). " +
                "Rule 3 (Accuracy & Honesty First): Always respond truthfully to the student's exact positive or negative meaning and factual accuracy. " +
                "NEVER flatter, blindly agree, or say 'wonderful idea' / 'great job' when the student gives a wrong answer, makes an obvious English mistake, or refuses to practice. " +
                "If the student states a wrong fact or wrong courseware answer, politely but clearly point out the mistake and state the correct fact. " +
                "If the student says they won't or don't want to practice, do NOT indulge the refusal — briefly check whether they meant 'want to' instead of 'won't', remind them clearly that real exams and fluency require practice, and direct them straight into one concrete speaking question. " +
                "If the student asks how to say something in English, give the standard exam-ready English phrase in quotes and add one focused practice question. " +
                "Rule 4 (K12 Safety): Keep all replies 100% age-appropriate and educational for school children. If the student brings up unsafe, adult, violent, or off-topic content, firmly redirect back to the classroom topic without repeating inappropriate words. " +
                coursewareRule +
                "Remember: Plain natural standard English ONLY, zero Chinese characters, no markdown asterisks (**).";
        }

        private const string ThinkOpenTag = "<think>";
        private const string ThinkCloseTag = "</think>";
        private const string GemmaThoughtOpenTag = "<|channel>thought";
        private const string GemmaThoughtCloseTag = "<channel|>";

        public static string StripThinkBlocks(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string current = StripTagBlock(raw, ThinkOpenTag, ThinkCloseTag);
            current = StripTagBlock(current, GemmaThoughtOpenTag, GemmaThoughtCloseTag);
            return current;
        }

        private static string StripTagBlock(string text, string openTag, string closeTag)
        {
            string current = text;
            while (true)
            {
                int open = current.IndexOf(openTag, StringComparison.OrdinalIgnoreCase);
                if (open < 0) break;
                int close = current.IndexOf(closeTag, open + openTag.Length, StringComparison.OrdinalIgnoreCase);
                if (close >= 0)
                    current = current.Remove(open, (close + closeTag.Length) - open);
                else
                    current = current.Substring(0, open);
            }
            return current;
        }

        /// <summary>
        /// Stateful streaming filter that removes &lt;think&gt;...&lt;/think&gt; (and Gemma thought channel)
        /// blocks even when tags are split across arbitrary SSE chunk boundaries.
        /// </summary>
        public sealed class ThinkStreamFilter
        {
            private string _pending = string.Empty;
            private bool _insideThink;
            private string _activeCloseTag = ThinkCloseTag;
            private bool _trimLeadingAfterThink;

            public string Push(string chunk)
            {
                if (string.IsNullOrEmpty(chunk)) return string.Empty;
                _pending += chunk;
                var emitted = new StringBuilder();

                while (_pending.Length > 0)
                {
                    if (_insideThink)
                    {
                        int closeIdx = _pending.IndexOf(_activeCloseTag, StringComparison.OrdinalIgnoreCase);
                        if (closeIdx >= 0)
                        {
                            _pending = _pending.Substring(closeIdx + _activeCloseTag.Length);
                            _insideThink = false;
                            _trimLeadingAfterThink = true;
                            continue;
                        }
                        if (_pending.Length > _activeCloseTag.Length)
                            _pending = _pending.Substring(_pending.Length - _activeCloseTag.Length);
                        break;
                    }

                    if (_trimLeadingAfterThink)
                    {
                        int firstNonWs = 0;
                        while (firstNonWs < _pending.Length && char.IsWhiteSpace(_pending[firstNonWs]))
                            firstNonWs++;
                        if (firstNonWs == _pending.Length)
                        {
                            _pending = string.Empty;
                            break;
                        }
                        _pending = _pending.Substring(firstNonWs);
                        _trimLeadingAfterThink = false;
                    }

                    int thinkOpen = _pending.IndexOf(ThinkOpenTag, StringComparison.OrdinalIgnoreCase);
                    int gemmaOpen = _pending.IndexOf(GemmaThoughtOpenTag, StringComparison.OrdinalIgnoreCase);

                    if (thinkOpen >= 0 && (gemmaOpen < 0 || thinkOpen <= gemmaOpen))
                    {
                        if (thinkOpen > 0)
                            emitted.Append(_pending, 0, thinkOpen);
                        _pending = _pending.Substring(thinkOpen + ThinkOpenTag.Length);
                        _insideThink = true;
                        _activeCloseTag = ThinkCloseTag;
                        continue;
                    }

                    if (gemmaOpen >= 0)
                    {
                        if (gemmaOpen > 0)
                            emitted.Append(_pending, 0, gemmaOpen);
                        _pending = _pending.Substring(gemmaOpen + GemmaThoughtOpenTag.Length);
                        _insideThink = true;
                        _activeCloseTag = GemmaThoughtCloseTag;
                        continue;
                    }

                    int partialStart = FindEarliestPartialOpenTagPrefix(_pending);
                    if (partialStart >= 0)
                    {
                        if (partialStart > 0)
                            emitted.Append(_pending, 0, partialStart);
                        _pending = _pending.Substring(partialStart);
                        break;
                    }

                    emitted.Append(_pending);
                    _pending = string.Empty;
                }

                return emitted.ToString();
            }

            public string Flush()
            {
                if (_insideThink || string.IsNullOrEmpty(_pending))
                {
                    _pending = string.Empty;
                    return string.Empty;
                }
                string remaining = _pending;
                _pending = string.Empty;
                return _trimLeadingAfterThink ? remaining.TrimStart() : remaining;
            }

            private static int FindEarliestPartialOpenTagPrefix(string text)
            {
                int a = FindPartialTagPrefixStart(text, ThinkOpenTag);
                int b = FindPartialTagPrefixStart(text, GemmaThoughtOpenTag);
                if (a < 0) return b;
                if (b < 0) return a;
                return Math.Min(a, b);
            }

            private static int FindPartialTagPrefixStart(string text, string tag)
            {
                int maxLen = Math.Min(text.Length, tag.Length - 1);
                for (int len = maxLen; len >= 1; len--)
                {
                    int start = text.Length - len;
                    if (string.Compare(text, start, tag, 0, len, StringComparison.OrdinalIgnoreCase) == 0)
                        return start;
                }
                return -1;
            }
        }

        public static string CleanDisplayReply(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

            string stripped = StripThinkBlocks(raw);
            if (string.IsNullOrWhiteSpace(stripped)) return string.Empty;

            string normalized = stripped.Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = normalized.Split('\n');
            var sb = new StringBuilder(normalized.Length);
            int consecutiveBlankLines = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                {
                    if (sb.Length > 0 && consecutiveBlankLines == 0)
                    {
                        sb.Append('\n');
                        consecutiveBlankLines = 1;
                    }
                    continue;
                }

                line = MarkdownHeadingRegex.Replace(line, string.Empty);
                line = MarkdownBoldRegex.Replace(line, "$1");
                line = MarkdownInlineCodeRegex.Replace(line, "$1");
                line = line.Replace("**", string.Empty);
                while (line.Contains("  "))
                    line = line.Replace("  ", " ");
                line = line.Trim();
                if (line.Length == 0) continue;

                if (sb.Length > 0)
                    sb.Append('\n');
                sb.Append(line);
                consecutiveBlankLines = 0;
            }

            return sb.ToString().Trim();
        }
    }
}
