using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Resources;
using ClassroomAi.Core.Speech;
using SherpaOnnx;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Sherpa
{
    public sealed class OfflineSpeechSynthesisService : ILocalSpeechSynthesisService, ISpeechSynthesisWarmup
    {
        private static readonly Regex MarkdownDecorationRegex = new Regex(@"[*_`~#]+", RegexOptions.Compiled);
        private static readonly Regex WhitespaceRegex = new Regex(@"\s+", RegexOptions.Compiled);

        private readonly OfflineSpeechSynthesisOptions _options;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly object _disposeLock = new object();
        private OfflineTts _tts;
        private KokoroEnglishPhonemizer _kokoroPhonemizer;
        private Task _disposeTask;
        private int _disposeRequested;
        private bool _warmupCompleted;

        public OfflineSpeechSynthesisService(OfflineSpeechSynthesisOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public async Task WarmUpAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposing();
            await _workQueue.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposing();
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Run(() =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    OfflineTts tts = GetOrCreateTts();
                    if (_warmupCompleted) return;
                    string sample = _options.Language.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
                        ? "你好。" : "Hello.";
                    OfflineTtsGeneratedAudio generated = GenerateAudio(tts, sample, ResolveSpeakerId(tts, sample), ResolveSpeed());
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (generated == null || generated.SampleRate <= 0 || generated.NumSamples <= 0)
                            throw new InvalidOperationException("The offline speech synthesis warm-up returned no audio.");
                    }
                    finally { generated?.Dispose(); }
                    _warmupCompleted = true;
                }, CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                _workQueue.Release();
            }
        }

        public async Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken)
        {
            string source = SanitizeForSpeech(text);
            if (source.Length == 0) throw new ArgumentException("Text to synthesize cannot be empty.", nameof(text));
            if (source.Length > _options.MaximumCharacters)
                source = source.Substring(0, _options.MaximumCharacters);
            ThrowIfDisposing();

            await _workQueue.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposing();
                cancellationToken.ThrowIfCancellationRequested();
                return await Task.Run(() => SynthesizeCore(source, cancellationToken), CancellationToken.None)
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

        private SpeechSynthesisResult SynthesizeCore(string text, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            OfflineTts tts = GetOrCreateTts();
            int speakerId = ResolveSpeakerId(tts, text);
            float speed = ResolveSpeed();

            var stopwatch = Stopwatch.StartNew();
            OfflineTtsGeneratedAudio generated = GenerateAudio(tts, text, speakerId, speed);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (generated == null || generated.SampleRate <= 0 || generated.NumSamples <= 0)
                    throw new InvalidOperationException("The offline speech synthesis engine returned no audio samples.");
                byte[] wave = WaveFileCodec.WriteMonoPcm16(generated.Samples, generated.SampleRate);
                var audio = new AudioClip(wave, generated.SampleRate, 1, 16,
                    TimeSpan.FromSeconds((double)generated.NumSamples / generated.SampleRate));
                stopwatch.Stop();
                return new SpeechSynthesisResult(audio, text, stopwatch.Elapsed, ResolveModelKind().ToString());
            }
            finally
            {
                generated?.Dispose();
            }
        }

        private OfflineTtsGeneratedAudio GenerateAudio(OfflineTts tts, string text, int speakerId, float speed)
        {
            if (_kokoroPhonemizer != null)
            {
                bool isBritish = KokoroEnglishPhonemizer.IsBritishSpeaker(speakerId);
                int[][] phonemeCodepoints = _kokoroPhonemizer.PhonemizeToCodepoints(text, isBritish);
                if (phonemeCodepoints.Length > 0)
                {
                    var genConfig = new OfflineTtsGenerationConfig
                    {
                        Sid = speakerId,
                        Speed = ResolveEffectiveKokoroSpeed(speed, phonemeCodepoints),
                        SilenceScale = ResolveSilenceScale(),
                        PhonemeCodepoints = phonemeCodepoints
                    };
                    return tts.GenerateWithConfig(string.Empty, genConfig, null);
                }
            }

            return tts.GenerateWithConfig(text, new OfflineTtsGenerationConfig
            {
                Sid = speakerId,
                Speed = speed,
                SilenceScale = ResolveSilenceScale()
            }, null);
        }

        internal static float ResolveEffectiveKokoroSpeed(float requestedSpeed, int[][] phonemeCodepoints)
        {
            if (phonemeCodepoints != null &&
                phonemeCodepoints.Length == 1 &&
                phonemeCodepoints[0] != null &&
                phonemeCodepoints[0].Length > 0 &&
                phonemeCodepoints[0].Length <= 8)
            {
                // Kokoro v1.0 stretches its leading pad frame on ultra-short isolated utterances
                // (e.g. "thing", "think", "three", "book", "cat") at slow speed (< 0.95), causing
                // the vocoder to hallucinate a phantom leading vowel/article ("a", "I", "the").
                return Math.Max(requestedSpeed, 0.95f);
            }
            return requestedSpeed;
        }

        private int ResolveSpeakerId(OfflineTts tts, string text)
        {
            int count = tts.NumSpeakers;
            if (_kokoroPhonemizer != null &&
                _kokoroPhonemizer.HasChineseLexicon &&
                KokoroEnglishPhonemizer.ContainsChineseCharacters(text))
            {
                int zhSpeaker = _options.ChineseSpeakerIdProvider != null
                    ? _options.ChineseSpeakerIdProvider()
                    : KokoroEnglishPhonemizer.DefaultChineseSpeakerId;
                if (zhSpeaker < 0 || (count > 0 && zhSpeaker >= count))
                    zhSpeaker = KokoroEnglishPhonemizer.DefaultChineseSpeakerId;
                if (count <= 0 || zhSpeaker < count)
                    return zhSpeaker;
            }

            int requested = _options.SpeakerIdProvider != null ? _options.SpeakerIdProvider() : _options.SpeakerId;
            if (requested < 0) requested = 0;
            if (count > 0 && requested >= count) requested = 0;
            return requested;
        }

        private float ResolveSpeed()
        {
            float requested = _options.SpeedProvider != null ? _options.SpeedProvider() : _options.Speed;
            if (float.IsNaN(requested) || float.IsInfinity(requested)) return 1.0f;
            return Math.Max(0.6f, Math.Min(1.6f, requested));
        }

        private float ResolveSilenceScale()
        {
            float requested = _options.SilenceScaleProvider != null
                ? _options.SilenceScaleProvider() : _options.SilenceScale;
            if (float.IsNaN(requested) || float.IsInfinity(requested)) return _options.SilenceScale;
            return Math.Max(0.1f, Math.Min(2.0f, requested));
        }

        private OfflineTtsModelKind ResolveModelKind() => _options.ModelKind == OfflineTtsModelKind.Auto
            ? OfflineSpeechSynthesisOptions.DetectModelKind(_options.ModelDirectory) : _options.ModelKind;

        private OfflineTts GetOrCreateTts()
        {
            if (_tts != null) return _tts;
            ModelFileManifestValidator.ValidateDirectory(_options.ModelDirectory);

            string modelPath = ResolveSafePath(_options.ModelFileName);
            string tokensPath = ResolveSafePath(_options.TokensFileName);
            string dataDirectory = string.IsNullOrWhiteSpace(_options.DataDirectoryName)
                ? string.Empty
                : ResolveSafePath(_options.DataDirectoryName);
            string dictDirectory = string.IsNullOrWhiteSpace(_options.DictDirectoryName)
                ? string.Empty
                : ResolveSafePath(_options.DictDirectoryName);
            string lexiconPaths = ResolveLexiconPaths(_options.LexiconFileName);

            OfflineTtsModelKind kind = ResolveModelKind();

            if (!File.Exists(modelPath) || !File.Exists(tokensPath) ||
                (kind != OfflineTtsModelKind.Kokoro && !string.IsNullOrWhiteSpace(dataDirectory) && !Directory.Exists(dataDirectory)))
                throw new FileNotFoundException("The offline English speech package is incomplete. Install the matching speech model pack.");

            var config = new OfflineTtsConfig();
            config.Model.NumThreads = _options.NumberOfThreads;
            config.Model.Provider = "cpu";
            config.Model.Debug = 0;
            config.SilenceScale = _options.SilenceScale;

            KokoroEnglishPhonemizer phonemizer = null;
            if (kind == OfflineTtsModelKind.Kokoro)
            {
                string voicesName = string.IsNullOrWhiteSpace(_options.VoicesFileName)
                    ? "voices.bin"
                    : _options.VoicesFileName;
                string voicesPath = ResolveSafePath(voicesName);
                if (!File.Exists(voicesPath))
                    throw new FileNotFoundException("The Kokoro TTS package is missing voices.bin.", voicesPath);

                config.Model.Kokoro.Model = modelPath;
                config.Model.Kokoro.Voices = voicesPath;
                config.Model.Kokoro.Tokens = tokensPath;
                config.Model.Kokoro.Lexicon = lexiconPaths;
                config.Model.Kokoro.DictDir = dictDirectory;
                config.Model.Kokoro.LengthScale = 1.0f;

                string usLex = ResolveOptionalExistingPath("lexicon-us-en.txt");
                string gbLex = ResolveOptionalExistingPath("lexicon-gb-en.txt");
                string zhLex = ResolveOptionalExistingPath("lexicon-zh.txt");
                if (usLex != null || gbLex != null || zhLex != null)
                    phonemizer = new KokoroEnglishPhonemizer(tokensPath, usLex, gbLex, zhLex);
            }
            else if (kind == OfflineTtsModelKind.Kitten)
            {
                string voicesName = string.IsNullOrWhiteSpace(_options.VoicesFileName)
                    ? "voices.bin"
                    : _options.VoicesFileName;
                string voicesPath = ResolveSafePath(voicesName);
                if (!File.Exists(voicesPath))
                    throw new FileNotFoundException("The Kitten TTS package is missing voices.bin.", voicesPath);

                config.Model.Kitten.Model = modelPath;
                config.Model.Kitten.Voices = voicesPath;
                config.Model.Kitten.Tokens = tokensPath;
                config.Model.Kitten.DataDir = dataDirectory;
                config.Model.Kitten.Lexicon = lexiconPaths;
                config.Model.Kitten.LengthScale = 1.0f;
            }
            else
            {
                config.Model.Vits.Model = modelPath;
                config.Model.Vits.Tokens = tokensPath;
                config.Model.Vits.DataDir = dataDirectory;
                config.Model.Vits.Lexicon = lexiconPaths;
                config.Model.Vits.DictDir = dictDirectory;
            }

            OfflineTts created = new OfflineTts(config);
            if (created.SampleRate <= 0)
            {
                created.Dispose();
                throw new InvalidOperationException("The offline speech synthesis engine failed to initialize.");
            }

            _kokoroPhonemizer = phonemizer;
            _tts = created;
            return _tts;
        }

        private string ResolveSafePath(string relativeName)
        {
            string root = _options.ModelDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(_options.ModelDirectory,
                relativeName.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new ModelResourceException("The speech synthesis model path resolves outside the model directory.");
            return full;
        }

        private string ResolveOptionalExistingPath(string relativeName)
        {
            if (string.IsNullOrWhiteSpace(relativeName)) return null;
            string full = ResolveSafePath(relativeName);
            return File.Exists(full) ? full : null;
        }

        private string ResolveLexiconPaths(string rawLexicons)
        {
            if (string.IsNullOrWhiteSpace(rawLexicons)) return string.Empty;
            var resolved = new List<string>();
            foreach (string part in rawLexicons.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = part.Trim();
                if (trimmed.Length == 0) continue;
                string full = ResolveSafePath(trimmed);
                if (File.Exists(full))
                    resolved.Add(full);
            }
            return string.Join(",", resolved);
        }

        private static string SanitizeForSpeech(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            string cleaned = MarkdownDecorationRegex.Replace(text, string.Empty);
            cleaned = WhitespaceRegex.Replace(cleaned, " ").Trim();
            return cleaned;
        }

        private async Task DisposeCoreAsync()
        {
            await _workQueue.WaitAsync().ConfigureAwait(false);
            try
            {
                _tts?.Dispose();
                _tts = null;
                _kokoroPhonemizer = null;
            }
            finally
            {
                _workQueue.Release();
            }
        }

        private void ThrowIfDisposing()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(OfflineSpeechSynthesisService));
        }
    }
}
