using ClassroomAi.Core.Conversation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Whiteboard.App
{
    internal sealed class FollowAlongWordItem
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

    internal sealed class FollowAlongMatchResult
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

    internal static class TutorK12Helpers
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

        public static string[] GenerateReplyHints(string tutorReply, string[] scenarioFallbacks, TutorDifficultyLevel difficulty)
        {
            string lower = (tutorReply ?? string.Empty).ToLowerInvariant();
            bool beginner = difficulty == TutorDifficultyLevel.Beginner;

            if (lower.Contains("your name") || lower.Contains("who are you"))
            {
                return beginner
                    ? new[] { "My name is Tom.", "I am Lily!", "Nice to meet you!" }
                    : new[] { "My name is Tom, nice to meet you!", "You can call me Lily.", "I'm a student in grade five." };
            }

            if (lower.Contains("breakfast") || lower.Contains("lunch") || lower.Contains("dinner") ||
                lower.Contains("eat") || lower.Contains("food") || lower.Contains("drink") || lower.Contains("menu") || lower.Contains("order"))
            {
                return beginner
                    ? new[] { "I ate eggs and milk.", "I like apples!", "Some juice, please." }
                    : new[] { "I had eggs and milk for breakfast.", "My favorite food is noodles.", "I would like some orange juice, please." };
            }

            if (lower.Contains("weather") || lower.Contains("sunny") || lower.Contains("rain"))
            {
                return beginner
                    ? new[] { "It is sunny today!", "It is a little cold.", "I like warm days." }
                    : new[] { "It is sunny and warm today!", "It's a bit windy outside.", "I like playing outside on sunny days." };
            }

            if (lower.Contains("school") || lower.Contains("subject") || lower.Contains("class") || lower.Contains("teacher") || lower.Contains("homework"))
            {
                return beginner
                    ? new[] { "I like English!", "Math is fun.", "I read books at school." }
                    : new[] { "My favorite subject is English.", "I had a great day at school today!", "I like reading stories in the library." };
            }

            if (lower.Contains("hobby") || lower.Contains("weekend") || lower.Contains("free time") || lower.Contains("sport") || lower.Contains("play") || lower.Contains("game"))
            {
                return beginner
                    ? new[] { "I like basketball.", "I like drawing!", "I went to the park." }
                    : new[] { "I like playing basketball after school.", "I went to the park with my family.", "I enjoy reading and listening to music." };
            }

            if (lower.Contains("animal") || lower.Contains("pet") || lower.Contains("dog") || lower.Contains("cat") || lower.Contains("panda"))
            {
                return beginner
                    ? new[] { "I like pandas!", "Dogs are cute.", "I have a little cat." }
                    : new[] { "My favorite animal is the giant panda.", "I love dogs because they are friendly.", "I saw cute animals at the zoo!" };
            }

            if (lower.Contains("travel") || lower.Contains("visit") || lower.Contains("london") || lower.Contains("subway") || lower.Contains("museum") || lower.Contains("trip"))
            {
                return beginner
                    ? new[] { "I want to visit London.", "Let's take the train!", "Where is the museum?" }
                    : new[] { "I would love to visit London one day.", "We went there by train and had fun.", "Excuse me, how do I get to the museum?" };
            }

            if (lower.Contains("how are you") || lower.Contains("how was your day") || lower.Contains("feeling"))
            {
                return beginner
                    ? new[] { "I am very happy!", "I'm fine, thank you!", "I had a good day." }
                    : new[] { "I'm doing great today, thank you!", "I had a really fun day at school.", "I'm a little tired, but happy!" };
            }

            if (lower.Contains("do you ") || lower.Contains("did you ") || lower.Contains("have you ") || lower.Contains("can you ") || lower.Contains("would you "))
            {
                return beginner
                    ? new[] { "Yes, I do!", "Yes, I did!", "No, not yet." }
                    : new[] { "Yes, I really enjoy it!", "Yes, I did! It was a lot of fun.", "Not yet, but I would like to try!" };
            }

            if (scenarioFallbacks != null && scenarioFallbacks.Length > 0)
                return scenarioFallbacks.Take(3).ToArray();

            return new[] { "That sounds great!", "Can you tell me more?", "Let's practice another sentence!" };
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

        private static string CleanToken(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            return CleanWordRegex.Replace(raw, string.Empty).Trim('\'').ToLowerInvariant();
        }
    }
}
