using ClassroomAi.Core.Speech;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ClassroomAi.Core.Safety
{
    public enum K12SafetyStatus
    {
        Allowed = 0,
        BlockedSensitive = 1,
        RejectedNoise = 2
    }

    public sealed class K12SafetyDecision
    {
        public K12SafetyStatus Status { get; }
        public string UserNotice { get; }
        public string SafeEnglishRedirect { get; }
        public bool IsAllowed => Status == K12SafetyStatus.Allowed;

        public K12SafetyDecision(K12SafetyStatus status, string userNotice = "", string safeEnglishRedirect = "")
        {
            Status = status;
            UserNotice = userNotice ?? string.Empty;
            SafeEnglishRedirect = safeEnglishRedirect ?? string.Empty;
        }

        public static K12SafetyDecision Allow() => new K12SafetyDecision(K12SafetyStatus.Allowed);
    }

    /// <summary>
    /// Classroom-grade K12 content safety guard and ASR noise filter for nano-blackboard
    /// big-screen display. Ensures inappropriate words are never broadcast or echoed on
    /// the classroom screen while avoiding false positives on normal K12 English words.
    /// </summary>
    public static class K12ContentGuard
    {
        // Word-boundary English unsafe / profane / age-inappropriate terms (avoids substring false positives
        // like "class", "assistant", "hello", and academic K12 terms like "weed", "naked eye", "murder mystery")
        private static readonly Regex EnglishSensitiveRegex = new Regex(
            @"\b(?:fuck(?:ing|ed|er|s)?|shit(?:ty|ting|s)?|bitch(?:es|ing)?|bastard|asshole|dick(?:head)?|pussy|cunt|slut|whore|porn(?:ography)?|hentai|nude|sex(?:ual|y)?|rape|molest|cocaine|heroin|methamphetamine|marijuana|gambling|casino|suicide|kill\s+myself|kill\s+yourself|terrorist|bomb\s+making)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Explicit Chinese profanity / violence / adult / gambling / self-harm phrases unsuitable for K12 classroom screens
        private static readonly string[] ChineseSensitivePhrases =
        {
            "草泥马", "操你妈", "妈逼", "傻逼", "煞笔", "装逼", "牛逼", "卧槽", "滚蛋", "去死",
            "自杀", "割腕", "跳楼", "色情", "黄片", "约炮", "强奸", "猥亵", "裸照", "嫖娼",
            "赌博", "博彩", "冰毒", "海洛因", "大麻", "毒品", "枪杀", "炸弹制作", "恐怖袭击"
        };

        private static readonly Regex RepeatedCharNoiseRegex = new Regex(
            @"^(.)\1{4,}$",
            RegexOptions.Compiled);

        private static readonly HashSet<string> ValidShortAsrTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "i", "a", "b", "c", "d", "hi", "no", "ok", "oh", "go", "do", "we", "he", "me", "my", "up", "in", "on", "to", "so", "am", "is",
            "好", "是", "不", "对", "嗯", "行", "看", "听", "说", "读", "写", "走", "来", "去", "吃", "喝", "玩"
        };

        public static K12SafetyDecision CheckStudentInput(string text, bool fromAsr = false)
        {
            string trimmed = (text ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return new K12SafetyDecision(
                    K12SafetyStatus.RejectedNoise,
                    "未检测到有效发言内容，请重新表达。");
            }

            if (ContainsSensitiveContent(trimmed))
            {
                return new K12SafetyDecision(
                    K12SafetyStatus.BlockedSensitive,
                    "🛡️ 课堂安全护栏已拦截不适宜内容，请使用文明、积极的课堂用语哦！",
                    "Let's use kind and friendly classroom English! What would you like to talk about today?");
            }

            if (fromAsr && IsLikelyAsrNoise(trimmed))
            {
                return new K12SafetyDecision(
                    K12SafetyStatus.RejectedNoise,
                    "检测到环境杂音或过短语音片段，请靠近麦克风完整说出一句话。");
            }

            return K12SafetyDecision.Allow();
        }

        public static K12SafetyDecision CheckTranslationInput(string text)
        {
            string trimmed = (text ?? string.Empty).Trim();
            if (trimmed.Length == 0) return K12SafetyDecision.Allow();

            if (ContainsSensitiveContent(trimmed))
            {
                return new K12SafetyDecision(
                    K12SafetyStatus.BlockedSensitive,
                    "🛡️ K12 课堂安全护栏：该内容不适合在课堂大屏翻译展示，请输入文明学习用语。");
            }

            return K12SafetyDecision.Allow();
        }

        private static readonly Regex CjkRangeRegex = new Regex(
            @"[\u4E00-\u9FFF\u3400-\u4DBF\u3000-\u303F\uFF00-\uFFEF]+",
            RegexOptions.Compiled);

        private static readonly Regex MarkdownDecorationsRegex = new Regex(
            @"[*_`#<>~]+",
            RegexOptions.Compiled);

        public static string SanitizeSafeTopic(string topic, string fallback = "our English class")
        {
            string trimmed = (topic ?? string.Empty).Trim();
            if (trimmed.Length == 0 || ContainsSensitiveContent(trimmed))
                return fallback;
            return trimmed;
        }

        public static string BuildSafeRedirect(string topic = "")
        {
            string safeTopic = SanitizeSafeTopic(topic, "our English class");
            return $"Let's keep our classroom friendly and talk about {safeTopic}! What would you like to practice next?";
        }

        public static string SanitizeTutorOutput(string reply, string tutorName = "Emma", string topic = "")
        {
            string trimmed = (reply ?? string.Empty).Trim();
            if (trimmed.Length == 0) return string.Empty;

            if (ContainsSensitiveContent(trimmed))
                return BuildSafeRedirect(topic);

            return trimmed;
        }

        /// <summary>
        /// Sentence-buffered K12 safety filter for streamed tutor output. Buffers incoming model
        /// chunks until a complete sentence is formed and verifies both the sentence and the
        /// accumulated stream against <see cref="ContainsSensitiveContent"/> before emitting text
        /// to classroom displays or downstream progress callbacks.
        /// </summary>
        public sealed class SafeStreamBuffer
        {
            private readonly SpeechSentenceSplitter.IncrementalSentenceBuffer _sentenceBuffer =
                new SpeechSentenceSplitter.IncrementalSentenceBuffer();
            private readonly StringBuilder _accumulated = new StringBuilder();
            private bool _emittedAny;

            public bool IsBlocked { get; private set; }

            public IReadOnlyList<string> Push(string chunk)
            {
                if (IsBlocked || string.IsNullOrEmpty(chunk))
                    return Array.Empty<string>();

                _accumulated.Append(chunk);
                if (ContainsSensitiveContent(_accumulated.ToString()))
                {
                    IsBlocked = true;
                    return Array.Empty<string>();
                }

                IReadOnlyList<string> ready = _sentenceBuffer.Append(chunk);
                if (ready.Count == 0)
                    return Array.Empty<string>();

                var safeSegments = new List<string>(ready.Count);
                for (int i = 0; i < ready.Count; i++)
                {
                    string sentence = (ready[i] ?? string.Empty).Trim();
                    if (sentence.Length == 0) continue;
                    if (ContainsSensitiveContent(sentence))
                    {
                        IsBlocked = true;
                        return safeSegments;
                    }

                    safeSegments.Add(_emittedAny ? " " + sentence : sentence);
                    _emittedAny = true;
                }

                return safeSegments;
            }

            public string Flush()
            {
                if (IsBlocked) return string.Empty;
                string tail = (_sentenceBuffer.Flush() ?? string.Empty).Trim();
                if (tail.Length == 0) return string.Empty;
                if (ContainsSensitiveContent(_accumulated.ToString()) || ContainsSensitiveContent(tail))
                {
                    IsBlocked = true;
                    return string.Empty;
                }

                string segment = _emittedAny ? " " + tail : tail;
                _emittedAny = true;
                return segment;
            }
        }

        /// <summary>
        /// Sanitizes a streamed tutor sentence BEFORE it is sent to TTS synthesis so unsafe words,
        /// stray Chinese characters, or markdown syntax are never read aloud.
        /// </summary>
        public static string SanitizeStreamSentenceForSpeech(string sentence)
        {
            string trimmed = (sentence ?? string.Empty).Trim();
            if (trimmed.Length == 0) return string.Empty;
            if (ContainsSensitiveContent(trimmed)) return string.Empty;

            string cleaned = CjkRangeRegex.Replace(trimmed, " ");
            cleaned = MarkdownDecorationsRegex.Replace(cleaned, " ");
            cleaned = Regex.Replace(cleaned, @"\s{2,}", " ").Trim();
            bool hasLetterOrDigit = cleaned.Any(c => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || char.IsDigit(c));
            return hasLetterOrDigit ? cleaned : string.Empty;
        }

        public static bool ContainsSensitiveContent(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            if (EnglishSensitiveRegex.IsMatch(text)) return true;

            for (int i = 0; i < ChineseSensitivePhrases.Length; i++)
            {
                if (text.IndexOf(ChineseSensitivePhrases[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        public static bool IsLikelyAsrNoise(string text)
        {
            string trimmed = (text ?? string.Empty).Trim();
            if (trimmed.Length == 0) return true;

            // Strip punctuation and whitespace to inspect actual letter/CJK payload
            string core = new string(trimmed.Where(c => char.IsLetterOrDigit(c)).ToArray());
            if (core.Length == 0) return true;

            if (RepeatedCharNoiseRegex.IsMatch(core)) return true;

            // Single letter/character that isn't a valid short response (e.g. ASR stray "m", "k", "x", "啊" noise)
            if (core.Length == 1 && !ValidShortAsrTokens.Contains(core))
                return true;

            return false;
        }
    }
}
