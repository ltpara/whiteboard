using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Conversation
{
    /// <summary>
    /// Routes English tutor replies to the primary provider (e.g. online OpenAI-compatible API)
    /// when configured and reachable, and falls back transparently to the local offline Qwen tutor
    /// if the primary call fails before completing.
    /// </summary>
    public sealed class FallbackConversationService : ILocalConversationService, IReplyHintService
    {
        private readonly ILocalConversationService _primary;
        private readonly ILocalConversationService _fallback;
        private readonly Func<bool> _canUsePrimary;
        private readonly Action<Exception> _onPrimaryFailure;
        private readonly bool _ownsPrimary;
        private readonly bool _ownsFallback;

        public FallbackConversationService(
            ILocalConversationService primary,
            ILocalConversationService fallback,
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

        public Task<TutorReply> ReplyAsync(TutorRequest request, CancellationToken cancellationToken)
        {
            return ReplyAsync(request, null, cancellationToken);
        }

        public async Task<IReadOnlyList<string>> SuggestRepliesAsync(
            ReplyHintRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            cancellationToken.ThrowIfCancellationRequested();

            if (_canUsePrimary() && _primary is IReplyHintService primaryHints)
            {
                try
                {
                    IReadOnlyList<string> hints = await primaryHints.SuggestRepliesAsync(request, cancellationToken)
                        .ConfigureAwait(false);
                    if (hints != null && hints.Count > 0)
                        return hints;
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

            if (_fallback is IReplyHintService fallbackHints)
                return await fallbackHints.SuggestRepliesAsync(request, cancellationToken).ConfigureAwait(false);

            return Array.Empty<string>();
        }

        public async Task<TutorReply> ReplyAsync(
            TutorRequest request, IProgress<string> partialText, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            cancellationToken.ThrowIfCancellationRequested();

            if (_canUsePrimary())
            {
                TrackingProgress trackingProgress = partialText == null ? null : new TrackingProgress(partialText);

                try
                {
                    return await _primary.ReplyAsync(request, trackingProgress, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _onPrimaryFailure?.Invoke(ex);
                    // Only fall back cleanly if we haven't already streamed partial tokens to the UI/TTS.
                    if (trackingProgress != null && trackingProgress.EmittedAnyChunk)
                        throw;
                }
            }

            return await _fallback.ReplyAsync(request, partialText, cancellationToken).ConfigureAwait(false);
        }

        private sealed class TrackingProgress : IProgress<string>
        {
            private readonly IProgress<string> _inner;
            private int _emitted;

            public TrackingProgress(IProgress<string> inner) => _inner = inner;
            public bool EmittedAnyChunk => Volatile.Read(ref _emitted) != 0;

            public void Report(string value)
            {
                if (!string.IsNullOrEmpty(value))
                    Interlocked.Exchange(ref _emitted, 1);
                _inner.Report(value);
            }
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
