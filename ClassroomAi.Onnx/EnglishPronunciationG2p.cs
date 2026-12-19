using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ClassroomAi.Onnx
{
    public sealed class ReferenceWordPhonemes
    {
        public string Word { get; }
        public int StartIndexInReference { get; }
        public int LengthInReference { get; }
        public IReadOnlyList<string> Phonemes { get; }

        public ReferenceWordPhonemes(string word, int startIndex, int length, IReadOnlyList<string> phonemes)
        {
            Word = word;
            StartIndexInReference = startIndex;
            LengthInReference = length;
            Phonemes = phonemes;
        }
    }

    /// <summary>
    /// Converts English reference sentences into eSpeak-compatible IPA phoneme sequences matching
    /// wav2vec2-lv-60-espeak-cv-ft's vocab.json. Uses optional Kokoro Misaki US/GB lexicons when
    /// available, backed by an embedded K12 classroom dictionary and rule-based English G2P.
    /// </summary>
    public sealed class EnglishPronunciationG2p
    {
        private static readonly Regex WordTokenRegex = new Regex(@"[A-Za-z]+(?:'[A-Za-z]+)?", RegexOptions.Compiled);

        private static readonly Dictionary<string, string[]> CoreK12Dictionary =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                // Accent-neutral function words & pronouns
                ["a"] = P("ə"), ["an"] = P("æ", "n"), ["the"] = P("ð", "ə"),
                ["i"] = P("aɪ"), ["i'm"] = P("aɪ", "m"), ["i've"] = P("aɪ", "v"), ["i'll"] = P("aɪ", "l"), ["i'd"] = P("aɪ", "d"),
                ["you"] = P("j", "uː"),
                ["he"] = P("h", "iː"), ["he's"] = P("h", "iː", "z"), ["his"] = P("h", "ɪ", "z"), ["him"] = P("h", "ɪ", "m"),
                ["she"] = P("ʃ", "iː"), ["she's"] = P("ʃ", "iː", "z"),
                ["it"] = P("ɪ", "t"), ["it's"] = P("ɪ", "t", "s"), ["its"] = P("ɪ", "t", "s"),
                ["we"] = P("w", "iː"), ["us"] = P("ʌ", "s"),
                ["they"] = P("ð", "eɪ"), ["them"] = P("ð", "ɛ", "m"),
                ["my"] = P("m", "aɪ"), ["me"] = P("m", "iː"),
                ["this"] = P("ð", "ɪ", "s"), ["that"] = P("ð", "æ", "t"), ["these"] = P("ð", "iː", "z"),
                ["is"] = P("ɪ", "z"), ["am"] = P("æ", "m"),
                ["be"] = P("b", "iː"), ["been"] = P("b", "ɪ", "n"), ["have"] = P("h", "æ", "v"), ["has"] = P("h", "æ", "z"), ["had"] = P("h", "æ", "d"),
                ["do"] = P("d", "uː"), ["does"] = P("d", "ʌ", "z"), ["did"] = P("d", "ɪ", "d"),
                ["doesn't"] = P("d", "ʌ", "z", "ə", "n", "t"), ["didn't"] = P("d", "ɪ", "d", "ə", "n", "t"),
                ["can"] = P("k", "æ", "n"), ["could"] = P("k", "ʊ", "d"),
                ["will"] = P("w", "ɪ", "l"), ["would"] = P("w", "ʊ", "d"), ["should"] = P("ʃ", "ʊ", "d"),
                ["to"] = P("t", "uː"), ["of"] = P("ʌ", "v"), ["in"] = P("ɪ", "n"),
                ["at"] = P("æ", "t"), ["with"] = P("w", "ɪ", "θ"), ["from"] = P("f", "ɹ", "ʌ", "m"),
                ["by"] = P("b", "aɪ"), ["about"] = P("ə", "b", "aʊ", "t"), ["into"] = P("ɪ", "n", "t", "uː"),
                ["and"] = P("æ", "n", "d"), ["but"] = P("b", "ʌ", "t"), ["because"] = P("b", "ɪ", "k", "ɔː", "z"),
                ["yes"] = P("j", "ɛ", "s"),
                ["when"] = P("w", "ɛ", "n"),
                ["who"] = P("h", "uː"), ["why"] = P("w", "aɪ"), ["how"] = P("h", "aʊ"), ["which"] = P("w", "ɪ", "tʃ"),
                ["very"] = P("v", "ɛ", "ɹ", "i"),
                ["all"] = P("ɔː", "l"), ["some"] = P("s", "ʌ", "m"), ["many"] = P("m", "ɛ", "n", "i"), ["much"] = P("m", "ʌ", "tʃ"),
                // Numbers
                ["one"] = P("w", "ʌ", "n"), ["two"] = P("t", "uː"), ["three"] = P("θ", "ɹ", "iː"),
                ["five"] = P("f", "aɪ", "v"), ["six"] = P("s", "ɪ", "k", "s"),
                ["seven"] = P("s", "ɛ", "v", "ə", "n"), ["eight"] = P("eɪ", "t"), ["nine"] = P("n", "aɪ", "n"),
                ["ten"] = P("t", "ɛ", "n"), ["twelve"] = P("t", "w", "ɛ", "l", "v"),
                // High-frequency K12 classroom vocabulary (accent-neutral)
                ["hi"] = P("h", "aɪ"), ["good"] = P("ɡ", "ʊ", "d"),
                ["evening"] = P("iː", "v", "n", "ɪ", "ŋ"), ["night"] = P("n", "aɪ", "t"),
                ["thank"] = P("θ", "æ", "ŋ", "k"), ["thanks"] = P("θ", "æ", "ŋ", "k", "s"), ["please"] = P("p", "l", "iː", "z"),
                ["english"] = P("ɪ", "ŋ", "ɡ", "l", "ɪ", "ʃ"), ["chinese"] = P("tʃ", "aɪ", "n", "iː", "z"),
                ["math"] = P("m", "æ", "θ"), ["music"] = P("m", "j", "uː", "z", "ɪ", "k"), ["science"] = P("s", "aɪ", "ə", "n", "s"),
                ["subject"] = P("s", "ʌ", "b", "dʒ", "ɛ", "k", "t"), ["favorite"] = P("f", "eɪ", "v", "ə", "ɹ", "ɪ", "t"),
                ["school"] = P("s", "k", "uː", "l"), ["student"] = P("s", "t", "uː", "d", "ə", "n", "t"),
                ["students"] = P("s", "t", "uː", "d", "ə", "n", "t", "s"),
                ["book"] = P("b", "ʊ", "k"), ["books"] = P("b", "ʊ", "k", "s"), ["page"] = P("p", "eɪ", "dʒ"),
                ["apple"] = P("æ", "p", "ə", "l"), ["apples"] = P("æ", "p", "ə", "l", "z"),
                ["zoo"] = P("z", "uː"),
                ["friend"] = P("f", "ɹ", "ɛ", "n", "d"), ["friends"] = P("f", "ɹ", "ɛ", "n", "d", "z"),
                ["today"] = P("t", "ə", "d", "eɪ"),
                ["monday"] = P("m", "ʌ", "n", "d", "eɪ"), ["friday"] = P("f", "ɹ", "aɪ", "d", "eɪ"), ["sunday"] = P("s", "ʌ", "n", "d", "eɪ"),
                ["went"] = P("w", "ɛ", "n", "t"),
                ["like"] = P("l", "aɪ", "k"), ["likes"] = P("l", "aɪ", "k", "s"), ["love"] = P("l", "ʌ", "v"),
                ["play"] = P("p", "l", "eɪ"), ["played"] = P("p", "l", "eɪ", "d"), ["playing"] = P("p", "l", "eɪ", "ɪ", "ŋ"),
                ["read"] = P("ɹ", "iː", "d"), ["write"] = P("ɹ", "aɪ", "t"), ["speak"] = P("s", "p", "iː", "k"),
                ["listen"] = P("l", "ɪ", "s", "ə", "n"),
                ["visit"] = P("v", "ɪ", "z", "ɪ", "t"), ["visited"] = P("v", "ɪ", "z", "ɪ", "t", "ɪ", "d"),
                ["eat"] = P("iː", "t"), ["ate"] = P("eɪ", "t"), ["see"] = P("s", "iː"), ["saw"] = P("s", "ɔː"),
                ["great"] = P("ɡ", "ɹ", "eɪ", "t"), ["happy"] = P("h", "æ", "p", "i"), ["nice"] = P("n", "aɪ", "s"),
                ["think"] = P("θ", "ɪ", "ŋ", "k"),
                ["spring"] = P("s", "p", "ɹ", "ɪ", "ŋ"),
                ["animal"] = P("æ", "n", "ɪ", "m", "ə", "l"), ["animals"] = P("æ", "n", "ɪ", "m", "ə", "l", "z"),
                ["panda"] = P("p", "æ", "n", "d", "ə"), ["elephant"] = P("ɛ", "l", "ə", "f", "ə", "n", "t"),
                ["football"] = P("f", "ʊ", "t", "b", "ɔː", "l"),
                ["question"] = P("k", "w", "ɛ", "s", "tʃ", "ə", "n"),
                ["beautiful"] = P("b", "j", "uː", "t", "ɪ", "f", "ə", "l"),
                ["quick"] = P("k", "w", "ɪ", "k"), ["brown"] = P("b", "ɹ", "aʊ", "n")
            };

        // Consistent British RP / non-rhotic overrides (matching Kokoro British voices & lexicon-gb-en.txt)
        private static readonly Dictionary<string, string[]> CoreK12BritishOverrides =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["you're"] = P("j", "ɔː"), ["your"] = P("j", "ɔː"), ["her"] = P("h", "ɜː"),
                ["we're"] = P("w", "ɪ", "ə"), ["our"] = P("aʊ", "ə"),
                ["they're"] = P("ð", "ɛ", "ə"), ["their"] = P("ð", "ɛ", "ə"),
                ["those"] = P("ð", "əʊ", "z"), ["are"] = P("ɑː"), ["was"] = P("w", "ɒ", "z"), ["were"] = P("w", "ɜː"),
                ["don't"] = P("d", "əʊ", "n", "t"), ["can't"] = P("k", "ɑː", "n", "t"),
                ["on"] = P("ɒ", "n"), ["for"] = P("f", "ɔː"), ["or"] = P("ɔː"),
                ["not"] = P("n", "ɒ", "t"), ["no"] = P("n", "əʊ"),
                ["what"] = P("w", "ɒ", "t"), ["where"] = P("w", "ɛ", "ə"),
                ["there"] = P("ð", "ɛ", "ə"), ["here"] = P("h", "ɪ", "ə"),
                ["four"] = P("f", "ɔː"),
                ["hello"] = P("h", "ə", "l", "əʊ"), ["morning"] = P("m", "ɔː", "n", "ɪ", "ŋ"),
                ["afternoon"] = P("ɑː", "f", "t", "ə", "n", "uː", "n"), ["teacher"] = P("t", "iː", "tʃ", "ə"),
                ["classroom"] = P("k", "l", "ɑː", "s", "ɹ", "uː", "m"), ["water"] = P("w", "ɔː", "t", "ə"),
                ["park"] = P("p", "ɑː", "k"), ["home"] = P("h", "əʊ", "m"),
                ["yesterday"] = P("j", "ɛ", "s", "t", "ə", "d", "i"), ["tomorrow"] = P("t", "ə", "m", "ɒ", "ɹ", "əʊ"),
                ["go"] = P("ɡ", "əʊ"), ["going"] = P("ɡ", "əʊ", "ɪ", "ŋ"),
                ["turn"] = P("t", "ɜː", "n"), ["open"] = P("əʊ", "p", "ə", "n"),
                ["know"] = P("n", "əʊ"), ["want"] = P("w", "ɒ", "n", "t"),
                ["weather"] = P("w", "ɛ", "ð", "ə"), ["summer"] = P("s", "ʌ", "m", "ə"),
                ["winter"] = P("w", "ɪ", "n", "t", "ə"), ["basketball"] = P("b", "ɑː", "s", "k", "ɪ", "t", "b", "ɔː", "l"),
                ["homework"] = P("h", "əʊ", "m", "w", "ɜː", "k"), ["answer"] = P("ɑː", "n", "s", "ə"),
                ["fox"] = P("f", "ɒ", "k", "s")
            };

        // Consistent General American / rhotic overrides (matching Kokoro US voices & lexicon-us-en.txt)
        private static readonly Dictionary<string, string[]> CoreK12AmericanOverrides =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["you're"] = P("j", "ʊ", "ɹ"), ["your"] = P("j", "ɔː", "ɹ"), ["her"] = P("h", "ɜː", "ɹ"),
                ["we're"] = P("w", "ɪ", "ɹ"), ["our"] = P("aʊ", "ɹ"),
                ["they're"] = P("ð", "ɛ", "ɹ"), ["their"] = P("ð", "ɛ", "ɹ"),
                ["those"] = P("ð", "oʊ", "z"), ["are"] = P("ɑː", "ɹ"), ["was"] = P("w", "ʌ", "z"), ["were"] = P("w", "ɜː", "ɹ"),
                ["don't"] = P("d", "oʊ", "n", "t"), ["can't"] = P("k", "æ", "n", "t"),
                ["on"] = P("ɑ", "n"), ["for"] = P("f", "ɔː", "ɹ"), ["or"] = P("ɔː", "ɹ"),
                ["not"] = P("n", "ɑ", "t"), ["no"] = P("n", "oʊ"),
                ["what"] = P("w", "ʌ", "t"), ["where"] = P("w", "ɛ", "ɹ"),
                ["there"] = P("ð", "ɛ", "ɹ"), ["here"] = P("h", "ɪ", "ɹ"),
                ["four"] = P("f", "ɔː", "ɹ"),
                ["hello"] = P("h", "ə", "l", "oʊ"), ["morning"] = P("m", "ɔː", "ɹ", "n", "ɪ", "ŋ"),
                ["afternoon"] = P("æ", "f", "t", "ɚ", "n", "uː", "n"), ["teacher"] = P("t", "iː", "tʃ", "ɚ"),
                ["classroom"] = P("k", "l", "æ", "s", "ɹ", "uː", "m"), ["water"] = P("w", "ɔː", "t", "ɚ"),
                ["park"] = P("p", "ɑː", "ɹ", "k"), ["home"] = P("h", "oʊ", "m"),
                ["yesterday"] = P("j", "ɛ", "s", "t", "ɚ", "d", "eɪ"), ["tomorrow"] = P("t", "ə", "m", "ɑ", "ɹ", "oʊ"),
                ["go"] = P("ɡ", "oʊ"), ["going"] = P("ɡ", "oʊ", "ɪ", "ŋ"),
                ["turn"] = P("t", "ɜː", "ɹ", "n"), ["open"] = P("oʊ", "p", "ə", "n"),
                ["know"] = P("n", "oʊ"), ["want"] = P("w", "ɑ", "n", "t"),
                ["weather"] = P("w", "ɛ", "ð", "ɚ"), ["summer"] = P("s", "ʌ", "m", "ɚ"),
                ["winter"] = P("w", "ɪ", "n", "t", "ɚ"), ["basketball"] = P("b", "æ", "s", "k", "ɪ", "t", "b", "ɔː", "l"),
                ["homework"] = P("h", "oʊ", "m", "w", "ɜː", "ɹ", "k"), ["answer"] = P("æ", "n", "s", "ɚ"),
                ["fox"] = P("f", "ɑ", "k", "s")
            };

        private static readonly Dictionary<string, string[]> AcousticEquivalenceGroups =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["iː"] = P("iː", "i"),
                ["i"] = P("i", "iː", "ɪ"),
                ["ɪ"] = P("ɪ", "i", "ᵻ", "ə"),
                ["uː"] = P("uː", "u", "ʊ"),
                ["u"] = P("u", "uː", "ʊ"),
                ["ʊ"] = P("ʊ", "u", "uː"),
                ["ɑː"] = P("ɑː", "ɑ", "aː", "a", "ɔ", "ɑːɹ"),
                ["ɑ"] = P("ɑ", "ɑː", "a", "ɔ", "ɑːɹ"),
                ["ɔː"] = P("ɔː", "ɔ", "oː", "o", "ɑː", "ɔːɹ", "oːɹ"),
                ["ɔ"] = P("ɔ", "ɔː", "o", "ɑ", "ɔːɹ"),
                ["ɜː"] = P("ɜː", "ɜ", "ɚ", "ə"),
                ["ɚ"] = P("ɚ", "ɜː", "ɜ", "ə", "ɹ"),
                ["ə"] = P("ə", "ɐ", "ʌ", "ᵻ", "ɪ"),
                ["ʌ"] = P("ʌ", "ə", "ɐ", "a"),
                ["ɛ"] = P("ɛ", "e", "æ", "ɛɹ"),
                ["eɪ"] = P("eɪ", "e", "eː"),
                ["oʊ"] = P("oʊ", "o", "oː", "əʊ"),
                ["əʊ"] = P("əʊ", "oʊ", "o"),
                ["ɒ"] = P("ɒ", "ɑ", "ɔ"),
                ["aɪ"] = P("aɪ", "a", "ɑɪ", "aɪə", "aɪɚ"),
                ["aʊ"] = P("aʊ", "au", "a", "aː"),
                ["ɔɪ"] = P("ɔɪ", "ɔ"),
                ["ɑːɹ"] = P("ɑːɹ", "ɑː", "ɑ", "ɚ", "ɹ"),
                ["ɔːɹ"] = P("ɔːɹ", "oːɹ", "ɔː", "ɔ", "ɚ", "ɹ"),
                ["ɛɹ"] = P("ɛɹ", "eə", "ɛ", "ɚ", "ɹ"),
                ["ɪɹ"] = P("ɪɹ", "iə", "ɪ", "ɚ", "ɹ"),
                ["ʊɹ"] = P("ʊɹ", "ʊə", "ʊ", "ɚ", "ɹ"),
                ["aɪə"] = P("aɪə", "aɪɚ", "aɪ", "ə"),
                ["aɪɚ"] = P("aɪɚ", "aɪə", "aɪ", "ɚ"),
                ["t"] = P("t", "ɾ"),
                ["d"] = P("d", "ɾ"),
                ["ɾ"] = P("ɾ", "t", "d"),
                ["ɹ"] = P("ɹ", "r", "ɚ"),
                ["ɡ"] = P("ɡ", "g"),
                ["əl"] = P("əl", "l", "ə"),
                ["tʃ"] = P("tʃ", "ʃ"),
                ["dʒ"] = P("dʒ", "ʒ")
            };

        private readonly Dictionary<string, string[]> _gbLexicon;
        private readonly Dictionary<string, string[]> _usLexicon;
        private readonly Func<string, string> _fallbackIpaLookup;
        private readonly Func<bool> _preferBritishProvider;

        public EnglishPronunciationG2p(
            string optionalLexiconDirectory = null,
            string primaryModelDirectory = null,
            Func<string, string> fallbackIpaLookup = null,
            Func<bool> preferBritishProvider = null)
        {
            // Prefer lexicons co-located inside Pronunciation/ first so pronunciation scoring does
            // not strictly depend on TTS/en being installed; fall back to TTS/en if present.
            // Load both GB and US lexicons so reference phonemes dynamically match whichever
            // British or American Kokoro voice the teacher selects at runtime.
            _gbLexicon = LoadExternalMisakiLexiconFile(primaryModelDirectory, "lexicon-gb-en.txt", isBritish: true)
                         ?? LoadExternalMisakiLexiconFile(optionalLexiconDirectory, "lexicon-gb-en.txt", isBritish: true);
            _usLexicon = LoadExternalMisakiLexiconFile(primaryModelDirectory, "lexicon-us-en.txt", isBritish: false)
                         ?? LoadExternalMisakiLexiconFile(optionalLexiconDirectory, "lexicon-us-en.txt", isBritish: false);
            _fallbackIpaLookup = fallbackIpaLookup;
            _preferBritishProvider = preferBritishProvider;
        }

        private bool PreferBritish
        {
            get
            {
                if (_preferBritishProvider == null) return true;
                try { return _preferBritishProvider(); }
                catch { return true; }
            }
        }

        public IReadOnlyList<ReferenceWordPhonemes> ConvertSentence(string sentence)
        {
            var result = new List<ReferenceWordPhonemes>();
            if (string.IsNullOrWhiteSpace(sentence)) return result;

            foreach (Match match in WordTokenRegex.Matches(sentence))
            {
                string word = match.Value;
                IReadOnlyList<string> phonemes = ConvertWord(word);
                if (phonemes.Count > 0)
                    result.Add(new ReferenceWordPhonemes(word, match.Index, match.Length, phonemes));
            }
            return result;
        }

        public IReadOnlyList<string> ConvertWord(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return Array.Empty<string>();
            string cleaned = word.Trim();
            bool isBritish = PreferBritish;
            if (TryLookupExactWord(cleaned, isBritish, out string[] exact))
                return exact;

            // Simple English plural / past suffix stripping onto dictionary stems
            string lower = cleaned.ToLowerInvariant();
            if (lower.Length > 3 && lower.EndsWith("s", StringComparison.Ordinal) && !lower.EndsWith("ss", StringComparison.Ordinal))
            {
                string stem = lower.Substring(0, lower.Length - 1);
                if (TryLookupExactWord(stem, isBritish, out string[] stemPh))
                    return AppendPhoneme(stemPh, IsVoicelessFinal(stemPh) ? "s" : "z");
            }
            if (lower.Length > 4 && lower.EndsWith("ed", StringComparison.Ordinal))
            {
                string stem = lower.Substring(0, lower.Length - 2);
                if (TryLookupExactWord(stem, isBritish, out string[] stemPh))
                    return AppendPhoneme(stemPh, IsVoicelessFinal(stemPh) ? "t" : "d");
                string stemE = lower.Substring(0, lower.Length - 1);
                if (TryLookupExactWord(stemE, isBritish, out string[] stemPhE))
                    return AppendPhoneme(stemPhE, IsVoicelessFinal(stemPhE) ? "t" : "d");
            }
            if (lower.Length > 5 && lower.EndsWith("ing", StringComparison.Ordinal))
            {
                string stem = lower.Substring(0, lower.Length - 3);
                if (TryLookupExactWord(stem, isBritish, out string[] stemPh))
                    return stemPh.Concat(P("ɪ", "ŋ")).ToArray();
            }

            return RuleBasedG2p(lower, isBritish);
        }

        private bool TryLookupExactWord(string word, bool isBritish, out string[] phonemes)
        {
            Dictionary<string, string[]> accentOverrides = isBritish ? CoreK12BritishOverrides : CoreK12AmericanOverrides;
            if (accentOverrides.TryGetValue(word, out phonemes)) return true;
            if (CoreK12Dictionary.TryGetValue(word, out phonemes)) return true;

            Dictionary<string, string[]> primaryLexicon = isBritish ? _gbLexicon : _usLexicon;
            Dictionary<string, string[]> secondaryLexicon = isBritish ? _usLexicon : _gbLexicon;
            if (primaryLexicon != null && primaryLexicon.TryGetValue(word, out phonemes) && phonemes.Length > 0)
                return true;
            if (secondaryLexicon != null && secondaryLexicon.TryGetValue(word, out phonemes) && phonemes.Length > 0)
                return true;
            if (TryLookupFallbackIpa(word, out phonemes))
                return true;

            phonemes = null;
            return false;
        }

        public static int ResolvePrimaryTokenId(string ipaPhoneme, IReadOnlyDictionary<string, int> vocab)
        {
            if (string.IsNullOrEmpty(ipaPhoneme) || vocab == null) return -1;
            if (vocab.TryGetValue(ipaPhoneme, out int exact)) return exact;
            if (AcousticEquivalenceGroups.TryGetValue(ipaPhoneme, out string[] alts))
            {
                foreach (string alt in alts)
                {
                    if (vocab.TryGetValue(alt, out int id)) return id;
                }
            }
            // Strip length mark if present
            string bare = ipaPhoneme.Replace("ː", string.Empty);
            if (bare.Length > 0 && vocab.TryGetValue(bare, out int bareId)) return bareId;
            return -1;
        }

        public static int[] ResolveEquivalentTokenIds(string ipaPhoneme, IReadOnlyDictionary<string, int> vocab)
        {
            var ids = new List<int>();
            if (string.IsNullOrEmpty(ipaPhoneme) || vocab == null) return ids.ToArray();

            void TryAdd(string sym)
            {
                if (vocab.TryGetValue(sym, out int id) && !ids.Contains(id))
                    ids.Add(id);
            }

            TryAdd(ipaPhoneme);
            if (AcousticEquivalenceGroups.TryGetValue(ipaPhoneme, out string[] alts))
            {
                foreach (string alt in alts) TryAdd(alt);
            }
            string bare = ipaPhoneme.Replace("ː", string.Empty);
            if (bare.Length > 0) TryAdd(bare);
            return ids.ToArray();
        }

        private bool TryLookupFallbackIpa(string word, out string[] phonemes)
        {
            phonemes = null;
            if (_fallbackIpaLookup == null || string.IsNullOrWhiteSpace(word))
                return false;
            string ipa;
            try { ipa = _fallbackIpaLookup(word); }
            catch { return false; }
            if (string.IsNullOrWhiteSpace(ipa))
                return false;
            string[] parsed = ParseStandardIpaToEspeakPhonemes(ipa);
            if (parsed.Length == 0)
                return false;
            phonemes = parsed;
            return true;
        }

        /// <summary>
        /// Parses a standard Unicode IPA string (e.g. from the 40,764-word embedded dictionary)
        /// into eSpeak-compatible phoneme symbols so pronunciation scoring stays accurate even
        /// when the optional TTS/en lexicon directory is not installed.
        /// </summary>
        public static string[] ParseStandardIpaToEspeakPhonemes(string ipa)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(ipa)) return list.ToArray();

            string s = ipa.Trim().Trim('/', '[', ']')
                .Replace('\u04D9', 'ə')
                .Replace('\u0454', 'ɛ')
                .Replace('ε', 'ɛ')
                .Replace(':', 'ː')
                .Replace('g', 'ɡ')
                .Replace('r', 'ɹ');

            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == 'ˈ' || c == 'ˌ' || c == '\'' || c == ',' || c == '.' || c == ' ' || c == '(' || c == ')' || c == '-')
                    continue;

                // Two-character IPA affricates, diphthongs, and long vowels
                if (i + 1 < s.Length)
                {
                    string two = s.Substring(i, 2);
                    switch (two)
                    {
                        case "tʃ": case "dʒ": case "eɪ": case "aɪ": case "ɔɪ":
                        case "aʊ": case "oʊ": case "əʊ": case "iː": case "uː":
                        case "ɑː": case "ɔː": case "ɜː":
                            list.Add(two);
                            i++;
                            continue;
                        case "ei": list.Add("eɪ"); i++; continue;
                        case "ai": list.Add("aɪ"); i++; continue;
                        case "au": list.Add("aʊ"); i++; continue;
                        case "ɔi": list.Add("ɔɪ"); i++; continue;
                        case "əu": list.Add("əʊ"); i++; continue;
                        case "ɒː": list.Add("ɔː"); i++; continue;
                    }
                }

                switch (c)
                {
                    case 'ɒ': list.Add("ɒ"); break;
                    case 'e': list.Add("ɛ"); break;
                    case 'a': list.Add("æ"); break;
                    case 'o': list.Add("oʊ"); break;
                    case 'ː': break;
                    default:
                        if (char.IsLetter(c) || c == 'θ' || c == 'ð' || c == 'ʃ' || c == 'ʒ' || c == 'ŋ' ||
                            c == 'æ' || c == 'ɛ' || c == 'ɪ' || c == 'ʊ' || c == 'ʌ' || c == 'ə' ||
                            c == 'ɚ' || c == 'ɜ' || c == 'ɑ' || c == 'ɔ' || c == 'ɡ' || c == 'ɹ')
                        {
                            list.Add(c.ToString());
                        }
                        break;
                }
            }
            return list.ToArray();
        }

        private static Dictionary<string, string[]> LoadExternalMisakiLexiconFile(
            string lexiconDirectory, string fileName, bool isBritish)
        {
            if (string.IsNullOrWhiteSpace(lexiconDirectory) || !Directory.Exists(lexiconDirectory))
                return null;

            string chosenPath = Path.Combine(lexiconDirectory, fileName);
            if (!File.Exists(chosenPath)) return null;

            var dict = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string rawLine in File.ReadLines(chosenPath))
                {
                    if (string.IsNullOrWhiteSpace(rawLine)) continue;
                    int split = rawLine.IndexOf(' ');
                    if (split <= 0 || split >= rawLine.Length - 1) continue;
                    string word = rawLine.Substring(0, split).Trim();
                    string misaki = rawLine.Substring(split + 1).Trim();
                    if (word.Length == 0 || misaki.Length == 0 || dict.ContainsKey(word)) continue;
                    string[] mapped = MapMisakiToEspeakIpa(misaki, isBritish);
                    if (mapped.Length > 0) dict[word] = mapped;
                }
            }
            catch
            {
                return null;
            }
            return dict;
        }

        public static string[] MapMisakiToEspeakIpa(string misaki, bool isBritish = false)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(misaki)) return list.ToArray();

            for (int i = 0; i < misaki.Length; i++)
            {
                char c = misaki[i];
                if (c == 'ˈ' || c == 'ˌ' || c == ' ' || c == 'ː' || c == '.') continue;
                switch (c)
                {
                    case 'A': list.Add("eɪ"); break;
                    case 'a': list.Add("æ"); break;
                    case 'I': list.Add("aɪ"); break;
                    case 'O': list.Add("oʊ"); break;
                    case 'W': list.Add("aʊ"); break;
                    case 'Y': list.Add("ɔ"); list.Add("ɪ"); break;
                    case 'Q': list.Add(isBritish ? "əʊ" : "oʊ"); break;
                    case 'ʧ': list.Add("tʃ"); break;
                    case 'ʤ': list.Add("dʒ"); break;
                    case 'ᵊ': list.Add("ə"); break;
                    case 'g': list.Add("ɡ"); break;
                    case 'i': list.Add("iː"); break;
                    case 'u': list.Add("uː"); break;
                    case 'ɑ': list.Add("ɑː"); break;
                    case 'ɔ': list.Add("ɔː"); break;
                    case 'ɜ': list.Add("ɜː"); break;
                    case 'ɒ': list.Add(isBritish ? "ɒ" : "ɑ"); break;
                    case 'r': list.Add("ɹ"); break;
                    default:
                        if (char.IsLetter(c) || c == 'θ' || c == 'ð' || c == 'ʃ' || c == 'ʒ' || c == 'ŋ' ||
                            c == 'æ' || c == 'ɛ' || c == 'ɪ' || c == 'ʊ' || c == 'ʌ' || c == 'ə' ||
                            c == 'ɚ' || c == 'ɹ' || c == 'ɡ' || c == 'ɾ' || c == 'ɐ' || c == 'ᵻ')
                        {
                            list.Add(c.ToString());
                        }
                        break;
                }
            }
            return list.ToArray();
        }

        private static string[] RuleBasedG2p(string word, bool isBritish)
        {
            var list = new List<string>();
            int i = 0;
            int n = word.Length;
            while (i < n)
            {
                string rem = word.Substring(i);
                if (rem.StartsWith("tion", StringComparison.Ordinal)) { list.Add("ʃ"); list.Add("ə"); list.Add("n"); i += 4; continue; }
                if (rem.StartsWith("sion", StringComparison.Ordinal)) { list.Add("ʒ"); list.Add("ə"); list.Add("n"); i += 4; continue; }
                if (rem.StartsWith("igh", StringComparison.Ordinal)) { list.Add("aɪ"); i += 3; continue; }
                if (rem.StartsWith("tch", StringComparison.Ordinal)) { list.Add("tʃ"); i += 3; continue; }
                if (rem.StartsWith("sh", StringComparison.Ordinal)) { list.Add("ʃ"); i += 2; continue; }
                if (rem.StartsWith("ch", StringComparison.Ordinal)) { list.Add("tʃ"); i += 2; continue; }
                if (rem.StartsWith("th", StringComparison.Ordinal)) { list.Add("θ"); i += 2; continue; }
                if (rem.StartsWith("ph", StringComparison.Ordinal)) { list.Add("f"); i += 2; continue; }
                if (rem.StartsWith("ng", StringComparison.Ordinal)) { list.Add("ŋ"); i += 2; continue; }
                if (rem.StartsWith("ck", StringComparison.Ordinal)) { list.Add("k"); i += 2; continue; }
                if (rem.StartsWith("qu", StringComparison.Ordinal)) { list.Add("k"); list.Add("w"); i += 2; continue; }
                if (rem.StartsWith("wh", StringComparison.Ordinal)) { list.Add("w"); i += 2; continue; }
                if (rem.StartsWith("ee", StringComparison.Ordinal) || rem.StartsWith("ea", StringComparison.Ordinal)) { list.Add("iː"); i += 2; continue; }
                if (rem.StartsWith("oo", StringComparison.Ordinal)) { list.Add("uː"); i += 2; continue; }
                if (rem.StartsWith("ou", StringComparison.Ordinal) || rem.StartsWith("ow", StringComparison.Ordinal)) { list.Add("aʊ"); i += 2; continue; }
                if (rem.StartsWith("ai", StringComparison.Ordinal) || rem.StartsWith("ay", StringComparison.Ordinal)) { list.Add("eɪ"); i += 2; continue; }
                if (rem.StartsWith("oa", StringComparison.Ordinal)) { list.Add(isBritish ? "əʊ" : "oʊ"); i += 2; continue; }
                if (rem.StartsWith("oi", StringComparison.Ordinal) || rem.StartsWith("oy", StringComparison.Ordinal)) { list.Add("ɔ"); list.Add("ɪ"); i += 2; continue; }
                if (rem.StartsWith("ar", StringComparison.Ordinal))
                {
                    list.Add("ɑː");
                    if (!isBritish) list.Add("ɹ");
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("er", StringComparison.Ordinal) || rem.StartsWith("ir", StringComparison.Ordinal) || rem.StartsWith("ur", StringComparison.Ordinal))
                {
                    list.Add(isBritish ? "ɜː" : "ɚ");
                    i += 2;
                    continue;
                }
                if (rem.StartsWith("or", StringComparison.Ordinal))
                {
                    list.Add("ɔː");
                    if (!isBritish) list.Add("ɹ");
                    i += 2;
                    continue;
                }

                char c = word[i];
                // Skip silent trailing 'e'
                if (c == 'e' && i == n - 1 && n > 2) { i++; continue; }
                // Collapse doubled consonants
                if (i + 1 < n && word[i + 1] == c && "bcdfglmnprstz".IndexOf(c) >= 0) i++;

                switch (c)
                {
                    case 'a': list.Add("æ"); break;
                    case 'b': list.Add("b"); break;
                    case 'c': list.Add(i + 1 < n && "eiy".IndexOf(word[i + 1]) >= 0 ? "s" : "k"); break;
                    case 'd': list.Add("d"); break;
                    case 'e': list.Add("ɛ"); break;
                    case 'f': list.Add("f"); break;
                    case 'g': list.Add(i + 1 < n && "ei".IndexOf(word[i + 1]) >= 0 ? "dʒ" : "ɡ"); break;
                    case 'h': list.Add("h"); break;
                    case 'i': list.Add("ɪ"); break;
                    case 'j': list.Add("dʒ"); break;
                    case 'k': list.Add("k"); break;
                    case 'l': list.Add("l"); break;
                    case 'm': list.Add("m"); break;
                    case 'n': list.Add("n"); break;
                    case 'o': list.Add(isBritish ? "ɒ" : "ɑ"); break;
                    case 'p': list.Add("p"); break;
                    case 'q': list.Add("k"); break;
                    case 'r': list.Add("ɹ"); break;
                    case 's': list.Add("s"); break;
                    case 't': list.Add("t"); break;
                    case 'u': list.Add("ʌ"); break;
                    case 'v': list.Add("v"); break;
                    case 'w': list.Add("w"); break;
                    case 'x': list.Add("k"); list.Add("s"); break;
                    case 'y': list.Add(i == 0 ? "j" : "i"); break;
                    case 'z': list.Add("z"); break;
                }
                i++;
            }
            return list.Count > 0 ? list.ToArray() : P("ə");
        }

        private static bool IsVoicelessFinal(string[] phonemes)
        {
            if (phonemes == null || phonemes.Length == 0) return false;
            string last = phonemes[phonemes.Length - 1];
            return last == "p" || last == "t" || last == "k" || last == "f" || last == "θ" || last == "s" || last == "ʃ" || last == "tʃ";
        }

        private static string[] AppendPhoneme(string[] stem, string suffix)
        {
            var arr = new string[stem.Length + 1];
            Array.Copy(stem, arr, stem.Length);
            arr[stem.Length] = suffix;
            return arr;
        }

        private static string[] P(params string[] phonemes) => phonemes;
    }
}
