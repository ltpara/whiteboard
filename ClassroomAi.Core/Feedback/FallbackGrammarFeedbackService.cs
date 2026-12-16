using System;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Feedback
{
    /// <summary>
    /// Routes grammar review to the primary provider (e.g. online OpenAI-compatible API) when
    /// configured and reachable, and falls back transparently to the local offline reviewer
    /// (local Qwen + K12 rule engine) on failure or offline conditions.
    /// </summary>
    public sealed class FallbackGrammarFeedbackService : IGrammarFeedbackService, IDisposable
    {
        private readonly IGrammarFeedbackService _primary;
        private readonly IGrammarFeedbackService _fallback;
        private readonly Func<bool> _canUsePrimary;
        private readonly Action<Exception> _onPrimaryFailure;
        private readonly bool _ownsPrimary;
        private readonly bool _ownsFallback;

        public FallbackGrammarFeedbackService(
            IGrammarFeedbackService primary,
            IGrammarFeedbackService fallback,
            Func<bool> canUsePrimary,
            Action<Exception> onPrimaryFailure = null,
            bool ownsPrimary = true,
            bool ownsFallback = false)
        {
            _primary = primary ?? throw new ArgumentNullException(nameof(primary));
            _fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
            _canUsePrimary = canUsePrimary ?? (() => true);
            _onPrimaryFailure = onPrimaryFailure;
            _ownsPrimary = ownsPrimary;
            _ownsFallback = ownsFallback;
        }

        public async Task<GrammarFeedbackResult> ReviewAsync(
            GrammarFeedbackRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            cancellationToken.ThrowIfCancellationRequested();

            if (_canUsePrimary())
            {
                try
                {
                    return await _primary.ReviewAsync(request, cancellationToken).ConfigureAwait(false);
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

            return await _fallback.ReviewAsync(request, cancellationToken).ConfigureAwait(false);
        }

        public void Dispose()
        {
            if (_ownsPrimary && _primary is IDisposable primaryDisposable)
                primaryDisposable.Dispose();
            if (_ownsFallback && _fallback is IDisposable fallbackDisposable)
                fallbackDisposable.Dispose();
        }
    }
}
