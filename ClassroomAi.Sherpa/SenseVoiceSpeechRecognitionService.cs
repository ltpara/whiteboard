using ClassroomAi.Core.Resources;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using SherpaOnnx;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Sherpa
{
    /// <summary>
    /// Offline bilingual (Chinese/English/mixed) speech recognition backed by Sherpa-ONNX SenseVoiceSmall
    /// with built-in punctuation, ITN, and automatic gain preprocessing.
    /// </summary>
    public sealed class SenseVoiceSpeechRecognitionService : ISpeechRecognitionService
    {
        private static readonly Regex ControlTagPattern = new Regex(@"<\|([^|]+)\|>", RegexOptions.Compiled);

        private readonly SenseVoiceSpeechRecognitionOptions _options;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly object _disposeLock = new object();
        private OfflineRecognizer _recognizer;
        private string _loadedLanguage;
        private Task _disposeTask;
        private int _disposeRequested;

        public SenseVoiceSpeechRecognitionService(SenseVoiceSpeechRecognitionOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public async Task<SpeechRecognitionResult> TranscribeAsync(
            SpeechRecognitionRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ThrowIfDisposing();
            await _workQueue.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposing();
                cancellationToken.ThrowIfCancellationRequested();
                return await Task.Run(() => TranscribeCore(request, cancellationToken), CancellationToken.None)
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

        private SpeechRecognitionResult TranscribeCore(
            SpeechRecognitionRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            float[] rawSamples = WaveFileCodec.ReadMonoPcm16(request.Audio);
            cancellationToken.ThrowIfCancellationRequested();
            float[] samples = AudioSignalPreprocessor.NormalizeForRecognition(rawSamples, request.Audio.SampleRate);

            string targetLanguage = MapLanguage(request.Language);
            OfflineRecognizer recognizer = GetOrCreateRecognizer(targetLanguage);
            var stopwatch = Stopwatch.StartNew();

            IReadOnlyList<(int Offset, int Length)> chunks =
                AudioSignalPreprocessor.SplitLongAudio(samples, request.Audio.SampleRate);
            var segments = new List<ClassroomAi.Core.Speech.SpeechSegment>(chunks.Count);
            var rawParts = new List<string>(chunks.Count);
            SpeechLanguage? tagLanguage = null;

            foreach ((int offset, int length) in chunks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                float[] chunkSamples;
                if (offset == 0 && length == samples.Length)
                {
                    chunkSamples = samples;
                }
                else
                {
                    chunkSamples = new float[length];
                    Array.Copy(samples, offset, chunkSamples, 0, length);
                }

                string rawText;
                using (OfflineStream stream = recognizer.CreateStream())
                {
                    stream.AcceptWaveform(request.Audio.SampleRate, chunkSamples);
                    recognizer.Decode(stream);
                    rawText = stream.Result?.Text ?? string.Empty;
                }

                if (tagLanguage == null)
                    tagLanguage = ExtractLanguageTag(rawText);

                string cleaned = CleanSenseVoiceText(rawText);
                if (cleaned.Length == 0) continue;

                rawParts.Add(cleaned);
                TimeSpan start = TimeSpan.FromSeconds((double)offset / request.Audio.SampleRate);
                TimeSpan end = TimeSpan.FromSeconds((double)(offset + length) / request.Audio.SampleRate);
                segments.Add(new ClassroomAi.Core.Speech.SpeechSegment(start, end, cleaned));
            }

            string combined = JoinRecognizedParts(rawParts);
            SpeechLanguage detectedLanguage = ResolveDetectedLanguage(request.Language, tagLanguage, combined);
            stopwatch.Stop();

            return new SpeechRecognitionResult(request, combined, detectedLanguage, segments, stopwatch.Elapsed);
        }

        private OfflineRecognizer GetOrCreateRecognizer(string language)
        {
            if (_recognizer != null && string.Equals(_loadedLanguage, language, StringComparison.Ordinal))
                return _recognizer;

            ModelFileManifestValidator.ValidateDirectory(_options.ModelDirectory);
            string modelPath = SenseVoiceSpeechRecognitionOptions.ResolveModelFile(_options.ModelDirectory);
            string tokensPath = Path.Combine(_options.ModelDirectory, "tokens.txt");
            if (modelPath == null || !File.Exists(tokensPath))
                throw new FileNotFoundException(
                    "The SenseVoice offline speech model is incomplete. Install the SenseVoice ASR model pack.",
                    modelPath ?? _options.ModelDirectory);

            var config = new OfflineRecognizerConfig();
            config.FeatConfig.SampleRate = 16000;
            config.FeatConfig.FeatureDim = 80;
            config.ModelConfig.SenseVoice.Model = modelPath;
            config.ModelConfig.SenseVoice.Language = language;
            config.ModelConfig.SenseVoice.UseInverseTextNormalization = _options.UseInverseTextNormalization ? 1 : 0;
            config.ModelConfig.Tokens = tokensPath;
            config.ModelConfig.NumThreads = _options.NumberOfThreads;
            config.ModelConfig.Provider = "cpu";
            config.ModelConfig.Debug = 0;
            config.DecodingMethod = "greedy_search";

            OfflineRecognizer created = new OfflineRecognizer(config);
            _recognizer?.Dispose();
            _recognizer = created;
            _loadedLanguage = language;
            return _recognizer;
        }

        private static string MapLanguage(SpeechLanguage language)
        {
            switch (language)
            {
                case SpeechLanguage.Chinese:
                    return "zh";
                case SpeechLanguage.English:
                    return "en";
                default:
                    return "auto";
            }
        }

        private static SpeechLanguage? ExtractLanguageTag(string rawText)
        {
            if (string.IsNullOrEmpty(rawText)) return null;
            foreach (Match match in ControlTagPattern.Matches(rawText))
            {
                string tag = match.Groups[1].Value;
                if (string.Equals(tag, "zh", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tag, "yue", StringComparison.OrdinalIgnoreCase))
                    return SpeechLanguage.Chinese;
                if (string.Equals(tag, "en", StringComparison.OrdinalIgnoreCase))
                    return SpeechLanguage.English;
            }
            return null;
        }

        private static string CleanSenseVoiceText(string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return string.Empty;
            string withoutTags = ControlTagPattern.Replace(rawText, string.Empty);
            return AudioSignalPreprocessor.CleanChineseSpacing(withoutTags);
        }

        private static string JoinRecognizedParts(IReadOnlyList<string> parts)
        {
            if (parts.Count == 0) return string.Empty;
            if (parts.Count == 1) return parts[0];
            string joined = string.Join(" ", parts);
            return AudioSignalPreprocessor.CleanChineseSpacing(joined);
        }

        private static SpeechLanguage ResolveDetectedLanguage(
            SpeechLanguage requested, SpeechLanguage? tagLanguage, string text)
        {
            if (requested == SpeechLanguage.Chinese) return SpeechLanguage.Chinese;
            if (requested == SpeechLanguage.English) return SpeechLanguage.English;

            if (!string.IsNullOrWhiteSpace(text))
            {
                TranslationDirection direction = LanguageDirectionDetector.Detect(text);
                if (direction == TranslationDirection.ChineseToEnglish) return SpeechLanguage.Chinese;
                if (direction == TranslationDirection.EnglishToChinese) return SpeechLanguage.English;
            }

            return tagLanguage ?? SpeechLanguage.Auto;
        }

        private async Task DisposeCoreAsync()
        {
            await _workQueue.WaitAsync().ConfigureAwait(false);
            try
            {
                _recognizer?.Dispose();
                _recognizer = null;
                _loadedLanguage = null;
            }
            finally
            {
                _workQueue.Release();
            }
        }

        private void ThrowIfDisposing()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(SenseVoiceSpeechRecognitionService));
        }
    }
}
