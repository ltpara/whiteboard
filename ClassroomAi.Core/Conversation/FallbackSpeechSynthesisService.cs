using System;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Speech;

namespace ClassroomAi.Core.Conversation
{
    /// <summary>
    /// Tries a preferred local speech engine and falls back to a second local engine.
    /// </summary>
    public sealed class FallbackSpeechSynthesisService : ILocalSpeechSynthesisService, ISpeechSynthesisWarmup
    {
        private readonly ILocalSpeechSynthesisService _primary;
        private readonly ILocalSpeechSynthesisService _fallback;
        private readonly Action<Exception> _onPrimaryFailure;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly object _disposeLock = new object();
        private Task _disposeTask;
        private int _disposeRequested;

        public FallbackSpeechSynthesisService(ILocalSpeechSynthesisService primary,
            ILocalSpeechSynthesisService fallback) : this(primary, fallback, null)
        {
        }

        public FallbackSpeechSynthesisService(ILocalSpeechSynthesisService primary,
            ILocalSpeechSynthesisService fallback, Action<Exception> onPrimaryFailure)
        {
            _primary = primary ?? throw new ArgumentNullException(nameof(primary));
            _fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
            _onPrimaryFailure = onPrimaryFailure;
            if (ReferenceEquals(primary, fallback))
                throw new ArgumentException("The primary and fallback speech services must be different instances.");
        }

        public async Task WarmUpAsync(CancellationToken cancellationToken)
        {
            if (!(_primary is ISpeechSynthesisWarmup warmup)) return;
            ThrowIfDisposing();
            await _workQueue.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposing();
                cancellationToken.ThrowIfCancellationRequested();
                await warmup.WarmUpAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _workQueue.Release();
            }
        }

        public async Task<SpeechSynthesisResult> SynthesizeAsync(string text,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposing();
            await _workQueue.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposing();
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return await _primary.SynthesizeAsync(text, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception primaryError)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    // Diagnostics must not prevent the recovery engine from speaking.
                    try { _onPrimaryFailure?.Invoke(primaryError); }
                    catch { }
                    try
                    {
                        SpeechSynthesisResult result = await _fallback.SynthesizeAsync(text, cancellationToken)
                            .ConfigureAwait(false);
                        return new SpeechSynthesisResult(result.Audio, result.Text, result.Elapsed,
                            result.EngineName, usedFallback: true, fallbackReason: primaryError.Message);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception fallbackError)
                    {
                        throw new AggregateException(
                            "Both local speech synthesis services failed.", primaryError, fallbackError);
                    }
                }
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

        private async Task DisposeCoreAsync()
        {
            await _workQueue.WaitAsync().ConfigureAwait(false);
            try
            {
                Exception firstError = null;
                try { await _primary.DisposeAsync().ConfigureAwait(false); }
                catch (Exception error) { firstError = error; }
                try { await _fallback.DisposeAsync().ConfigureAwait(false); }
                catch (Exception error) { firstError ??= error; }
                if (firstError != null) throw firstError;
            }
            finally
            {
                _workQueue.Release();
            }
        }

        private void ThrowIfDisposing()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(FallbackSpeechSynthesisService));
        }
    }
}
