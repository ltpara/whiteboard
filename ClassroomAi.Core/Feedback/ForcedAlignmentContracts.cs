using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Speech;

namespace ClassroomAi.Core.Feedback
{
    public sealed class AlignedSpeechUnit
    {
        public string Text { get; }
        public TimeSpan Start { get; }
        public TimeSpan End { get; }

        public AlignedSpeechUnit(string text, TimeSpan start, TimeSpan end)
        {
            if (start < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(start));
            if (end < start) throw new ArgumentOutOfRangeException(nameof(end));
            Text = text ?? string.Empty;
            Start = start;
            End = end;
        }
    }

    public enum ForcedAlignmentStatus
    {
        Completed = 0,
        AudioRejected = 1,
        EngineUnavailable = 2,
        TextUnsupported = 3
    }

    public sealed class ForcedAlignmentResult
    {
        private readonly AlignedSpeechUnit[] _phones;
        private readonly AlignedSpeechUnit[] _words;

        public ForcedAlignmentStatus Status { get; }
        public string Message { get; }
        public IReadOnlyList<AlignedSpeechUnit> Phones => Array.AsReadOnly(_phones);
        public IReadOnlyList<AlignedSpeechUnit> Words => Array.AsReadOnly(_words);
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public TimeSpan Elapsed { get; }

        public ForcedAlignmentResult(ForcedAlignmentRequest request, ForcedAlignmentStatus status,
            string message, IEnumerable<AlignedSpeechUnit> phones, IEnumerable<AlignedSpeechUnit> words,
            TimeSpan elapsed)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            Status = status;
            Message = message ?? string.Empty;
            _phones = phones == null ? Array.Empty<AlignedSpeechUnit>() : new List<AlignedSpeechUnit>(phones).ToArray();
            _words = words == null ? Array.Empty<AlignedSpeechUnit>() : new List<AlignedSpeechUnit>(words).ToArray();
            SessionId = request.SessionId;
            TurnId = request.TurnId;
            Elapsed = elapsed;
        }
    }

    public sealed class ForcedAlignmentRequest
    {
        public string ReferenceText { get; }
        public AudioClip Audio { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }

        public ForcedAlignmentRequest(string referenceText, AudioClip audio,
            Guid sessionId = default(Guid), Guid turnId = default(Guid))
        {
            ReferenceText = referenceText ?? string.Empty;
            Audio = audio ?? throw new ArgumentNullException(nameof(audio));
            SessionId = sessionId == Guid.Empty ? Guid.NewGuid() : sessionId;
            TurnId = turnId == Guid.Empty ? Guid.NewGuid() : turnId;
        }
    }

    public interface IForcedAlignmentService : IDisposable
    {
        Task<ForcedAlignmentResult> AlignAsync(ForcedAlignmentRequest request, CancellationToken cancellationToken);
        Task DisposeAsync();
    }
}
