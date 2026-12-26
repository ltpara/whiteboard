using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Speech;

namespace ClassroomAi.Core.Conversation
{
    public enum ClassroomRole
    {
        Teacher = 0,
        Student = 1,
        Tutor = 2
    }

    public sealed class ConversationMessage
    {
        public ClassroomRole Role { get; }
        public string Text { get; }
        public DateTimeOffset Timestamp { get; }

        public ConversationMessage(ClassroomRole role, string text, DateTimeOffset timestamp)
        {
            Role = role;
            Text = text ?? string.Empty;
            Timestamp = timestamp;
        }
    }

    public enum TutorDifficultyLevel
    {
        Beginner = 0,
        Intermediate = 1,
        Advanced = 2,
        HighSchool = 3
    }

    public sealed class TutorRequest
    {
        private readonly ConversationMessage[] _history;

        public string StudentText { get; }
        public string ClassroomTopic { get; }
        public IReadOnlyList<ConversationMessage> History => Array.AsReadOnly(_history);
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public TutorDifficultyLevel Difficulty { get; }
        public string TutorName { get; }
        public string ReferenceContext { get; }

        public TutorRequest(string studentText, string classroomTopic, IEnumerable<ConversationMessage> history,
            Guid sessionId = default(Guid), Guid turnId = default(Guid),
            TutorDifficultyLevel difficulty = TutorDifficultyLevel.Intermediate,
            string tutorName = "Emma",
            string referenceContext = null)
        {
            StudentText = studentText ?? string.Empty;
            ClassroomTopic = classroomTopic ?? string.Empty;
            _history = history == null ? Array.Empty<ConversationMessage>() : new List<ConversationMessage>(history).ToArray();
            SessionId = sessionId == Guid.Empty ? Guid.NewGuid() : sessionId;
            TurnId = turnId == Guid.Empty ? Guid.NewGuid() : turnId;
            Difficulty = difficulty;
            TutorName = string.IsNullOrWhiteSpace(tutorName) ? "Emma" : tutorName.Trim();
            ReferenceContext = (referenceContext ?? string.Empty).Trim();
        }
    }

    public sealed class TutorReply
    {
        public string Text { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public TimeSpan Elapsed { get; }

        public TutorReply(TutorRequest request, string text, TimeSpan elapsed)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            Text = text ?? string.Empty;
            SessionId = request.SessionId;
            TurnId = request.TurnId;
            Elapsed = elapsed;
        }
    }

    public interface ILocalConversationService : IDisposable
    {
        Task<TutorReply> ReplyAsync(TutorRequest request, CancellationToken cancellationToken);
        Task<TutorReply> ReplyAsync(TutorRequest request, IProgress<string> partialText,
            CancellationToken cancellationToken);
        Task DisposeAsync();
    }

    /// <summary>
    /// Request for generating context-aware K12 student reply hints tailored to the tutor's latest utterance.
    /// </summary>
    public sealed class ReplyHintRequest
    {
        private readonly ConversationMessage[] _history;

        public string TutorReply { get; }
        public string LastStudentText { get; }
        public string ClassroomTopic { get; }
        public TutorDifficultyLevel Difficulty { get; }
        public IReadOnlyList<ConversationMessage> History => Array.AsReadOnly(_history);

        public ReplyHintRequest(
            string tutorReply,
            string lastStudentText = null,
            string classroomTopic = null,
            TutorDifficultyLevel difficulty = TutorDifficultyLevel.Intermediate,
            IEnumerable<ConversationMessage> history = null)
        {
            TutorReply = tutorReply ?? string.Empty;
            LastStudentText = lastStudentText ?? string.Empty;
            ClassroomTopic = classroomTopic ?? string.Empty;
            Difficulty = difficulty;
            _history = history == null ? Array.Empty<ConversationMessage>() : new List<ConversationMessage>(history).ToArray();
        }
    }

    /// <summary>
    /// Generates natural, grade-appropriate English reply suggestions directly answering the tutor's latest turn.
    /// </summary>
    public interface IReplyHintService
    {
        Task<IReadOnlyList<string>> SuggestRepliesAsync(ReplyHintRequest request, CancellationToken cancellationToken);
    }

    public sealed class SpeechSynthesisResult
    {
        public AudioClip Audio { get; }
        public string Text { get; }
        public TimeSpan Elapsed { get; }
        public string EngineName { get; }
        public bool UsedFallback { get; }
        public string FallbackReason { get; }

        public SpeechSynthesisResult(AudioClip audio, string text, TimeSpan elapsed)
            : this(audio, text, elapsed, null)
        {
        }

        public SpeechSynthesisResult(AudioClip audio, string text, TimeSpan elapsed,
            string engineName, bool usedFallback = false, string fallbackReason = null)
        {
            Audio = audio ?? throw new ArgumentNullException(nameof(audio));
            Text = text ?? string.Empty;
            Elapsed = elapsed;
            EngineName = engineName ?? string.Empty;
            UsedFallback = usedFallback;
            FallbackReason = fallbackReason ?? string.Empty;
        }
    }

    public interface ILocalSpeechSynthesisService : IDisposable
    {
        Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken);
        Task DisposeAsync();
    }

    /// <summary>
    /// Optional warm-up contract allowing heavy neural TTS models to initialize off the UI thread
    /// before the first reply arrives.
    /// </summary>
    public interface ISpeechSynthesisWarmup
    {
        Task WarmUpAsync(CancellationToken cancellationToken);
    }
}
