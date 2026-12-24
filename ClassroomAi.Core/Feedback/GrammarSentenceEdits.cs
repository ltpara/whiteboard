using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ClassroomAi.Core.Feedback
{
    /// <summary>Aligns a minimally corrected sentence to immutable learner text. Rejects the entire proposal only on unsafe semantic/numeric mutations.</summary>
    public static class GrammarSentenceEdits
    {
        private static readonly Regex Tokens = new Regex(@"[A-Za-z]+(?:['’][A-Za-z]*)*|\d+(?:[.,]\d+)*|[^\s]", RegexOptions.Compiled);
        // Protect only invariants that grammar correction must never silently corrupt:
        // numbers, physical measurement units, and pronoun person/gender identity.
        private static readonly Regex ProtectedNumberOrUnit = new Regex(
            @"\d+(?:[.,]\d+)*|\b(?:kg|km|cm|mm|ml|mg|km/h|m/s)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ProtectedPronoun = new Regex(
            @"\b(?:I|me|my|mine|myself|we|us|our|ours|ourselves|you|your|yours|yourself|yourselves|he|him|his|himself|she|her|hers|herself|it|its|itself|they|them|their|theirs|themselves)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex Frame = new Regex(@"^(?:can|could|would|will) you (?:please )?(?:tell|show) me\b|^do you (?:know|remember)\b|^I (?:wonder|know)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        // Closed-class grammatical words (articles, prepositions, auxiliaries, modals, conjunctions,
        // pronouns, determiners, particles, common grammatical adverbs) that grammar fixes may freely insert, delete, or adjust.
        private static readonly Regex ClosedClassWord = new Regex(
            @"^(?:a|an|the|to|in|on|at|by|of|for|from|with|about|as|into|onto|over|under|through|between|among|during|until|till|before|after|across|along|around|against|without|within|behind|beside|besides|near|off|out|up|down|away|back|again|" +
            @"some|any|no|not|none|neither|either|both|all|every|each|other|another|others|else|much|many|few|little|more|most|less|least|enough|too|very|so|such|quite|rather|almost|already|yet|still|just|ever|never|always|often|sometimes|seldom|rarely|hardly|barely|scarcely|also|only|even|here|there|ago|soon|long|once|twice|several|various|certain|own|" +
            @"do|did|does|doing|don't|doesn't|didn't|be|is|are|was|were|am|been|being|isn't|aren't|wasn't|weren't|have|has|had|having|haven't|hasn't|hadn't|" +
            @"will|would|shall|should|can|could|may|might|must|won't|wouldn't|shan't|shouldn't|can't|cannot|couldn't|mightn't|mustn't|needn't|ought|" +
            @"that|which|who|whom|whose|where|when|how|what|why|whether|if|unless|although|though|because|since|while|whereas|and|or|but|nor|than|plus|however|therefore|otherwise|instead|" +
            @"i|me|my|mine|myself|we|us|our|ours|ourselves|you|your|yours|yourself|yourselves|he|him|his|himself|she|her|hers|herself|it|its|itself|they|them|their|theirs|themselves|this|that|these|those|one|ones|lot|lots|able|better|forward)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex PunctuationOnly = new Regex(@"^[^a-zA-Z\d]+$", RegexOptions.Compiled);
        private static readonly HashSet<(string, string)> AntonymBlockPairs = new HashSet<(string, string)>
        {
            ("like", "hate"), ("hate", "like"), ("love", "hate"), ("hate", "love"),
            ("yes", "no"), ("no", "yes"), ("true", "false"), ("false", "true"),
            ("buy", "sell"), ("sell", "buy"), ("bought", "sold"), ("sold", "bought"),
            ("open", "close"), ("close", "open"), ("opened", "closed"), ("closed", "opened"),
            ("start", "stop"), ("stop", "start"), ("begin", "end"), ("end", "begin"),
            ("happy", "sad"), ("sad", "happy"), ("hot", "cold"), ("cold", "hot"),
            ("big", "small"), ("small", "big"), ("fast", "slow"), ("slow", "fast"),
            ("old", "young"), ("young", "old"), ("new", "old"), ("rich", "poor"), ("poor", "rich"),
            ("right", "wrong"), ("wrong", "right"), ("win", "lose"), ("lose", "win"),
            ("pass", "fail"), ("fail", "pass"), ("agree", "disagree"), ("disagree", "agree")
        };
        private static readonly HashSet<(string, string)> ConfusableWordPairs = new HashSet<(string, string)>
        {
            ("borrow", "lend"), ("borrowed", "lent"), ("lend", "borrow"), ("lent", "borrowed"),
            ("say", "tell"), ("said", "told"), ("speak", "talk"), ("talk", "speak"),
            ("tell", "say"), ("told", "said"), ("speak", "say"), ("talk", "tell"),
            ("very", "much"), ("very", "far"), ("if", "whether"), ("because", "why"),
            ("will", "would"), ("can", "could"), ("may", "might"), ("shall", "should"),
            ("another", "other"), ("other", "another"), ("hear", "listen"), ("look", "see"),
            ("see", "watch"), ("watch", "see"), ("see", "read"), ("look", "read"),
            ("eat", "take"), ("ate", "took"), ("open", "turn"), ("close", "turn"),
            ("big", "heavy"), ("high", "expensive"), ("high", "tall"), ("tall", "high"),
            ("make", "take"), ("made", "took"), ("make", "do"), ("do", "make"),
            ("bring", "take"), ("take", "bring"), ("brought", "took"), ("took", "brought"),
            ("win", "beat"), ("won", "beat"), ("beat", "win"),
            ("rob", "steal"), ("robbed", "stole"), ("wear", "put"), ("dress", "wear"),
            ("accept", "except"), ("except", "accept"), ("affect", "effect"), ("effect", "affect"),
            ("alone", "lonely"), ("lonely", "alone"), ("alive", "living"), ("living", "alive"),
            ("arrive", "reach"), ("reach", "arrive"), ("fit", "suit"), ("hope", "wish"),
            ("job", "work"), ("home", "house"), ("problem", "question"), ("voice", "sound"),
            ("trip", "travel"), ("journey", "trip"), ("price", "cost"),
            ("spend", "cost"), ("spends", "costs"), ("spent", "cost"),
            ("spend", "take"), ("spends", "takes"), ("spent", "took"),
            ("good", "well"), ("well", "good"), ("good", "best"), ("good", "better"),
            ("bad", "worst"), ("bad", "worse"), ("bad", "badly"),
            ("whether", "weather"), ("weather", "whether"),
            ("since", "for"), ("for", "since"), ("ago", "before"), ("before", "ago"),
            ("one", "first"), ("two", "second"), ("three", "third"), ("four", "fourth"),
            ("five", "fifth"), ("six", "sixth"), ("seven", "seventh"), ("eight", "eighth"),
            ("nine", "ninth"), ("ten", "tenth"),
            ("been", "gone"), ("gone", "been"),
            ("long", "soon"), ("so", "such"), ("such", "so"),
            ("lied", "lay"), ("lay", "laid"), ("laid", "lay"), ("lie", "lay"), ("lay", "lie"),
            ("raise", "rise"), ("raises", "rises"), ("raised", "rose"), ("rise", "raise"),
            ("died", "dead"), ("dead", "died"), ("bought", "had"), ("bought", "owned"), ("borrowed", "kept"),
            ("join", "attend"), ("attend", "join"), ("find", "found"), ("hang", "hung"),
            ("quiet", "quite"), ("quite", "quiet"), ("worth", "worthy"), ("learn", "study"),
            ("suggest", "advise"), ("remember", "remind"), ("remind", "remember"),
            ("discover", "invent"), ("invent", "discover"), ("realize", "recognize"),
            ("refuse", "reject"), ("protect", "prevent"), ("prevent", "protect"),
            ("take", "regain"), ("took", "regained"), ("moment", "time"), ("moments", "times"),
            ("arrive", "get"), ("arrived", "got"), ("manner", "way"), ("issue", "subject"),
            ("give", "offer"), ("gave", "offered"), ("put", "place"), ("get", "become"), ("got", "became"),
            ("large", "big"), ("big", "large"), ("little", "small"), ("small", "little"),
            ("do", "take"), ("did", "took"), ("make", "build"), ("have", "take"), ("had", "took"),
            ("did", "made"), ("does", "makes"), ("doing", "making"),
            ("is", "costs"), ("are", "cost"), ("was", "cost"), ("were", "cost"),
            ("mass", "lot"), ("bellow", "shouting"), ("bellow", "shout"),
            ("sit", "seat"), ("sat", "seated"), ("cost", "pay"), ("pay", "cost"), ("paid", "cost")
        };
        private static string Key(string value) => value.Replace('’', '\'').ToLowerInvariant();

        private static string NormalizePronounGroup(string token)
        {
            switch (token)
            {
                case "i": case "me": case "my": case "mine": case "myself": return "P1S";
                case "we": case "us": case "our": case "ours": case "ourselves": return "P1P";
                case "you": case "your": case "yours": case "yourself": case "yourselves": return "P2";
                case "he": case "him": case "his": case "himself": return "P3M";
                case "she": case "her": case "hers": case "herself": return "P3F";
                case "it": case "its": case "itself": return "P3N";
                case "they": case "them": case "their": case "theirs": case "themselves": return "P3P";
                default: return token;
            }
        }

        private static string[] NumberUnitSignature(string text) =>
            ProtectedNumberOrUnit.Matches(text).Cast<Match>().Select(m => Key(m.Value)).ToArray();

        private static string[] PronounSignature(string text) =>
            ProtectedPronoun.Matches(text).Cast<Match>().Select(m => NormalizePronounGroup(Key(m.Value))).ToArray();

        private static bool SignaturesCompatible(string source, string proposal)
        {
            // 1. Never silently mutate numbers or physical measurement units.
            if (!NumberUnitSignature(source).SequenceEqual(NumberUnitSignature(proposal)))
                return false;

            // 2. Reject bare deletion of meaning-bearing "more"/"less" unless it's a grammatical comparative fix
            // or an "any more" -> "anymore" spelling merge (e.g. allow "more big" -> "bigger", "any more" -> "anymore",
            // "not as more difficult as"; block "I want more water" -> "I want water").
            int srcMore = Regex.Matches(source, @"\bmore\b", RegexOptions.IgnoreCase).Count;
            int propMore = Regex.Matches(proposal, @"\bmore\b", RegexOptions.IgnoreCase).Count;
            int addedAnymore = Regex.Matches(proposal, @"\banymore\b", RegexOptions.IgnoreCase).Count -
                               Regex.Matches(source, @"\banymore\b", RegexOptions.IgnoreCase).Count;
            if (propMore + Math.Max(0, addedAnymore) < srcMore &&
                !Regex.IsMatch(source, @"\bas\s+more\s+[a-z]+\s+as\b", RegexOptions.IgnoreCase))
            {
                var srcWords = new HashSet<string>(Tokens.Matches(source).Cast<Match>().Select(m => Key(m.Value)));
                bool introducedComparative = Tokens.Matches(proposal).Cast<Match>()
                    .Select(m => Key(m.Value))
                    .Any(w => !srcWords.Contains(w) &&
                              Regex.IsMatch(w, @"^(?:[a-z]{3,}er|better|worse|farther|further)$", RegexOptions.IgnoreCase));
                if (!introducedComparative)
                    return false;
            }

            // 3. Protect pronoun person/gender identity while allowing:
            //    - same-person case/possessive/reflexive fixes (we->us, Her->She, it->its, them->themselves),
            //    - 3rd-person singular-neuter <-> plural number agreement ("school...their"->"its", "Facebook and Twitter...it"->"them"),
            //    - polite coordination reorder ("I and my sister" -> "My sister and I"),
            //    - dummy/expletive/redundant "it" insertion or deletion ("too heavy to carry it", "find that"->"find it", "It is known").
            string[] s = PronounSignature(source);
            string[] p = PronounSignature(proposal);
            if (s.SequenceEqual(p)) return true;

            // Allow 3rd-person number agreement between neuter singular (P3N: it/its) and plural (P3P: they/them/their),
            // while still strictly blocking person/gender swaps (I<->he, he<->she, we<->they).
            string[] sNumNorm = s.Select(t => t == "P3N" ? "P3NP" : (t == "P3P" ? "P3NP" : t)).ToArray();
            string[] pNumNorm = p.Select(t => t == "P3N" ? "P3NP" : (t == "P3P" ? "P3NP" : t)).ToArray();
            if (sNumNorm.SequenceEqual(pNumNorm)) return true;

            // Allow pronoun order swap when multiset is identical (e.g. "I and my sister" -> "My sister and I").
            if (s.Length == p.Length && s.OrderBy(t => t).SequenceEqual(p.OrderBy(t => t)))
                return true;

            // Allow inserting/deleting dummy "it" (P3N) or reflexive/tag pronouns without changing other person groups.
            var sNoIt = s.Where(t => t != "P3N").ToArray();
            var pNoIt = p.Where(t => t != "P3N").ToArray();
            if (sNoIt.SequenceEqual(pNoIt))
                return true;

            // Allow adding a tag-question pronoun at sentence end or adding a missing reflexive pronoun of an existing subject.
            if (p.Length == s.Length + 1 && p.All(t => s.Contains(t) || t == "P3N"))
                return true;
            if (s.Length == p.Length + 1 && s.All(t => p.Contains(t) || t == "P3N"))
                return true;

            // Allow splitting a glued first-person pronoun typo common in Chinese K12 typing (e.g. "Idon't" -> "I don't", "Ithought" -> "I thought"),
            // or fixing a standalone OCR/typo first-person token ("iI" / "Ii" / "l" -> "I").
            if (p.Length == s.Length + 1 &&
                (Regex.IsMatch(source, @"\bI(?:don['’]t|didn['’]t|doesn['’]t|can['’]t|won['’]t|am|was|have|had|will|would|thought|think|like|want|went|know|feel|felt)\b") ||
                 Regex.IsMatch(source, @"\b(?:iI|Ii|l)\b")))
                return true;

            // Allow inserting a missing possessive determiner (e.g. "Linda is helping mother" -> "Linda is helping her mother")
            // or replacing a repeated content noun with an anaphoric 3rd-person pronoun (e.g. "care for animals, protect animals" -> "care for animals and protect them")
            // without changing any existing pronoun's person/gender identity.
            if (p.Length > s.Length && p.Length <= s.Length + 2)
            {
                var propMatches = ProtectedPronoun.Matches(proposal).Cast<Match>().ToArray();
                var srcContentCounts = Tokens.Matches(source).Cast<Match>()
                    .Select(m => Key(m.Value))
                    .Where(w => w.Length >= 3 && !ClosedClassWord.IsMatch(w) && !PunctuationOnly.IsMatch(w))
                    .GroupBy(w => w)
                    .ToDictionary(g => g.Key, g => g.Count());
                bool hasRepeatedSrcNoun = srcContentCounts.Values.Any(cnt => cnt >= 2);
                int idxS = 0;
                int extraAllowed = 0;
                bool typoIInSource = Regex.IsMatch(source, @"\b(?:iI|Ii|l)\b");
                bool allExtrasAllowed = true;
                for (int idxP = 0; idxP < propMatches.Length; idxP++)
                {
                    string pGroup = NormalizePronounGroup(Key(propMatches[idxP].Value));
                    if (idxS < s.Length && s[idxS] == pGroup)
                    {
                        idxS++;
                        continue;
                    }
                    string rawP = Key(propMatches[idxP].Value);
                    bool isPossessiveDet = rawP == "my" || rawP == "your" || rawP == "his" || rawP == "her" || rawP == "our" || rawP == "their";
                    bool isTypoIFix = rawP == "i" && typoIInSource;
                    bool isAnaphoricObject = hasRepeatedSrcNoun && (rawP == "them" || rawP == "it");
                    if (isPossessiveDet || isTypoIFix || isAnaphoricObject || pGroup == "P3N")
                    {
                        extraAllowed++;
                    }
                    else
                    {
                        allExtrasAllowed = false;
                        break;
                    }
                }
                if (allExtrasAllowed && idxS == s.Length && extraAllowed > 0)
                    return true;
            }

            return false;
        }

        private static readonly Dictionary<string, string> DigitToEnglishCardinal = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["0"] = "zero", ["1"] = "one", ["2"] = "two", ["3"] = "three", ["4"] = "four",
            ["5"] = "five", ["6"] = "six", ["7"] = "seven", ["8"] = "eight", ["9"] = "nine",
            ["10"] = "ten", ["11"] = "eleven", ["12"] = "twelve", ["13"] = "thirteen", ["14"] = "fourteen",
            ["15"] = "fifteen", ["16"] = "sixteen", ["17"] = "seventeen", ["18"] = "eighteen", ["19"] = "nineteen",
            ["20"] = "twenty"
        };

        private static readonly Dictionary<string, string> DigitOrdinalToEnglish = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["1st"] = "first", ["2nd"] = "second", ["3rd"] = "third", ["4th"] = "fourth", ["5th"] = "fifth",
            ["6th"] = "sixth", ["7th"] = "seventh", ["8th"] = "eighth", ["9th"] = "ninth", ["10th"] = "tenth",
            ["11th"] = "eleventh", ["12th"] = "twelfth", ["20th"] = "twentieth"
        };

        private static readonly Regex SourceDigitOrdinalRegex = new Regex(@"\b(\d+(?:st|nd|rd|th))\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SourceBareDigitRegex = new Regex(@"\b(\d{1,2})\b(?!(?:st|nd|rd|th)\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly HashSet<string> KnownAllCapsAcronyms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "tv", "uk", "us", "usa", "cd", "pc", "ai", "pe", "id", "iq", "ok", "un", "eu", "bbc", "dna", "gps", "vip", "diy"
        };

        private static readonly HashSet<string> KnownProperCapitalizedWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "english", "chinese", "french", "german", "spanish", "japanese", "russian", "italian", "korean", "portuguese",
            "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday",
            "january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december",
            "china", "america", "britain", "england", "france", "germany", "japan", "spain", "italy", "russia", "india", "australia", "canada",
            "beijing", "shanghai", "london", "paris", "tokyo", "europe", "asia", "africa", "christmas", "easter", "earth", "internet"
        };

        private static readonly HashSet<string> ProperNounIntroducers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "called", "named", "titled", "mr", "mrs", "ms", "dr", "prof"
        };

        private static string RestoreSpelledOutDigits(string source, string proposal)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(proposal))
                return proposal;
            if (NumberUnitSignature(source).SequenceEqual(NumberUnitSignature(proposal)))
                return proposal;

            string updated = proposal;
            foreach (Match m in SourceDigitOrdinalRegex.Matches(source))
            {
                string digitOrd = m.Groups[1].Value;
                if (updated.IndexOf(digitOrd, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (DigitOrdinalToEnglish.TryGetValue(digitOrd, out string word))
                {
                    var wordRegex = new Regex(@"\b" + Regex.Escape(word) + @"\b", RegexOptions.IgnoreCase);
                    if (wordRegex.Matches(updated).Count > wordRegex.Matches(source).Count)
                        updated = wordRegex.Replace(updated, digitOrd, 1);
                }
            }

            foreach (Match m in SourceBareDigitRegex.Matches(source))
            {
                string digit = m.Groups[1].Value;
                if (Regex.IsMatch(updated, @"\b" + Regex.Escape(digit) + @"\b")) continue;
                if (DigitToEnglishCardinal.TryGetValue(digit, out string word))
                {
                    var wordRegex = new Regex(@"\b" + Regex.Escape(word) + @"\b", RegexOptions.IgnoreCase);
                    if (wordRegex.Matches(updated).Count > wordRegex.Matches(source).Count)
                        updated = wordRegex.Replace(updated, digit, 1);
                }
            }

            // Also restore the reverse direction: when the source wrote an English cardinal word (e.g. "Seven")
            // and the LLM shortened it to an equivalent bare digit ("7"), restore the source word (preserving casing)
            // so numeric protection doesn't reject genuine grammar fixes elsewhere in the sentence.
            foreach (var kv in DigitToEnglishCardinal)
            {
                string digit = kv.Key;
                string word = kv.Value;
                var digitRegex = new Regex(@"\b" + Regex.Escape(digit) + @"\b");
                if (digitRegex.Matches(updated).Count <= digitRegex.Matches(source).Count) continue;
                var wordRegex = new Regex(@"\b" + Regex.Escape(word) + @"\b", RegexOptions.IgnoreCase);
                var srcWordMatches = wordRegex.Matches(source);
                if (srcWordMatches.Count > wordRegex.Matches(updated).Count)
                {
                    string srcCasedWord = srcWordMatches[0].Value;
                    updated = digitRegex.Replace(updated, srcCasedWord, 1);
                }
            }
            return updated;
        }

        private static bool IsHighPrecisionCaseFix(Match[] srcMatches, int srcIndex, string origToken, string propToken)
        {
            if (string.Equals(origToken, propToken, StringComparison.Ordinal))
                return false;
            if (!string.Equals(origToken, propToken, StringComparison.OrdinalIgnoreCase))
                return false;

            string lower = Key(origToken);
            // 1. First-person pronoun "i" / "i'm" / "i've" / "i'll" / "i'd" -> capitalized
            if ((lower == "i" || lower == "i'm" || lower == "i've" || lower == "i'll" || lower == "i'd") &&
                char.IsLower(origToken[0]) && char.IsUpper(propToken[0]))
                return true;

            // 2. Sentence-initial lowercase letter -> Uppercase
            bool isSentenceStart = srcIndex == 0 ||
                (srcIndex > 0 && (srcMatches[srcIndex - 1].Value == "." || srcMatches[srcIndex - 1].Value == "?" || srcMatches[srcIndex - 1].Value == "!"));
            if (isSentenceStart && char.IsLower(origToken[0]) && char.IsUpper(propToken[0]))
                return true;

            // 3. Well-known all-caps acronyms (e.g. "tv" -> "TV", "uk" -> "UK")
            if (KnownAllCapsAcronyms.Contains(lower) && propToken.All(char.IsUpper) && !origToken.All(char.IsUpper))
                return true;

            // 4. All-lowercase proper noun upcased to TitleCase (known proper words, or right after "called"/"named")
            bool origAllLower = origToken.All(c => !char.IsLetter(c) || char.IsLower(c));
            bool propTitle = propToken.Length >= 2 && char.IsUpper(propToken[0]) && propToken.Skip(1).All(c => !char.IsLetter(c) || char.IsLower(c));
            if (origAllLower && propTitle)
            {
                if (KnownProperCapitalizedWords.Contains(lower))
                    return true;
                if (srcIndex > 0 && ProperNounIntroducers.Contains(Key(srcMatches[srcIndex - 1].Value)))
                    return true;
            }

            // 5. Stray mid-sentence capitalization lowered (e.g. "After supper, She watches", "lead to Some misunderstanding",
            // "In my point of view, Cycling contributes"), while strictly avoiding multi-word capitalized titles/names
            // like "Contemporary Art" (adjacent to another capitalized word) or known proper nouns.
            bool origTitle = origToken.Length >= 2 && char.IsUpper(origToken[0]) && origToken.Skip(1).All(c => !char.IsLetter(c) || char.IsLower(c));
            bool propAllLower = propToken.All(c => !char.IsLetter(c) || char.IsLower(c));
            if (origTitle && propAllLower && !isSentenceStart && srcIndex > 0 && !KnownProperCapitalizedWords.Contains(lower))
            {
                string prevVal = srcMatches[srcIndex - 1].Value;
                bool afterPunctStarter = prevVal == ":" || prevVal == "\"" || prevVal == "'" || prevVal == "“" || prevVal == "‘";
                bool prevIsCapWord = char.IsUpper(prevVal[0]);
                bool nextIsCapWord = srcIndex + 1 < srcMatches.Length && char.IsUpper(srcMatches[srcIndex + 1].Value[0]);
                if (!afterPunctStarter && !prevIsCapWord && !nextIsCapWord)
                {
                    if (ClosedClassWord.IsMatch(lower) || prevVal == ",")
                        return true;
                }
            }

            return false;
        }

        private sealed class RawDiffSpan
        {
            public int Start;
            public int End;
            public int Target;
            public int TargetEnd;
            public bool IsUnsafe;
            public bool IsPlausible;
            public bool IsCaseOnly;
        }

        public static IReadOnlyList<GrammarCorrection> Align(string source, string proposal)
        {
            var none = Array.Empty<GrammarCorrection>();
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(proposal) || source.Length > 512 || proposal.Length > 640)
                return none;
            proposal = proposal.Trim();
            if (proposal.Length > 1 && proposal[0] == '"' && proposal.EndsWith("\"") && !source.TrimStart().StartsWith("\""))
                proposal = proposal.Substring(1, proposal.Length - 2);
            // Spoken ASR transcripts often lack terminal punctuation; ignore a purely appended trailing period.
            string trimmedSource = source.TrimEnd();
            if (trimmedSource.Length > 0 &&
                ".?!\"'”’);:".IndexOf(trimmedSource[trimmedSource.Length - 1]) < 0 &&
                proposal.EndsWith(".", StringComparison.Ordinal) &&
                !proposal.EndsWith("..", StringComparison.Ordinal))
            {
                proposal = proposal.Substring(0, proposal.Length - 1).TrimEnd();
            }
            // Restore digits that the LLM spelled out as equivalent English words (e.g. "3" -> "three", "3rd" -> "third")
            // so numeric protection doesn't discard genuine grammar fixes elsewhere in the sentence.
            proposal = RestoreSpelledOutDigits(source, proposal);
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
            int maxEdits = Math.Min(16, Math.Max(3, (int)Math.Ceiling(n * 0.6)));
            if (cost[0, 0] > maxEdits) return none;

            var rawSpans = new List<RawDiffSpan>();
            for (int i = 0, j = 0; i < n || j < m;)
            {
                if (i < n && j < m && x[i] == y[j])
                {
                    if (IsHighPrecisionCaseFix(a, i, a[i].Value, b[j].Value))
                    {
                        rawSpans.Add(new RawDiffSpan
                        {
                            Start = i, End = i + 1, Target = j, TargetEnd = j + 1,
                            IsUnsafe = false, IsPlausible = true, IsCaseOnly = true
                        });
                    }
                    i++;
                    j++;
                    continue;
                }
                int start = i, target = j;
                while ((i < n || j < m) && (i == n || j == m || x[i] != y[j]))
                {
                    if (i < n && j < m && cost[i, j] == 1 + cost[i + 1, j + 1]) { i++; j++; }
                    else if (i < n && cost[i, j] == 1 + cost[i + 1, j]) i++;
                    else j++;
                }
                // Include a following word whose capitalization changed after a sentence-boundary punctuation fix
                // (both ", we" -> ". We" and ". Because" -> ", because" / " because").
                if (i < n && j < m && x[i] == y[j] && a[i].Value != b[j].Value &&
                    ((j > target && (b[j - 1].Value == "." || b[j - 1].Value == "?" || b[j - 1].Value == "!")) ||
                     (i > start && (a[i - 1].Value == "." || a[i - 1].Value == "?" || a[i - 1].Value == "!"))))
                {
                    i++;
                    j++;
                }
                string[] spanBefore = x.Skip(start).Take(i - start).ToArray();
                string[] spanAfter = y.Skip(target).Take(j - target).ToArray();
                // Reject deleting a sentence-ending period when the following word stays capitalized mid-sentence
                // (e.g. "more happy. Because" -> "more happy Because").
                bool danglingCapitalAfterPeriodDrop =
                    spanBefore.Length == 1 && spanAfter.Length == 0 &&
                    (spanBefore[0] == "." || spanBefore[0] == "?" || spanBefore[0] == "!") &&
                    i < n && j < m && x[i] == y[j] && a[i].Value == b[j].Value &&
                    b[j].Value.Length >= 2 && char.IsUpper(b[j].Value[0]) && b[j].Value.Skip(1).All(char.IsLower) &&
                    !KnownProperCapitalizedWords.Contains(y[j]);
                bool isUnsafe = HasHardUnsafeSpanChange(a, start, i - start, b, target, j - target, spanBefore, spanAfter);
                if (isUnsafe)
                    return none;
                bool isPlausible = !danglingCapitalAfterPeriodDrop &&
                    (i - start <= 7 && j - target <= 7) &&
                    Plausible(a, start, i - start, b, target, j - target, spanBefore, spanAfter);
                rawSpans.Add(new RawDiffSpan
                {
                    Start = start, End = i, Target = target, TargetEnd = j,
                    IsUnsafe = false, IsPlausible = isPlausible, IsCaseOnly = false
                });
            }
            if (rawSpans.Count == 0) return none;

            // Prevent coupled half-span corruption (e.g. "take control of inflation" -> "control inflation" where
            // skipping "take -> ''" while keeping "control of -> control" would produce ungrammatical "take control inflation"),
            // without suppressing independent single-word inflection/spelling fixes (e.g. "want" -> "wants", "America" -> "American")
            // that merely sit 1 token away from a skipped paraphrase.
            bool IsIndependentWordFix(RawDiffSpan sp)
            {
                if (sp.IsCaseOnly) return true;
                if (sp.End - sp.Start != 1 || sp.TargetEnd - sp.Target != 1) return false;
                string w1 = x[sp.Start], w2 = y[sp.Target];
                if (RuleBasedGrammarFeedbackService.AreVerbForms(w1, w2) ||
                    RuleBasedGrammarFeedbackService.AreIrregularWordForms(w1, w2))
                    return true;
                int minL = Math.Min(w1.Length, w2.Length);
                int cp = 0;
                while (cp < minL && w1[cp] == w2[cp]) cp++;
                return cp >= 4 && Math.Abs(w1.Length - w2.Length) <= 3;
            }
            var skipSpan = new bool[rawSpans.Count];
            for (int k = 0; k < rawSpans.Count; k++)
            {
                if (!rawSpans[k].IsPlausible)
                {
                    skipSpan[k] = true;
                    if (k > 0 && !IsIndependentWordFix(rawSpans[k - 1]) && rawSpans[k].Start - rawSpans[k - 1].End <= 1)
                        skipSpan[k - 1] = true;
                    if (k + 1 < rawSpans.Count && !IsIndependentWordFix(rawSpans[k + 1]) && rawSpans[k + 1].Start - rawSpans[k].End <= 1)
                        skipSpan[k + 1] = true;
                }
            }

            var edits = new List<GrammarCorrection>();
            int lastSourceEnd = 0;
            for (int k = 0; k < rawSpans.Count; k++)
            {
                var sp = rawSpans[k];
                if (skipSpan[k])
                {
                    lastSourceEnd = Math.Max(lastSourceEnd, sp.End);
                    continue;
                }
                if (sp.Start < lastSourceEnd)
                {
                    continue;
                }
                bool CanAbsorbRight(int nextSourceIndex, int nextTargetIndex)
                {
                    if (nextSourceIndex >= n || nextTargetIndex >= m || x[nextSourceIndex] != y[nextTargetIndex])
                        return false;
                    for (int mIdx = k + 1; mIdx < rawSpans.Count; mIdx++)
                    {
                        var next = rawSpans[mIdx];
                        bool touchesSource =
                            (next.Start == nextSourceIndex && next.End == nextSourceIndex) ||
                            (next.Start <= nextSourceIndex && nextSourceIndex < next.End);
                        bool touchesTarget =
                            (next.Target == nextTargetIndex && next.TargetEnd == nextTargetIndex) ||
                            (next.Target <= nextTargetIndex && nextTargetIndex < next.TargetEnd);
                        if (!touchesSource && !touchesTarget) continue;

                        // The only later edit that may be folded into this range is the exact one-token
                        // case-only correction for the same aligned source/target token.
                        return !skipSpan[mIdx] && next.IsCaseOnly &&
                            next.Start == nextSourceIndex && next.End == nextSourceIndex + 1 &&
                            next.Target == nextTargetIndex && next.TargetEnd == nextTargetIndex + 1;
                    }
                    return true;
                }
                int start = sp.Start, i = sp.End, target = sp.Target, j = sp.TargetEnd;
                // The UI requires nonempty source and replacement spans. Anchor gaps to an unchanged word without overlapping the prior edit.
                if (start == i || target == j)
                {
                    if (start > lastSourceEnd && target > 0 && x[start - 1] == y[target - 1]) { start--; target--; }
                    else if (i < n && j < m && CanAbsorbRight(i, j)) { i++; j++; }
                    else { lastSourceEnd = Math.Max(lastSourceEnd, i); continue; }
                }
                // Prevent word-glue corruption when replacing punctuation attached to the prior word with a word token
                // (e.g. "pink shirt, a white shoes" -> "pink shirtand white shoes" if ", a" is replaced with "and").
                if (start > lastSourceEnd && target > 0 && x[start - 1] == y[target - 1] &&
                    a[start].Index > 0 && !char.IsWhiteSpace(source[a[start].Index - 1]) &&
                    char.IsLetterOrDigit(b[target].Value[0]))
                {
                    start--;
                    target--;
                }
                // Symmetric guard on the right when replacing punctuation attached to the following word/digit with a word token
                // (e.g. "8:40-9:45" -> "8:40 to 9:45" instead of "8:40 to9:45").
                if (i < n && j < m && CanAbsorbRight(i, j) &&
                    a[i - 1].Index + a[i - 1].Length < source.Length &&
                    !char.IsWhiteSpace(source[a[i - 1].Index + a[i - 1].Length]) &&
                    char.IsLetterOrDigit(b[j - 1].Value[b[j - 1].Value.Length - 1]))
                {
                    i++;
                    j++;
                }
                lastSourceEnd = Math.Max(lastSourceEnd, i);
                int offset = a[start].Index;
                string original = source.Substring(offset, a[i - 1].Index + a[i - 1].Length - offset);
                string replacement = proposal.Substring(b[target].Index, b[j - 1].Index + b[j - 1].Length - b[target].Index);
                if (source.Contains("’") && !source.Contains("'")) replacement = replacement.Replace('\'', '’');
                // Guard against adding a stray space before punctuation when anchoring a pure insertion
                // (e.g. "dancing and to swim" -> "dancing , and swimming").
                if (replacement.Length > 0 && (replacement[0] == ',' || replacement[0] == '.' || replacement[0] == ';' || replacement[0] == ':' || replacement[0] == '?' || replacement[0] == '!') &&
                    offset > 0 && char.IsWhiteSpace(source[offset - 1]))
                {
                    int prevStart = offset - 1;
                    while (prevStart > 0 && char.IsWhiteSpace(source[prevStart - 1])) prevStart--;
                    int extend = offset - prevStart;
                    offset = prevStart;
                    original = source.Substring(offset, original.Length + extend);
                }
                var (category, reason) = sp.IsCaseOnly
                    ? ("大小写", $"此处大小写应规范写作「{replacement}」。")
                    : Explain(original, replacement);
                var edit = GrammarCorrectionValidator.LocateAndNormalize(source, offset, original.Length, original, replacement, category, reason);
                if (edit == null) continue;
                edits.Add(edit);
            }
            if (edits.Count == 0) return none;

            // Drop purely stylistic optional edits (optional comma toggles, optional "to" after "help",
            // optional "that" insertion after reporting verbs, restrictive "that"->"who"/"which",
            // coordinated "and which"->"and", formal "is that of"->"is", demonstrative "this"->"it",
            // quote-spacing micro-tweaks, or ':' -> ';') while keeping all genuine grammatical edits in the same sentence.
            var filtered = edits.Where(e => !IsPurelyStylisticEdit(source, e)).ToList();
            if (filtered.Count == 0) return none;
            string filteredApplied = GrammarCorrectionValidator.Apply(source, filtered);
            foreach (var question in RuleBasedGrammarFeedbackService.EmbeddedQuestionEdits(source))
                if (filteredApplied.IndexOf(question.SuggestedFragment, StringComparison.OrdinalIgnoreCase) < 0) return none;
            return filtered.AsReadOnly();
        }

        /// <summary>
        /// Returns true when <paramref name="proposal"/> only differs from <paramref name="source"/>
        /// by an appended trailing period on unpunctuated ASR input or by optional comma toggles.
        /// </summary>
        public static bool IsTrivialStylisticDifference(string source, string proposal)
        {
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(proposal))
                return false;
            string s = source.Trim();
            string p = proposal.Trim();
            if (p.Length > 1 && p[0] == '"' && p.EndsWith("\"") && !s.StartsWith("\""))
                p = p.Substring(1, p.Length - 2).Trim();
            if (".?!\"'”’);:".IndexOf(s[s.Length - 1]) < 0 &&
                p.EndsWith(".", StringComparison.Ordinal) &&
                !p.EndsWith("..", StringComparison.Ordinal))
            {
                p = p.Substring(0, p.Length - 1).TrimEnd();
            }
            if (string.Equals(s, p, StringComparison.Ordinal))
                return true;
            string sNoComma = Regex.Replace(s, @"\s*,\s*", " ").Trim();
            string pNoComma = Regex.Replace(p, @"\s*,\s*", " ").Trim();
            return string.Equals(sNoComma, pNoComma, StringComparison.Ordinal);
        }

        private static readonly Regex OptionalThatVerbs = new Regex(
            @"^(?:think|thinks|thought|believe|believes|believed|hope|hopes|hoped|know|knows|knew|say|says|said|feel|feels|felt|doubt|doubts|doubted|suppose|supposes|supposed|guess|guesses|guessed|wish|wishes|wished|agree|agrees|agreed|realize|realizes|realized|notice|notices|noticed|hear|hears|heard)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        internal static bool IsPurelyStylisticEdit(string source, GrammarCorrection edit)
        {
            string orig = (edit.OriginalFragment ?? string.Empty).Trim();
            string repl = (edit.SuggestedFragment ?? string.Empty).Trim();
            if (string.Equals(orig, repl, StringComparison.Ordinal))
                return true;

            // 1. Pure optional comma insertion or deletion (e.g. "work" -> "work,", "rather," -> "rather", "Please," -> "Please").
            string origNoComma = Regex.Replace(orig, @"\s*,\s*", " ").Trim();
            string replNoComma = Regex.Replace(repl, @"\s*,\s*", " ").Trim();
            if (string.Equals(origNoComma, replNoComma, StringComparison.Ordinal))
                return true;

            // 2. Pure ':' <-> ';' stylistic punctuation swap.
            if ((orig == ":" && repl == ";") || (orig == ";" && repl == ":"))
                return true;

            // 3. Pure quote/apostrophe spacing micro-tweak (e.g. "Candide '" -> "Candide'"),
            // without suppressing real glued-word splits that happen to contain an apostrophe (e.g. "Idon't" -> "I don't").
            if ((Regex.IsMatch(orig, @"(?:\s['""]|['""]\s)") || Regex.IsMatch(repl, @"(?:\s['""]|['""]\s)")) &&
                string.Equals(orig.Replace(" ", ""), repl.Replace(" ", ""), StringComparison.Ordinal))
                return true;

            // 4. Optional "to" deletion in "help <obj> to <verb>" (e.g. "helps us to understand" -> "helps us understand").
            if (orig.EndsWith(" to", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(orig.Substring(0, orig.Length - 3).TrimEnd(), repl, StringComparison.OrdinalIgnoreCase))
            {
                string prefix = source.Substring(0, Math.Max(0, edit.StartIndex));
                if (Regex.IsMatch(prefix, @"\bhelp(?:s|ed|ing)?\s+$", RegexOptions.IgnoreCase))
                    return true;
            }

            // 5. Optional "that" insertion after common reporting/mental verbs (e.g. "doubt" -> "doubt that").
            if (repl.EndsWith(" that", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(repl.Substring(0, repl.Length - 5).TrimEnd(), orig, StringComparison.OrdinalIgnoreCase) &&
                OptionalThatVerbs.IsMatch(orig))
            {
                return true;
            }

            // 6. Purely stylistic restrictive relative-pronoun swap ("that" <-> "who"/"which"), while preserving
            // real K12 exam errors: non-restrictive ", that" -> ", which/who" and preposition + "that" ("in that" -> "in which").
            if ((orig.Equals("that", StringComparison.OrdinalIgnoreCase) &&
                 (repl.Equals("who", StringComparison.OrdinalIgnoreCase) || repl.Equals("which", StringComparison.OrdinalIgnoreCase))) ||
                (orig.Equals("which", StringComparison.OrdinalIgnoreCase) &&
                 repl.Equals("that", StringComparison.OrdinalIgnoreCase)))
            {
                string prefix = source.Substring(0, Math.Max(0, edit.StartIndex)).TrimEnd();
                bool afterComma = prefix.EndsWith(",", StringComparison.Ordinal);
                bool afterPrep = Regex.IsMatch(prefix, @"\b(?:in|on|at|by|for|with|to|from|of|about|through|under|over|between|among|without|during)$", RegexOptions.IgnoreCase);
                if (!afterComma && !afterPrep)
                    return true;
            }

            // 7. Coordinated relative pronoun deletion ("which ..., and which ..." -> "and") where preceding text already has a relative pronoun.
            if ((orig.Equals("and which", StringComparison.OrdinalIgnoreCase) || orig.Equals("and who", StringComparison.OrdinalIgnoreCase)) &&
                repl.Equals("and", StringComparison.OrdinalIgnoreCase))
            {
                string prefix = source.Substring(0, Math.Max(0, edit.StartIndex));
                if (Regex.IsMatch(prefix, @"\b(?:which|who|that)\b", RegexOptions.IgnoreCase))
                    return true;
            }

            // 8. Formal "is/was that of" / "are/were those of" deletion (e.g. "Another important issue is that of conserving energy.").
            if (Regex.IsMatch(orig, @"^(is|was)\s+that\s+of$", RegexOptions.IgnoreCase) &&
                Regex.IsMatch(repl, @"^(is|was)$", RegexOptions.IgnoreCase))
                return true;
            if (Regex.IsMatch(orig, @"^(are|were)\s+those\s+of$", RegexOptions.IgnoreCase) &&
                Regex.IsMatch(repl, @"^(are|were)$", RegexOptions.IgnoreCase))
                return true;

            // 9. Pure demonstrative pronoun style swap ("this" -> "it") without adjacent grammar change.
            if (orig.Equals("this", StringComparison.OrdinalIgnoreCase) &&
                repl.Equals("it", StringComparison.OrdinalIgnoreCase))
                return true;

            // 10. Pure standard contraction expansion (e.g. "it's" -> "it is", "don't" -> "do not").
            if (StandardContractionExpansions.TryGetValue(Key(orig), out string expanded) &&
                string.Equals(Key(repl), expanded, StringComparison.Ordinal))
                return true;

            // 11. Dropping a trailing ellipsis (e.g. "but..." -> "but").
            if (orig.EndsWith("...", StringComparison.Ordinal) &&
                string.Equals(orig.Substring(0, orig.Length - 3).TrimEnd(), repl, StringComparison.Ordinal))
                return true;

            return false;
        }

        private static readonly Dictionary<string, string> StandardContractionExpansions =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["it's"] = "it is", ["that's"] = "that is", ["there's"] = "there is",
                ["what's"] = "what is", ["who's"] = "who is", ["he's"] = "he is", ["she's"] = "she is",
                ["i'm"] = "i am", ["we're"] = "we are", ["you're"] = "you are", ["they're"] = "they are",
                ["i've"] = "i have", ["we've"] = "we have", ["you've"] = "you have", ["they've"] = "they have",
                ["i'll"] = "i will", ["we'll"] = "we will", ["you'll"] = "you will", ["they'll"] = "they will",
                ["he'll"] = "he will", ["she'll"] = "she will", ["it'll"] = "it will",
                ["don't"] = "do not", ["doesn't"] = "does not", ["didn't"] = "did not",
                ["can't"] = "cannot", ["won't"] = "will not",
                ["isn't"] = "is not", ["aren't"] = "are not", ["wasn't"] = "was not", ["weren't"] = "were not",
                ["haven't"] = "have not", ["hasn't"] = "has not", ["hadn't"] = "had not",
                ["wouldn't"] = "would not", ["couldn't"] = "could not", ["shouldn't"] = "should not"
            };

        private static bool HasHardUnsafeSpanChange(Match[] srcMatches, int srcStart, int srcLen, Match[] dstMatches, int dstStart, int dstLen, string[] before, string[] after)
        {
            // Hard block replacing a mid-sentence proper noun with a different capitalized proper noun (e.g. "Tom" -> "Bob").
            if (srcLen == 1 && dstLen == 1 && srcStart > 0 && dstStart > 0)
            {
                string rawBefore = srcMatches[srcStart].Value;
                string rawAfter = dstMatches[dstStart].Value;
                bool beforeProp = rawBefore.Length >= 2 && char.IsUpper(rawBefore[0]) && rawBefore.Skip(1).All(char.IsLower);
                bool afterProp = rawAfter.Length >= 2 && char.IsUpper(rawAfter[0]) && rawAfter.Skip(1).All(char.IsLower);
                if (beforeProp && afterProp &&
                    !ClosedClassWord.IsMatch(before[0]) && !ClosedClassWord.IsMatch(after[0]))
                {
                    int propDist = EditDistance(before[0], after[0]);
                    int commonPrefix = 0;
                    int minPropLen = Math.Min(before[0].Length, after[0].Length);
                    while (commonPrefix < minPropLen && before[0][commonPrefix] == after[0][commonPrefix]) commonPrefix++;
                    // Only hard-reject the entire sentence when swapping to an unrelated proper noun (e.g. "Tom" -> "Bob").
                    // Same-stem morphological shifts like "Canada" -> "Canadian" (prefix >= 4) are handled per-span by Plausible().
                    if ((propDist > 1 || minPropLen < 5) && commonPrefix < 4)
                        return true;
                }
            }

            // Hard block direct antonym flips (e.g. "like" -> "hate").
            var left = before.Where(w => !ClosedClassWord.IsMatch(w) && !PunctuationOnly.IsMatch(w)).ToArray();
            var right = after.Where(w => !ClosedClassWord.IsMatch(w) && !PunctuationOnly.IsMatch(w)).ToArray();
            if (left.Length == right.Length)
            {
                for (int i = 0; i < left.Length; i++)
                    if (AntonymBlockPairs.Contains((left[i], right[i])))
                        return true;
            }
            return false;
        }

        private static readonly HashSet<string> RedundantDeletableWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "order", "doubt", "fact", "way", "thing", "things", "case", "reason", "got"
        };

        private static bool Plausible(Match[] srcMatches, int srcStart, int srcLen, Match[] dstMatches, int dstStart, int dstLen, string[] before, string[] after)
        {
            if (HasHardUnsafeSpanChange(srcMatches, srcStart, srcLen, dstMatches, dstStart, dstLen, before, after))
                return false;

            // Skip isolated mid-sentence proper-noun morphological shifts (e.g. "Canada" -> "Canadian") per-span
            // without hard-rejecting unrelated valid grammar fixes in the same sentence.
            if (srcLen == 1 && dstLen == 1 && srcStart > 0 && dstStart > 0)
            {
                string rawBefore = srcMatches[srcStart].Value;
                string rawAfter = dstMatches[dstStart].Value;
                bool beforeProp = rawBefore.Length >= 2 && char.IsUpper(rawBefore[0]) && rawBefore.Skip(1).All(char.IsLower);
                bool afterProp = rawAfter.Length >= 2 && char.IsUpper(rawAfter[0]) && rawAfter.Skip(1).All(char.IsLower);
                if (beforeProp && afterProp && !ClosedClassWord.IsMatch(before[0]) && !ClosedClassWord.IsMatch(after[0]) &&
                    EditDistance(before[0], after[0]) > 1)
                {
                    return false;
                }
            }

            // Allow pure reorder (e.g. "I and my sister" -> "my sister and I", inversion, adverb placement),
            // and narrowly allow possessive-strip reorder ONLY for "<noun>'s <verb-ing>" nominalization fixes
            // (e.g. "international cooperation's increasing" -> "increasing international cooperation") so ordinary
            // possessive noun flips ("The manager's assistant" -> "The assistant manager") remain blocked.
            if (before.Length == after.Length && before.Length >= 2)
            {
                if (before.OrderBy(w => w).SequenceEqual(after.OrderBy(w => w)))
                    return true;
                bool hasPossessiveGerund = false;
                for (int idx = 0; idx + 1 < before.Length; idx++)
                {
                    if (before[idx].EndsWith("'s", StringComparison.Ordinal) && before[idx].Length > 2 &&
                        before[idx + 1].EndsWith("ing", StringComparison.Ordinal) && before[idx + 1].Length >= 5)
                    {
                        hasPossessiveGerund = true;
                        break;
                    }
                }
                if (hasPossessiveGerund)
                {
                    string StripPoss(string w) => w.EndsWith("'s", StringComparison.Ordinal) && w.Length > 2 ? w.Substring(0, w.Length - 2) : w;
                    if (before.Select(StripPoss).OrderBy(w => w).SequenceEqual(after.Select(StripPoss).OrderBy(w => w)))
                        return true;
                }
            }

            // Check explicit K12 confusable word pairs BEFORE stripping ClosedClassWord,
            // so light-verb & quantifier collocation fixes (e.g. "do"->"make", "have"->"take", "are"->"cost", "mass"->"lot")
            // are not mistakenly discarded as open-class insertions/deletions.
            var beforeWords = before.Where(w => !PunctuationOnly.IsMatch(w)).ToArray();
            var afterWords = after.Where(w => !PunctuationOnly.IsMatch(w)).ToArray();
            if (beforeWords.Length == 1 && afterWords.Length == 1 &&
                ConfusableWordPairs.Contains((beforeWords[0], afterWords[0])))
                return true;
            if (beforeWords.Length == 1 && afterWords.Length == 2 &&
                ((ClosedClassWord.IsMatch(afterWords[0]) && ConfusableWordPairs.Contains((beforeWords[0], afterWords[1]))) ||
                 (ClosedClassWord.IsMatch(afterWords[1]) && ConfusableWordPairs.Contains((beforeWords[0], afterWords[0])))))
                return true;
            if (beforeWords.Length == 2 && afterWords.Length == 1 &&
                ((ClosedClassWord.IsMatch(beforeWords[0]) && ConfusableWordPairs.Contains((beforeWords[1], afterWords[0]))) ||
                 (ClosedClassWord.IsMatch(beforeWords[1]) && ConfusableWordPairs.Contains((beforeWords[0], afterWords[0])))))
                return true;

            // Strip closed-class words and punctuation; if no open-class content word changed, always allow.
            var left = before.Where(w => !ClosedClassWord.IsMatch(w) && !PunctuationOnly.IsMatch(w)).ToArray();
            var right = after.Where(w => !ClosedClassWord.IsMatch(w) && !PunctuationOnly.IsMatch(w)).ToArray();
            if (left.Length == 0 && right.Length == 0) return true;

            // Allow replacing a repeated open-class noun with an anaphoric 3rd-person pronoun
            // (e.g. "care for animals, protect animals" -> "care for animals and protect them").
            if (left.Length == 1 && right.Length == 0 &&
                afterWords.Any(w => w == "them" || w == "it"))
            {
                string targetNoun = left[0];
                int nounOcc = 0;
                for (int idx = 0; idx < srcMatches.Length; idx++)
                    if (Key(srcMatches[idx].Value) == targetNoun) nounOcc++;
                if (nounOcc >= 2)
                    return true;
            }

            // Allow deleting redundant learner filler words (e.g. "in order to" -> "to", "not doubt it is" -> "it is").
            if (left.Length == 1 && right.Length == 0 && RedundantDeletableWords.Contains(left[0]))
                return true;

            // Allow deleting an immediately duplicated word or 1-3 word phrase (dittography / stutter, e.g. "staying at home at home alone").
            if (after.Length == 0 && before.Length >= 1 && before.Length <= 3)
            {
                bool matchesPrev = srcStart >= srcLen &&
                    Enumerable.Range(0, srcLen).All(k => Key(srcMatches[srcStart - srcLen + k].Value) == before[k]);
                bool matchesNext = srcStart + 2 * srcLen <= srcMatches.Length &&
                    Enumerable.Range(0, srcLen).All(k => Key(srcMatches[srcStart + srcLen + k].Value) == before[k]);
                if (matchesPrev || matchesNext)
                    return true;
            }

            // Allow inserting/deleting at most 1 open-class word only when it's a split/merge spelling fix (e.g. "alot"->"a lot", "everyday"->"every day")
            // or a common grammatical auxiliary/verb-phrase completion, while blocking wholesale clause rewriting.
            if (left.Length != right.Length)
            {
                // Allow inserting a missing semi-auxiliary verb before an infinitive "to"
                // (e.g. "didn't to talk" -> "didn't want to talk", "because I tell you" -> "because I want to tell you").
                if (left.Length == 0 && right.Length == 1 &&
                    (right[0] == "want" || right[0] == "wants" || right[0] == "wanted" || right[0] == "need" || right[0] == "needs" || right[0] == "needed"))
                {
                    bool hasToAfter = after.Contains("to") ||
                        (dstStart + dstLen < dstMatches.Length && Key(dstMatches[dstStart + dstLen].Value) == "to");
                    if (hasToAfter)
                        return true;
                }
                // Allow fixing a misspelled closed-class word adjacent to another edit (e.g. "in ths" -> "this", "teh" -> "the").
                if (left.Length == 1 && right.Length == 0 &&
                    after.Any(w => ClosedClassWord.IsMatch(w) && (EditDistance(left[0], w) <= 1 || IsSingleTransposition(left[0], w))))
                    return true;
                if (left.Length == 1 && right.Length == 0 &&
                    (after.Length > 0 && (left[0].StartsWith(after[0], StringComparison.Ordinal) || left[0].EndsWith(after[after.Length - 1], StringComparison.Ordinal))))
                    return true;
                if (right.Length == 1 && left.Length == 0 &&
                    (before.Length > 0 && (right[0].StartsWith(before[0], StringComparison.Ordinal) || right[0].EndsWith(before[before.Length - 1], StringComparison.Ordinal))))
                    return true;
                // Allow single-word open-class split/merge (e.g. "NewZealand" -> "New Zealand", "every day" <-> "everyday",
                // "baby sitting" -> "babysit") even when adjacent to closed-class edits.
                string leftOpenJoined = string.Concat(left);
                string rightOpenJoined = string.Concat(right);
                if (leftOpenJoined.Length > 0 && rightOpenJoined.Length > 0 &&
                    (EditDistance(leftOpenJoined, rightOpenJoined) <= 2 ||
                     RuleBasedGrammarFeedbackService.AreVerbForms(leftOpenJoined, rightOpenJoined) ||
                     (Math.Min(leftOpenJoined.Length, rightOpenJoined.Length) >= 5 &&
                      (leftOpenJoined.StartsWith(rightOpenJoined, StringComparison.Ordinal) ||
                       rightOpenJoined.StartsWith(leftOpenJoined, StringComparison.Ordinal)) &&
                      Math.Abs(leftOpenJoined.Length - rightOpenJoined.Length) <= 4)))
                    return true;
                string leftJoined = string.Concat(before.Where(w => !PunctuationOnly.IsMatch(w)));
                string rightJoined = string.Concat(after.Where(w => !PunctuationOnly.IsMatch(w)));
                if (EditDistance(leftJoined, rightJoined) <= 2)
                    return true;
                return Math.Abs(left.Length - right.Length) <= 1 && Math.Max(left.Length, right.Length) <= 2 &&
                       (left.Length == 0 || right.Length == 0 ? false : left.Intersect(right).Any());
            }

            // Allow swapping two open-class words (e.g. word order fix).
            if (left.Length == 2 && left[0] == right[1] && left[1] == right[0]) return true;

            for (int i = 0; i < left.Length; i++)
            {
                string a = left[i], b = right[i];
                if (a == b) continue;
                if (AntonymBlockPairs.Contains((a, b))) return false;
                if (ConfusableWordPairs.Contains((a, b)) ||
                    a.Replace("'", "") == b.Replace("'", "") ||
                    RuleBasedGrammarFeedbackService.AreVerbForms(a, b) ||
                    RuleBasedGrammarFeedbackService.AreIrregularWordForms(a, b))
                    continue;
                // Allow morphological/derivational changes sharing a 3+ char stem (e.g. happy/happily, delicious/deliciously, interest/interesting).
                int commonPrefix = 0;
                int minLen = Math.Min(a.Length, b.Length);
                while (commonPrefix < minLen && a[commonPrefix] == b[commonPrefix]) commonPrefix++;
                if (commonPrefix >= 3 && Math.Abs(a.Length - b.Length) <= 6) continue;
                if (commonPrefix >= 2 && Math.Abs(a.Length - b.Length) <= 4) continue;
                // Allow spelling fixes: 1-char edit or adjacent transposition for len >= 3, or 2-char edit for len >= 5.
                int dist = EditDistance(a, b);
                if (minLen >= 3 && (dist <= 1 || IsSingleTransposition(a, b) || (minLen >= 5 && dist <= 2))) continue;
                return false;
            }
            return true;
        }

        private static int EditDistance(string a, string b)
        {
            int[,] dp = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) dp[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) dp[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                    dp[i, j] = Math.Min(
                        Math.Min(dp[i - 1, j] + 1, dp[i, j - 1] + 1),
                        dp[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return dp[a.Length, b.Length];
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
            if (Regex.IsMatch(a, @"^(?:at|on|in|by|for|with|to|from)$") && ClosedClassWord.IsMatch(b))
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
