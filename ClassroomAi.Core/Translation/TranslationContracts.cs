using System;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Translation
{
    public enum TranslationDirection
    {
        Auto = 0,
        ChineseToEnglish = 1,
        EnglishToChinese = 2,
        Unknown = 3
    }

    public enum TranslationStatus
    {
        Translated = 0,
        PhraseMatched = 1,
        Unchanged = 2,
        DirectionRequired = 3
    }

    public sealed class TranslationRequest
    {
        public string Text { get; }
        public TranslationDirection Direction { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public long Revision { get; }

        public TranslationRequest(
            string text,
            TranslationDirection direction,
            Guid sessionId = default(Guid),
            Guid turnId = default(Guid),
            long revision = 0)
        {
            Text = text ?? string.Empty;
            Direction = direction;
            SessionId = sessionId == Guid.Empty ? Guid.NewGuid() : sessionId;
            TurnId = turnId == Guid.Empty ? Guid.NewGuid() : turnId;
            Revision = revision;
        }
    }

    public sealed class TranslationResult
    {
        public string SourceText { get; }
        public string TranslatedText { get; }
        public TranslationDirection Direction { get; }
        public TranslationStatus Status { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public long Revision { get; }
        public TimeSpan Elapsed { get; }
        public string ProviderName { get; }

        public TranslationResult(
            TranslationRequest request,
            string translatedText,
            TranslationDirection direction,
            TranslationStatus status,
            TimeSpan elapsed)
            : this(request, translatedText, direction, status, elapsed, null)
        {
        }

        public TranslationResult(
            TranslationRequest request,
            string translatedText,
            TranslationDirection direction,
            TranslationStatus status,
            TimeSpan elapsed,
            string providerName)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            SourceText = request.Text;
            TranslatedText = translatedText ?? string.Empty;
            Direction = direction;
            Status = status;
            SessionId = request.SessionId;
            TurnId = request.TurnId;
            Revision = request.Revision;
            Elapsed = elapsed;
            ProviderName = providerName ?? string.Empty;
        }
    }

    public interface ITranslationService : IDisposable
    {
        Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken);

        Task DisposeAsync();
    }

    public sealed class TranslationResourceException : Exception
    {
        public TranslationResourceException(string message) : base(message) { }
        public TranslationResourceException(string message, Exception innerException) : base(message, innerException) { }
    }
}
