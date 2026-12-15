using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Speech;

namespace ClassroomAi.Core.Feedback
{
    public enum PronunciationAssessmentStatus
    {
        Completed = 0,
        AudioRejected = 1,
        AudioUncalibrated = 2,
        EngineUnavailable = 3,
        AlignmentUnavailable = 4
    }

    public enum PronunciationFeedbackCategory
    {
        Acceptable = 0,
        NeedsPractice = 1,
        UnableToDetermine = 2
    }

    public sealed class PronunciationAssessmentRequest
    {
        public string ReferenceText { get; }
        public AudioClip Audio { get; }
        public AudioQualityReport Quality { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }

        public PronunciationAssessmentRequest(string referenceText, AudioClip audio, AudioQualityReport quality,
            Guid sessionId = default(Guid), Guid turnId = default(Guid))
        {
            ReferenceText = referenceText ?? string.Empty;
            Audio = audio ?? throw new ArgumentNullException(nameof(audio));
            Quality = quality ?? throw new ArgumentNullException(nameof(quality));
            SessionId = sessionId == Guid.Empty ? Guid.NewGuid() : sessionId;
            TurnId = turnId == Guid.Empty ? Guid.NewGuid() : turnId;
        }
    }

    public sealed class PronunciationFeedback
    {
        public int StartIndex { get; }
        public int Length { get; }
        public string ReferenceFragment { get; }
        public PronunciationFeedbackCategory Category { get; }
        public string Explanation { get; }

        public PronunciationFeedback(int startIndex, int length, string referenceFragment,
            PronunciationFeedbackCategory category, string explanation)
        {
            if (startIndex < 0) throw new ArgumentOutOfRangeException(nameof(startIndex));
            if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
            StartIndex = startIndex;
            Length = length;
            ReferenceFragment = referenceFragment ?? string.Empty;
            Category = category;
            Explanation = explanation ?? string.Empty;
        }
    }

    public sealed class PronunciationAssessmentResult
    {
        private readonly PronunciationFeedback[] _feedback;

        public PronunciationAssessmentStatus Status { get; }
        public string StatusMessage { get; }
        public IReadOnlyList<PronunciationFeedback> Feedback => Array.AsReadOnly(_feedback);
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public TimeSpan Elapsed { get; }

        public PronunciationAssessmentResult(PronunciationAssessmentRequest request,
            PronunciationAssessmentStatus status, string statusMessage,
            IEnumerable<PronunciationFeedback> feedback, TimeSpan elapsed)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            Status = status;
            StatusMessage = statusMessage ?? string.Empty;
            _feedback = feedback == null ? Array.Empty<PronunciationFeedback>() : new List<PronunciationFeedback>(feedback).ToArray();
            SessionId = request.SessionId;
            TurnId = request.TurnId;
            Elapsed = elapsed;
        }
    }

    public interface IPronunciationAssessmentService : IDisposable
    {
        Task<PronunciationAssessmentResult> AssessAsync(
            PronunciationAssessmentRequest request, CancellationToken cancellationToken);
        Task DisposeAsync();
    }

    public sealed class UnavailablePronunciationAssessmentService : IPronunciationAssessmentService
    {
        public Task<PronunciationAssessmentResult> AssessAsync(
            PronunciationAssessmentRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            cancellationToken.ThrowIfCancellationRequested();

            PronunciationAssessmentStatus status = request.Quality.Status == AudioQualityStatus.Usable
                ? PronunciationAssessmentStatus.EngineUnavailable
                : request.Quality.Status == AudioQualityStatus.Uncalibrated
                    ? PronunciationAssessmentStatus.AudioUncalibrated
                    : PronunciationAssessmentStatus.AudioRejected;
            string message = status == PronunciationAssessmentStatus.AudioUncalibrated
                ? "此麦克风和摆放方式尚未完成收音校准，当前录音只用于转写。"
                : status == PronunciationAssessmentStatus.AudioRejected
                    ? "当前录音未通过音频质量检查，请调整麦克风或重录。"
                    : "本机没有已校准的发音评测引擎，当前不生成发音分数。";

            return Task.FromResult(new PronunciationAssessmentResult(request, status, message,
                Array.Empty<PronunciationFeedback>(), TimeSpan.Zero));
        }

        public void Dispose() { }
        public Task DisposeAsync() => Task.CompletedTask;
    }
}
