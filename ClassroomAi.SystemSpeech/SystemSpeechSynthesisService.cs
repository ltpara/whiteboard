using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using System;
using System.Collections.Generic;
using System.IO;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.SystemSpeech
{
    public sealed class SystemSpeechSynthesisService : ILocalSpeechSynthesisService
    {
        private readonly SystemSpeechSynthesisOptions _options;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly object _disposeLock = new object();
        private Task _disposeTask;
        private int _disposeRequested;

        public SystemSpeechSynthesisService(SystemSpeechSynthesisOptions options = null)
        {
            _options = options ?? new SystemSpeechSynthesisOptions();
        }

        public IReadOnlyList<LocalSpeechVoice> GetAvailableEnglishVoices()
        {
            using (var synthesizer = new SpeechSynthesizer())
            {
                var voices = new List<LocalSpeechVoice>();
                foreach (InstalledVoice installedVoice in synthesizer.GetInstalledVoices())
                {
                    if (!installedVoice.Enabled) continue;
                    VoiceInfo info = installedVoice.VoiceInfo;
                    if (!info.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase)) continue;
                    voices.Add(new LocalSpeechVoice(info.Name, info.Culture.Name,
                        info.Gender.ToString(), info.Age.ToString()));
                }
                return voices.AsReadOnly();
            }
        }

        public async Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken)
        {
            string source = (text ?? string.Empty).Trim();
            if (source.Length == 0) throw new ArgumentException("Text to synthesize cannot be empty.", nameof(text));
            if (source.Length > _options.MaximumCharacters)
                throw new ArgumentException("The text exceeds the configured local speech limit.", nameof(text));
            ThrowIfDisposed();

            await _workQueue.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposed();
                cancellationToken.ThrowIfCancellationRequested();
                return await Task.Run(() => SynthesizeCoreAsync(source, cancellationToken), CancellationToken.None)
                    .ConfigureAwait(false);
            }
            finally
            {
                _workQueue.Release();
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
            // SynthesizeAsync holds the queue until the SAPI synthesizer and stream are disposed.
            await _workQueue.WaitAsync().ConfigureAwait(false);
            _workQueue.Release();
        }

        private async Task<SpeechSynthesisResult> SynthesizeCoreAsync(string text,
            CancellationToken cancellationToken)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            using (var synthesizer = new SpeechSynthesizer())
            using (var output = new MemoryStream())
            {
                int effectiveRate = _options.Rate;
                if (_options.SpeedProvider != null)
                {
                    try { effectiveRate = SystemSpeechSynthesisOptions.MapSpeedToSapiRate(_options.SpeedProvider()); }
                    catch { effectiveRate = _options.Rate; }
                }
                synthesizer.Rate = effectiveRate;

                PromptBuilder mixedPrompt = TryBuildMixedLanguagePrompt(synthesizer, text);
                if (mixedPrompt == null)
                    SelectVoiceForText(synthesizer, text);

                synthesizer.SetOutputToWaveStream(output);
                var completed = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
                EventHandler<SpeakCompletedEventArgs> handler = (sender, args) =>
                {
                    if (args.Cancelled)
                        completed.TrySetCanceled();
                    else
                        completed.TrySetResult(args.Error);
                };
                synthesizer.SpeakCompleted += handler;

                object cancelGate = new object();
                bool speakStarted = false;
                bool canceled = false;

                try
                {
                    using (cancellationToken.Register(() =>
                    {
                        bool shouldCancelNow;
                        lock (cancelGate)
                        {
                            canceled = true;
                            shouldCancelNow = speakStarted;
                        }
                        if (shouldCancelNow)
                        {
                            try { synthesizer.SpeakAsyncCancelAll(); }
                            catch (ObjectDisposedException) { }
                        }
                    }))
                    {
                        bool canceledDuringStart;
                        lock (cancelGate)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (canceled)
                                throw new OperationCanceledException(cancellationToken);

                            if (mixedPrompt != null)
                                synthesizer.SpeakAsync(mixedPrompt);
                            else
                                synthesizer.SpeakAsync(text);
                            speakStarted = true;
                            canceledDuringStart = canceled || cancellationToken.IsCancellationRequested;
                        }

                        if (canceledDuringStart)
                        {
                            try { synthesizer.SpeakAsyncCancelAll(); }
                            catch (ObjectDisposedException) { }
                        }

                        Exception error = await completed.Task.ConfigureAwait(false);
                        cancellationToken.ThrowIfCancellationRequested();
                        if (error != null)
                            throw new SpeechSynthesisUnavailableException("The selected Windows voice could not synthesize the reply.", error);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception) when (!(exception is SpeechSynthesisUnavailableException))
                {
                    throw new SpeechSynthesisUnavailableException("The Windows English speech voice is unavailable.", exception);
                }
                finally
                {
                    synthesizer.SpeakCompleted -= handler;
                    synthesizer.SetOutputToNull();
                }

                cancellationToken.ThrowIfCancellationRequested();
                byte[] wave = output.ToArray();
                WaveFormatInfo format = WaveFormatInfo.Read(wave);
                var audio = new AudioClip(wave, format.SampleRate, format.Channels, format.BitsPerSample,
                    TimeSpan.FromSeconds((double)format.DataLength /
                        (format.SampleRate * format.Channels * format.BitsPerSample / 8.0)));
                stopwatch.Stop();
                return new SpeechSynthesisResult(audio, text, stopwatch.Elapsed, "Windows 系统语音");
            }
        }

        private PromptBuilder TryBuildMixedLanguagePrompt(SpeechSynthesizer synthesizer, string text)
        {
            IReadOnlyList<(string Segment, bool IsChinese)> runs =
                LanguageRoutingSpeechSynthesisService.SplitIntoLanguageRuns(text);
            if (runs.Count <= 1) return null;

            string zhVoice = FindInstalledVoiceName(synthesizer, "zh", "zh-CN");
            string enVoice = ResolveEnglishVoiceName(synthesizer);
            if (string.IsNullOrEmpty(zhVoice) || string.IsNullOrEmpty(enVoice))
                return null;

            var builder = new PromptBuilder();
            for (int i = 0; i < runs.Count; i++)
            {
                if (i > 0)
                    builder.AppendBreak(TimeSpan.FromMilliseconds(110));
                builder.StartVoice(runs[i].IsChinese ? zhVoice : enVoice);
                builder.AppendText(runs[i].Segment);
                builder.EndVoice();
            }
            return builder;
        }

        private static string FindInstalledVoiceName(SpeechSynthesizer synthesizer, string culturePrefix, string preferredCulture)
        {
            string fallback = null;
            foreach (InstalledVoice installedVoice in synthesizer.GetInstalledVoices())
            {
                if (!installedVoice.Enabled ||
                    !installedVoice.VoiceInfo.Culture.Name.StartsWith(culturePrefix, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.Equals(installedVoice.VoiceInfo.Culture.Name, preferredCulture, StringComparison.OrdinalIgnoreCase))
                    return installedVoice.VoiceInfo.Name;
                if (fallback == null)
                    fallback = installedVoice.VoiceInfo.Name;
            }
            return fallback;
        }

        private string ResolveEnglishVoiceName(SpeechSynthesizer synthesizer)
        {
            if (!string.IsNullOrWhiteSpace(_options.VoiceName))
            {
                foreach (InstalledVoice installedVoice in synthesizer.GetInstalledVoices())
                {
                    if (installedVoice.Enabled &&
                        string.Equals(installedVoice.VoiceInfo.Name, _options.VoiceName, StringComparison.OrdinalIgnoreCase) &&
                        installedVoice.VoiceInfo.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                        return installedVoice.VoiceInfo.Name;
                }
            }
            return FindInstalledVoiceName(synthesizer, "en", "en-US");
        }

        private void SelectVoiceForText(SpeechSynthesizer synthesizer, string text)
        {
            if (ContainsChineseCharacters(text))
            {
                InstalledVoice chineseVoice = null;
                foreach (InstalledVoice installedVoice in synthesizer.GetInstalledVoices())
                {
                    if (!installedVoice.Enabled ||
                        !installedVoice.VoiceInfo.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                        continue;
                    chineseVoice = installedVoice;
                    if (string.Equals(installedVoice.VoiceInfo.Culture.Name, "zh-CN", StringComparison.OrdinalIgnoreCase))
                        break;
                }
                if (chineseVoice != null)
                {
                    synthesizer.SelectVoice(chineseVoice.VoiceInfo.Name);
                    return;
                }
            }
            SelectEnglishVoice(synthesizer);
        }

        private static bool ContainsChineseCharacters(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3400' && c <= '\u4DBF'))
                    return true;
            }
            return false;
        }

        private void SelectEnglishVoice(SpeechSynthesizer synthesizer)
        {
            if (!string.IsNullOrWhiteSpace(_options.VoiceName))
            {
                foreach (InstalledVoice installedVoice in synthesizer.GetInstalledVoices())
                {
                    if (!installedVoice.Enabled || !string.Equals(installedVoice.VoiceInfo.Name,
                        _options.VoiceName, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!installedVoice.VoiceInfo.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                        throw new SpeechSynthesisUnavailableException("The selected Windows voice is not an English voice.");
                    synthesizer.SelectVoice(installedVoice.VoiceInfo.Name);
                    return;
                }
                throw new SpeechSynthesisUnavailableException("The selected Windows English voice is not installed.");
            }

            InstalledVoice englishVoice = null;
            foreach (InstalledVoice installedVoice in synthesizer.GetInstalledVoices())
            {
                if (!installedVoice.Enabled ||
                    !installedVoice.VoiceInfo.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                    continue;
                englishVoice = installedVoice;
                if (string.Equals(installedVoice.VoiceInfo.Culture.Name, "en-US", StringComparison.OrdinalIgnoreCase))
                    break;
            }

            if (englishVoice == null)
                throw new SpeechSynthesisUnavailableException("Windows has no installed English speech voice. Captions remain available.");
            synthesizer.SelectVoice(englishVoice.VoiceInfo.Name);
        }

        private void ThrowIfDisposed()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(SystemSpeechSynthesisService));
        }

        private sealed class WaveFormatInfo
        {
            public int SampleRate { get; private set; }
            public int Channels { get; private set; }
            public int BitsPerSample { get; private set; }
            public int DataLength { get; private set; }

            public static WaveFormatInfo Read(byte[] wave)
            {
                if (wave == null || wave.Length < 44 || !IsChunk(wave, 0, "RIFF") || !IsChunk(wave, 8, "WAVE"))
                    throw new InvalidDataException("Windows speech synthesis returned an invalid WAV file.");

                int sampleRate = 0;
                int channels = 0;
                int bitsPerSample = 0;
                int dataLength = 0;
                int offset = 12;
                while (offset + 8 <= wave.Length)
                {
                    int chunkLength = ReadInt32(wave, offset + 4);
                    if (chunkLength < 0 || offset + 8L + chunkLength > wave.Length)
                        throw new InvalidDataException("Windows speech synthesis returned an invalid WAV chunk.");
                    if (IsChunk(wave, offset, "fmt ") && chunkLength >= 16)
                    {
                        if (ReadInt16(wave, offset + 8) != 1)
                            throw new InvalidDataException("The Windows speech voice returned unsupported audio encoding.");
                        channels = ReadInt16(wave, offset + 10);
                        sampleRate = ReadInt32(wave, offset + 12);
                        bitsPerSample = ReadInt16(wave, offset + 22);
                    }
                    else if (IsChunk(wave, offset, "data"))
                    {
                        dataLength = chunkLength;
                    }
                    offset += 8 + chunkLength + (chunkLength & 1);
                }

                if (sampleRate <= 0 || channels <= 0 || bitsPerSample <= 0 || dataLength <= 0)
                    throw new InvalidDataException("Windows speech synthesis returned incomplete WAV metadata.");
                return new WaveFormatInfo
                {
                    SampleRate = sampleRate,
                    Channels = channels,
                    BitsPerSample = bitsPerSample,
                    DataLength = dataLength
                };
            }

            private static bool IsChunk(byte[] data, int offset, string name)
            {
                return offset >= 0 && offset + 4 <= data.Length && data[offset] == name[0] &&
                    data[offset + 1] == name[1] && data[offset + 2] == name[2] && data[offset + 3] == name[3];
            }

            private static int ReadInt32(byte[] data, int offset)
            {
                return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
            }

            private static int ReadInt16(byte[] data, int offset)
            {
                return data[offset] | (data[offset + 1] << 8);
            }
        }
    }
}
