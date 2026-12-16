using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Resources;
using ClassroomAi.Core.Translation;
using SherpaOnnx;
using Vosk;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;

namespace ClassroomAi.Sherpa
{
    public sealed class VoskSpeechRecognitionService : ISpeechRecognitionService
    {
        private readonly VoskSpeechRecognitionOptions _options;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly object _disposeLock = new object();
        private Model _chineseModel;
        private Model _englishModel;
        private Task _disposeTask;
        private int _disposeRequested;

        public VoskSpeechRecognitionService(VoskSpeechRecognitionOptions options)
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
            float[] conditioned = AudioSignalPreprocessor.NormalizeForRecognition(rawSamples, request.Audio.SampleRate);
            byte[] samples = AudioSignalPreprocessor.FloatToPcm16Bytes(conditioned);
            cancellationToken.ThrowIfCancellationRequested();
            var stopwatch = Stopwatch.StartNew();
            string text;
            SpeechLanguage detectedLanguage;

            if (request.Language == SpeechLanguage.Chinese)
            {
                text = AudioSignalPreprocessor.CleanChineseSpacing(
                    Decode(GetOrCreateChineseRecognizer(), request.Audio.SampleRate, samples, cancellationToken));
                detectedLanguage = SpeechLanguage.Chinese;
            }
            else if (request.Language == SpeechLanguage.English)
            {
                text = Decode(GetOrCreateEnglishRecognizer(), request.Audio.SampleRate, samples, cancellationToken);
                detectedLanguage = SpeechLanguage.English;
            }
            else
            {
                string chineseText = AudioSignalPreprocessor.CleanChineseSpacing(
                    Decode(GetOrCreateChineseRecognizer(), request.Audio.SampleRate, samples, cancellationToken));
                cancellationToken.ThrowIfCancellationRequested();
                string englishText = Decode(GetOrCreateEnglishRecognizer(), request.Audio.SampleRate, samples, cancellationToken);
                (text, detectedLanguage) = SelectAutomaticResult(chineseText, englishText);
            }

            stopwatch.Stop();
            IEnumerable<ClassroomAi.Core.Speech.SpeechSegment> segments = string.IsNullOrWhiteSpace(text)
                ? Enumerable.Empty<ClassroomAi.Core.Speech.SpeechSegment>()
                : new[] { new ClassroomAi.Core.Speech.SpeechSegment(TimeSpan.Zero, request.Audio.Duration, text) };
            return new SpeechRecognitionResult(request, text, detectedLanguage, segments, stopwatch.Elapsed);
        }

        private string Decode(Model model, int sampleRate, byte[] samples,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (var recognizer = new VoskRecognizer(model, sampleRate))
            {
                // Drain each endpoint so a pause doesn't lose the preceding sentence.
                var parts = new List<string>();
                var block = new byte[sampleRate / 5 * sizeof(short)];
                for (int offset = 0; offset < samples.Length; offset += block.Length)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int length = Math.Min(block.Length, samples.Length - offset);
                    Buffer.BlockCopy(samples, offset, block, 0, length);
                    if (recognizer.AcceptWaveform(block, length))
                        parts.Add(ParseVoskText(recognizer.Result()));
                }
                cancellationToken.ThrowIfCancellationRequested();
                parts.Add(ParseVoskText(recognizer.FinalResult()));
                return string.Join(" ", parts.Where(part => part.Length > 0));
            }
        }

        private Model GetOrCreateChineseRecognizer()
        {
            if (_chineseModel != null) return _chineseModel;
            _chineseModel = CreateRecognizer(_options.ChineseModelDirectory);
            return _chineseModel;
        }

        private Model GetOrCreateEnglishRecognizer()
        {
            if (_englishModel != null) return _englishModel;
            _englishModel = CreateRecognizer(_options.EnglishModelDirectory);
            return _englishModel;
        }

        private static Model CreateRecognizer(string modelDirectory)
        {
            ModelFileManifestValidator.ValidateDirectory(modelDirectory);
            if (!Directory.Exists(modelDirectory) ||
                !File.Exists(Path.Combine(modelDirectory, "am", "final.mdl")) ||
                !File.Exists(Path.Combine(modelDirectory, "conf", "model.conf")))
                throw new FileNotFoundException("A Vosk offline speech model is incomplete. Install both language model packs.");

            return new Model(modelDirectory);
        }

        private static string ParseVoskText(string result)
        {
            if (string.IsNullOrWhiteSpace(result)) return string.Empty;
            try
            {
                using (JsonDocument document = JsonDocument.Parse(result))
                {
                    JsonElement text;
                    if (document.RootElement.TryGetProperty("text", out text))
                        return (text.GetString() ?? string.Empty).Trim();
                }
            }
            catch (JsonException)
            {
            }
            return string.Empty;
        }

        private static (string Text, SpeechLanguage Language) SelectAutomaticResult(
            string chineseText, string englishText)
        {
            TranslationDirection chineseDirection = LanguageDirectionDetector.Detect(chineseText);
            TranslationDirection englishDirection = LanguageDirectionDetector.Detect(englishText);
            bool chineseMatched = chineseDirection == TranslationDirection.ChineseToEnglish;
            bool englishMatched = englishDirection == TranslationDirection.EnglishToChinese;
            if (chineseMatched && !englishMatched) return (chineseText, SpeechLanguage.Chinese);
            if (englishMatched && !chineseMatched) return (englishText, SpeechLanguage.English);
            if (string.IsNullOrWhiteSpace(chineseText)) return (englishText, SpeechLanguage.English);
            if (string.IsNullOrWhiteSpace(englishText)) return (chineseText, SpeechLanguage.Chinese);

            int chineseWeightedScore = CountChineseLetters(chineseText) * 4;
            int englishLetterCount = CountLatinLetters(englishText);
            return chineseWeightedScore >= englishLetterCount
                ? (chineseText, SpeechLanguage.Chinese)
                : (englishText, SpeechLanguage.English);
        }

        private static int CountChineseLetters(string text)
        {
            int count = 0;
            foreach (char character in text)
                if (character >= 0x3400 && character <= 0x9FFF) count++;
            return count;
        }

        private static int CountLatinLetters(string text)
        {
            int count = 0;
            foreach (char character in text)
                if ((character >= 'a' && character <= 'z') || (character >= 'A' && character <= 'Z')) count++;
            return count;
        }

        private async Task DisposeCoreAsync()
        {
            await _workQueue.WaitAsync().ConfigureAwait(false);
            try
            {
                _chineseModel?.Dispose();
                _englishModel?.Dispose();
                _chineseModel = null;
                _englishModel = null;
            }
            finally
            {
                _workQueue.Release();
            }
        }

        private void ThrowIfDisposing()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(VoskSpeechRecognitionService));
        }
    }
}
