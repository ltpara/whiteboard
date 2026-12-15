using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Resources;
using ClassroomAi.Core.Speech;
using SherpaOnnx;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Sherpa
{
    public sealed class OfflineSpeechSynthesisService : ILocalSpeechSynthesisService
    {
        private readonly OfflineSpeechSynthesisOptions _options;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly object _disposeLock = new object();
        private OfflineTts _tts;
        private Task _disposeTask;
        private int _disposeRequested;

        public OfflineSpeechSynthesisService(OfflineSpeechSynthesisOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public async Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken)
        {
            string source = (text ?? string.Empty).Trim();
            if (source.Length == 0) throw new ArgumentException("Text to synthesize cannot be empty.", nameof(text));
            if (source.Length > _options.MaximumCharacters)
                throw new ArgumentException("The text exceeds the configured offline speech synthesis limit.", nameof(text));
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
            var stopwatch = Stopwatch.StartNew();
            OfflineTtsGeneratedAudio generated = tts.Generate(text, _options.Speed, _options.SpeakerId);
            cancellationToken.ThrowIfCancellationRequested();
            byte[] wave = WaveFileCodec.WriteMonoPcm16(generated.Samples, generated.SampleRate);
            var audio = new AudioClip(wave, generated.SampleRate, 1, 16,
                TimeSpan.FromSeconds((double)generated.NumSamples / generated.SampleRate));
            stopwatch.Stop();
            return new SpeechSynthesisResult(audio, text, stopwatch.Elapsed);
        }

        private OfflineTts GetOrCreateTts()
        {
            if (_tts != null) return _tts;
            ModelFileManifestValidator.ValidateDirectory(_options.ModelDirectory);
            string modelPath = Path.Combine(_options.ModelDirectory, _options.ModelFileName);
            string tokensPath = Path.Combine(_options.ModelDirectory, _options.TokensFileName);
            string dataDirectory = string.IsNullOrWhiteSpace(_options.DataDirectoryName)
                ? string.Empty
                : Path.Combine(_options.ModelDirectory, _options.DataDirectoryName);
            string lexiconPath = string.IsNullOrWhiteSpace(_options.LexiconFileName)
                ? string.Empty
                : Path.Combine(_options.ModelDirectory, _options.LexiconFileName);
            if (!File.Exists(modelPath) || !File.Exists(tokensPath) ||
                (!string.IsNullOrWhiteSpace(dataDirectory) && !Directory.Exists(dataDirectory)) ||
                (!string.IsNullOrWhiteSpace(lexiconPath) && !File.Exists(lexiconPath)))
                throw new FileNotFoundException("The offline English speech package is incomplete. Install the matching speech model pack.");

            var config = new OfflineTtsConfig();
            config.Model.NumThreads = _options.NumberOfThreads;
            config.Model.Provider = "cpu";
            config.Model.Vits.Model = modelPath;
            config.Model.Vits.Tokens = tokensPath;
            config.Model.Vits.DataDir = dataDirectory;
            config.Model.Vits.Lexicon = lexiconPath;
            config.SilenceScale = 0.2f;
            _tts = new OfflineTts(config);
            return _tts;
        }

        private async Task DisposeCoreAsync()
        {
            await _workQueue.WaitAsync().ConfigureAwait(false);
            try
            {
                _tts?.Dispose();
                _tts = null;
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
