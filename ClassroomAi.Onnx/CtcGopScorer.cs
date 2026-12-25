using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;

namespace ClassroomAi.Onnx
{
    public sealed class GopCalibrationParameters
    {
        // Calibrated for wav2vec2-lv-60-espeak-cv-ft INT8 log-posterior GOP values:
        // Near-native phoneme GOP ≈ -0.15 to -1.2 -> 90..98;
        // Mild accent/fair GOP ≈ -1.8 to -3.2 -> 70..85;
        // Clear mispronunciation/substitution GOP <= -5.0 -> < 55.
        public double MidpointGop { get; set; } = -3.6;
        public double Steepness { get; set; } = 0.68;
        public double FrameStepSeconds { get; set; } = 0.020; // 320 samples / 16000 Hz

        /// <summary>
        /// K12 grade-calibrated GOP curve:
        /// Beginner (grades 1-3): higher tolerance for child pitch &amp; developing articulation;
        /// Intermediate (grades 4-6): balanced classroom calibration;
        /// Advanced (grades 7-9): stricter exam-aligned calibration.
        /// </summary>
        public static GopCalibrationParameters ForDifficulty(TutorDifficultyLevel difficulty)
        {
            switch (difficulty)
            {
                case TutorDifficultyLevel.Beginner:
                    return new GopCalibrationParameters { MidpointGop = -4.3, Steepness = 0.62 };
                case TutorDifficultyLevel.Advanced:
                    return new GopCalibrationParameters { MidpointGop = -3.1, Steepness = 0.74 };
                case TutorDifficultyLevel.HighSchool:
                    return new GopCalibrationParameters { MidpointGop = -2.7, Steepness = 0.78 };
                default:
                    return new GopCalibrationParameters { MidpointGop = -3.6, Steepness = 0.68 };
            }
        }
    }

    /// <summary>
    /// Pure algorithmic CTC Forced Alignment + Goodness of Pronunciation (GOP) scorer.
    /// Operates directly on frame-level logits [T, V] so it can be unit-tested deterministically
    /// without native ONNX binaries and invoked by <see cref="LocalAcousticPronunciationService"/>.
    /// </summary>
    public static class CtcGopScorer
    {
        private static readonly Regex WordSplitRegex = new Regex(@"[A-Za-z]+(?:'[A-Za-z]+)?", RegexOptions.Compiled);

        public static PronunciationScoreSummary ScoreFromLogits(
            float[] logits,
            int frameCount,
            int vocabSize,
            int blankTokenId,
            IReadOnlyDictionary<string, int> vocab,
            IReadOnlyList<ReferenceWordPhonemes> referenceWords,
            string recognizedText,
            TimeSpan trimOffset,
            string engineName = "本地声学评测 (Wav2Vec2-GOP)",
            GopCalibrationParameters calibration = null)
        {
            calibration = calibration ?? new GopCalibrationParameters();
            if (logits == null)
                throw new ArgumentNullException(nameof(logits));
            if (frameCount <= 0 || vocabSize <= 0)
            {
                return new PronunciationScoreSummary(0, 0, 0, 0, engineName, Array.Empty<WordPronunciationScore>());
            }
            if (blankTokenId < 0 || blankTokenId >= vocabSize)
                throw new ArgumentOutOfRangeException(nameof(blankTokenId), "The blank token ID must be within [0, vocabSize).");
            if (logits.Length < (long)frameCount * vocabSize)
                throw new ArgumentException("The logits buffer is smaller than frameCount * vocabSize.", nameof(logits));
            if (vocabSize <= 1 || vocab == null || referenceWords == null || referenceWords.Count == 0)
            {
                return new PronunciationScoreSummary(0, 0, 0, 0, engineName, Array.Empty<WordPronunciationScore>());
            }

            // Step 1: Compute numerically stable log-softmax per frame [T, V]
            float[] logProbs = ComputeLogSoftmax(logits, frameCount, vocabSize);

            // Step 2: Flatten all target phonemes and record which word owns each phoneme
            var flatTokens = new List<int>();
            var flatEquivIds = new List<int[]>();
            var flatSymbols = new List<string>();
            var flatIsWeakReducible = new List<bool>();
            var wordPhonemeSpans = new List<(int Start, int Count)>();

            foreach (ReferenceWordPhonemes rw in referenceWords)
            {
                int spanStart = flatTokens.Count;
                bool isWeakFunctionWord = WeakFormFunctionWords.Contains(rw.Word);
                IReadOnlyList<string> phs = rw.Phonemes;
                for (int pi = 0; pi < phs.Count; pi++)
                {
                    string sym = phs[pi];
                    string nextSym = pi + 1 < phs.Count ? phs[pi + 1] : null;
                    string afterNextSym = pi + 2 < phs.Count ? phs[pi + 2] : null;

                    // Fuse vowel + coda /ɹ/ and /aɪ/ + /ə,ɚ/ into wav2vec2-lv-60-espeak's native
                    // composite tokens when present in the model vocab (e.g. US "park" -> ɑːɹ,
                    // US "exercise" -> ɚ, GB "requires" -> aɪə) so forced alignment matches single-token peaks.
                    if (TryFuseEspeakComposite(sym, nextSym, afterNextSym, vocab, out string fused))
                    {
                        sym = fused;
                        pi++;
                        nextSym = pi + 1 < phs.Count ? phs[pi + 1] : null;
                    }

                    int primary = EnglishPronunciationG2p.ResolvePrimaryTokenId(sym, vocab);
                    if (primary < 0 || primary == blankTokenId || primary >= vocabSize) continue;
                    int[] equiv = EnglishPronunciationG2p.ResolveEquivalentTokenIds(sym, vocab);
                    if (equiv.Length == 0) equiv = new[] { primary };

                    bool isVowel = IsVowelSymbol(sym);
                    bool weakReducible = sym == "ə" || (isWeakFunctionWord && isVowel);
                    if (isWeakFunctionWord && isVowel)
                    {
                        var expanded = new List<int>(equiv);
                        foreach (string weakSym in WeakFormSchwaFallbacks)
                        {
                            if (vocab.TryGetValue(weakSym, out int wid) && !expanded.Contains(wid))
                                expanded.Add(wid);
                        }
                        if (rw.Word.Equals("our", StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (string ourSym in new[] { "ɑː", "ɑːɹ", "aː", "ɑ" })
                            {
                                if (vocab.TryGetValue(ourSym, out int oid) && !expanded.Contains(oid))
                                    expanded.Add(oid);
                            }
                        }
                        equiv = expanded.ToArray();
                    }
                    else if (sym == "aʊ" && (nextSym == "ə" || nextSym == "ɚ"))
                    {
                        // British RP smoothing of triphthong /aʊə/ in "hour", "our", "power", "flower"
                        var expanded = new List<int>(equiv);
                        foreach (string smoothSym in new[] { "ɑː", "ɑːɹ", "aː", "ɑ" })
                        {
                            if (vocab.TryGetValue(smoothSym, out int sid) && !expanded.Contains(sid))
                                expanded.Add(sid);
                        }
                        equiv = expanded.ToArray();
                    }

                    flatTokens.Add(primary);
                    flatEquivIds.Add(equiv);
                    flatSymbols.Add(sym);
                    flatIsWeakReducible.Add(weakReducible);
                }
                wordPhonemeSpans.Add((spanStart, flatTokens.Count - spanStart));
            }

            if (flatTokens.Count == 0)
            {
                return new PronunciationScoreSummary(0, 0, 0, 0, engineName, Array.Empty<WordPronunciationScore>());
            }

            // Step 3: Viterbi CTC Forced Alignment on [T, 2M + 1]
            int[] alignedPhonemeFrameStarts;
            int[] alignedPhonemeFrameEnds;
            RunCtcForcedAlignment(
                logProbs, frameCount, vocabSize, blankTokenId,
                flatTokens, flatEquivIds,
                out alignedPhonemeFrameStarts, out alignedPhonemeFrameEnds);

            // Step 4: Precompute per-frame best non-blank log-prob (competitor ceiling)
            var specialIds = new HashSet<int> { blankTokenId };
            foreach (string special in new[] { "<pad>", "<s>", "</s>", "<unk>", "|" })
            {
                if (vocab.TryGetValue(special, out int sid)) specialIds.Add(sid);
            }
            double[] frameMaxNonBlank = new double[frameCount];
            for (int t = 0; t < frameCount; t++)
            {
                int row = t * vocabSize;
                double best = double.NegativeInfinity;
                for (int v = 0; v < vocabSize; v++)
                {
                    if (specialIds.Contains(v)) continue;
                    double lp = logProbs[row + v];
                    if (lp > best) best = lp;
                }
                frameMaxNonBlank[t] = double.IsNegativeInfinity(best) ? -10.0 : best;
            }

            // Step 5: Match recognized words (if ASR transcript provided) to catch omissions & gross substitutions
            bool[] wordMatchedInAsr = MatchRecognizedWords(referenceWords, recognizedText);
            bool hasAsr = !string.IsNullOrWhiteSpace(recognizedText);

            // Step 6: Compute phoneme & word GOP scores
            var wordScores = new List<WordPronunciationScore>(referenceWords.Count);
            double weightedAccuracySum = 0;
            double totalWeight = 0;
            int nonOmittedWords = 0;
            int totalSyllables = 0;
            double totalAbnormalPauseSec = 0;
            double prevWordEndSec = -1;
            double firstWordStartSec = double.MaxValue;
            double lastWordEndSec = 0;

            for (int w = 0; w < referenceWords.Count; w++)
            {
                ReferenceWordPhonemes rw = referenceWords[w];
                (int pStart, int pCount) = wordPhonemeSpans[w];
                var phonemeResults = new List<PhonemePronunciationScore>(pCount);

                int wordStartFrame = frameCount - 1;
                int wordEndFrame = 0;
                double phonemeScoreSum = 0;
                double minPhonemeScore = 100.0;
                double minNonSchwaScore = 100.0;
                int activePhonemeFrames = 0;

                for (int k = 0; k < pCount; k++)
                {
                    int idx = pStart + k;
                    int fStart = alignedPhonemeFrameStarts[idx];
                    int fEnd = alignedPhonemeFrameEnds[idx];
                    if (fStart >= 0 && fEnd >= fStart)
                    {
                        if (fStart < wordStartFrame) wordStartFrame = fStart;
                        if (fEnd > wordEndFrame) wordEndFrame = fEnd;
                        activePhonemeFrames += (fEnd - fStart + 1);
                    }

                    double gop = ComputePhonemeGop(logProbs, frameCount, vocabSize,
                        fStart, fEnd, flatEquivIds[idx], frameMaxNonBlank, blankTokenId);
                    double pScore = MapGopToScore(gop, calibration);
                    string sym = flatSymbols[idx];
                    string tip = pScore < 80.0 ? PhonemeArticulationTips.GetTip(sym) : string.Empty;
                    phonemeResults.Add(new PhonemePronunciationScore(sym, pScore, tip));
                    phonemeScoreSum += pScore;
                    if (pScore < minPhonemeScore) minPhonemeScore = pScore;
                    if (!flatIsWeakReducible[idx] && pScore < minNonSchwaScore) minNonSchwaScore = pScore;
                }

                double rawWordScore = pCount > 0 ? phonemeScoreSum / pCount : 0.0;
                if (pCount >= 2 && minPhonemeScore < 50.0)
                    rawWordScore = rawWordScore * 0.65 + minPhonemeScore * 0.35;
                // Reduced schwa can have weak frame-level support in otherwise correct speech.
                // Clear errors in other phonemes must remain visible even when ASR matches.
                if (pCount >= 2 && minNonSchwaScore < 50.0)
                    rawWordScore = Math.Min(rawWordScore, 59.0);

                // Acoustic GOP is the primary signal. K12 learner ASR transcripts are noisy, so an ASR
                // mismatch must not zero or heavily dampen a word that was actually pronounced; only
                // treat a word as omitted when its acoustic support is truly near-zero. When ASR heard
                // a different word AND acoustics are only mediocre (<80), apply a mild substitution
                // dampening so clear substitutions (e.g. three -> free) are still flagged.
                bool omitted = activePhonemeFrames == 0 ||
                    rawWordScore < 15.0 ||
                    (hasAsr && !wordMatchedInAsr[w] && rawWordScore < 20.0);
                if (!omitted && hasAsr && !wordMatchedInAsr[w] && rawWordScore < 80.0)
                    rawWordScore = Math.Min(rawWordScore * 0.85, 74.0);

                double finalWordScore = omitted ? 0.0 : rawWordScore;
                PronunciationWordStatus status = WordPronunciationScore.ClassifyScore(finalWordScore, omitted);

                double startSec = wordStartFrame <= wordEndFrame ? wordStartFrame * calibration.FrameStepSeconds : 0;
                double endSec = wordStartFrame <= wordEndFrame ? (wordEndFrame + 1) * calibration.FrameStepSeconds : startSec;

                if (!omitted)
                {
                    nonOmittedWords++;
                    totalSyllables += Math.Max(1, CountRoughSyllables(rw.Word));
                    if (startSec < firstWordStartSec) firstWordStartSec = startSec;
                    if (endSec > lastWordEndSec) lastWordEndSec = endSec;
                    if (prevWordEndSec >= 0)
                    {
                        double pause = startSec - prevWordEndSec;
                        if (pause > 0.65) totalAbnormalPauseSec += (pause - 0.65);
                    }
                    prevWordEndSec = endSec;
                }

                double weight = Math.Max(1.0, pCount);
                weightedAccuracySum += finalWordScore * weight;
                totalWeight += weight;

                wordScores.Add(new WordPronunciationScore(
                    rw.Word,
                    finalWordScore,
                    trimOffset + TimeSpan.FromSeconds(startSec),
                    trimOffset + TimeSpan.FromSeconds(endSec),
                    status,
                    phonemeResults));
            }

            double completeness = referenceWords.Count > 0
                ? (double)nonOmittedWords / referenceWords.Count * 100.0
                : 0.0;
            double accuracy = totalWeight > 0 ? weightedAccuracySum / totalWeight : 0.0;

            double fluency;
            if (nonOmittedWords == 0 || lastWordEndSec <= firstWordStartSec)
            {
                fluency = 0.0;
            }
            else
            {
                double speechDuration = Math.Max(0.25, lastWordEndSec - firstWordStartSec);
                double syllablesPerSec = totalSyllables / speechDuration;
                // K12 comfortable band: 1.8 - 4.8 syllables/sec -> 95..100 before pause penalties
                double rateScore;
                if (syllablesPerSec >= 1.8 && syllablesPerSec <= 4.8)
                    rateScore = 96.0;
                else if (syllablesPerSec < 1.8)
                    rateScore = Math.Max(45.0, 96.0 - (1.8 - syllablesPerSec) * 32.0);
                else
                    rateScore = Math.Max(55.0, 96.0 - (syllablesPerSec - 4.8) * 14.0);

                double pausePenalty = Math.Min(45.0, totalAbnormalPauseSec * 22.0);
                double completenessFactor = 0.4 + 0.6 * (completeness / 100.0);
                fluency = Math.Max(0.0, Math.Min(100.0, (rateScore - pausePenalty) * completenessFactor));
            }

            double overall = accuracy * 0.70 + completeness * 0.15 + fluency * 0.15;
            int weakOrOmittedWords = 0;
            for (int i = 0; i < wordScores.Count; i++)
            {
                if (wordScores[i].Status == PronunciationWordStatus.NeedsPractice ||
                    wordScores[i].Status == PronunciationWordStatus.Omitted)
                {
                    weakOrOmittedWords++;
                }
            }

            // Never let completeness=100 or fluency=96 mask mispronounced/omitted words into an inflated high score.
            if (weakOrOmittedWords > 0 && referenceWords.Count > 0)
            {
                overall = Math.Min(overall, accuracy + 2.0);
                double weakRatio = (double)weakOrOmittedWords / referenceWords.Count;
                if (weakRatio >= 0.50)
                    overall = Math.Min(overall, 68.0);
                else if (weakRatio >= 0.30)
                    overall = Math.Min(overall, 74.0);
                else
                    overall = Math.Min(overall, 84.0);
            }
            if (nonOmittedWords == 0) overall = 0.0;

            return new PronunciationScoreSummary(overall, accuracy, completeness, fluency, engineName, wordScores);
        }

        private static double ComputePhonemeGop(
            float[] logProbs,
            int frameCount,
            int vocabSize,
            int fStart,
            int fEnd,
            int[] equivTokenIds,
            double[] frameMaxNonBlank,
            int blankTokenId)
        {
            if (fStart < 0 || fEnd < fStart || fStart >= frameCount)
                return -12.0;

            int clampedEnd = Math.Min(frameCount - 1, fEnd);
            double sumGop = 0;
            double bestFrameGop = double.NegativeInfinity;
            int count = 0;

            for (int t = fStart; t <= clampedEnd; t++)
            {
                int row = t * vocabSize;
                double targetLogProb = double.NegativeInfinity;
                for (int i = 0; i < equivTokenIds.Length; i++)
                {
                    int tid = equivTokenIds[i];
                    if (tid >= 0 && tid < vocabSize)
                    {
                        double lp = logProbs[row + tid];
                        if (lp > targetLogProb) targetLogProb = lp;
                    }
                }

                // If the frame is overwhelmingly blank (>97% blank probability), penalize missing phonetic energy
                double blankLogProb = logProbs[row + blankTokenId];
                double gop = targetLogProb - frameMaxNonBlank[t];
                if (blankLogProb > -0.03 && targetLogProb < -4.5)
                    gop = Math.Min(gop, targetLogProb);

                sumGop += gop;
                if (gop > bestFrameGop) bestFrameGop = gop;
                count++;
            }

            if (count == 0) return -12.0;
            double meanGop = sumGop / count;
            // Blend mean (65%) and peak frame (35%) to stay resilient to phoneme boundary coarticulation transitions
            return meanGop * 0.65 + bestFrameGop * 0.35;
        }

        public static double MapGopToScore(double gop, GopCalibrationParameters calibration)
        {
            if (double.IsNaN(gop) || double.IsInfinity(gop)) return 0.0;
            if (gop >= -0.05) return 99.0;
            double z = calibration.Steepness * (gop - calibration.MidpointGop);
            double sig = 1.0 / (1.0 + Math.Exp(-z));
            return Math.Max(0.0, Math.Min(100.0, sig * 100.0));
        }

        private static void RunCtcForcedAlignment(
            float[] logProbs,
            int frameCount,
            int vocabSize,
            int blankTokenId,
            List<int> flatTokens,
            List<int[]> flatEquivIds,
            out int[] phonemeFrameStarts,
            out int[] phonemeFrameEnds)
        {
            int m = flatTokens.Count;
            phonemeFrameStarts = Enumerable.Repeat(-1, m).ToArray();
            phonemeFrameEnds = Enumerable.Repeat(-1, m).ToArray();

            int stateCount = 2 * m + 1;
            const double NegInf = -1e18;

            double[] prev = new double[stateCount];
            double[] curr = new double[stateCount];
            int[] backptr = new int[frameCount * stateCount];

            for (int s = 0; s < stateCount; s++) prev[s] = NegInf;
            prev[0] = StateEmissionLogProb(logProbs, 0, vocabSize, blankTokenId, 0, flatEquivIds);
            if (stateCount > 1)
                prev[1] = StateEmissionLogProb(logProbs, 0, vocabSize, blankTokenId, 1, flatEquivIds);

            for (int t = 1; t < frameCount; t++)
            {
                int rowPtr = t * stateCount;
                for (int s = 0; s < stateCount; s++)
                {
                    double bestPrev = prev[s];
                    int bestFrom = s;

                    if (s >= 1 && prev[s - 1] > bestPrev)
                    {
                        bestPrev = prev[s - 1];
                        bestFrom = s - 1;
                    }
                    // Allow skipping intermediate blank between two distinct phoneme states
                    if (s >= 2 && (s % 2 == 1))
                    {
                        int curPh = s / 2;
                        int prevPh = (s - 2) / 2;
                        if (flatTokens[curPh] != flatTokens[prevPh] && prev[s - 2] > bestPrev)
                        {
                            bestPrev = prev[s - 2];
                            bestFrom = s - 2;
                        }
                    }

                    double emit = StateEmissionLogProb(logProbs, t, vocabSize, blankTokenId, s, flatEquivIds);
                    curr[s] = bestPrev <= NegInf * 0.5 ? NegInf : bestPrev + emit;
                    backptr[rowPtr + s] = bestFrom;
                }

                double[] swap = prev;
                prev = curr;
                curr = swap;
            }

            // Pick best terminal state (last phoneme or trailing blank); fall back to best reachable state if frames < M
            int endState = stateCount - 1;
            if (stateCount >= 2 && prev[stateCount - 2] > prev[stateCount - 1])
                endState = stateCount - 2;
            if (prev[endState] <= NegInf * 0.5)
            {
                double bestVal = NegInf;
                for (int s = 0; s < stateCount; s++)
                {
                    if (prev[s] > bestVal) { bestVal = prev[s]; endState = s; }
                }
            }

            int state = endState;
            for (int t = frameCount - 1; t >= 0; t--)
            {
                if (state % 2 == 1)
                {
                    int phIdx = state / 2;
                    if (phonemeFrameEnds[phIdx] < 0) phonemeFrameEnds[phIdx] = t;
                    phonemeFrameStarts[phIdx] = t;
                }
                if (t > 0) state = backptr[t * stateCount + state];
            }
        }

        private static double StateEmissionLogProb(
            float[] logProbs, int frame, int vocabSize, int blankTokenId,
            int stateIndex, List<int[]> flatEquivIds)
        {
            int row = frame * vocabSize;
            if (stateIndex % 2 == 0)
                return logProbs[row + blankTokenId];

            int[] equiv = flatEquivIds[stateIndex / 2];
            double best = double.NegativeInfinity;
            for (int i = 0; i < equiv.Length; i++)
            {
                int id = equiv[i];
                if (id >= 0 && id < vocabSize)
                {
                    double lp = logProbs[row + id];
                    if (lp > best) best = lp;
                }
            }
            return double.IsNegativeInfinity(best) ? -15.0 : best;
        }

        private static float[] ComputeLogSoftmax(float[] logits, int frameCount, int vocabSize)
        {
            var result = new float[frameCount * vocabSize];
            for (int t = 0; t < frameCount; t++)
            {
                int row = t * vocabSize;
                float max = float.NegativeInfinity;
                for (int v = 0; v < vocabSize; v++)
                {
                    float val = logits[row + v];
                    if (val > max) max = val;
                }
                double sumExp = 0;
                for (int v = 0; v < vocabSize; v++)
                    sumExp += Math.Exp(logits[row + v] - max);
                float logZ = (float)(max + Math.Log(Math.Max(1e-30, sumExp)));
                for (int v = 0; v < vocabSize; v++)
                    result[row + v] = logits[row + v] - logZ;
            }
            return result;
        }

        private static bool[] MatchRecognizedWords(IReadOnlyList<ReferenceWordPhonemes> refWords, string recognizedText)
        {
            bool[] matched = new bool[refWords.Count];
            if (string.IsNullOrWhiteSpace(recognizedText)) return matched;

            var recWords = WordSplitRegex.Matches(recognizedText)
                .Cast<Match>()
                .Select(m => m.Value.ToLowerInvariant())
                .ToList();
            if (recWords.Count == 0) return matched;

            // Ordered LCS word matching so repeated words and omissions are aligned cleanly
            int n = refWords.Count;
            int m = recWords.Count;
            int[,] dp = new int[n + 1, m + 1];
            for (int i = 1; i <= n; i++)
            {
                string rw = refWords[i - 1].Word.ToLowerInvariant();
                for (int j = 1; j <= m; j++)
                {
                    if (WordsFuzzyMatch(rw, recWords[j - 1]))
                        dp[i, j] = dp[i - 1, j - 1] + 1;
                    else
                        dp[i, j] = Math.Max(dp[i - 1, j], dp[i, j - 1]);
                }
            }

            int r = n, c = m;
            while (r > 0 && c > 0)
            {
                string rw = refWords[r - 1].Word.ToLowerInvariant();
                if (WordsFuzzyMatch(rw, recWords[c - 1]) && dp[r, c] == dp[r - 1, c - 1] + 1)
                {
                    matched[r - 1] = true;
                    r--; c--;
                }
                else if (dp[r - 1, c] >= dp[r, c - 1]) r--;
                else c--;
            }
            return matched;
        }

        private static bool WordsFuzzyMatch(string reference, string recognized)
        {
            if (string.Equals(reference, recognized, StringComparison.OrdinalIgnoreCase)) return true;
            // Strip apostrophes (e.g. "im" vs "i'm")
            string a = reference.Replace("'", string.Empty);
            string b = recognized.Replace("'", string.Empty);
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static int CountRoughSyllables(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return 1;
            int count = 0;
            bool inVowel = false;
            string lower = word.ToLowerInvariant();
            for (int i = 0; i < lower.Length; i++)
            {
                bool isVowel = "aeiouy".IndexOf(lower[i]) >= 0;
                if (isVowel && !inVowel) count++;
                inVowel = isVowel;
            }
            if (lower.EndsWith("e", StringComparison.Ordinal) && count > 1) count--;
            return Math.Max(1, count);
        }

        private static readonly HashSet<string> WeakFormFunctionWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "a", "an", "the", "to", "of", "for", "from", "at", "and", "or", "but",
            "our", "your", "her", "his", "their", "are", "was", "were", "can",
            "that", "them", "us", "as", "than", "have", "has", "had", "do", "does"
        };

        private static readonly string[] WeakFormSchwaFallbacks = { "ə", "ɚ", "ɐ", "ᵻ" };

        private static readonly HashSet<string> VowelPhonemeSymbols = new HashSet<string>(StringComparer.Ordinal)
        {
            "iː", "i", "ɪ", "uː", "u", "ʊ", "ɑː", "ɑ", "ɔː", "ɔ", "ɜː", "ɜ", "ɚ", "ə", "ɐ", "ʌ", "ᵻ",
            "ɛ", "e", "æ", "eɪ", "oʊ", "əʊ", "ɒ", "aɪ", "aʊ", "ɔɪ", "a", "aː", "o", "oː",
            "ɑːɹ", "ɔːɹ", "oːɹ", "ɛɹ", "ɪɹ", "ʊɹ", "aɪə", "aɪɚ", "iə", "eə", "ʊə"
        };

        private static bool IsVowelSymbol(string sym) =>
            !string.IsNullOrEmpty(sym) && VowelPhonemeSymbols.Contains(sym);

        private static bool TryFuseEspeakComposite(
            string sym,
            string nextSym,
            string afterNextSym,
            IReadOnlyDictionary<string, int> vocab,
            out string fused)
        {
            fused = null;
            if (string.IsNullOrEmpty(sym) || string.IsNullOrEmpty(nextSym) || vocab == null)
                return false;

            // Triphthongs /aɪə/ and /aɪɚ/ (e.g. "requires", "fire", "tired")
            if (sym == "aɪ" && (nextSym == "ə" || nextSym == "ɚ"))
            {
                string candidate = nextSym == "ɚ" ? "aɪɚ" : "aɪə";
                if (vocab.ContainsKey(candidate))
                {
                    fused = candidate;
                    return true;
                }
            }

            // Coda rhotic vowel + /ɹ/ fusion (only when NOT followed by a vowel, so intervocalic
            // /ɹ/ like "very" or "around" remains a separate consonant state)
            if (nextSym == "ɹ" && !IsVowelSymbol(afterNextSym))
            {
                string candidate = null;
                switch (sym)
                {
                    case "ə":
                    case "ɜː":
                    case "ɜ":
                        candidate = "ɚ";
                        break;
                    case "ɑː":
                    case "ɑ":
                        candidate = "ɑːɹ";
                        break;
                    case "ɔː":
                    case "ɔ":
                        candidate = "ɔːɹ";
                        break;
                    case "ɛ":
                        candidate = "ɛɹ";
                        break;
                    case "ɪ":
                        candidate = "ɪɹ";
                        break;
                    case "ʊ":
                        candidate = "ʊɹ";
                        break;
                }
                if (candidate != null && vocab.ContainsKey(candidate))
                {
                    fused = candidate;
                    return true;
                }
            }

            return false;
        }
    }
}
