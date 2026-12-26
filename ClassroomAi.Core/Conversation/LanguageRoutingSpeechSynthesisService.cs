using ClassroomAi.Core.Speech;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Conversation
{
    /// <summary>
    /// Routes English synthesis to a dedicated English TTS engine (e.g., Kokoro v1.0)
    /// and Chinese synthesis to a dedicated Mandarin TTS engine (e.g., Kokoro v1.1-zh).
    /// For mixed Chinese + English sentences (e.g., "Good job! 你真棒"), splits into contiguous
    /// language runs, synthesizes each run with its matching engine, and concatenates the PCM clips.
    /// </summary>
    public sealed class LanguageRoutingSpeechSynthesisService : ILocalSpeechSynthesisService, ISpeechSynthesisWarmup
    {
        private readonly ILocalSpeechSynthesisService _englishService;
        private readonly ILocalSpeechSynthesisService _chineseService;
        private readonly object _disposeLock = new object();
        private Task _disposeTask;
        private int _disposeRequested;

        public LanguageRoutingSpeechSynthesisService(
            ILocalSpeechSynthesisService englishService,
            ILocalSpeechSynthesisService chineseService)
        {
            _englishService = englishService ?? throw new ArgumentNullException(nameof(englishService));
            _chineseService = chineseService ?? throw new ArgumentNullException(nameof(chineseService));
        }

        public async Task WarmUpAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposing();
            if (_englishService is ISpeechSynthesisWarmup enWarmup)
                await enWarmup.WarmUpAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (_chineseService is ISpeechSynthesisWarmup zhWarmup)
                await zhWarmup.WarmUpAsync(cancellationToken).ConfigureAwait(false);
        }

        public Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken)
        {
            ThrowIfDisposing();
            IReadOnlyList<(string Segment, bool IsChinese)> runs = SplitIntoLanguageRuns(text);
            if (runs.Count <= 1)
            {
                bool useChinese = runs.Count == 1 ? runs[0].IsChinese : ContainsChineseCharacters(text);
                ILocalSpeechSynthesisService target = useChinese ? _chineseService : _englishService;
                return target.SynthesizeAsync(text, cancellationToken);
            }

            return SynthesizeMixedAsync(text, runs, cancellationToken);
        }

        private async Task<SpeechSynthesisResult> SynthesizeMixedAsync(
            string originalText,
            IReadOnlyList<(string Segment, bool IsChinese)> runs,
            CancellationToken cancellationToken)
        {
            var stopwatch = Stopwatch.StartNew();
            var clips = new List<AudioClip>(runs.Count);
            var results = new List<SpeechSynthesisResult>(runs.Count);
            foreach ((string segment, bool isChinese) in runs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ILocalSpeechSynthesisService target = isChinese ? _chineseService : _englishService;
                SpeechSynthesisResult part = await target.SynthesizeAsync(segment, cancellationToken).ConfigureAwait(false);
                if (part?.Audio != null)
                {
                    clips.Add(part.Audio);
                    results.Add(part);
                }
            }

            if (clips.Count == 0)
                return await _englishService.SynthesizeAsync(originalText, cancellationToken).ConfigureAwait(false);

            AudioClip merged = clips.Count == 1 ? clips[0] : ConcatenatePcmClips(clips, interClipPauseMs: 110);
            stopwatch.Stop();
            string engines = string.Join(" / ", results.Select(r => r.EngineName)
                .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct());
            string reasons = string.Join(" / ", results.Where(r => r.UsedFallback)
                .Select(r => r.FallbackReason).Where(reason => !string.IsNullOrWhiteSpace(reason)).Distinct());
            return new SpeechSynthesisResult(merged, originalText, stopwatch.Elapsed,
                engines, results.Any(r => r.UsedFallback), reasons);
        }

        /// <summary>
        /// Splits mixed Chinese/English text into clean alternating runs so English phrases are
        /// spoken by the English voice and Chinese phrases by the Mandarin voice.
        /// </summary>
        public static IReadOnlyList<(string Segment, bool IsChinese)> SplitIntoLanguageRuns(string text)
        {
            var result = new List<(string Segment, bool IsChinese)>();
            if (string.IsNullOrWhiteSpace(text)) return result;

            bool hasZh = ContainsChineseCharacters(text);
            bool hasEnWord = ContainsEnglishWord(text);
            if (!hasZh || !hasEnWord)
            {
                result.Add((text.Trim(), hasZh));
                return result;
            }

            var current = new StringBuilder();
            bool? currentIsChinese = null;
            int i = 0;
            while (i < text.Length)
            {
                char ch = text[i];
                if (IsChineseChar(ch))
                {
                    if (currentIsChinese == false && current.Length > 0)
                    {
                        FlushRun(result, current, isChinese: false);
                    }
                    currentIsChinese = true;
                    current.Append(ch);
                    i++;
                }
                else if (IsAsciiLetter(ch))
                {
                    // Scan the contiguous English word (including internal apostrophe/hyphen).
                    int start = i;
                    while (i < text.Length && (IsAsciiLetter(text[i]) ||
                           ((text[i] == '\'' || text[i] == '\u2019' || text[i] == '-') && i + 1 < text.Length && IsAsciiLetter(text[i + 1]))))
                    {
                        i++;
                    }
                    string word = text.Substring(start, i - start);
                    if (currentIsChinese == true && current.Length > 0)
                    {
                        FlushRun(result, current, isChinese: true);
                    }
                    currentIsChinese = false;
                    current.Append(word);
                }
                else
                {
                    current.Append(ch);
                    i++;
                }
            }

            if (current.Length > 0)
                FlushRun(result, current, currentIsChinese ?? false);

            return result;
        }

        private static void FlushRun(List<(string Segment, bool IsChinese)> target, StringBuilder sb, bool isChinese)
        {
            string trimmed = sb.ToString().Trim();
            sb.Clear();
            if (trimmed.Length == 0) return;

            bool hasSpeakable = false;
            for (int i = 0; i < trimmed.Length; i++)
            {
                if (char.IsLetterOrDigit(trimmed[i]) || IsChineseChar(trimmed[i]))
                {
                    hasSpeakable = true;
                    break;
                }
            }
            if (!hasSpeakable) return;

            if (target.Count > 0 && target[target.Count - 1].IsChinese == isChinese)
            {
                var prev = target[target.Count - 1];
                target[target.Count - 1] = (prev.Segment + " " + trimmed, isChinese);
            }
            else
            {
                target.Add((trimmed, isChinese));
            }
        }

        private static AudioClip ConcatenatePcmClips(IReadOnlyList<AudioClip> clips, int interClipPauseMs)
        {
            int targetRate = clips[0].SampleRate;
            var allSamples = new List<short>();
            int pauseSamples = Math.Max(0, targetRate * interClipPauseMs / 1000);

            for (int c = 0; c < clips.Count; c++)
            {
                short[] mono = ExtractMonoPcm16(clips[c], out int srcRate);
                if (mono.Length == 0) continue;

                if (allSamples.Count > 0 && pauseSamples > 0)
                {
                    for (int p = 0; p < pauseSamples; p++) allSamples.Add(0);
                }

                if (srcRate == targetRate || srcRate <= 0)
                {
                    allSamples.AddRange(mono);
                }
                else
                {
                    int outLen = Math.Max(1, (int)Math.Round((double)mono.Length * targetRate / srcRate));
                    double step = (double)(mono.Length - 1) / Math.Max(1, outLen - 1);
                    for (int k = 0; k < outLen; k++)
                    {
                        double pos = k * step;
                        int idx = Math.Min(mono.Length - 1, (int)pos);
                        int next = Math.Min(mono.Length - 1, idx + 1);
                        double frac = pos - idx;
                        double val = mono[idx] * (1.0 - frac) + mono[next] * frac;
                        allSamples.Add((short)Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(val))));
                    }
                }
            }

            byte[] wave = BuildMonoPcm16Wave(allSamples, targetRate);
            TimeSpan duration = TimeSpan.FromSeconds((double)allSamples.Count / Math.Max(1, targetRate));
            return new AudioClip(wave, targetRate, 1, 16, duration);
        }

        private static short[] ExtractMonoPcm16(AudioClip clip, out int sampleRate)
        {
            sampleRate = clip.SampleRate;
            byte[] raw = clip.CopyWaveData();
            if (raw.Length < 44) return Array.Empty<short>();

            int channels = Math.Max(1, clip.Channels);
            int bitsPerSample = clip.BitsPerSample;
            int dataOffset = -1;
            int dataSize = 0;

            long pos = 12;
            while (pos + 8 <= raw.Length)
            {
                int posInt = (int)pos;
                string chunkId = Encoding.ASCII.GetString(raw, posInt, 4);
                int chunkSize = BitConverter.ToInt32(raw, posInt + 4);
                long payload = pos + 8L;
                if (chunkSize < 0 || payload + (long)chunkSize > raw.Length)
                    break;
                if (chunkId == "fmt " && chunkSize >= 16)
                {
                    int payloadInt = (int)payload;
                    channels = Math.Max(1, (int)BitConverter.ToInt16(raw, payloadInt + 2));
                    sampleRate = BitConverter.ToInt32(raw, payloadInt + 4);
                    bitsPerSample = BitConverter.ToInt16(raw, payloadInt + 14);
                }
                else if (chunkId == "data")
                {
                    dataOffset = (int)payload;
                    dataSize = chunkSize;
                    break;
                }
                long nextPos = payload + (long)chunkSize + (chunkSize & 1);
                if (nextPos <= pos || nextPos > raw.Length)
                    break;
                pos = nextPos;
            }

            if (dataOffset < 0 || dataSize <= 0 || bitsPerSample != 16)
                return Array.Empty<short>();

            int frameBytes = channels * 2;
            int frameCount = dataSize / frameBytes;
            var samples = new short[frameCount];
            for (int f = 0; f < frameCount; f++)
            {
                int sum = 0;
                int baseIdx = dataOffset + f * frameBytes;
                for (int ch = 0; ch < channels; ch++)
                    sum += BitConverter.ToInt16(raw, baseIdx + ch * 2);
                samples[f] = (short)(sum / channels);
            }
            return samples;
        }

        private static byte[] BuildMonoPcm16Wave(List<short> samples, int sampleRate)
        {
            int dataBytes = samples.Count * 2;
            using (var ms = new MemoryStream(44 + dataBytes))
            using (var bw = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataBytes);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // Mono
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataBytes);
                for (int i = 0; i < samples.Count; i++)
                    bw.Write(samples[i]);
                bw.Flush();
                return ms.ToArray();
            }
        }

        public void Dispose()
        {
            _ = DisposeAsync();
        }

        public Task DisposeAsync()
        {
            lock (_disposeLock)
            {
                if (_disposeTask != null) return _disposeTask;
                Interlocked.Exchange(ref _disposeRequested, 1);
                _disposeTask = DisposeCoreAsync();
                return _disposeTask;
            }
        }

        private async Task DisposeCoreAsync()
        {
            Exception firstError = null;
            try { await _englishService.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) { firstError = ex; }
            try { await _chineseService.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) { firstError ??= ex; }
            if (firstError != null) throw firstError;
        }

        private void ThrowIfDisposing()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(LanguageRoutingSpeechSynthesisService));
        }

        private static bool IsChineseChar(char c) =>
            (c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3400' && c <= '\u4DBF');

        private static bool IsAsciiLetter(char c) =>
            (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

        private static bool ContainsChineseCharacters(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (IsChineseChar(text[i])) return true;
            }
            return false;
        }

        private static bool ContainsEnglishWord(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (IsAsciiLetter(text[i])) return true;
            }
            return false;
        }
    }
}
