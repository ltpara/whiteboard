using System;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Speech
{
    /// <summary>
    /// Tries a preferred speech recognition engine (such as SenseVoice) and falls back to a secondary engine (such as Vosk).
    /// </summary>
    public sealed class FallbackSpeechRecognitionService : ISpeechRecognitionService
    {
        private readonly ISpeechRecognitionService _primary;
        private readonly ISpeechRecognitionService _fallback;
        private readonly Func<bool> _canUsePrimary;
        private readonly Action<Exception> _onPrimaryFailure;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly object _disposeLock = new object();
        private Task _disposeTask;
        private int _disposeRequested;

        public FallbackSpeechRecognitionService(
            ISpeechRecognitionService primary,
            ISpeechRecognitionService fallback,
            Func<bool> canUsePrimary = null,
            Action<Exception> onPrimaryFailure = null)
        {
            _primary = primary ?? throw new ArgumentNullException(nameof(primary));
            _fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
            if (ReferenceEquals(primary, fallback))
                throw new ArgumentException("The primary and fallback speech recognition services must be different instances.");
            _canUsePrimary = canUsePrimary;
            _onPrimaryFailure = onPrimaryFailure;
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

                bool usePrimary = _canUsePrimary == null || _canUsePrimary();
                if (!usePrimary)
                    return await _fallback.TranscribeAsync(request, cancellationToken).ConfigureAwait(false);

                try
                {
                    return await _primary.TranscribeAsync(request, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception primaryError)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try { _onPrimaryFailure?.Invoke(primaryError); }
                    catch { }
                    try
                    {
                        return await _fallback.TranscribeAsync(request, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception fallbackError)
                    {
                        throw new AggregateException(
                            "Both offline speech recognition services failed.", primaryError, fallbackError);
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
                throw new ObjectDisposedException(nameof(FallbackSpeechRecognitionService));
        }
    }
}
