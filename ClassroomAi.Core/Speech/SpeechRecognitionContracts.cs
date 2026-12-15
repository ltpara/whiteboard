using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Speech
{
    public enum SpeechLanguage
    {
        Auto = 0,
        Chinese = 1,
        English = 2
    }

    public sealed class SpeechRecognitionRequest
    {
        public AudioClip Audio { get; }
        public SpeechLanguage Language { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public long Revision { get; }

        public SpeechRecognitionRequest(AudioClip audio, SpeechLanguage language = SpeechLanguage.Auto,
            Guid sessionId = default(Guid), Guid turnId = default(Guid), long revision = 0)
        {
            Audio = audio ?? throw new ArgumentNullException(nameof(audio));
            Language = language;
            SessionId = sessionId == Guid.Empty ? Guid.NewGuid() : sessionId;
            TurnId = turnId == Guid.Empty ? Guid.NewGuid() : turnId;
            Revision = revision;
        }
    }

    public sealed class SpeechSegment
    {
        public TimeSpan Start { get; }
        public TimeSpan End { get; }
        public string Text { get; }

        public SpeechSegment(TimeSpan start, TimeSpan end, string text)
        {
            if (start < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(start));
            if (end < start) throw new ArgumentOutOfRangeException(nameof(end));
            Start = start;
            End = end;
            Text = text ?? string.Empty;
        }
    }

    public sealed class SpeechRecognitionResult
    {
        private readonly SpeechSegment[] _segments;

        public string Text { get; }
        public SpeechLanguage DetectedLanguage { get; }
        public IReadOnlyList<SpeechSegment> Segments => Array.AsReadOnly(_segments);
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public long Revision { get; }
        public TimeSpan Elapsed { get; }

        public SpeechRecognitionResult(SpeechRecognitionRequest request, string text,
            SpeechLanguage detectedLanguage, IEnumerable<SpeechSegment> segments, TimeSpan elapsed)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            Text = text ?? string.Empty;
            DetectedLanguage = detectedLanguage;
            _segments = segments == null ? Array.Empty<SpeechSegment>() : new List<SpeechSegment>(segments).ToArray();
            SessionId = request.SessionId;
            TurnId = request.TurnId;
            Revision = request.Revision;
            Elapsed = elapsed;
        }
    }

    public interface ISpeechRecognitionService : IDisposable
    {
        Task<SpeechRecognitionResult> TranscribeAsync(
            SpeechRecognitionRequest request, CancellationToken cancellationToken);
        Task DisposeAsync();
    }
}
