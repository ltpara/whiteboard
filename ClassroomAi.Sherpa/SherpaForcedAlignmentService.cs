using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Resources;
using ClassroomAi.Core.Speech;
using SherpaOnnx;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CoreAlignmentResult = ClassroomAi.Core.Feedback.ForcedAlignmentResult;
using SherpaAlignmentResult = SherpaOnnx.ForcedAlignmentResult;

namespace ClassroomAi.Sherpa
{
    public sealed class SherpaForcedAlignmentService : IForcedAlignmentService
    {
        private readonly ForcedAlignmentOptions _options;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly object _disposeLock = new object();
        private ForcedAligner _aligner;
        private Task _disposeTask;
        private int _disposeRequested;

        public SherpaForcedAlignmentService(ForcedAlignmentOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public async Task<CoreAlignmentResult> AlignAsync(ForcedAlignmentRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ThrowIfDisposing();
            await _workQueue.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposing();
                cancellationToken.ThrowIfCancellationRequested();
                return await Task.Run(() => AlignCore(request, cancellationToken), CancellationToken.None)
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

        private CoreAlignmentResult AlignCore(ForcedAlignmentRequest request,
            CancellationToken cancellationToken)
        {
            var stopwatch = Stopwatch.StartNew();
            if (request.Audio.SampleRate != _options.ExpectedSampleRate ||
                request.Audio.Channels != 1 || request.Audio.BitsPerSample != 16)
            {
                stopwatch.Stop();
                return new CoreAlignmentResult(request, ForcedAlignmentStatus.AudioRejected,
                    "Forced alignment requires the configured mono PCM recording format.", null, null, stopwatch.Elapsed);
            }
            if (string.IsNullOrWhiteSpace(request.ReferenceText))
            {
                stopwatch.Stop();
                return new CoreAlignmentResult(request, ForcedAlignmentStatus.TextUnsupported,
                    "Enter the sentence to practise before recording.", null, null, stopwatch.Elapsed);
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                string lexiconPath = Path.Combine(_options.ModelDirectory, "lexicon.txt");
                if (!File.Exists(lexiconPath) ||
                    !File.Exists(Path.Combine(_options.ModelDirectory, "final.alimdl")) ||
                    !File.Exists(Path.Combine(_options.ModelDirectory, "tree")) ||
                    !File.Exists(Path.Combine(_options.ModelDirectory, "lda.mat")) ||
                    !File.Exists(Path.Combine(_options.ModelDirectory, "phones.txt")) ||
                    !File.Exists(Path.Combine(_options.ModelDirectory, "meta.json")))
                    throw new FileNotFoundException("The English forced alignment model package is incomplete.");

                ForcedAligner aligner = GetOrCreateAligner(lexiconPath);
                float[] samples = WaveFileCodec.ReadMonoPcm16(request.Audio);
                using (OfflineStream stream = aligner.CreateStream())
                {
                    stream.AcceptWaveform(request.Audio.SampleRate, samples);
                    cancellationToken.ThrowIfCancellationRequested();
                    SherpaAlignmentResult result = aligner.Compute(stream, request.ReferenceText);
                    cancellationToken.ThrowIfCancellationRequested();
                    AlignmentTier[] tiers = result.Tiers;
                    IReadOnlyList<AlignedSpeechUnit> phones = tiers.Length > 0
                        ? ConvertIntervals(tiers[0].Intervals)
                        : Array.Empty<AlignedSpeechUnit>();
                    IReadOnlyList<AlignedSpeechUnit> words = tiers.Length > 1
                        ? ConvertIntervals(tiers[1].Intervals)
                        : Array.Empty<AlignedSpeechUnit>();
                    stopwatch.Stop();
                    return new CoreAlignmentResult(request, ForcedAlignmentStatus.Completed,
                        "Alignment provides word and phoneme timing. It does not measure pronunciation accuracy.",
                        phones, words, stopwatch.Elapsed);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (ArgumentException exception)
            {
                stopwatch.Stop();
                return new CoreAlignmentResult(request, ForcedAlignmentStatus.TextUnsupported,
                    exception.Message, null, null, stopwatch.Elapsed);
            }
            catch (Exception exception)
            {
                stopwatch.Stop();
                return new CoreAlignmentResult(request, ForcedAlignmentStatus.EngineUnavailable,
                    exception.Message, null, null, stopwatch.Elapsed);
            }
        }

        private ForcedAligner GetOrCreateAligner(string lexiconPath)
        {
            if (_aligner != null) return _aligner;
            ModelFileManifestValidator.ValidateDirectory(_options.ModelDirectory);
            var config = new ForcedAlignerConfig
            {
                ModelDir = _options.ModelDirectory,
                Lexicon = lexiconPath
            };
            _aligner = new ForcedAligner(config);
            return _aligner;
        }

        private static IReadOnlyList<AlignedSpeechUnit> ConvertIntervals(AlignmentInterval[] intervals)
        {
            if (intervals == null || intervals.Length == 0) return Array.Empty<AlignedSpeechUnit>();
            var converted = new List<AlignedSpeechUnit>(intervals.Length);
            foreach (AlignmentInterval interval in intervals)
                converted.Add(new AlignedSpeechUnit(interval.Text,
                    TimeSpan.FromSeconds(Math.Max(0, interval.Start)),
                    TimeSpan.FromSeconds(Math.Max(interval.Start, interval.End))));
            return converted.AsReadOnly();
        }

        private async Task DisposeCoreAsync()
        {
            await _workQueue.WaitAsync().ConfigureAwait(false);
            try
            {
                _aligner?.Dispose();
                _aligner = null;
            }
            finally
            {
                _workQueue.Release();
            }
        }

        private void ThrowIfDisposing()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(SherpaForcedAlignmentService));
        }

    }
}
