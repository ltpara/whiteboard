using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Translation;

namespace ClassroomAi.Onnx
{
    public sealed class MarianTranslationService : ITranslationService
    {
        private readonly MarianTranslationOptions _options;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly Dictionary<TranslationDirection, MarianDirectionModel> _models =
            new Dictionary<TranslationDirection, MarianDirectionModel>();
        private readonly object _disposeLock = new object();
        private ClassroomPhraseCatalog _phraseCatalog;
        private Task _disposeTask;
        private int _disposeRequested;

        public MarianTranslationService(MarianTranslationOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ThrowIfDisposing();
            return Task.Run(() => TranslateCoreAsync(request, cancellationToken), CancellationToken.None);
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

        private async Task<TranslationResult> TranslateCoreAsync(
            TranslationRequest request,
            CancellationToken cancellationToken)
        {
            await _workQueue.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposing();
                cancellationToken.ThrowIfCancellationRequested();
                var stopwatch = Stopwatch.StartNew();

                TranslationDirection direction = request.Direction == TranslationDirection.Auto
                    ? LanguageDirectionDetector.Detect(request.Text)
                    : request.Direction;
                if (string.IsNullOrWhiteSpace(request.Text) || LanguageDirectionDetector.IsNumericOrPunctuationOnly(request.Text))
                    return new TranslationResult(request, request.Text, direction, TranslationStatus.Unchanged, stopwatch.Elapsed);
                if (direction == TranslationDirection.Unknown || direction == TranslationDirection.Auto)
                    return new TranslationResult(request, request.Text, TranslationDirection.Unknown,
                        TranslationStatus.DirectionRequired, stopwatch.Elapsed);
                if (direction != TranslationDirection.ChineseToEnglish && direction != TranslationDirection.EnglishToChinese)
                    throw new ArgumentOutOfRangeException(nameof(request), "The requested translation direction is not supported.");

                ClassroomPhraseCatalog phraseCatalog = GetPhraseCatalog();
                if (phraseCatalog.TryTranslate(request.Text, direction, out string phraseTranslation))
                    return new TranslationResult(request, phraseTranslation, direction, TranslationStatus.PhraseMatched,
                        stopwatch.Elapsed, "课堂审核短语");

                cancellationToken.ThrowIfCancellationRequested();
                string normalizedSource = TranslationTextCleaner.NormalizeSourceForDirection(request.Text, direction);
                MarianDirectionModel model = GetOrCreateModel(direction);
                string rawTranslated = model.Translate(normalizedSource, cancellationToken);
                string translated = TranslationTextCleaner.CleanModelOutput(normalizedSource, rawTranslated, direction);
                if (string.IsNullOrWhiteSpace(translated))
                    throw new TranslationEngineException("The offline translation model returned an empty translation.");

                stopwatch.Stop();
                return new TranslationResult(request, translated, direction, TranslationStatus.Translated,
                    stopwatch.Elapsed, "离线 Marian");
            }
            finally
            {
                _workQueue.Release();
            }
        }

        private ClassroomPhraseCatalog GetPhraseCatalog()
        {
            if (_phraseCatalog != null) return _phraseCatalog;
            string path = Path.Combine(_options.ModelDirectory, "classroom-phrases.json");
            if (!File.Exists(path))
            {
                _phraseCatalog = ClassroomPhraseCatalog.Empty;
                return _phraseCatalog;
            }

            try
            {
                using (FileStream stream = File.OpenRead(path))
                    _phraseCatalog = ClassroomPhraseCatalog.Load(stream);
                return _phraseCatalog;
            }
            catch (Exception exception) when (exception is IOException || exception is JsonException || exception is InvalidDataException)
            {
                throw new TranslationResourceException("The classroom phrase catalog is invalid.", exception);
            }
        }

        private MarianDirectionModel GetOrCreateModel(TranslationDirection direction)
        {
            if (_models.TryGetValue(direction, out MarianDirectionModel model)) return model;
            string directionKey = direction == TranslationDirection.EnglishToChinese ? "en-zh" : "zh-en";
            model = new MarianDirectionModel(_options, direction, directionKey);
            _models.Add(direction, model);
            return model;
        }

        private async Task DisposeCoreAsync()
        {
            await Task.Yield();
            await _workQueue.WaitAsync().ConfigureAwait(false);
            try
            {
                foreach (MarianDirectionModel model in _models.Values)
                    model.Dispose();
                _models.Clear();
                _phraseCatalog = null;
            }
            finally
            {
                _workQueue.Release();
            }
        }

        private void ThrowIfDisposing()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(MarianTranslationService));
        }
    }
}
