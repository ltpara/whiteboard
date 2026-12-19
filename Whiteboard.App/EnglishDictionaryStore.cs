using ClassroomAi.Core.Feedback;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    [DataContract]
    internal sealed class EnglishDictionaryEntry
    {
        [DataMember(Order = 0)] public string Word { get; set; }
        [DataMember(Order = 1)] public string Phonetic { get; set; }
        [DataMember(Order = 2)] public string Definition { get; set; }
        [DataMember(Order = 3)] public string Translation { get; set; }

        public BoardEnglishWord ToPracticeWord() => new BoardEnglishWord
        {
            Word = Word,
            Phonetic = Phonetic,
            Definition = Definition,
            Translation = Translation
        };
    }

    internal static class EnglishDictionaryStore
    {
        private const string ResourceName = "Whiteboard.App.Data.EnglishDictionarySources.zip";
        private static readonly Lazy<List<EnglishDictionaryEntry>> Entries =
            new Lazy<List<EnglishDictionaryEntry>>(LoadEntries, true);
        private static readonly Lazy<Dictionary<string, EnglishDictionaryEntry>> ByWord =
            new Lazy<Dictionary<string, EnglishDictionaryEntry>>(() => Entries.Value.ToDictionary(
                entry => entry.Word, StringComparer.OrdinalIgnoreCase), true);

        public static int EntryCount => Entries.Value.Count;

        public static void AppendOfflineSpellingCorrections(
            string text,
            List<GrammarCorrection> corrections,
            int maxCorrections = 3)
        {
            if (string.IsNullOrWhiteSpace(text) || corrections == null || maxCorrections <= 0)
                return;

            int idx = 0;
            int found = 0;
            while (idx < text.Length && found < maxCorrections)
            {
                while (idx < text.Length && !((text[idx] >= 'A' && text[idx] <= 'Z') || (text[idx] >= 'a' && text[idx] <= 'z')))
                    idx++;
                int start = idx;
                while (idx < text.Length && ((text[idx] >= 'A' && text[idx] <= 'Z') || (text[idx] >= 'a' && text[idx] <= 'z') || text[idx] == '\''))
                    idx++;
                int len = idx - start;
                if (len < 4 || len > 20) continue;

                bool overlapsExisting = corrections.Any(c => start < c.StartIndex + c.Length && start + len > c.StartIndex);
                if (overlapsExisting) continue;

                string token = text.Substring(start, len);
                string suggestion = SuggestClosestSpelling(token);
                if (!string.IsNullOrEmpty(suggestion) && !string.Equals(suggestion, token, StringComparison.OrdinalIgnoreCase))
                {
                    corrections.Add(new GrammarCorrection(
                        start, len, token, suggestion,
                        "拼写", $"单词「{token}」疑似拼写错误，可能是「{suggestion}」。"));
                    found++;
                }
            }
        }

        public static bool IsKnownWordOrInflection(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return true;
            Dictionary<string, EnglishDictionaryEntry> dict = ByWord.Value;
            if (dict.ContainsKey(word)) return true;

            string lower = word.ToLowerInvariant();
            if (dict.ContainsKey(lower)) return true;

            // Strip common contractions / possessives
            int apos = lower.IndexOf('\'');
            if (apos > 0)
            {
                string stem = lower.Substring(0, apos);
                if (dict.ContainsKey(stem) || stem == "isn" || stem == "aren" || stem == "wasn" ||
                    stem == "weren" || stem == "don" || stem == "doesn" || stem == "didn" ||
                    stem == "can" || stem == "couldn" || stem == "won" || stem == "wouldn" ||
                    stem == "shouldn" || stem == "haven" || stem == "hasn" || stem == "hadn" ||
                    stem == "mustn" || stem == "let" || stem == "that" || stem == "there" ||
                    stem == "what" || stem == "who" || stem == "where" || stem == "here")
                    return true;
            }

            if (lower.Length < 4) return false;

            // Plurals / 3rd-person singular: -s, -es, -ies -> -y
            if (lower.EndsWith("ies") && lower.Length > 4 && dict.ContainsKey(lower.Substring(0, lower.Length - 3) + "y"))
                return true;
            if (lower.EndsWith("es") && lower.Length > 3 && dict.ContainsKey(lower.Substring(0, lower.Length - 2)))
                return true;
            if (lower.EndsWith("s") && !lower.EndsWith("ss") && dict.ContainsKey(lower.Substring(0, lower.Length - 1)))
                return true;

            // Past tense / participle: -ed, -d, -ied -> -y, doubled consonant + ed
            if (lower.EndsWith("ied") && lower.Length > 4 && dict.ContainsKey(lower.Substring(0, lower.Length - 3) + "y"))
                return true;
            if (lower.EndsWith("ed") && lower.Length > 3)
            {
                string noEd = lower.Substring(0, lower.Length - 2);
                if (dict.ContainsKey(noEd) || dict.ContainsKey(lower.Substring(0, lower.Length - 1)))
                    return true;
                if (noEd.Length >= 3 && noEd[noEd.Length - 1] == noEd[noEd.Length - 2] &&
                    dict.ContainsKey(noEd.Substring(0, noEd.Length - 1)))
                    return true;
            }

            // Gerund / present participle: -ing, -e + ing, doubled consonant + ing
            if (lower.EndsWith("ing") && lower.Length > 4)
            {
                string noIng = lower.Substring(0, lower.Length - 3);
                if (dict.ContainsKey(noIng) || dict.ContainsKey(noIng + "e"))
                    return true;
                if (noIng.Length >= 3 && noIng[noIng.Length - 1] == noIng[noIng.Length - 2] &&
                    dict.ContainsKey(noIng.Substring(0, noIng.Length - 1)))
                    return true;
            }

            // Comparatives / superlatives / adverbs
            if (lower.EndsWith("ier") && lower.Length > 4 && dict.ContainsKey(lower.Substring(0, lower.Length - 3) + "y"))
                return true;
            if (lower.EndsWith("iest") && lower.Length > 5 && dict.ContainsKey(lower.Substring(0, lower.Length - 4) + "y"))
                return true;
            if (lower.EndsWith("er") && lower.Length > 3)
            {
                string noEr = lower.Substring(0, lower.Length - 2);
                if (dict.ContainsKey(noEr) || dict.ContainsKey(noEr + "e")) return true;
                if (noEr.Length >= 3 && noEr[noEr.Length - 1] == noEr[noEr.Length - 2] &&
                    dict.ContainsKey(noEr.Substring(0, noEr.Length - 1)))
                    return true;
            }
            if (lower.EndsWith("est") && lower.Length > 4)
            {
                string noEst = lower.Substring(0, lower.Length - 3);
                if (dict.ContainsKey(noEst) || dict.ContainsKey(noEst + "e")) return true;
                if (noEst.Length >= 3 && noEst[noEst.Length - 1] == noEst[noEst.Length - 2] &&
                    dict.ContainsKey(noEst.Substring(0, noEst.Length - 1)))
                    return true;
            }
            if (lower.EndsWith("ily") && lower.Length > 4 && dict.ContainsKey(lower.Substring(0, lower.Length - 3) + "y"))
                return true;
            if (lower.EndsWith("ly") && lower.Length > 4 && dict.ContainsKey(lower.Substring(0, lower.Length - 2)))
                return true;

            return false;
        }

        public static string SuggestClosestSpelling(string word)
        {
            if (string.IsNullOrWhiteSpace(word) || word.Length < 4 || word.Length > 20)
                return null;
            for (int i = 0; i < word.Length; i++)
            {
                char c = word[i];
                if (c < 'a' || c > 'z') return null; // Skip proper nouns, acronyms, hyphenated/apostrophe tokens
            }
            if (IsKnownWordOrInflection(word)) return null;

            var (bestWord, bestRank) = FindClosestDictionaryWord(word, maxDistance: 1, minCandidateLength: 3);

            // Check inflected typos like "aples" -> "apples", "eeting" -> "eating", "studing" -> "studying"
            // and pick whichever candidate has the most plausible typo rank (e.g. doubled-letter "apples" beats deletion "apes").
            // Add a small +1 synthetic-inflection bias so real direct dictionary words win ties.
            if (word.EndsWith("s") && word.Length >= 5)
            {
                var (singularFix, rank) = FindClosestDictionaryWord(word.Substring(0, word.Length - 1), maxDistance: 1, minCandidateLength: 3);
                if (singularFix != null && rank + 1 < bestRank)
                {
                    bestWord = singularFix + "s";
                    bestRank = rank + 1;
                }
            }
            if (word.EndsWith("ing") && word.Length >= 6)
            {
                var (stemFix, rank) = FindClosestDictionaryWord(word.Substring(0, word.Length - 3), maxDistance: 1, minCandidateLength: 3);
                if (stemFix != null && rank + 1 < bestRank)
                {
                    bestWord = (stemFix.EndsWith("e") && !stemFix.EndsWith("ee"))
                        ? stemFix.Substring(0, stemFix.Length - 1) + "ing"
                        : stemFix + "ing";
                    bestRank = rank + 1;
                }
            }
            if (word.EndsWith("ed") && word.Length >= 5)
            {
                var (stemFix, rank) = FindClosestDictionaryWord(word.Substring(0, word.Length - 2), maxDistance: 1, minCandidateLength: 3);
                if (stemFix != null && rank + 1 < bestRank)
                {
                    bestWord = stemFix.EndsWith("e") ? stemFix + "d" : stemFix + "ed";
                    bestRank = rank + 1;
                }
            }

            return bestWord;
        }

        private static (string Word, int Rank) FindClosestDictionaryWord(string target, int maxDistance, int minCandidateLength = 3)
        {
            List<EnglishDictionaryEntry> entries = Entries.Value;
            string best = null;
            int bestDist = maxDistance + 1;
            int bestRank = int.MaxValue;
            char first = target[0];
            char second = target.Length > 1 ? target[1] : '\0';

            for (int i = 0; i < entries.Count; i++)
            {
                string candidate = entries[i].Word;
                if (string.IsNullOrEmpty(candidate) || candidate.Length < minCandidateLength) continue;
                int lenDiff = candidate.Length - target.Length;
                if (lenDiff < -maxDistance || lenDiff > maxDistance) continue;

                char c0 = char.ToLowerInvariant(candidate[0]);
                if (c0 != first && c0 != second) continue;

                bool allLetters = true;
                for (int k = 0; k < candidate.Length; k++)
                {
                    char ch = candidate[k];
                    if (!((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z')))
                    {
                        allLetters = false;
                        break;
                    }
                }
                if (!allLetters) continue;

                string lowerCand = candidate.ToLowerInvariant();
                int dist = ComputeDamerauDistance(target, lowerCand, maxDistance);
                if (dist > maxDistance) continue;

                int rank = ComputeTypoPlausibilityRank(target, lowerCand, dist);
                if (dist < bestDist || (dist == bestDist && rank < bestRank))
                {
                    bestDist = dist;
                    bestRank = rank;
                    best = lowerCand;
                    if (bestDist == 1 && bestRank == 0)
                        break;
                }
            }
            return bestDist <= maxDistance ? (best, bestRank) : (null, int.MaxValue);
        }

        private static int ComputeTypoPlausibilityRank(string typo, string candidate, int dist)
        {
            if (dist != 1) return 10;
            bool sameFirst = typo[0] == candidate[0];
            int penalty = sameFirst ? 0 : 10;

            // 1. Missing or extra doubled letter (e.g. "aple" -> "apple", "schol" -> "school", "happpy" -> "happy")
            if (candidate.Length == typo.Length + 1 && IsSingleDoubledLetterDiff(typo, candidate))
                return penalty + 0;
            if (typo.Length == candidate.Length + 1 && IsSingleDoubledLetterDiff(candidate, typo))
                return penalty + 1;

            // 2. Adjacent letter transposition (e.g. "freind" -> "friend", "becuase" -> "because")
            if (candidate.Length == typo.Length && IsAdjacentTransposition(typo, candidate))
                return penalty + 2;

            // 3. Same-length single-letter substitution (e.g. "eet" -> "eat", "definately" -> "definitely")
            if (candidate.Length == typo.Length)
                return penalty + 3;

            // 4. Omitted letter (candidate is 1 char longer than typo)
            if (candidate.Length == typo.Length + 1)
                return penalty + 4;

            // 5. Extra letter (candidate is 1 char shorter than typo)
            return penalty + 5;
        }

        private static bool IsSingleDoubledLetterDiff(string shorter, string longer)
        {
            int i = 0, j = 0;
            bool usedSkip = false;
            while (i < shorter.Length && j < longer.Length)
            {
                if (shorter[i] == longer[j])
                {
                    i++;
                    j++;
                }
                else if (!usedSkip && j > 0 && longer[j] == longer[j - 1])
                {
                    usedSkip = true;
                    j++;
                }
                else
                {
                    return false;
                }
            }
            if (!usedSkip && j == longer.Length - 1 && j > 0 && longer[j] == longer[j - 1])
                return true;
            return usedSkip && i == shorter.Length && j == longer.Length;
        }

        private static bool IsAdjacentTransposition(string a, string b)
        {
            int diff = -1;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    if (diff < 0)
                    {
                        if (i + 1 >= a.Length || a[i] != b[i + 1] || a[i + 1] != b[i])
                            return false;
                        diff = i;
                        i++;
                    }
                    else
                    {
                        return false;
                    }
                }
            }
            return diff >= 0;
        }

        private static int ComputeDamerauDistance(string a, string b, int maxDist)
        {
            int n = a.Length, m = b.Length;
            if (Math.Abs(n - m) > maxDist) return maxDist + 1;
            int[,] dp = new int[n + 1, m + 1];
            for (int i = 0; i <= n; i++) dp[i, 0] = i;
            for (int j = 0; j <= m; j++) dp[0, j] = j;
            for (int i = 1; i <= n; i++)
            {
                int rowMin = maxDist + 1;
                for (int j = 1; j <= m; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    int val = Math.Min(Math.Min(dp[i - 1, j] + 1, dp[i, j - 1] + 1), dp[i - 1, j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                        val = Math.Min(val, dp[i - 2, j - 2] + 1);
                    dp[i, j] = val;
                    if (val < rowMin) rowMin = val;
                }
                if (rowMin > maxDist) return maxDist + 1;
            }
            return dp[n, m];
        }

        public static bool IsValidQuery(string value)
        {
            string text = (value ?? string.Empty).Trim();
            return text.Length > 0 && text.Length <= 48 && text.All(character =>
                character >= 'A' && character <= 'Z' || character >= 'a' && character <= 'z' ||
                character == '\'' || character == '-');
        }

        public static List<BoardEnglishWord> Search(string query, int maximumResults = 60)
        {
            string text = (query ?? string.Empty).Trim();
            if (!IsValidQuery(text) || maximumResults < 1 || maximumResults > 200)
                return new List<BoardEnglishWord>();

            if (ByWord.Value.TryGetValue(text, out EnglishDictionaryEntry exact))
                return new List<BoardEnglishWord> { exact.ToPracticeWord() };

            IEnumerable<EnglishDictionaryEntry> prefixMatches = Entries.Value.Where(entry =>
                entry.Word.StartsWith(text, StringComparison.OrdinalIgnoreCase));
            List<BoardEnglishWord> results = prefixMatches.Take(maximumResults)
                .Select(entry => entry.ToPracticeWord()).ToList();
            if (results.Count > 0) return results;

            return Entries.Value.Where(entry => entry.Word.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                .Take(maximumResults).Select(entry => entry.ToPracticeWord()).ToList();
        }

        private static List<EnglishDictionaryEntry> LoadEntries()
        {
            using (Stream resource = typeof(EnglishDictionaryStore).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (resource == null) throw new InvalidOperationException("英语离线词典资源缺失。");
                using (var archive = new ZipArchive(resource, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry dictionary = archive.GetEntry("dictionary.json");
                    if (dictionary == null) throw new InvalidOperationException("英语离线词典数据文件缺失。");
                    using (Stream stream = dictionary.Open())
                    {
                        var serializer = new DataContractJsonSerializer(typeof(List<EnglishDictionaryEntry>),
                            new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 1000000 });
                        var entries = (List<EnglishDictionaryEntry>)serializer.ReadObject(stream);
                        if (entries == null || entries.Count == 0 || entries.Any(entry =>
                            entry == null || string.IsNullOrWhiteSpace(entry.Word) ||
                            string.IsNullOrWhiteSpace(entry.Phonetic) || string.IsNullOrWhiteSpace(entry.Translation)))
                            throw new SerializationException("英语离线词典数据不完整。");
                        return entries;
                    }
                }
            }
        }

    }
}
