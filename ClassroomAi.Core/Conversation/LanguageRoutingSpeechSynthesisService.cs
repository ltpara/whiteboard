using System;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Conversation
{
    /// <summary>
    /// Routes English synthesis to a dedicated English TTS engine (e.g., Kokoro v1.0)
    /// and Chinese/mixed synthesis to a dedicated Mandarin TTS engine (e.g., Kokoro v1.1-zh).
    /// </summary>
    public sealed class LanguageRoutingSpeechSynthesisService : ILocalSpeechSynthesisService, ISpeechSynthesisWarmup
    {
        private readonly ILocalSpeechSynthesisService _englishService;
        private readonly ILocalSpeechSynthesisService _chineseService;
        private readonly object _disposeLock = new object();
        private Task _disposeTask;
        private int _disposeRequested;

        public LanguageRoutingSpeechSynthesisService(
            ILocalSpeechSynthesisService englishService,
            ILocalSpeechSynthesisService chineseService)
        {
            _englishService = englishService ?? throw new ArgumentNullException(nameof(englishService));
            _chineseService = chineseService ?? throw new ArgumentNullException(nameof(chineseService));
        }

        public async Task WarmUpAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposing();
            if (_englishService is ISpeechSynthesisWarmup enWarmup)
                await enWarmup.WarmUpAsync(cancellationToken).ConfigureAwait(false);
        }

        public Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken)
        {
            ThrowIfDisposing();
            ILocalSpeechSynthesisService target = ContainsChineseCharacters(text)
                ? _chineseService
                : _englishService;
            return target.SynthesizeAsync(text, cancellationToken);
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
            try { await _englishService.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) { firstError = ex; }
            try { await _chineseService.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) { firstError ??= ex; }
            if (firstError != null) throw firstError;
        }

        private void ThrowIfDisposing()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(LanguageRoutingSpeechSynthesisService));
        }

        private static bool ContainsChineseCharacters(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3400' && c <= '\u4DBF'))
                    return true;
            }
            return false;
        }
    }
}
