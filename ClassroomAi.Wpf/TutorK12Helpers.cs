using ClassroomAi.Core.Conversation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ClassroomAi.Wpf
{
    public sealed class FollowAlongWordItem
    {
        public string Display { get; }
        public string CleanWord { get; }
        public bool? IsMatched { get; }

        public FollowAlongWordItem(string display, string cleanWord, bool? isMatched)
        {
            Display = display;
            CleanWord = cleanWord;
            IsMatched = isMatched;
        }
    }

    public sealed class FollowAlongMatchResult
    {
        public IReadOnlyList<FollowAlongWordItem> Words { get; }
        public int MatchedCount { get; }
        public int TotalCount { get; }
        public double MatchRatio => TotalCount > 0 ? (double)MatchedCount / TotalCount : 0.0;

        public FollowAlongMatchResult(IReadOnlyList<FollowAlongWordItem> words, int matchedCount, int totalCount)
        {
            Words = words;
            MatchedCount = matchedCount;
            TotalCount = totalCount;
        }
    }

    public static class TutorK12Helpers
    {
        private static readonly Regex CleanWordRegex = new Regex(@"[^a-zA-Z0-9']", RegexOptions.Compiled);
        private static readonly Regex ClickableTokenRegex = new Regex(@"([A-Za-z]+(?:'[A-Za-z]+)*|[^A-Za-z]+)", RegexOptions.Compiled);

        public static IReadOnlyList<(string Text, bool IsWord)> SplitForClickableWords(string text)
        {
            var result = new List<(string Text, bool IsWord)>();
            if (string.IsNullOrEmpty(text)) return result;

            foreach (Match m in ClickableTokenRegex.Matches(text))
            {
                string val = m.Value;
                bool isWord = val.Length > 0 && ((val[0] >= 'A' && val[0] <= 'Z') || (val[0] >= 'a' && val[0] <= 'z'));
                result.Add((val, isWord));
            }
            return result;
        }

        public static IReadOnlyList<FollowAlongWordItem> BuildInitialWordTiles(string referenceSentence)
        {
            var tiles = new List<FollowAlongWordItem>();
            if (string.IsNullOrWhiteSpace(referenceSentence)) return tiles;

            foreach (string raw in referenceSentence.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string clean = CleanToken(raw);
                tiles.Add(new FollowAlongWordItem(raw, clean, isMatched: null));
            }
            return tiles;
        }

        public static FollowAlongMatchResult EvaluateFollowAlong(string referenceSentence, string recognizedText)
        {
            IReadOnlyList<FollowAlongWordItem> initial = BuildInitialWordTiles(referenceSentence);
            var spoken = new List<string>();
            if (!string.IsNullOrWhiteSpace(recognizedText))
            {
                foreach (string raw in recognizedText.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string clean = CleanToken(raw);
                    if (clean.Length > 0) spoken.Add(clean);
                }
            }

            var evaluated = new List<FollowAlongWordItem>(initial.Count);
            int total = 0;
            int matched = 0;
            int cursor = 0;

            foreach (FollowAlongWordItem tile in initial)
            {
                if (tile.CleanWord.Length == 0)
                {
                    evaluated.Add(tile);
                    continue;
                }

                total++;
                bool hit = false;
                // Look ahead up to 4 words in spoken transcript to tolerate small extra filler words.
                int searchLimit = Math.Min(spoken.Count, cursor + 5);
                for (int j = cursor; j < searchLimit; j++)
                {
                    if (string.Equals(spoken[j], tile.CleanWord, StringComparison.OrdinalIgnoreCase))
                    {
                        hit = true;
                        cursor = j + 1;
                        break;
                    }
                }
                if (!hit && spoken.Any(w => string.Equals(w, tile.CleanWord, StringComparison.OrdinalIgnoreCase)))
                {
                    hit = true;
                }

                if (hit) matched++;
                evaluated.Add(new FollowAlongWordItem(tile.Display, tile.CleanWord, isMatched: hit));
            }

            return new FollowAlongMatchResult(evaluated, matched, total);
        }

        private static readonly Regex EitherOrQuestionRegex = new Regex(
            @"(?:prefer|like|want|choose|pick|eat|drink|watch|play|visit|love)\s+([a-zA-Z][a-zA-Z\s'-]{0,20}?)\s+or\s+([a-zA-Z][a-zA-Z\s'-]{0,20}?)(?:\s+(?:better|more|best|first|today|now))?\s*\?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AreOrIsChoiceRegex = new Regex(
            @"(?:is|are|was|were)\s+(?:it|they|he|she|the\s+[a-zA-Z]+)\s+([a-zA-Z][a-zA-Z\s'-]{0,18}?)\s+or\s+([a-zA-Z][a-zA-Z\s'-]{0,18}?)\s*\?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string[] GenerateReplyHints(string tutorReply, string[] scenarioFallbacks, TutorDifficultyLevel difficulty)
        {
            string raw = (tutorReply ?? string.Empty).Trim();
            if (raw.Length == 0)
            {
                return scenarioFallbacks != null && scenarioFallbacks.Length > 0
                    ? scenarioFallbacks.Take(3).ToArray()
                    : Array.Empty<string>();
            }

            // Focus on the actual question sentence (if the tutor asked one) so earlier praise
            // doesn't steer the reply hints off-topic.
            string focusSentence = ExtractFocusQuestion(raw);
            string lower = focusSentence.ToLowerInvariant();
            string fullLower = raw.ToLowerInvariant();
            bool beginner = difficulty == TutorDifficultyLevel.Beginner;

            // 1. Dynamic "A or B?" choice extraction directly from the tutor's exact question
            Match choiceMatch = EitherOrQuestionRegex.Match(focusSentence);
            if (choiceMatch.Success)
            {
                string optA = CleanChoiceOption(choiceMatch.Groups[1].Value);
                string optB = CleanChoiceOption(choiceMatch.Groups[2].Value);
                if (optA.Length > 0 && optB.Length > 0 && !string.Equals(optA, optB, StringComparison.OrdinalIgnoreCase))
                {
                    return beginner
                        ? new[] { $"I like {optA}!", $"I like {optB}!", "I like both!" }
                        : new[] { $"I prefer {optA}!", $"I like {optB} better.", $"Actually, I enjoy both {optA} and {optB}!" };
                }
            }

            Match adjChoice = AreOrIsChoiceRegex.Match(focusSentence);
            if (adjChoice.Success)
            {
                string optA = CleanChoiceOption(adjChoice.Groups[1].Value);
                string optB = CleanChoiceOption(adjChoice.Groups[2].Value);
                if (optA.Length > 0 && optB.Length > 0 && !string.Equals(optA, optB, StringComparison.OrdinalIgnoreCase))
                {
                    return beginner
                        ? new[] { $"It is {optA}!", $"It is {optB}!", "A little of both!" }
                        : new[] { $"I think it's {optA}!", $"It is definitely {optB}.", $"Sometimes {optA}, and sometimes {optB}." };
                }
            }

            if (difficulty == TutorDifficultyLevel.HighSchool)
            {
                if (lower.Contains("your name") || lower.Contains("who are you"))
                    return new[] { "My name is Tom, and I'm a senior high school student.",
                        "You can call me Lily. I'm preparing for university.", "I'm interested in science and learning about other cultures." };
                if (lower.Contains("why ") || lower.Contains("what makes"))
                    return new[] { "One reason is that it helps us develop independent thinking.",
                        "From my perspective, the long-term benefits deserve careful consideration.",
                        "I would explain my view with a concrete example." };
                if (lower.Contains("how ") || lower.Contains("what ") || lower.Contains("think") || lower.Contains("opinion"))
                    return new[] { "In my opinion, we should consider both the benefits and the drawbacks.",
                        "A practical first step would be to identify the main challenge.",
                        "I would support my argument with evidence and a relevant example." };
                return new[] { "I agree to some extent, although there are other factors to consider.",
                    "Could you explain the reasoning behind that view?", "I would like to explore a different perspective." };
            }

            if (lower.Contains("your name") || lower.Contains("who are you"))
            {
                return beginner
                    ? new[] { "My name is Tom.", "I am Lily!", "Nice to meet you!" }
                    : new[] { "My name is Tom, nice to meet you!", "You can call me Lily.", "I'm a student in grade five." };
            }

            if (lower.Contains("color") || lower.Contains("colour"))
            {
                return beginner
                    ? new[] { "I like blue!", "My favorite color is green.", "It is red and yellow." }
                    : new[] { "My favorite color is sky blue!", "I really like green because it feels fresh.", "I love bright yellow and orange." };
            }

            if (lower.Contains("breakfast") || lower.Contains("lunch") || lower.Contains("dinner") ||
                lower.Contains("eat") || lower.Contains("food") || lower.Contains("drink") || lower.Contains("menu") || lower.Contains("order") || lower.Contains("fruit"))
            {
                return beginner
                    ? new[] { "I ate eggs and milk.", "I like apples!", "Some juice, please." }
                    : new[] { "I had eggs and milk for breakfast.", "My favorite food is noodles.", "I would like some orange juice, please." };
            }

            if (lower.Contains("weather") || lower.Contains("sunny") || lower.Contains("rain") || lower.Contains("season"))
            {
                return beginner
                    ? new[] { "It is sunny today!", "I like spring best.", "It is a little cool." }
                    : new[] { "It is sunny and warm today!", "My favorite season is autumn because it's cool.", "I like playing outside when it's sunny." };
            }

            if (lower.Contains("family") || lower.Contains("mother") || lower.Contains("father") || lower.Contains("mom") || lower.Contains("dad") || lower.Contains("brother") || lower.Contains("sister") || lower.Contains("friend"))
            {
                return beginner
                    ? new[] { "I went with my mom.", "My best friend is Amy.", "We had a great time!" }
                    : new[] { "I spent time with my family and it was fun!", "My best friend is very kind and funny.", "We love doing things together on weekends." };
            }

            if (lower.Contains("music") || lower.Contains("song") || lower.Contains("sing") || lower.Contains("movie") || lower.Contains("book") || lower.Contains("story") || lower.Contains("read"))
            {
                return beginner
                    ? new[] { "I like fun stories!", "This song is great.", "I read it yesterday." }
                    : new[] { "I love exciting adventure stories!", "I like listening to cheerful pop songs.", "My favorite part was the happy ending!" };
            }

            if (lower.Contains("school") || lower.Contains("subject") || lower.Contains("class") || lower.Contains("teacher") || lower.Contains("homework"))
            {
                return beginner
                    ? new[] { "I like English!", "Math is fun.", "I read books at school." }
                    : new[] { "My favorite subject is English.", "I had a great day at school today!", "I like reading stories in the library." };
            }

            if (lower.Contains("hobby") || lower.Contains("weekend") || lower.Contains("free time") || lower.Contains("sport") || lower.Contains("play") || lower.Contains("game") || lower.Contains("football") || lower.Contains("basketball"))
            {
                return beginner
                    ? new[] { "I like basketball.", "I like drawing!", "I went to the park." }
                    : new[] { "I like playing basketball after school.", "I went to the park with my family.", "I enjoy reading and listening to music." };
            }

            if (lower.Contains("animal") || lower.Contains("pet") || lower.Contains("dog") || lower.Contains("cat") || lower.Contains("panda") || lower.Contains("zoo"))
            {
                return beginner
                    ? new[] { "I like pandas!", "I saw monkeys too.", "They were so cute!" }
                    : new[] { "My favorite animal at the zoo was the giant panda.", "I also saw playful monkeys and tall giraffes!", "I love animals because they are so cute." };
            }

            if (lower.Contains("travel") || lower.Contains("visit") || lower.Contains("london") || lower.Contains("subway") || lower.Contains("museum") || lower.Contains("trip") || lower.Contains("country") || lower.Contains("city"))
            {
                return beginner
                    ? new[] { "I want to visit London.", "We went by train!", "It was so much fun!" }
                    : new[] { "I would love to visit Beijing or London one day.", "We went there by train and took lots of photos.", "The best part of the trip was seeing new places!" };
            }

            if (lower.Contains("how are you") || lower.Contains("how was your day") || lower.Contains("feeling") || lower.Contains("ready to"))
            {
                return beginner
                    ? new[] { "I am very happy!", "I'm fine, thank you!", "Yes, I am ready!" }
                    : new[] { "I'm doing great today, thank you!", "I had a really fun day at school.", "Yes, I'm ready to practice speaking!" };
            }

            if (lower.Contains("why ") || lower.Contains("what makes"))
            {
                return beginner
                    ? new[] { "Because it is fun!", "Because I like it!", "It makes me happy." }
                    : new[] { "Because it's really interesting and fun!", "I love it because it makes me feel happy.", "It's a great way to learn something new." };
            }

            if (lower.Contains("when ") || lower.Contains("what time") || lower.Contains("how often"))
            {
                return beginner
                    ? new[] { "Every day!", "On weekends.", "At seven o'clock." }
                    : new[] { "I usually do it every weekend.", "I do it after school around five o'clock.", "About two or three times a week." };
            }

            if (lower.Contains("do you ") || lower.Contains("did you ") || lower.Contains("have you ") || lower.Contains("can you ") || lower.Contains("would you ") || lower.Contains("are you ") || lower.Contains("aren't they"))
            {
                return beginner
                    ? new[] { "Yes, I do!", "Yes, I did!", "Not yet, I want to try!" }
                    : new[] { "Yes, definitely! I really enjoyed it.", "Yes, I did! It was a lot of fun.", "Not yet, but I would love to try it!" };
            }

            // Only use static scenario starters for an initial greeting, never mid-conversation.
            if ((fullLower.Contains("hi!") || fullLower.Contains("hello") || fullLower.Contains("welcome")) &&
                scenarioFallbacks != null && scenarioFallbacks.Length > 0)
            {
                return scenarioFallbacks.Take(3).ToArray();
            }

            return beginner
                ? new[] { "Yes, I think so!", "That sounds fun!", "Can you tell me more?" }
                : new[] { "That sounds really interesting!", "I think so too! Tell me more about it.", "I'd love to try that sometime!" };
        }

        private static string ExtractFocusQuestion(string text)
        {
            int qMark = text.LastIndexOf('?');
            if (qMark < 0) return text;

            int start = qMark - 1;
            while (start > 0)
            {
                char ch = text[start - 1];
                if (ch == '.' || ch == '!' || ch == '?' || ch == '\n')
                    break;
                start--;
            }
            return text.Substring(start, qMark - start + 1).Trim();
        }

        private static string CleanChoiceOption(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = raw.Trim(' ', ',', '.', '?', '!', '"', '\'');
            if (s.Length > 24 || s.Split(' ').Length > 3) return string.Empty;
            return s;
        }

        public static TutorCharacterKind ResolveCharacterForSpeaker(int speakerId, out string displayName, out string subtitle)
        {
            switch (speakerId)
            {
                case 16:
                    displayName = "Michael";
                    subtitle = "AI 美式男外教 · 活力伴学";
                    return TutorCharacterKind.MaleSporty;
                case 26:
                    displayName = "George";
                    subtitle = "AI 英式男外教 · 优雅口语";
                    return TutorCharacterKind.MaleBritish;
                case 21:
                    displayName = "Emma";
                    subtitle = "AI 英式女外教 · 课堂伴学";
                    return TutorCharacterKind.FemaleAcademy;
                case 2:
                    displayName = "Bella";
                    subtitle = "AI 美式女外教 · 活泼伴学";
                    return TutorCharacterKind.FemaleAcademy;
                case 9:
                    displayName = "Sarah";
                    subtitle = "AI 美式女外教 · 温柔伴学";
                    return TutorCharacterKind.FemaleAcademy;
                default:
                    displayName = "Emma";
                    subtitle = "AI 卡通英语外教 · 课堂伴学";
                    return TutorCharacterKind.FemaleAcademy;
            }
        }

        /// <summary>
        /// Returns "online" only when an active cloud service produced the result; used by the
        /// online/offline mode switches and readiness checks.
        /// </summary>
        public static string FormatOnlineEngineTag(string rawProviderOrEngine)
        {
            if (string.IsNullOrWhiteSpace(rawProviderOrEngine)) return string.Empty;
            string text = rawProviderOrEngine.Trim();
            if (text.Contains("已回退")) return string.Empty;
            if (text.IndexOf("online", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.Contains("在线") ||
                text.IndexOf("azure", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "online";
            }
            return string.Empty;
        }

        /// <summary>
        /// Formats any provider/engine label for end-user UI. Online services still collapse to
        /// "online"; local engines get a short explicit tag so users can tell whether a result came
        /// from Gemma / HY-MT / Marian / the offline acoustic scorer.
        /// </summary>
        public static string FormatEngineDisplayTag(string rawProviderOrEngine)
        {
            string onlineTag = FormatOnlineEngineTag(rawProviderOrEngine);
            if (!string.IsNullOrEmpty(onlineTag)) return onlineTag;
            if (string.IsNullOrWhiteSpace(rawProviderOrEngine)) return string.Empty;
            string text = rawProviderOrEngine.Trim();
            if (text.Contains("已回退")) return string.Empty;
            if (text.IndexOf("HY-MT", StringComparison.OrdinalIgnoreCase) >= 0 || text.Contains("混元"))
                return "本地 HY-MT";
            if (text.IndexOf("Marian", StringComparison.OrdinalIgnoreCase) >= 0)
                return "离线 Marian";
            if (text.IndexOf("Gemma", StringComparison.OrdinalIgnoreCase) >= 0)
                return "本地 Gemma";
            if (text.IndexOf("Qwen", StringComparison.OrdinalIgnoreCase) >= 0)
                return "本地 Qwen";
            if (text.Contains("声学") || text.IndexOf("GOP", StringComparison.OrdinalIgnoreCase) >= 0)
                return "离线声学评测";
            if (text.Contains("短语")) return "课堂短语";
            return string.Empty;
        }

        private static string CleanToken(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            return CleanWordRegex.Replace(raw, string.Empty).Trim('\'').ToLowerInvariant();
        }
    }
}
