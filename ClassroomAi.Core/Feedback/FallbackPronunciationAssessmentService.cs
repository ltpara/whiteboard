using System;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Feedback
{
    /// <summary>
    /// Routes pronunciation assessment to an optional primary scorer (e.g. Azure Speech REST API)
    /// when configured and reachable, and falls back transparently to the local offline acoustic
    /// Wav2Vec2-CTC GOP scorer when offline or unconfigured.
    /// </summary>
    public sealed class FallbackPronunciationAssessmentService : IPronunciationAssessmentService
    {
        private readonly IPronunciationAssessmentService _primary;
        private readonly IPronunciationAssessmentService _fallback;
        private readonly Func<bool> _canUsePrimary;
        private readonly Action<Exception> _onPrimaryFailure;
        private readonly bool _ownsPrimary;
        private readonly bool _ownsFallback;

        public FallbackPronunciationAssessmentService(
            IPronunciationAssessmentService primary,
            IPronunciationAssessmentService fallback,
            Func<bool> canUsePrimary,
            Action<Exception> onPrimaryFailure = null,
            bool ownsPrimary = true,
            bool ownsFallback = true)
        {
            _primary = primary ?? throw new ArgumentNullException(nameof(primary));
            _fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
            _canUsePrimary = canUsePrimary ?? (() => true);
            _onPrimaryFailure = onPrimaryFailure;
            _ownsPrimary = ownsPrimary;
            _ownsFallback = ownsFallback;
        }

        public async Task<PronunciationAssessmentResult> AssessAsync(
            PronunciationAssessmentRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            cancellationToken.ThrowIfCancellationRequested();

            if (_canUsePrimary())
            {
                try
                {
                    PronunciationAssessmentResult primaryResult = await _primary
                        .AssessAsync(request, cancellationToken)
                        .ConfigureAwait(false);
                    if (primaryResult != null &&
                        (primaryResult.Status == PronunciationAssessmentStatus.Completed ||
                         primaryResult.Status == PronunciationAssessmentStatus.AudioRejected))
                    {
                        return primaryResult;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _onPrimaryFailure?.Invoke(ex);
                }
            }

            return await _fallback.AssessAsync(request, cancellationToken).ConfigureAwait(false);
        }

        public void Dispose()
        {
            if (_ownsPrimary) _primary.Dispose();
            if (_ownsFallback) _fallback.Dispose();
        }

        public async Task DisposeAsync()
        {
            if (_ownsPrimary) await _primary.DisposeAsync().ConfigureAwait(false);
            if (_ownsFallback) await _fallback.DisposeAsync().ConfigureAwait(false);
        }
    }
}
