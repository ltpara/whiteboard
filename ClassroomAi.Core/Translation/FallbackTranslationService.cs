using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Translation
{
    public sealed class TranslationProviderStage
    {
        public string Name { get; }
        public ITranslationService Service { get; }
        public Func<bool> IsEnabled { get; }
        public bool Owned { get; }

        public TranslationProviderStage(
            string name,
            ITranslationService service,
            Func<bool> isEnabled = null,
            bool owned = true)
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Translation" : name;
            Service = service ?? throw new ArgumentNullException(nameof(service));
            IsEnabled = isEnabled;
            Owned = owned;
        }
    }

    /// <summary>
    /// Runs translation through a prioritized chain of providers (e.g. Online DeepSeek API -> Local Qwen -> Offline Marian),
    /// with instant local phrase-catalog and numeric/direction checks up front.
    /// </summary>
    public sealed class FallbackTranslationService : ITranslationService
    {
        private readonly IReadOnlyList<TranslationProviderStage> _stages;
        private readonly Func<ClassroomPhraseCatalog> _phraseCatalogProvider;
        private readonly Action<string, Exception> _onFallback;
        private readonly object _disposeLock = new object();
        private Task _disposeTask;
        private int _disposeRequested;

        public FallbackTranslationService(
            IEnumerable<TranslationProviderStage> stages,
            Func<ClassroomPhraseCatalog> phraseCatalogProvider = null,
            Action<string, Exception> onFallback = null)
        {
            if (stages == null) throw new ArgumentNullException(nameof(stages));
            var list = new List<TranslationProviderStage>(stages);
            if (list.Count == 0)
                throw new ArgumentException("At least one translation provider stage is required.", nameof(stages));
            _stages = list.AsReadOnly();
            _phraseCatalogProvider = phraseCatalogProvider;
            _onFallback = onFallback;
        }

        public async Task<TranslationResult> TranslateAsync(
            TranslationRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ThrowIfDisposing();
            cancellationToken.ThrowIfCancellationRequested();

            var stopwatch = Stopwatch.StartNew();
            TranslationDirection direction = request.Direction == TranslationDirection.Auto
                ? LanguageDirectionDetector.Detect(request.Text)
                : request.Direction;

            if (string.IsNullOrWhiteSpace(request.Text) ||
                LanguageDirectionDetector.IsNumericOrPunctuationOnly(request.Text))
                return new TranslationResult(request, request.Text, direction, TranslationStatus.Unchanged, stopwatch.Elapsed);

            if (direction == TranslationDirection.Unknown || direction == TranslationDirection.Auto)
                return new TranslationResult(request, request.Text, TranslationDirection.Unknown,
                    TranslationStatus.DirectionRequired, stopwatch.Elapsed);

            if (direction != TranslationDirection.ChineseToEnglish &&
                direction != TranslationDirection.EnglishToChinese)
                throw new ArgumentOutOfRangeException(nameof(request), "The requested translation direction is not supported.");

            ClassroomPhraseCatalog catalog = _phraseCatalogProvider?.Invoke();
            if (catalog != null && catalog.TryTranslate(request.Text, direction, out string phraseTranslation))
                return new TranslationResult(request, phraseTranslation, direction, TranslationStatus.PhraseMatched,
                    stopwatch.Elapsed, "课堂审核短语");

            var normalizedRequest = new TranslationRequest(
                TranslationTextCleaner.NormalizeSourceForDirection(request.Text, direction),
                direction,
                request.SessionId,
                request.TurnId,
                request.Revision);

            Exception lastError = null;
            bool fellBack = false;
            int attempted = 0;

            foreach (TranslationProviderStage stage in _stages)
            {
                ThrowIfDisposing();
                cancellationToken.ThrowIfCancellationRequested();
                if (stage.IsEnabled != null && !stage.IsEnabled()) continue;

                attempted++;
                try
                {
                    TranslationResult result = await stage.Service.TranslateAsync(normalizedRequest, cancellationToken)
                        .ConfigureAwait(false);
                    string provider = string.IsNullOrWhiteSpace(result.ProviderName) ? stage.Name : result.ProviderName;
                    if (fellBack)
                        provider += "（已回退）";
                    return new TranslationResult(
                        request,
                        result.TranslatedText,
                        result.Direction,
                        result.Status,
                        result.Elapsed,
                        provider);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception error)
                {
                    lastError = error;
                    fellBack = true;
                    try { _onFallback?.Invoke(stage.Name, error); }
                    catch { }
                }
            }

            if (lastError != null) throw lastError;
            if (attempted == 0)
                throw new TranslationResourceException("没有可用的翻译引擎，请检查本地模型或在线 API 配置。");
            throw new TranslationEngineException("翻译未能完成。");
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
            foreach (TranslationProviderStage stage in _stages)
            {
                if (!stage.Owned) continue;
                try { await stage.Service.DisposeAsync().ConfigureAwait(false); }
                catch (Exception error) { firstError ??= error; }
            }
            if (firstError != null) throw firstError;
        }

        private void ThrowIfDisposing()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(FallbackTranslationService));
        }
    }
}
