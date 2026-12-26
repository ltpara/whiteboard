using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ClassroomAi.Sherpa
{
    /// <summary>
    /// Offline English grapheme-to-phoneme converter for Kokoro v1.0 under Sherpa-ONNX 2.0+
    /// (where espeak-ng was removed). Uses the bundled US/GB Misaki lexicons with full
    /// English morphological inflection, number expansion, dialect selection, and rule-based
    /// G2P fallback so everyday words are never silently skipped as OOV.
    /// </summary>
    public sealed class KokoroEnglishPhonemizer
    {
        private const int MaxPhonemesPerChunk = 340;

        private static readonly Regex CurrencyRegex = new Regex(@"\$(\d+)(?:\.(\d{1,2}))?", RegexOptions.Compiled);
        private static readonly Regex PercentRegex = new Regex(@"\b(\d+(?:\.\d+)?)%", RegexOptions.Compiled);
        private static readonly Regex TimeRegex = new Regex(@"\b([01]?\d|2[0-3]):([0-5]\d)\b", RegexOptions.Compiled);
        private static readonly Regex OrdinalRegex = new Regex(@"\b(\d+)(st|nd|rd|th)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex DecimalRegex = new Regex(@"\b(\d+)\.(\d+)\b", RegexOptions.Compiled);
        private static readonly Regex NumberRegex = new Regex(@"\b(\d{1,9})\b", RegexOptions.Compiled);
        private static readonly Regex TokenRegex = new Regex(@"[A-Za-z]+(?:['-][A-Za-z]+)*|[,.;:!?—…()""]", RegexOptions.Compiled);
        private static readonly HashSet<string> SentenceAbbreviations = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "mr", "mrs", "ms", "dr", "prof", "sr", "jr", "st", "vs", "e.g", "i.e", "no", "fig"
        };

        private static readonly string[] SmallNumbers =
        {
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine",
            "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"
        };

        private static readonly string[] TensNumbers =
        {
            "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"
        };

        private static readonly Dictionary<string, string> OrdinalOnes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["one"] = "first",
            ["two"] = "second",
            ["three"] = "third",
            ["five"] = "fifth",
            ["eight"] = "eighth",
            ["nine"] = "ninth",
            ["twelve"] = "twelfth"
        };

        private static readonly Dictionary<char, string> LetterPronunciations = new Dictionary<char, string>
        {
            ['a'] = "ˈA", ['b'] = "bˈi", ['c'] = "sˈi", ['d'] = "dˈi", ['e'] = "ˈi",
            ['f'] = "ˈɛf", ['g'] = "ʤˈi", ['h'] = "ˈAʧ", ['i'] = "ˈI", ['j'] = "ʤˈA",
            ['k'] = "kˈA", ['l'] = "ˈɛl", ['m'] = "ˈɛm", ['n'] = "ˈɛn", ['o'] = "ˈO",
            ['p'] = "pˈi", ['q'] = "kjˈu", ['r'] = "ˈɑɹ", ['s'] = "ˈɛs", ['t'] = "tˈi",
            ['u'] = "jˈu", ['v'] = "vˈi", ['w'] = "dˈʌbᵊlju", ['x'] = "ˈɛks", ['y'] = "wˈI", ['z'] = "zˈi"
        };

        private static readonly string[] CommonPrefixes =
        {
            "under", "super", "multi", "inter", "over", "anti", "self", "pre", "non", "mis", "dis", "out", "sub", "un", "re", "co"
        };

        private static readonly HashSet<char> VowelPhonemes = new HashSet<char>
        {
            'A', 'I', 'O', 'Q', 'W', 'Y', 'a', 'e', 'i', 'o', 'u',
            'ɑ', 'ɐ', 'ɒ', 'æ', 'ɔ', 'ə', 'ɚ', 'ɛ', 'ɜ', 'ɨ', 'ɪ', 'ʊ', 'ʌ', 'ᵻ', 'ᵊ'
        };

        private static readonly HashSet<char> SibilantPhonemes = new HashSet<char>
        {
            's', 'z', 'ʃ', 'ʒ', 'ʧ', 'ʤ'
        };

        private static readonly HashSet<char> VoicelessPhonemes = new HashSet<char>
        {
            'p', 't', 'k', 'f', 'θ', 's', 'ʃ', 'ʧ'
        };

        public const int DefaultChineseSpeakerId = 47; // zf_xiaoxiao (clear standard Mandarin female)

        private static readonly Regex ZhYearRegex = new Regex(@"(?<!\d)(19\d{2}|20\d{2})(?=年)", RegexOptions.Compiled);
        private static readonly Regex ZhPercentRegex = new Regex(@"(\d+(?:\.\d+)?)%", RegexOptions.Compiled);
        private static readonly Regex ZhDecimalRegex = new Regex(@"(?<!\d)(\d+)\.(\d+)(?!\d)", RegexOptions.Compiled);
        private static readonly Regex ZhNumberRegex = new Regex(@"(?<!\d)(\d{1,8})(?!\d)", RegexOptions.Compiled);
        private static readonly string[] ZhDigits = { "零", "一", "二", "三", "四", "五", "六", "七", "八", "九" };

        private readonly Dictionary<string, string> _usExact;
        private readonly Dictionary<string, string> _usLower;
        private readonly Dictionary<string, string> _gbExact;
        private readonly Dictionary<string, string> _gbLower;
        private readonly Dictionary<string, string> _zhLexicon;
        private readonly int _zhMaxWordLength;
        private readonly HashSet<int> _validCodepoints;

        public bool HasChineseLexicon => _zhLexicon.Count > 0;

        public KokoroEnglishPhonemizer(string tokensPath, string usLexiconPath, string gbLexiconPath, string zhLexiconPath = null)
        {
            _validCodepoints = LoadValidCodepoints(tokensPath);
            Dictionary<string, string> usExact = null, usLower = null, gbExact = null, gbLower = null;
            Dictionary<string, string> zhLexicon = null;
            int zhMaxLen = 1;
            Parallel.Invoke(
                () => LoadLexicon(usLexiconPath, out usExact, out usLower),
                () => LoadLexicon(gbLexiconPath, out gbExact, out gbLower),
                () => LoadChineseLexicon(zhLexiconPath, out zhLexicon, out zhMaxLen));
            _usExact = usExact;
            _usLower = usLower;
            _gbExact = gbExact;
            _gbLower = gbLower;
            _zhLexicon = zhLexicon;
            _zhMaxWordLength = zhMaxLen;
        }

        public static bool ContainsChineseCharacters(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (IsCjkIdeograph(text[i])) return true;
            }
            return false;
        }

        public static bool IsChineseSpeaker(int speakerId)
        {
            // Kokoro v1.0 speaker table: 45..48 zf_*, 49..52 zm_*
            return speakerId >= 45 && speakerId <= 52;
        }

        public static bool IsBritishSpeaker(int speakerId)
        {
            // Kokoro v1.0 speaker table: 20..23 bf_*, 24..27 bm_*
            return speakerId >= 20 && speakerId <= 27;
        }

        public string PhonemizeText(string text, bool isBritish)
        {
            int[][] chunks = PhonemizeToCodepoints(text, isBritish);
            if (chunks.Length == 0) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < chunks.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                foreach (int cp in chunks[i])
                    sb.Append((char)cp);
            }
            return sb.ToString();
        }

        public int[][] PhonemizeToCodepoints(string text, bool isBritish)
        {
            if (string.IsNullOrWhiteSpace(text))
                return Array.Empty<int[]>();

            bool hasChinese = _zhLexicon.Count > 0 && ContainsChineseCharacters(text);
            string normalized = hasChinese ? NormalizeChineseInput(text) : NormalizeInput(text);
            var sentences = SplitSentences(normalized);
            var result = new List<int[]>();

            foreach (string sentence in sentences)
            {
                string ipa = hasChinese
                    ? PhonemizeChineseMixedSentence(sentence, isBritish)
                    : PhonemizeSentence(sentence, isBritish);
                if (string.IsNullOrWhiteSpace(ipa)) continue;

                foreach (string piece in SplitLongPhonemeSequence(ipa))
                {
                    int[] codepoints = ToValidCodepoints(piece);
                    if (codepoints.Length > 0)
                        result.Add(codepoints);
                }
            }

            return result.ToArray();
        }

        private string PhonemizeChineseMixedSentence(string sentence, bool isBritish)
        {
            var sb = new StringBuilder(sentence.Length * 3);
            var zhPhrase = new List<(string Text, string Ipa)>();
            int i = 0;
            bool lastWasEnglish = false;

            void FlushZhPhrase()
            {
                if (zhPhrase.Count == 0) return;
                sb.Append(ApplyMandarinToneSandhi(zhPhrase));
                zhPhrase.Clear();
            }

            while (i < sentence.Length)
            {
                char c = sentence[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                if (IsCjkIdeograph(c))
                {
                    if (lastWasEnglish && sb.Length > 0 && sb[sb.Length - 1] != ' ')
                        sb.Append(' ');
                    lastWasEnglish = false;

                    int maxLen = Math.Min(_zhMaxWordLength, sentence.Length - i);
                    bool matched = false;
                    for (int len = maxLen; len >= 1; len--)
                    {
                        string sub = sentence.Substring(i, len);
                        if (_zhLexicon.TryGetValue(sub, out string zhIpa))
                        {
                            zhPhrase.Add((sub, zhIpa));
                            i += len;
                            matched = true;
                            break;
                        }
                    }
                    if (!matched) i++;
                    continue;
                }

                FlushZhPhrase();

                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                {
                    int start = i;
                    while (i < sentence.Length &&
                           ((sentence[i] >= 'A' && sentence[i] <= 'Z') ||
                            (sentence[i] >= 'a' && sentence[i] <= 'z') ||
                            sentence[i] == '\'' || sentence[i] == '-'))
                    {
                        i++;
                    }
                    string word = sentence.Substring(start, i - start).Trim('\'', '-');
                    if (word.Length > 0)
                    {
                        string enIpa = ResolveWord(word, null, isBritish);
                        if (!string.IsNullOrEmpty(enIpa))
                        {
                            if (sb.Length > 0 && sb[sb.Length - 1] != ' ' && !IsPunctuationToken(sb[sb.Length - 1]))
                                sb.Append(' ');
                            sb.Append(enIpa);
                            lastWasEnglish = true;
                        }
                    }
                    continue;
                }

                if (IsPunctuationToken(c))
                {
                    sb.Append(c);
                    lastWasEnglish = false;
                }
                i++;
            }

            FlushZhPhrase();
            return sb.ToString().Trim();
        }

        /// <summary>
        /// Applies standard Mandarin tone sandhi within a continuous Chinese phrase:
        /// 1) "不" before 4th tone (↘) becomes 2nd tone (↗), e.g., 不错/不对.
        /// 2) "一" (non-ordinal/non-counting) before 4th tone (↘) becomes 2nd tone (↗),
        ///    and before 1st/2nd/3rd tone (→/↗/↓) becomes 4th tone (↘), e.g., 一样/一只.
        /// 3) Third-tone sandhi: consecutive 3rd tones (↓ + ↓) convert the earlier ↓ to 2nd tone (↗),
        ///    e.g., 你好 (ni↗xau↓), 可以 (kʰɤ↗i↓), 很好 (xə↗nxau↓), 语法 (y↗fa↓).
        /// </summary>
        private static string ApplyMandarinToneSandhi(List<(string Text, string Ipa)> phrase)
        {
            // Expand into mutable per-character/token IPA entries while keeping exact character alignment
            // for "一" / "不" sandhi and tone-arrow indices for 3rd-tone sandhi.
            var textChars = new StringBuilder();
            var ipaBuilder = new StringBuilder();
            var tokenStarts = new List<(string Text, int IpaStart, int IpaLength)>(phrase.Count);

            foreach (var item in phrase)
            {
                int start = ipaBuilder.Length;
                ipaBuilder.Append(item.Ipa);
                tokenStarts.Add((item.Text, start, item.Ipa.Length));
                textChars.Append(item.Text);
            }

            char[] ipa = ipaBuilder.ToString().ToCharArray();

            // 1. "不" and "一" tone sandhi across token boundaries and inside 2-char words like 不错 / 一只.
            // Supports both Kokoro v1.0 arrow tones (→ ↗ ↓ ↘) and Kokoro v1.1-zh numeric tones (1 2 3 4 5).
            for (int t = 0; t < tokenStarts.Count; t++)
            {
                var cur = tokenStarts[t];
                string txt = cur.Text;

                if (txt.StartsWith("不", StringComparison.Ordinal))
                {
                    int firstToneIdx = FindFirstToneIndex(ipa, cur.IpaStart, cur.IpaStart + cur.IpaLength);
                    int nextToneIdx = txt.Length >= 2
                        ? FindFirstToneIndex(ipa, firstToneIdx + 1, cur.IpaStart + cur.IpaLength)
                        : (t + 1 < tokenStarts.Count ? FindFirstToneIndex(ipa, tokenStarts[t + 1].IpaStart, tokenStarts[t + 1].IpaStart + tokenStarts[t + 1].IpaLength) : -1);

                    if (firstToneIdx >= 0 && nextToneIdx >= 0)
                    {
                        if (ipa[firstToneIdx] == '↘' && ipa[nextToneIdx] == '↘')
                            ipa[firstToneIdx] = '↗';
                        else if (ipa[firstToneIdx] == '4' && ipa[nextToneIdx] == '4')
                            ipa[firstToneIdx] = '2';
                    }
                }

                if (txt.StartsWith("一", StringComparison.Ordinal))
                {
                    bool precededByOrdinalOrDigit = t > 0 && IsChineseOrdinalOrDigitEnd(tokenStarts[t - 1].Text);
                    bool followedByDigit = (txt.Length >= 2 && IsChineseDigitChar(txt[1])) ||
                                           (txt.Length == 1 && t + 1 < tokenStarts.Count && IsChineseDigitChar(tokenStarts[t + 1].Text[0]));
                    if (!precededByOrdinalOrDigit && !followedByDigit)
                    {
                        int firstToneIdx = FindFirstToneIndex(ipa, cur.IpaStart, cur.IpaStart + cur.IpaLength);
                        int nextToneIdx = txt.Length >= 2
                            ? FindFirstToneIndex(ipa, firstToneIdx + 1, cur.IpaStart + cur.IpaLength)
                            : (t + 1 < tokenStarts.Count ? FindFirstToneIndex(ipa, tokenStarts[t + 1].IpaStart, tokenStarts[t + 1].IpaStart + tokenStarts[t + 1].IpaLength) : -1);

                        if (firstToneIdx >= 0 && nextToneIdx >= 0)
                        {
                            char curTone = ipa[firstToneIdx];
                            char nextTone = ipa[nextToneIdx];
                            if (curTone == '→')
                            {
                                if (nextTone == '↘') ipa[firstToneIdx] = '↗';
                                else if (nextTone == '→' || nextTone == '↗' || nextTone == '↓') ipa[firstToneIdx] = '↘';
                            }
                            else if (curTone == '1')
                            {
                                if (nextTone == '4') ipa[firstToneIdx] = '2';
                                else if (nextTone == '1' || nextTone == '2' || nextTone == '3') ipa[firstToneIdx] = '4';
                            }
                        }
                    }
                }
            }

            // 2. Third-tone sandhi (↓+↓ -> ↗+↓, or 3+3 -> 2+3) within the phrase.
            var tonePositions = new List<int>();
            for (int k = 0; k < ipa.Length; k++)
            {
                if (IsToneMarker(ipa[k]))
                    tonePositions.Add(k);
            }

            for (int p = 0; p + 1 < tonePositions.Count; p++)
            {
                int curPos = tonePositions[p];
                int nextPos = tonePositions[p + 1];
                if (nextPos - curPos <= 6)
                {
                    if (ipa[curPos] == '↓' && ipa[nextPos] == '↓')
                        ipa[curPos] = '↗';
                    else if (ipa[curPos] == '3' && ipa[nextPos] == '3')
                        ipa[curPos] = '2';
                }
            }

            return new string(ipa);
        }

        private static int FindFirstToneIndex(char[] ipa, int start, int endExclusive)
        {
            if (start < 0) return -1;
            int limit = Math.Min(endExclusive, ipa.Length);
            for (int k = start; k < limit; k++)
            {
                if (IsToneMarker(ipa[k])) return k;
            }
            return -1;
        }

        private static bool IsToneMarker(char ch)
        {
            return ch == '→' || ch == '↗' || ch == '↓' || ch == '↘' ||
                   ch == '1' || ch == '2' || ch == '3' || ch == '4' || ch == '5';
        }

        private static bool IsChineseOrdinalOrDigitEnd(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            char last = text[text.Length - 1];
            return last == '第' || last == '初' || last == '十' || last == '百' || last == '千' || last == '万' || IsChineseDigitChar(last);
        }

        private static bool IsChineseDigitChar(char c)
        {
            return c == '零' || c == '一' || c == '二' || c == '三' || c == '四' ||
                   c == '五' || c == '六' || c == '七' || c == '八' || c == '九';
        }

        private string PhonemizeSentence(string sentence, bool isBritish)
        {
            MatchCollection matches = TokenRegex.Matches(sentence);
            if (matches.Count == 0) return string.Empty;

            var tokens = new List<string>(matches.Count);
            for (int i = 0; i < matches.Count; i++)
                tokens.Add(matches[i].Value);

            var sb = new StringBuilder(sentence.Length * 2);
            bool needSpace = false;

            for (int i = 0; i < tokens.Count; i++)
            {
                string tok = tokens[i];
                if (tok.Length == 1 && IsPunctuationToken(tok[0]))
                {
                    char p = tok[0];
                    if (p == '(')
                    {
                        if (needSpace) sb.Append(' ');
                        sb.Append(p);
                        needSpace = false;
                    }
                    else
                    {
                        sb.Append(p);
                        needSpace = true;
                    }
                    continue;
                }

                string nextWord = FindNextWord(tokens, i + 1);
                string ipa = ResolveWord(tok, nextWord, isBritish);
                if (string.IsNullOrEmpty(ipa)) continue;

                if (needSpace) sb.Append(' ');
                sb.Append(ipa);
                needSpace = true;
            }

            return sb.ToString().Trim();
        }

        private string ResolveWord(string word, string nextWord, bool isBritish)
        {
            if (string.IsNullOrEmpty(word)) return string.Empty;

            // Keep isolated vocabulary and explicitly capitalized emphasis in their strong forms.
            if (!string.IsNullOrEmpty(nextWord) && !IsAllUpperAscii(word))
            {
                string lowerFunctionWord = word.ToLowerInvariant();
                if (lowerFunctionWord == "and") return "ənd";
                if (lowerFunctionWord == "of") return "əv";
                if (lowerFunctionWord == "to" || lowerFunctionWord == "for")
                {
                    string nextIpa = LookupDirect(nextWord, isBritish);
                    bool beforeVowel = !string.IsNullOrEmpty(nextIpa) && StartsWithVowelSound(nextIpa);
                    if (lowerFunctionWord == "to") return beforeVowel ? "tu" : "tə";
                    return !isBritish || beforeVowel ? "fəɹ" : "fə";
                }
            }

            // Natural unstressed English articles.
            if (string.Equals(word, "a", StringComparison.Ordinal))
                return "ɐ";
            if (string.Equals(word, "the", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(nextWord))
                {
                    string nextIpa = LookupDirect(nextWord, isBritish);
                    if (!string.IsNullOrEmpty(nextIpa) && StartsWithVowelSound(nextIpa))
                        return "ði";
                }
                return "ðə";
            }

            // 1. Direct lexicon hit (dialect-aware).
            string direct = LookupDirect(word, isBritish);
            if (direct != null) return direct;

            // 2. Hyphenated words (e.g., "well-known", "twenty-five").
            if (word.IndexOf('-') >= 0)
            {
                string[] parts = word.Split(new[] { '-' }, StringSplitOptions.RemoveEmptyEntries);
                var joined = new StringBuilder();
                for (int i = 0; i < parts.Length; i++)
                {
                    string partIpa = ResolveWord(parts[i], null, isBritish);
                    if (string.IsNullOrEmpty(partIpa)) continue;
                    if (joined.Length > 0) joined.Append(' ');
                    joined.Append(partIpa);
                }
                if (joined.Length > 0) return joined.ToString();
            }

            // 3. Contractions & possessives ("Emma's", "students'", "you're", "isn't", etc.).
            if (word.IndexOf('\'') >= 0)
            {
                string contracted = ResolveApostropheWord(word, isBritish);
                if (contracted != null) return contracted;
            }

            string lower = word.ToLowerInvariant();

            // 4. All-caps short acronyms not in lexicon ("AI", "UK", "TV", "DIY", "PDF").
            if (word.Length >= 2 && word.Length <= 5 && IsAllUpperAscii(word))
            {
                return SpellAcronym(lower);
            }

            // 5. Morphological inflection lookup (plurals, past, -ing, -er, -est, -ly, etc.).
            string inflected = ResolveInflectedWord(lower, isBritish);
            if (inflected != null) return inflected;

            // 6. Common English prefixes (e.g., "repractice", "unhelpful", "overthink").
            string prefixed = ResolvePrefixedWord(lower, isBritish);
            if (prefixed != null) return prefixed;

            // 7. Rule-based English G2P fallback (guarantees zero OOV skips).
            return FallbackGraphemeToPhoneme(lower, isBritish);
        }

        private string ResolveApostropheWord(string word, bool isBritish)
        {
            string lower = word.ToLowerInvariant();

            if (lower.EndsWith("'s", StringComparison.Ordinal) && lower.Length > 2)
            {
                string stem = word.Substring(0, word.Length - 2);
                string stemIpa = ResolveWord(stem, null, isBritish);
                return AppendPluralSuffix(stemIpa, isBritish);
            }

            if (lower.EndsWith("'", StringComparison.Ordinal) && lower.Length > 1)
            {
                return ResolveWord(word.Substring(0, word.Length - 1), null, isBritish);
            }

            if (lower.EndsWith("n't", StringComparison.Ordinal) && lower.Length > 3)
            {
                string stem = lower.Substring(0, lower.Length - 3);
                string stemIpa = LookupDirect(stem, isBritish);
                if (stemIpa != null) return stemIpa + "ᵊnt";
            }

            if (lower.EndsWith("'re", StringComparison.Ordinal) && lower.Length > 3)
            {
                string stemIpa = ResolveWord(word.Substring(0, word.Length - 3), null, isBritish);
                return stemIpa + (isBritish ? "ə" : "ɹ");
            }

            if (lower.EndsWith("'ve", StringComparison.Ordinal) && lower.Length > 3)
            {
                string stemIpa = ResolveWord(word.Substring(0, word.Length - 3), null, isBritish);
                return stemIpa + "v";
            }

            if (lower.EndsWith("'ll", StringComparison.Ordinal) && lower.Length > 3)
            {
                string stemIpa = ResolveWord(word.Substring(0, word.Length - 3), null, isBritish);
                return stemIpa + "l";
            }

            if (lower.EndsWith("'d", StringComparison.Ordinal) && lower.Length > 2)
            {
                string stemIpa = ResolveWord(word.Substring(0, word.Length - 2), null, isBritish);
                return stemIpa + "d";
            }

            if (lower.EndsWith("'m", StringComparison.Ordinal) && lower.Length > 2)
            {
                string stemIpa = ResolveWord(word.Substring(0, word.Length - 2), null, isBritish);
                return stemIpa + "m";
            }

            return LookupDirect(lower.Replace("'", string.Empty), isBritish);
        }

        private string ResolveInflectedWord(string lower, bool isBritish)
        {
            // Plurals & 3rd-person singular (-ies, -ves, -es, -s)
            if (lower.Length > 4 && lower.EndsWith("ies", StringComparison.Ordinal))
            {
                string stem = LookupDirect(lower.Substring(0, lower.Length - 3) + "y", isBritish);
                if (stem != null) return AppendPluralSuffix(stem, isBritish);
            }

            if (lower.Length > 4 && lower.EndsWith("ves", StringComparison.Ordinal))
            {
                string stemF = LookupDirect(lower.Substring(0, lower.Length - 3) + "f", isBritish)
                    ?? LookupDirect(lower.Substring(0, lower.Length - 3) + "fe", isBritish);
                if (stemF != null && stemF.EndsWith("f", StringComparison.Ordinal))
                    return stemF.Substring(0, stemF.Length - 1) + "vz";
            }

            if (lower.Length > 3 && lower.EndsWith("es", StringComparison.Ordinal))
            {
                string stem2 = LookupDirect(lower.Substring(0, lower.Length - 2), isBritish);
                if (stem2 != null) return AppendPluralSuffix(stem2, isBritish);
            }

            if (lower.Length > 2 && lower.EndsWith("s", StringComparison.Ordinal) && !lower.EndsWith("ss", StringComparison.Ordinal))
            {
                string stem1 = LookupDirect(lower.Substring(0, lower.Length - 1), isBritish);
                if (stem1 != null) return AppendPluralSuffix(stem1, isBritish);
            }

            // Past tense / participle (-ied, -ed, -d, doubled consonant + -ed)
            if (lower.Length > 4 && lower.EndsWith("ied", StringComparison.Ordinal))
            {
                string stem = LookupDirect(lower.Substring(0, lower.Length - 3) + "y", isBritish);
                if (stem != null) return AppendPastSuffix(stem, isBritish);
            }

            if (lower.Length > 3 && lower.EndsWith("ed", StringComparison.Ordinal))
            {
                string baseNoEd = lower.Substring(0, lower.Length - 2);
                string stem = LookupDirect(baseNoEd, isBritish)
                    ?? LookupDirect(lower.Substring(0, lower.Length - 1), isBritish);
                if (stem == null && baseNoEd.Length >= 3 && baseNoEd[baseNoEd.Length - 1] == baseNoEd[baseNoEd.Length - 2])
                    stem = LookupDirect(baseNoEd.Substring(0, baseNoEd.Length - 1), isBritish);
                if (stem != null) return AppendPastSuffix(stem, isBritish);
            }

            // Present participle (-ing, silent-e + -ing, doubled consonant + -ing, -ying -> -ie)
            if (lower.Length > 4 && lower.EndsWith("ing", StringComparison.Ordinal))
            {
                string baseNoIng = lower.Substring(0, lower.Length - 3);
                string stem = LookupDirect(baseNoIng, isBritish)
                    ?? LookupDirect(baseNoIng + "e", isBritish);
                if (stem == null && baseNoIng.Length >= 3 && baseNoIng[baseNoIng.Length - 1] == baseNoIng[baseNoIng.Length - 2])
                    stem = LookupDirect(baseNoIng.Substring(0, baseNoIng.Length - 1), isBritish);
                if (stem == null && baseNoIng.EndsWith("y", StringComparison.Ordinal))
                    stem = LookupDirect(baseNoIng.Substring(0, baseNoIng.Length - 1) + "ie", isBritish);
                if (stem != null) return stem + "ɪŋ";
            }

            // Comparatives / agent nouns (-ier, -er) & superlatives (-iest, -est)
            if (lower.Length > 4 && lower.EndsWith("ier", StringComparison.Ordinal))
            {
                string stem = LookupDirect(lower.Substring(0, lower.Length - 3) + "y", isBritish);
                if (stem != null) return stem + (isBritish ? "ə" : "əɹ");
            }
            if (lower.Length > 3 && lower.EndsWith("er", StringComparison.Ordinal))
            {
                string baseNoEr = lower.Substring(0, lower.Length - 2);
                string stem = LookupDirect(baseNoEr, isBritish) ?? LookupDirect(baseNoEr + "e", isBritish);
                if (stem == null && baseNoEr.Length >= 3 && baseNoEr[baseNoEr.Length - 1] == baseNoEr[baseNoEr.Length - 2])
                    stem = LookupDirect(baseNoEr.Substring(0, baseNoEr.Length - 1), isBritish);
                if (stem != null) return stem + (isBritish ? "ə" : "əɹ");
            }

            if (lower.Length > 5 && lower.EndsWith("iest", StringComparison.Ordinal))
            {
                string stem = LookupDirect(lower.Substring(0, lower.Length - 4) + "y", isBritish);
                if (stem != null) return stem + (isBritish ? "ɪst" : "ᵻst");
            }
            if (lower.Length > 4 && lower.EndsWith("est", StringComparison.Ordinal))
            {
                string baseNoEst = lower.Substring(0, lower.Length - 3);
                string stem = LookupDirect(baseNoEst, isBritish) ?? LookupDirect(baseNoEst + "e", isBritish);
                if (stem == null && baseNoEst.Length >= 3 && baseNoEst[baseNoEst.Length - 1] == baseNoEst[baseNoEst.Length - 2])
                    stem = LookupDirect(baseNoEst.Substring(0, baseNoEst.Length - 1), isBritish);
                if (stem != null) return stem + (isBritish ? "ɪst" : "ᵻst");
            }

            // Adverbs (-ily, -ly)
            if (lower.Length > 4 && lower.EndsWith("ily", StringComparison.Ordinal))
            {
                string stem = LookupDirect(lower.Substring(0, lower.Length - 3) + "y", isBritish);
                if (stem != null) return stem + "li";
            }
            if (lower.Length > 3 && lower.EndsWith("ly", StringComparison.Ordinal))
            {
                string stem = LookupDirect(lower.Substring(0, lower.Length - 2), isBritish);
                if (stem != null) return stem + "li";
            }

            // Common derivational suffixes (-ness, -ful, -less, -ment)
            if (lower.Length > 5 && lower.EndsWith("ness", StringComparison.Ordinal))
            {
                string stem = LookupDirect(lower.Substring(0, lower.Length - 4), isBritish);
                if (stem != null) return stem + "nəs";
            }
            if (lower.Length > 4 && lower.EndsWith("ful", StringComparison.Ordinal))
            {
                string stem = LookupDirect(lower.Substring(0, lower.Length - 3), isBritish);
                if (stem != null) return stem + "fʊl";
            }
            if (lower.Length > 5 && lower.EndsWith("less", StringComparison.Ordinal))
            {
                string stem = LookupDirect(lower.Substring(0, lower.Length - 4), isBritish);
                if (stem != null) return stem + "ləs";
            }

            return null;
        }

        private string ResolvePrefixedWord(string lower, bool isBritish)
        {
            foreach (string prefix in CommonPrefixes)
            {
                if (lower.Length <= prefix.Length + 2 || !lower.StartsWith(prefix, StringComparison.Ordinal))
                    continue;

                string rest = lower.Substring(prefix.Length);
                string restIpa = LookupDirect(rest, isBritish) ?? ResolveInflectedWord(rest, isBritish);
                if (restIpa == null) continue;

                string prefixIpa = LookupDirect(prefix, isBritish) ?? FallbackGraphemeToPhoneme(prefix, isBritish);
                return StripPrimaryStress(prefixIpa) + restIpa;
            }
            return null;
        }

        private static string AppendPluralSuffix(string stemIpa, bool isBritish)
        {
            if (string.IsNullOrEmpty(stemIpa)) return "z";
            char last = LastPhoneme(stemIpa);
            if (SibilantPhonemes.Contains(last))
                return stemIpa + (isBritish ? "ɪz" : "ᵻz");
            if (VoicelessPhonemes.Contains(last))
                return stemIpa + "s";
            return stemIpa + "z";
        }

        private static string AppendPastSuffix(string stemIpa, bool isBritish)
        {
            if (string.IsNullOrEmpty(stemIpa)) return "d";
            char last = LastPhoneme(stemIpa);
            if (last == 't' || last == 'd' || last == 'ɾ')
                return stemIpa + (isBritish ? "ɪd" : "ᵻd");
            if (VoicelessPhonemes.Contains(last))
                return stemIpa + "t";
            return stemIpa + "d";
        }

        private static char LastPhoneme(string ipa)
        {
            for (int i = ipa.Length - 1; i >= 0; i--)
            {
                char ch = ipa[i];
                if (ch != 'ː' && ch != 'ˈ' && ch != 'ˌ' && ch != 'ʰ' && ch != 'ʲ')
                    return ch;
            }
            return '\0';
        }

        private static bool StartsWithVowelSound(string ipa)
        {
            for (int i = 0; i < ipa.Length; i++)
            {
                char ch = ipa[i];
                if (ch == 'ˈ' || ch == 'ˌ') continue;
                return VowelPhonemes.Contains(ch);
            }
            return false;
        }

        private static string StripPrimaryStress(string ipa)
        {
            return ipa.Replace("ˈ", "ˌ");
        }

        private string LookupDirect(string word, bool isBritish)
        {
            Dictionary<string, string> primaryExact = isBritish ? _gbExact : _usExact;
            Dictionary<string, string> primaryLower = isBritish ? _gbLower : _usLower;
            Dictionary<string, string> secondaryExact = isBritish ? _usExact : _gbExact;
            Dictionary<string, string> secondaryLower = isBritish ? _usLower : _gbLower;

            if (primaryExact.TryGetValue(word, out string hit)) return hit;
            string lower = word.ToLowerInvariant();
            if (primaryLower.TryGetValue(lower, out hit)) return hit;
            if (secondaryExact.TryGetValue(word, out hit)) return hit;
            if (secondaryLower.TryGetValue(lower, out hit)) return hit;
            return null;
        }

        private static string SpellAcronym(string lower)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < lower.Length; i++)
            {
                if (LetterPronunciations.TryGetValue(lower[i], out string p))
                {
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append(p);
                }
            }
            return sb.ToString();
        }

        private static string FallbackGraphemeToPhoneme(string lower, bool isBritish)
        {
            var sb = new StringBuilder(lower.Length * 2);
            int i = 0;
            bool stressed = false;

            while (i < lower.Length)
            {
                string rem = lower.Substring(i);
                if (rem.StartsWith("tion", StringComparison.Ordinal) || rem.StartsWith("sion", StringComparison.Ordinal))
                {
                    sb.Append("ʃən");
                    i += 4;
                    continue;
                }
                if (rem.StartsWith("igh", StringComparison.Ordinal))
                {
                    AppendVowel(sb, "I", ref stressed);
                    i += 3;
                    continue;
                }
                if (rem.StartsWith("tch", StringComparison.Ordinal))
                {
                    sb.Append('ʧ');
                    i += 3;
                    continue;
                }
                if (rem.StartsWith("ch", StringComparison.Ordinal))
                {
                    sb.Append('ʧ');
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("sh", StringComparison.Ordinal))
                {
                    sb.Append('ʃ');
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("th", StringComparison.Ordinal))
                {
                    sb.Append('θ');
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("ph", StringComparison.Ordinal))
                {
                    sb.Append('f');
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("ng", StringComparison.Ordinal))
                {
                    sb.Append('ŋ');
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("ck", StringComparison.Ordinal))
                {
                    sb.Append('k');
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("qu", StringComparison.Ordinal))
                {
                    sb.Append("kw");
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("wh", StringComparison.Ordinal))
                {
                    sb.Append('w');
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("ee", StringComparison.Ordinal) || rem.StartsWith("ea", StringComparison.Ordinal))
                {
                    AppendVowel(sb, "i", ref stressed);
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("oo", StringComparison.Ordinal))
                {
                    AppendVowel(sb, "u", ref stressed);
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("ou", StringComparison.Ordinal) || rem.StartsWith("ow", StringComparison.Ordinal))
                {
                    AppendVowel(sb, "W", ref stressed);
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("oi", StringComparison.Ordinal) || rem.StartsWith("oy", StringComparison.Ordinal))
                {
                    AppendVowel(sb, "Y", ref stressed);
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("ai", StringComparison.Ordinal) || rem.StartsWith("ay", StringComparison.Ordinal))
                {
                    AppendVowel(sb, "A", ref stressed);
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("oa", StringComparison.Ordinal))
                {
                    AppendVowel(sb, isBritish ? "Q" : "O", ref stressed);
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("ar", StringComparison.Ordinal))
                {
                    AppendVowel(sb, isBritish ? "ɑː" : "ɑɹ", ref stressed);
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("er", StringComparison.Ordinal) || rem.StartsWith("ir", StringComparison.Ordinal) || rem.StartsWith("ur", StringComparison.Ordinal))
                {
                    AppendVowel(sb, isBritish ? "ɜː" : "ɜɹ", ref stressed);
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("or", StringComparison.Ordinal))
                {
                    AppendVowel(sb, isBritish ? "ɔː" : "ɔɹ", ref stressed);
                    i += 2;
                    continue;
                }

                char c = lower[i];
                char next = i + 1 < lower.Length ? lower[i + 1] : '\0';
                switch (c)
                {
                    case 'a': AppendVowel(sb, "æ", ref stressed); break;
                    case 'e':
                        if (i == lower.Length - 1 && lower.Length > 2) break; // silent trailing e
                        AppendVowel(sb, "ɛ", ref stressed);
                        break;
                    case 'i': AppendVowel(sb, "ɪ", ref stressed); break;
                    case 'o': AppendVowel(sb, isBritish ? "ɒ" : "ɑ", ref stressed); break;
                    case 'u': AppendVowel(sb, "ʌ", ref stressed); break;
                    case 'y':
                        if (i == 0) sb.Append('j');
                        else AppendVowel(sb, "i", ref stressed);
                        break;
                    case 'c':
                        sb.Append(next == 'e' || next == 'i' || next == 'y' ? 's' : 'k');
                        break;
                    case 'g':
                        sb.Append(next == 'e' || next == 'i' || next == 'y' ? 'ʤ' : 'ɡ');
                        break;
                    case 'j': sb.Append('ʤ'); break;
                    case 'q': sb.Append('k'); break;
                    case 'r': sb.Append('ɹ'); break;
                    case 'x': sb.Append("ks"); break;
                    case 'b':
                    case 'd':
                    case 'f':
                    case 'h':
                    case 'k':
                    case 'l':
                    case 'm':
                    case 'n':
                    case 'p':
                    case 's':
                    case 't':
                    case 'v':
                    case 'w':
                    case 'z':
                        // Skip duplicate consecutive consonants.
                        if (next == c) break;
                        sb.Append(c);
                        break;
                }
                i++;
            }

            return sb.ToString();
        }

        private static void AppendVowel(StringBuilder sb, string vowel, ref bool stressed)
        {
            if (!stressed)
            {
                sb.Append('ˈ');
                stressed = true;
            }
            sb.Append(vowel);
        }

        private static string NormalizeChineseInput(string text)
        {
            string s = text
                .Replace('，', ',')
                .Replace('、', ',')
                .Replace('。', '.')
                .Replace('！', '!')
                .Replace('？', '?')
                .Replace('；', ';')
                .Replace('：', ':')
                .Replace('（', '(')
                .Replace('）', ')')
                .Replace('“', '"')
                .Replace('”', '"')
                .Replace('「', '"')
                .Replace('」', '"')
                .Replace('《', '"')
                .Replace('》', '"')
                .Replace('\u2018', '\'')
                .Replace('\u2019', '\'')
                .Replace("——", "—")
                .Replace("……", "…");

            s = ZhYearRegex.Replace(s, m => DigitsToChinese(m.Groups[1].Value));
            s = ZhPercentRegex.Replace(s, m => "百分之" + ExpandChineseDecimalOrInteger(m.Groups[1].Value));
            s = ZhDecimalRegex.Replace(s, m => ExpandChineseDecimalOrInteger(m.Value));
            s = ZhNumberRegex.Replace(s, m => IntegerToChinese(ParseLong(m.Groups[1].Value)));
            return s;
        }

        private static string ExpandChineseDecimalOrInteger(string raw)
        {
            int dot = raw.IndexOf('.');
            if (dot < 0) return IntegerToChinese(ParseLong(raw));
            string whole = IntegerToChinese(ParseLong(raw.Substring(0, dot)));
            string frac = DigitsToChinese(raw.Substring(dot + 1));
            return whole + "点" + frac;
        }

        private static string DigitsToChinese(string digits)
        {
            var sb = new StringBuilder(digits.Length);
            for (int i = 0; i < digits.Length; i++)
            {
                int d = digits[i] - '0';
                if (d >= 0 && d <= 9) sb.Append(ZhDigits[d]);
            }
            return sb.ToString();
        }

        private static string IntegerToChinese(long n)
        {
            if (n == 0) return "零";
            if (n < 0) return "负" + IntegerToChinese(-n);
            if (n >= 100000000) return DigitsToChinese(n.ToString(CultureInfo.InvariantCulture));

            var sb = new StringBuilder();
            if (n >= 10000)
            {
                sb.Append(IntegerUnderTenThousand(n / 10000, omitLeadingOneTen: sb.Length == 0));
                sb.Append('万');
                long rem = n % 10000;
                if (rem > 0)
                {
                    if (rem < 1000) sb.Append('零');
                    sb.Append(IntegerUnderTenThousand(rem, omitLeadingOneTen: false));
                }
                return sb.ToString();
            }

            return IntegerUnderTenThousand(n, omitLeadingOneTen: true);
        }

        private static string IntegerUnderTenThousand(long n, bool omitLeadingOneTen)
        {
            if (n == 0) return string.Empty;
            var sb = new StringBuilder();
            long thousands = n / 1000;
            long hundreds = (n % 1000) / 100;
            long tens = (n % 100) / 10;
            long ones = n % 10;
            bool needZero = false;

            if (thousands > 0) { sb.Append(ZhDigits[thousands]); sb.Append('千'); }
            if (hundreds > 0) { sb.Append(ZhDigits[hundreds]); sb.Append('百'); }
            else if (thousands > 0 && (tens > 0 || ones > 0)) needZero = true;

            if (tens > 0)
            {
                if (needZero) { sb.Append('零'); needZero = false; }
                if (!(omitLeadingOneTen && thousands == 0 && hundreds == 0 && tens == 1))
                    sb.Append(ZhDigits[tens]);
                sb.Append('十');
            }
            else if (hundreds > 0 && ones > 0)
            {
                needZero = true;
            }

            if (ones > 0)
            {
                if (needZero) sb.Append('零');
                sb.Append(ZhDigits[ones]);
            }

            return sb.ToString();
        }

        private static bool IsCjkIdeograph(char c)
        {
            return (c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3400' && c <= '\u4DBF');
        }

        private static void LoadChineseLexicon(string path, out Dictionary<string, string> lexicon, out int maxWordLength)
        {
            lexicon = new Dictionary<string, string>(70000, StringComparer.Ordinal);
            maxWordLength = 1;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;

            char[] compactBuffer = new char[256];
            foreach (string line in File.ReadLines(path, Encoding.UTF8))
            {
                if (string.IsNullOrEmpty(line)) continue;
                int firstSpace = line.IndexOf(' ');
                if (firstSpace <= 0 || firstSpace >= line.Length - 1) continue;

                string word = line.Substring(0, firstSpace);
                int maxLen = line.Length - firstSpace - 1;
                if (maxLen > compactBuffer.Length)
                    compactBuffer = new char[maxLen * 2];

                int count = 0;
                for (int i = firstSpace + 1; i < line.Length; i++)
                {
                    char c = line[i];
                    if (c != ' ' && c != '\t' && c != '\r' && c != '\n')
                        compactBuffer[count++] = c;
                }
                if (count == 0) continue;

                if (!lexicon.ContainsKey(word))
                {
                    lexicon[word] = new string(compactBuffer, 0, count);
                    if (word.Length > maxWordLength && word.Length <= 8)
                        maxWordLength = word.Length;
                }
            }
        }

        private static string NormalizeInput(string text)
        {
            string s = text
                .Replace('\u2018', '\'')
                .Replace('\u2019', '\'')
                .Replace('\u201C', '"')
                .Replace('\u201D', '"')
                .Replace('\u2013', ' ')
                .Replace("&", " and ");

            s = CurrencyRegex.Replace(s, m =>
            {
                long dollars = ParseLong(m.Groups[1].Value);
                string phrase = NumberToWords(dollars) + (dollars == 1 ? " dollar" : " dollars");
                if (m.Groups[2].Success)
                {
                    string centsText = m.Groups[2].Value.PadRight(2, '0');
                    long cents = ParseLong(centsText);
                    if (cents > 0)
                        phrase += " and " + NumberToWords(cents) + (cents == 1 ? " cent" : " cents");
                }
                return phrase;
            });

            s = PercentRegex.Replace(s, m => ExpandDecimalOrInteger(m.Groups[1].Value) + " percent");

            s = TimeRegex.Replace(s, m =>
            {
                int hour = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                int minute = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                int h12 = hour == 0 ? 12 : (hour > 12 ? hour - 12 : hour);
                if (minute == 0) return NumberToWords(h12) + " o'clock";
                if (minute < 10) return NumberToWords(h12) + " oh " + NumberToWords(minute);
                return NumberToWords(h12) + " " + NumberToWords(minute);
            });

            s = OrdinalRegex.Replace(s, m => NumberToOrdinalWords(ParseLong(m.Groups[1].Value)));
            s = DecimalRegex.Replace(s, m => ExpandDecimalOrInteger(m.Value));
            s = NumberRegex.Replace(s, m =>
            {
                long val = ParseLong(m.Groups[1].Value);
                if (val >= 1900 && val <= 2099 && m.Groups[1].Value.Length == 4)
                    return YearToWords((int)val);
                return NumberToWords(val);
            });

            return s;
        }

        private static string ExpandDecimalOrInteger(string raw)
        {
            int dot = raw.IndexOf('.');
            if (dot < 0) return NumberToWords(ParseLong(raw));
            string whole = NumberToWords(ParseLong(raw.Substring(0, dot)));
            string frac = raw.Substring(dot + 1);
            var sb = new StringBuilder(whole);
            sb.Append(" point");
            for (int i = 0; i < frac.Length; i++)
            {
                int d = frac[i] - '0';
                if (d >= 0 && d <= 9)
                {
                    sb.Append(' ');
                    sb.Append(SmallNumbers[d]);
                }
            }
            return sb.ToString();
        }

        private static string YearToWords(int year)
        {
            if (year >= 2000 && year <= 2009)
                return "two thousand" + (year > 2000 ? " " + SmallNumbers[year - 2000] : string.Empty);
            int hi = year / 100;
            int lo = year % 100;
            if (lo == 0) return NumberToWords(hi) + " hundred";
            if (lo < 10) return NumberToWords(hi) + " oh " + SmallNumbers[lo];
            return NumberToWords(hi) + " " + NumberToWords(lo);
        }

        private static string NumberToOrdinalWords(long n)
        {
            string cardinal = NumberToWords(n);
            int splitIdx = cardinal.LastIndexOfAny(new[] { ' ', '-' });
            string prefix = splitIdx >= 0 ? cardinal.Substring(0, splitIdx + 1) : string.Empty;
            string last = splitIdx >= 0 ? cardinal.Substring(splitIdx + 1) : cardinal;

            if (OrdinalOnes.TryGetValue(last, out string irregular))
                return prefix + irregular;
            if (last.EndsWith("y", StringComparison.Ordinal))
                return prefix + last.Substring(0, last.Length - 1) + "ieth";
            return prefix + last + "th";
        }

        private static string NumberToWords(long n)
        {
            if (n == 0) return "zero";
            if (n < 0) return "minus " + NumberToWords(-n);

            var parts = new List<string>();
            if (n >= 1_000_000)
            {
                parts.Add(NumberToWords(n / 1_000_000) + " million");
                n %= 1_000_000;
            }
            if (n >= 1_000)
            {
                parts.Add(NumberToWords(n / 1_000) + " thousand");
                n %= 1_000;
            }
            if (n >= 100)
            {
                parts.Add(SmallNumbers[n / 100] + " hundred");
                n %= 100;
            }
            if (n >= 20)
            {
                string tens = TensNumbers[n / 10];
                long rem = n % 10;
                parts.Add(rem > 0 ? tens + " " + SmallNumbers[rem] : tens);
            }
            else if (n > 0)
            {
                parts.Add(SmallNumbers[n]);
            }

            return string.Join(" ", parts);
        }

        private static long ParseLong(string digits)
        {
            return long.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : 0;
        }

        private static List<string> SplitSentences(string text)
        {
            var result = new List<string>();
            var current = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\r' || ch == '\n')
                {
                    FlushSentence(current, result);
                    continue;
                }

                current.Append(ch);
                if (ch == '.' || ch == '!' || ch == '?' || ch == ';')
                {
                    if (ch == '.' && IsAbbreviationPeriod(text, i)) continue;
                    bool followedBySpaceOrEnd = i + 1 >= text.Length || char.IsWhiteSpace(text[i + 1]) ||
                        text[i + 1] == '"' || text[i + 1] == ')' || IsCjkIdeograph(text[i + 1]);
                    if (followedBySpaceOrEnd)
                        FlushSentence(current, result);
                }
            }

            FlushSentence(current, result);
            return result;
        }

        private static bool IsAbbreviationPeriod(string text, int periodIndex)
        {
            int start = periodIndex - 1;
            while (start >= 0 && (char.IsLetter(text[start]) || text[start] == '.')) start--;
            start++;
            if (start >= periodIndex) return false;
            string token = text.Substring(start, periodIndex - start);
            return SentenceAbbreviations.Contains(token) || token.IndexOf('.') >= 0;
        }

        private static void FlushSentence(StringBuilder current, List<string> output)
        {
            string s = current.ToString().Trim();
            current.Clear();
            if (s.Length > 0) output.Add(s);
        }

        private static List<string> SplitLongPhonemeSequence(string ipa)
        {
            var chunks = new List<string>();
            if (ipa.Length <= MaxPhonemesPerChunk)
            {
                chunks.Add(ipa);
                return chunks;
            }

            int start = 0;
            while (start < ipa.Length)
            {
                int remaining = ipa.Length - start;
                if (remaining <= MaxPhonemesPerChunk)
                {
                    string tail = ipa.Substring(start).Trim();
                    if (tail.Length > 0) chunks.Add(tail);
                    break;
                }

                int end = start + MaxPhonemesPerChunk;
                int split = ipa.LastIndexOf(',', end, MaxPhonemesPerChunk / 2);
                if (split <= start) split = ipa.LastIndexOf(' ', end, MaxPhonemesPerChunk);
                if (split <= start) split = end;

                bool consumeDelimiter = split < ipa.Length && (ipa[split] == ',' || ipa[split] == ' ');
                string piece = ipa.Substring(start, split - start + (split < ipa.Length && ipa[split] == ',' ? 1 : 0)).Trim();
                if (piece.Length > 0) chunks.Add(piece);
                start = consumeDelimiter ? split + 1 : split;
            }
            return chunks;
        }

        private int[] ToValidCodepoints(string ipa)
        {
            var list = new List<int>(ipa.Length);
            for (int i = 0; i < ipa.Length; i++)
            {
                int cp = ipa[i];
                if (_validCodepoints.Count == 0 || _validCodepoints.Contains(cp))
                    list.Add(cp);
            }
            return list.ToArray();
        }

        private static string FindNextWord(List<string> tokens, int startIndex)
        {
            for (int i = startIndex; i < tokens.Count; i++)
            {
                string t = tokens[i];
                if (t.Length > 1 || !IsPunctuationToken(t[0]))
                    return t;
            }
            return null;
        }

        private static bool IsPunctuationToken(char c)
        {
            return c == ',' || c == '.' || c == ';' || c == ':' || c == '!' || c == '?' ||
                   c == '—' || c == '…' || c == '(' || c == ')' || c == '"';
        }

        private static bool IsAllUpperAscii(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c < 'A' || c > 'Z') return false;
            }
            return true;
        }

        private static HashSet<int> LoadValidCodepoints(string tokensPath)
        {
            var set = new HashSet<int>();
            if (string.IsNullOrWhiteSpace(tokensPath) || !File.Exists(tokensPath))
                return set;

            foreach (string line in File.ReadLines(tokensPath, Encoding.UTF8))
            {
                if (string.IsNullOrEmpty(line)) continue;
                int spaceIdx = line.LastIndexOf(' ');
                if (spaceIdx <= 0) continue;
                string token = line.Substring(0, spaceIdx);
                if (token.Length == 1)
                    set.Add(token[0]);
            }
            return set;
        }

        private static void LoadLexicon(string path, out Dictionary<string, string> exact, out Dictionary<string, string> lower)
        {
            exact = new Dictionary<string, string>(190000, StringComparer.Ordinal);
            lower = new Dictionary<string, string>(190000, StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;

            char[] compactBuffer = new char[256];
            foreach (string line in File.ReadLines(path, Encoding.UTF8))
            {
                if (string.IsNullOrEmpty(line)) continue;
                int firstSpace = line.IndexOf(' ');
                if (firstSpace <= 0 || firstSpace >= line.Length - 1) continue;

                string word = line.Substring(0, firstSpace);
                int maxLen = line.Length - firstSpace - 1;
                if (maxLen > compactBuffer.Length)
                    compactBuffer = new char[maxLen * 2];

                int count = 0;
                for (int i = firstSpace + 1; i < line.Length; i++)
                {
                    char c = line[i];
                    if (c != ' ' && c != '\t' && c != '\r' && c != '\n')
                        compactBuffer[count++] = c;
                }
                if (count == 0) continue;

                string compact = new string(compactBuffer, 0, count);
                if (!exact.ContainsKey(word))
                    exact[word] = compact;

                string lw = word.ToLowerInvariant();
                if (!lower.ContainsKey(lw))
                    lower[lw] = compact;
            }
        }
    }
}
