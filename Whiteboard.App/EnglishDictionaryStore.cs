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

        /// <summary>
        /// Normalizes legacy dictionary phonetic strings (which contain Cyrillic U+04D9 / U+0454,
        /// Greek epsilon, ASCII apostrophe/colon/comma stress marks, and legacy diphthong glyphs)
        /// into clean standard Unicode IPA suitable for UI display and G2P conversion.
        /// </summary>
        public static string NormalizePhoneticToIpa(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = raw.Trim().Trim('/', '[', ']');
            if (s.Length == 0) return string.Empty;

            s = s
                .Replace('\u04D9', 'ə') // Cyrillic small schwa -> IPA schwa
                .Replace('\u0454', 'ɛ') // Cyrillic Ukrainian ie -> IPA open-mid front unrounded
                .Replace('\u03B5', 'ɛ') // Greek epsilon -> IPA ɛ
                .Replace('\u02CA', 'ˈ') // Modifier acute -> IPA primary stress
                .Replace('\'', 'ˈ')     // ASCII apostrophe -> IPA primary stress
                .Replace(',', 'ˌ')      // ASCII comma -> IPA secondary stress
                .Replace(':', 'ː')      // ASCII colon -> IPA triangular colon
                .Replace('（', '(')
                .Replace('）', ')')
                .Replace('g', 'ɡ')
                .Replace("əu", "əʊ")
                .Replace("ei", "eɪ")
                .Replace("ai", "aɪ")
                .Replace("au", "aʊ")
                .Replace("ɔi", "ɔɪ")
                .Replace("ɒː", "ɔː");
            return s.Trim();
        }

        public static string TryGetNormalizedIpa(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return null;
            if (ByWord.Value.TryGetValue(word.Trim(), out EnglishDictionaryEntry entry))
                return entry.Phonetic;
            return null;
        }

        public static BoardEnglishWord LookupWordExactOrInflection(string word)
        {
            EnglishDictionaryEntry entry = LookupEntryExactOrInflection(word);
            return entry?.ToPracticeWord();
        }

        private static EnglishDictionaryEntry LookupEntryExactOrInflection(string word)
        {
            string key = (word ?? string.Empty).Trim().Trim('\'');
            if (key.Length == 0) return null;

            Dictionary<string, EnglishDictionaryEntry> dict = ByWord.Value;
            if (dict.TryGetValue(key, out EnglishDictionaryEntry entry))
                return entry;

            string lower = key.ToLowerInvariant();
            if (dict.TryGetValue(lower, out entry))
                return entry;

            if (lower.Length < 3) return null;

            // -ves -> -f / -fe (wolves -> wolf, knives -> knife)
            if (lower.EndsWith("ves", StringComparison.Ordinal) && lower.Length > 4)
            {
                string stem = lower.Substring(0, lower.Length - 3);
                if (dict.TryGetValue(stem + "f", out entry)) return entry;
                if (dict.TryGetValue(stem + "fe", out entry)) return entry;
            }

            // -ies / -ied -> -y (studies -> study, studied -> study)
            if ((lower.EndsWith("ies", StringComparison.Ordinal) || lower.EndsWith("ied", StringComparison.Ordinal)) && lower.Length > 4)
            {
                string stem = lower.Substring(0, lower.Length - 3);
                if (dict.TryGetValue(stem + "y", out entry)) return entry;
            }

            // -s / -es (try -s before -es so cares -> care, hopes -> hope, uses -> use; then -es for boxes -> box)
            if (lower.EndsWith("s", StringComparison.Ordinal) && !lower.EndsWith("ss", StringComparison.Ordinal) && lower.Length > 2)
            {
                if (dict.TryGetValue(lower.Substring(0, lower.Length - 1), out entry)) return entry;
            }
            if (lower.EndsWith("es", StringComparison.Ordinal) && lower.Length > 3)
            {
                if (dict.TryGetValue(lower.Substring(0, lower.Length - 2), out entry)) return entry;
            }

            // -ed: try stem + "e" first (liked -> like, cared -> care, hoped -> hope), then stem (added -> add), then undoubled consonant (stopped -> stop)
            if (lower.EndsWith("ed", StringComparison.Ordinal) && lower.Length > 3)
            {
                string stem = lower.Substring(0, lower.Length - 2);
                if (dict.TryGetValue(stem + "e", out entry)) return entry;
                if (dict.TryGetValue(stem, out entry)) return entry;
                if (stem.Length >= 3 && stem[stem.Length - 1] == stem[stem.Length - 2] &&
                    dict.TryGetValue(stem.Substring(0, stem.Length - 1), out entry))
                    return entry;
            }

            // -ing: try stem + "e" first (making -> make, hoping -> hope), then stem (calling -> call), then undoubled consonant (running -> run)
            if (lower.EndsWith("ing", StringComparison.Ordinal) && lower.Length > 4)
            {
                string stem = lower.Substring(0, lower.Length - 3);
                if (dict.TryGetValue(stem + "e", out entry)) return entry;
                if (dict.TryGetValue(stem, out entry)) return entry;
                if (stem.Length >= 3 && stem[stem.Length - 1] == stem[stem.Length - 2] &&
                    dict.TryGetValue(stem.Substring(0, stem.Length - 1), out entry))
                    return entry;
            }

            // -ier / -iest / -er / -est / -ily / -ly
            if (lower.EndsWith("ier", StringComparison.Ordinal) && lower.Length > 4 &&
                dict.TryGetValue(lower.Substring(0, lower.Length - 3) + "y", out entry))
                return entry;
            if (lower.EndsWith("iest", StringComparison.Ordinal) && lower.Length > 5 &&
                dict.TryGetValue(lower.Substring(0, lower.Length - 4) + "y", out entry))
                return entry;
            if (lower.EndsWith("er", StringComparison.Ordinal) && lower.Length > 3)
            {
                string stem = lower.Substring(0, lower.Length - 2);
                if (dict.TryGetValue(stem + "e", out entry)) return entry;
                if (dict.TryGetValue(stem, out entry)) return entry;
                if (stem.Length >= 3 && stem[stem.Length - 1] == stem[stem.Length - 2] &&
                    dict.TryGetValue(stem.Substring(0, stem.Length - 1), out entry))
                    return entry;
            }
            if (lower.EndsWith("est", StringComparison.Ordinal) && lower.Length > 4)
            {
                string stem = lower.Substring(0, lower.Length - 3);
                if (dict.TryGetValue(stem + "e", out entry)) return entry;
                if (dict.TryGetValue(stem, out entry)) return entry;
                if (stem.Length >= 3 && stem[stem.Length - 1] == stem[stem.Length - 2] &&
                    dict.TryGetValue(stem.Substring(0, stem.Length - 1), out entry))
                    return entry;
            }
            if (lower.EndsWith("ily", StringComparison.Ordinal) && lower.Length > 4 &&
                dict.TryGetValue(lower.Substring(0, lower.Length - 3) + "y", out entry))
                return entry;
            if (lower.EndsWith("ly", StringComparison.Ordinal) && lower.Length > 4 &&
                dict.TryGetValue(lower.Substring(0, lower.Length - 2), out entry))
                return entry;

            return null;
        }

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
                int end = idx;
                while (start < end && text[start] == '\'') start++;
                while (end > start && text[end - 1] == '\'') end--;
                int len = end - start;
                if (len < 4 || len > 20) continue;

                bool overlapsExisting = corrections.Any(c => start < c.StartIndex + c.Length && start + len > c.StartIndex);
                if (overlapsExisting) continue;

                string token = text.Substring(start, len);
                if (InformalExamSlangFixes.TryGetValue(token, out string formalSlang))
                {
                    string casedFormal = char.IsUpper(token[0])
                        ? char.ToUpperInvariant(formalSlang[0]) + formalSlang.Substring(1)
                        : formalSlang;
                    corrections.Add(new GrammarCorrection(
                        start, len, token, casedFormal,
                        "规范表达", $"「{token}」为非正式口语缩略，中高考与规范英语应使用「{formalSlang}」。"));
                    found++;
                    continue;
                }
                string suggestion = SuggestClosestSpelling(token);
                if (string.IsNullOrEmpty(suggestion) && IsAtSentenceStart(text, start))
                    suggestion = SuggestHighConfidenceSentenceStartSpelling(token);
                if (!string.IsNullOrEmpty(suggestion) && !string.Equals(suggestion, token, StringComparison.OrdinalIgnoreCase))
                {
                    corrections.Add(new GrammarCorrection(
                        start, len, token, suggestion,
                        "拼写", $"单词「{token}」疑似拼写错误，可能是「{suggestion}」。"));
                    found++;
                }
            }
        }

        private static readonly Dictionary<string, string> InformalExamSlangFixes =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["gonna"] = "going to",
                ["wanna"] = "want to",
                ["gotta"] = "have got to",
                ["kinda"] = "kind of",
                ["sorta"] = "sort of",
                ["dunno"] = "don't know"
            };

        private static bool IsAtSentenceStart(string text, int index)
        {
            int cursor = index - 1;
            while (cursor >= 0 && char.IsWhiteSpace(text[cursor])) cursor--;
            if (cursor < 0) return true;
            char ch = text[cursor];
            return ch == '.' || ch == '!' || ch == '?' || ch == '。' || ch == '！' || ch == '？';
        }

        private static readonly HashSet<string> KnownSpokenAndBritishVariants =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                // Complete closed set of standard English irregular verb forms (past & past participle)
                // because EnglishDictionarySources.zip stores base lemmas only.
                "was", "were", "been", "being", "went", "gone", "came", "done", "does", "doing", "had", "has", "having",
                "said", "says", "made", "making", "took", "taken", "taking", "gave", "given", "giving", "got", "gotten", "getting",
                "saw", "seen", "knew", "known", "thought", "told", "found", "became", "become", "left", "felt", "brought",
                "began", "begun", "kept", "held", "wrote", "written", "writing", "stood", "heard", "meant", "met",
                "ran", "running", "paid", "sat", "sitting", "spoke", "spoken", "laid", "lain", "lying", "led", "grew", "grown",
                "lost", "fell", "fallen", "sent", "built", "understood", "drew", "drawn", "broke", "broken", "spent", "cutting",
                "rose", "risen", "drove", "driven", "driving", "bought", "wore", "worn", "chose", "chosen", "ate", "eaten",
                "drank", "drunk", "drunken", "sang", "sung", "swam", "swum", "swimming", "flew", "flown", "threw", "thrown",
                "blew", "blown", "taught", "caught", "fought", "slept", "swept", "wept", "crept", "forgot", "forgotten",
                "forgave", "forgiven", "hid", "hidden", "hiding", "bit", "bitten", "shook", "shaken", "stole", "stolen",
                "woke", "woken", "froze", "frozen", "rode", "ridden", "riding", "rang", "rung", "sank", "sunk", "sunken",
                "shrank", "shrunk", "shrunken", "sold", "shone", "shot", "shut", "hung", "dug", "stuck", "struck", "swung",
                "won", "winning", "fed", "fled", "bled", "bred", "dealt", "lent", "bent", "lit", "slid", "split", "spread",
                "beaten", "bound", "bore", "born", "borne", "clung", "flung", "forbade", "forbidden", "knelt", "leapt",
                "mistook", "mistaken", "overcame", "overcome", "proven", "sought", "sewn", "sown", "sawn", "mown", "strewn",
                "shod", "slain", "slung", "smelt", "sped", "spelt", "spilt", "spun", "spat", "spoilt", "sprang", "sprung",
                "stung", "stank", "stunk", "strode", "striven", "swore", "sworn", "tore", "torn", "trod", "trodden",
                "underwent", "undergone", "wove", "woven", "withdrew", "withdrawn", "wrung", "shown", "awoke", "awoken",
                "arose", "arisen", "rebuilt", "rewrote", "rewritten", "overslept", "outgrew", "outgrown", "upheld",
                "withstood", "misunderstood", "undid", "undone", "retold", "repaid", "resold", "outdid", "outdone",
                "overheard", "overtook", "overtaken", "overthrew", "overthrown", "undertook", "undertaken", "wrought",
                "learnt", "burnt", "dreamt", "dwelt",
                // Closed irregular plurals, comparatives/superlatives, reflexives, and function words
                "children", "people", "women", "teeth", "feet", "mice", "geese", "oxen", "dice",
                "better", "best", "worse", "worst", "less", "least", "more", "most",
                "farther", "farthest", "further", "furthest", "elder", "eldest", "cannot",
                "myself", "yourself", "himself", "herself", "itself", "ourselves", "yourselves", "themselves",
                // Common British classroom vocabulary
                "maths", "mum", "grey", "programme", "programmes", "pyjamas", "tyre", "tyres",
                "cheque", "cheques", "aeroplane", "aeroplanes", "aluminium", "plough", "skeptical", "sceptical",
                // Standard everyday words missing from the base-lemma lexicon (no informal exam-penalized slang like wanna/gonna)
                "yeah", "okay",
                "hotpot", "selfie", "selfies", "emoji", "emojis", "vlog", "vlogs", "podcast", "podcasts",
                "wifi", "apps", "smoothie", "smoothies"
            };

        private static bool MatchesBritishVariantInDictionary(string lower, Dictionary<string, EnglishDictionaryEntry> dict)
        {
            if (lower.Length < 4) return false;
            // -re / -res -> -er / -ers (theatre, centre, metre, litre, fibre)
            if (lower.EndsWith("re") && dict.ContainsKey(lower.Substring(0, lower.Length - 2) + "er"))
                return true;
            if (lower.EndsWith("res") && lower.Length > 4 && dict.ContainsKey(lower.Substring(0, lower.Length - 3) + "ers"))
                return true;
            // -our* -> -or* (colour, favourite, neighbour, behaviour, honoured, humour)
            int ourIdx = lower.IndexOf("our", StringComparison.Ordinal);
            if (ourIdx >= 1)
            {
                string us = lower.Substring(0, ourIdx) + "or" + lower.Substring(ourIdx + 3);
                if (dict.ContainsKey(us) || IsDirectInflectionInDict(us, dict))
                    return true;
            }
            // -ise* -> -ize* (organise, realised, apologising, organisation)
            foreach (var pair in new[]
            {
                ("isation", "ization"), ("isations", "izations"),
                ("ising", "izing"), ("ised", "ized"), ("ises", "izes"), ("ise", "ize")
            })
            {
                if (lower.EndsWith(pair.Item1) && lower.Length > pair.Item1.Length + 2)
                {
                    string us = lower.Substring(0, lower.Length - pair.Item1.Length) + pair.Item2;
                    if (dict.ContainsKey(us) || IsDirectInflectionInDict(us, dict))
                        return true;
                }
            }
            // Doubled British -ll- before vowel suffix (travelling, cancelled, labelled, modelling)
            foreach (string suf in new[] { "lled", "lling", "ller", "llers" })
            {
                if (lower.EndsWith(suf) && lower.Length > suf.Length + 2)
                {
                    string us = lower.Substring(0, lower.Length - suf.Length) + suf.Substring(1);
                    if (dict.ContainsKey(us) || IsDirectInflectionInDict(us, dict))
                        return true;
                }
            }
            // -ogue / -ogues -> -og / -ogs (dialogue, catalogue, prologue)
            if (lower.EndsWith("ogue") && lower.Length > 5 && dict.ContainsKey(lower.Substring(0, lower.Length - 2)))
                return true;
            if (lower.EndsWith("ogues") && lower.Length > 6 && dict.ContainsKey(lower.Substring(0, lower.Length - 3) + "s"))
                return true;
            // -ence / -ences -> -ense / -enses (defence, offence, licence, pretence)
            if (lower.EndsWith("ence") && lower.Length > 5 && dict.ContainsKey(lower.Substring(0, lower.Length - 4) + "ense"))
                return true;
            if (lower.EndsWith("ences") && lower.Length > 6 && dict.ContainsKey(lower.Substring(0, lower.Length - 5) + "enses"))
                return true;
            return false;
        }

        private static bool IsDirectInflectionInDict(string lower, Dictionary<string, EnglishDictionaryEntry> dict)
        {
            if (dict.ContainsKey(lower)) return true;
            if (lower.EndsWith("s") && lower.Length > 3 && dict.ContainsKey(lower.Substring(0, lower.Length - 1))) return true;
            if (lower.EndsWith("ed") && lower.Length > 4)
            {
                string stem = lower.Substring(0, lower.Length - 2);
                if (dict.ContainsKey(stem) || dict.ContainsKey(stem + "e")) return true;
            }
            if (lower.EndsWith("ing") && lower.Length > 5)
            {
                string stem = lower.Substring(0, lower.Length - 3);
                if (dict.ContainsKey(stem) || dict.ContainsKey(stem + "e")) return true;
            }
            return false;
        }

        public static string SuggestHighConfidenceSentenceStartSpelling(string token)
        {
            if (string.IsNullOrWhiteSpace(token) || token.Length < 6 || token.Length > 20)
                return null;
            if (token[0] < 'A' || token[0] > 'Z') return null;
            for (int i = 1; i < token.Length; i++)
            {
                if (token[i] < 'a' || token[i] > 'z') return null;
            }
            string lower = token.ToLowerInvariant();
            if (IsKnownWordOrInflection(lower)) return null;

            // Only accept high-plausibility typos (doubled-letter omission/duplication or adjacent transposition, rank <= 2)
            // so sentence-initial proper nouns like "Chengdu" or "Xiaoming" are never misflagged.
            var (bestWord, bestRank) = FindClosestDictionaryWord(lower, maxDistance: 1, minCandidateLength: 5);
            if (bestWord == null || bestRank > 2) return null;
            return char.ToUpperInvariant(bestWord[0]) + bestWord.Substring(1);
        }

        public static bool IsKnownWordOrInflection(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return true;
            Dictionary<string, EnglishDictionaryEntry> dict = ByWord.Value;
            if (dict.ContainsKey(word)) return true;

            string lower = word.ToLowerInvariant();
            if (dict.ContainsKey(lower) || KnownSpokenAndBritishVariants.Contains(lower) ||
                MatchesBritishVariantInDictionary(lower, dict))
                return true;

            // Strip common contractions / possessives (strictly validating the apostrophe suffix)
            int apos = lower.IndexOf('\'');
            if (apos > 0)
            {
                if (lower.IndexOf('\'', apos + 1) >= 0) return false;
                string stem = lower.Substring(0, apos);
                string suffix = lower.Substring(apos + 1);
                bool validSuffix =
                    suffix == "s" || suffix == "t" || suffix == "re" || suffix == "ve" ||
                    suffix == "ll" || suffix == "d" || suffix == "m" ||
                    (suffix.Length == 0 && stem.EndsWith("s", StringComparison.Ordinal));
                if (!validSuffix) return false;

                if (suffix == "t")
                {
                    return stem == "isn" || stem == "aren" || stem == "wasn" || stem == "weren" ||
                        stem == "don" || stem == "doesn" || stem == "didn" || stem == "can" ||
                        stem == "couldn" || stem == "won" || stem == "wouldn" || stem == "shouldn" ||
                        stem == "haven" || stem == "hasn" || stem == "hadn" || stem == "mustn" ||
                        stem == "needn" || stem == "mightn" || stem == "shan" || stem == "ain";
                }

                if (dict.ContainsKey(stem) || KnownSpokenAndBritishVariants.Contains(stem) ||
                    stem == "let" || stem == "that" || stem == "there" ||
                    stem == "what" || stem == "who" || stem == "where" || stem == "here")
                    return true;

                if (suffix.Length == 0 && stem.EndsWith("s", StringComparison.Ordinal) &&
                    stem.Length > 2 && IsKnownWordOrInflection(stem))
                    return true;

                return false;
            }

            if (lower.Length < 4) return false;

            // Plurals / 3rd-person singular: -ves -> -f/-fe, -ies -> -y, -es, -s
            if (lower.EndsWith("ves") && lower.Length > 4)
            {
                string stem = lower.Substring(0, lower.Length - 3);
                if (dict.ContainsKey(stem + "f") || dict.ContainsKey(stem + "fe"))
                    return true;
            }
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
                var (stemFix, rank) = FindClosestDictionaryWord(word.Substring(0, word.Length - 3), maxDistance: 1, minCandidateLength: 3, verbsOnly: true);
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
                var (stemFix, rank) = FindClosestDictionaryWord(word.Substring(0, word.Length - 2), maxDistance: 1, minCandidateLength: 3, verbsOnly: true);
                if (stemFix != null && rank + 1 < bestRank)
                {
                    bestWord = stemFix.EndsWith("e") ? stemFix + "d" : stemFix + "ed";
                    bestRank = rank + 1;
                }
            }

            return bestWord;
        }

        private static (string Word, int Rank) FindClosestDictionaryWord(string target, int maxDistance,
            int minCandidateLength = 3, bool verbsOnly = false)
        {
            List<EnglishDictionaryEntry> entries = Entries.Value;
            string best = null;
            int bestDist = maxDistance + 1;
            int bestRank = int.MaxValue;
            bool ambiguous = false;

            for (int i = 0; i < entries.Count; i++)
            {
                string candidate = entries[i].Word;
                if (string.IsNullOrEmpty(candidate) || candidate.Length < minCandidateLength) continue;
                // Never suggest capitalized proper nouns (e.g. "Anna", "London") as spelling fixes for lowercase words.
                if (char.IsUpper(candidate[0])) continue;
                if (verbsOnly && (candidate[0] != target[0] || !IsDictionaryVerb(entries[i].Definition))) continue;
                int lenDiff = candidate.Length - target.Length;
                if (lenDiff < -maxDistance || lenDiff > maxDistance) continue;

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
                if (dist < bestDist)
                    ambiguous = false;
                else if (dist == bestDist && !string.Equals(best, lowerCand, StringComparison.Ordinal))
                    ambiguous = true;
                if (dist < bestDist || (dist == bestDist && rank < bestRank))
                {
                    bestDist = dist;
                    bestRank = rank;
                    best = lowerCand;
                    if (bestDist == 1 && bestRank == 0)
                        break;
                }
            }
            return bestDist <= maxDistance && (bestRank <= 2 || !ambiguous)
                ? (best, bestRank) : (null, int.MaxValue);
        }

        internal static bool IsDictionaryVerb(string definition)
        {
            if (string.IsNullOrEmpty(definition)) return false;
            for (int i = 0; i < definition.Length; i++)
            {
                char c = definition[i];
                if (c != 'v' && c != 'V') continue;

                if (i > 0)
                {
                    char prev = definition[i - 1];
                    bool precededByLetter = (prev >= 'a' && prev <= 'z') || (prev >= 'A' && prev <= 'Z');
                    bool isLiteralNewlineEscape = prev == 'n' && i >= 2 && definition[i - 2] == '\\';
                    if (precededByLetter && !isLiteralNewlineEscape)
                        continue;
                }

                int next = i + 1;
                if (next < definition.Length)
                {
                    char c1 = definition[next];
                    if (c1 == '.' || c1 == ' ')
                        return true;
                    if ((c1 == 't' || c1 == 'i' || c1 == 'T' || c1 == 'I') && next + 1 < definition.Length)
                    {
                        char c2 = definition[next + 1];
                        if (c2 == '.' || c2 == ' ')
                            return true;
                    }
                }
            }
            return false;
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
                        for (int i = 0; i < entries.Count; i++)
                            entries[i].Phonetic = NormalizePhoneticToIpa(entries[i].Phonetic);
                        return entries;
                    }
                }
            }
        }

    }
}
