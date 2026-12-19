using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Conversation;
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

    public enum PronunciationWordStatus
    {
        Good = 0,          // >= 85
        Fair = 1,          // 60 - 84
        NeedsPractice = 2, // < 60
        Omitted = 3        // Skipped / missing word
    }

    public sealed class PhonemePronunciationScore
    {
        public string Phoneme { get; }
        public double Score { get; }
        public string Tip { get; }

        public PhonemePronunciationScore(string phoneme, double score, string tip = "")
        {
            Phoneme = phoneme ?? string.Empty;
            Score = ClampScore(score);
            Tip = tip ?? string.Empty;
        }

        private static double ClampScore(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 0;
            return Math.Max(0.0, Math.Min(100.0, Math.Round(value, 1)));
        }
    }

    public sealed class WordPronunciationScore
    {
        private readonly PhonemePronunciationScore[] _phonemes;

        public string Word { get; }
        public double AccuracyScore { get; }
        public TimeSpan Start { get; }
        public TimeSpan End { get; }
        public PronunciationWordStatus Status { get; }
        public IReadOnlyList<PhonemePronunciationScore> Phonemes => Array.AsReadOnly(_phonemes);

        public WordPronunciationScore(string word, double accuracyScore, TimeSpan start, TimeSpan end,
            PronunciationWordStatus status, IEnumerable<PhonemePronunciationScore> phonemes = null)
        {
            Word = word ?? string.Empty;
            AccuracyScore = ClampScore(accuracyScore);
            Start = start < TimeSpan.Zero ? TimeSpan.Zero : start;
            End = end < Start ? Start : end;
            Status = status;
            _phonemes = phonemes == null
                ? Array.Empty<PhonemePronunciationScore>()
                : new List<PhonemePronunciationScore>(phonemes).ToArray();
        }

        public static PronunciationWordStatus ClassifyScore(double score, bool omitted = false)
        {
            if (omitted) return PronunciationWordStatus.Omitted;
            if (score >= 85.0) return PronunciationWordStatus.Good;
            if (score >= 60.0) return PronunciationWordStatus.Fair;
            return PronunciationWordStatus.NeedsPractice;
        }

        private static double ClampScore(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 0;
            return Math.Max(0.0, Math.Min(100.0, Math.Round(value, 1)));
        }
    }

    public sealed class PronunciationScoreSummary
    {
        private readonly WordPronunciationScore[] _words;

        public double OverallScore { get; }
        public double AccuracyScore { get; }
        public double CompletenessScore { get; }
        public double FluencyScore { get; }
        public string EngineName { get; }
        public IReadOnlyList<WordPronunciationScore> Words => Array.AsReadOnly(_words);

        public PronunciationScoreSummary(
            double overallScore,
            double accuracyScore,
            double completenessScore,
            double fluencyScore,
            string engineName,
            IEnumerable<WordPronunciationScore> words)
        {
            OverallScore = ClampScore(overallScore);
            AccuracyScore = ClampScore(accuracyScore);
            CompletenessScore = ClampScore(completenessScore);
            FluencyScore = ClampScore(fluencyScore);
            EngineName = string.IsNullOrWhiteSpace(engineName) ? "离线发音评测" : engineName.Trim();
            _words = words == null
                ? Array.Empty<WordPronunciationScore>()
                : new List<WordPronunciationScore>(words).ToArray();
        }

        public int WeakOrOmittedWordCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _words.Length; i++)
                {
                    if (_words[i].Status == PronunciationWordStatus.NeedsPractice ||
                        _words[i].Status == PronunciationWordStatus.Omitted)
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        /// <summary>
        /// Strict exam-aligned passing rule: overall >= 75, 100% completeness, and zero
        /// mispronounced (&lt;60) or omitted words.
        /// </summary>
        public bool IsPassing =>
            OverallScore >= 75.0 &&
            CompletenessScore >= 100.0 &&
            WeakOrOmittedWordCount == 0;

        public int RewardStars
        {
            get
            {
                if (!IsPassing) return 0;
                return OverallScore >= 90.0 ? 3
                    : OverallScore >= 80.0 ? 2
                    : OverallScore >= 75.0 ? 1
                    : 0;
            }
        }

        public string GradeTitle
        {
            get
            {
                if (WeakOrOmittedWordCount > 0)
                    return OverallScore >= 60.0 ? "需重点纠正" : "未达标，需重读";
                return OverallScore >= 90.0 ? "发音优秀"
                    : OverallScore >= 80.0 ? "发音良好"
                    : OverallScore >= 75.0 ? "基本达标"
                    : OverallScore >= 60.0 ? "需改进"
                    : "未达标，需重读";
            }
        }

        private static double ClampScore(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 0;
            return Math.Max(0.0, Math.Min(100.0, Math.Round(value, 1)));
        }
    }

    public sealed class PronunciationAssessmentRequest
    {
        public string ReferenceText { get; }
        public AudioClip Audio { get; }
        public AudioQualityReport Quality { get; }
        public string RecognizedText { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public TutorDifficultyLevel Difficulty { get; }

        public PronunciationAssessmentRequest(string referenceText, AudioClip audio, AudioQualityReport quality,
            Guid sessionId = default(Guid), Guid turnId = default(Guid), string recognizedText = "",
            TutorDifficultyLevel difficulty = TutorDifficultyLevel.Intermediate)
        {
            ReferenceText = referenceText ?? string.Empty;
            Audio = audio ?? throw new ArgumentNullException(nameof(audio));
            Quality = quality ?? throw new ArgumentNullException(nameof(quality));
            RecognizedText = recognizedText ?? string.Empty;
            SessionId = sessionId == Guid.Empty ? Guid.NewGuid() : sessionId;
            TurnId = turnId == Guid.Empty ? Guid.NewGuid() : turnId;
            Difficulty = difficulty;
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
        public PronunciationScoreSummary ScoreSummary { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public TimeSpan Elapsed { get; }

        public PronunciationAssessmentResult(PronunciationAssessmentRequest request,
            PronunciationAssessmentStatus status, string statusMessage,
            IEnumerable<PronunciationFeedback> feedback, TimeSpan elapsed,
            PronunciationScoreSummary scoreSummary = null)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            Status = status;
            StatusMessage = statusMessage ?? string.Empty;
            _feedback = feedback == null ? Array.Empty<PronunciationFeedback>() : new List<PronunciationFeedback>(feedback).ToArray();
            ScoreSummary = scoreSummary;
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
                    : "本机没有已安装的发音评测模型，请先安装离线声学模型或配置在线评测。";

            return Task.FromResult(new PronunciationAssessmentResult(request, status, message,
                Array.Empty<PronunciationFeedback>(), TimeSpan.Zero));
        }

        public void Dispose() { }
        public Task DisposeAsync() => Task.CompletedTask;
    }

    /// <summary>
    /// Provides concise K12 Chinese articulation tips for common English phonemes.
    /// </summary>
    public static class PhonemeArticulationTips
    {
        private static readonly Dictionary<string, string> Tips = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["θ"] = "舌尖轻触上下门牙之间，轻轻吐气发清音 /θ/，不要读成 /s/。",
            ["th"] = "舌尖轻触上下门牙之间，轻轻吐气发清音 /θ/，不要读成 /s/。",
            ["ð"] = "舌尖轻触上下齿间并声带振动发浊音 /ð/，不要读成 /z/ 或 /d/。",
            ["dh"] = "舌尖轻触上下齿间并声带振动发浊音 /ð/，不要读成 /z/ 或 /d/。",
            ["æ"] = "嘴巴张大向两侧拉开，发饱满的大口 /æ/，注意区别于 /e/。",
            ["ae"] = "嘴巴张大向两侧拉开，发饱满的大口 /æ/，注意区别于 /e/。",
            ["ɹ"] = "舌尖向后上方微卷，不要触碰上颚，发圆润的 /r/。",
            ["r"] = "舌尖向后上方微卷，不要触碰上颚，发圆润的 /r/。",
            ["v"] = "上门牙轻咬下唇并振动声带发 /v/，不要读成 /w/。",
            ["w"] = "双唇收圆突出再迅速滑开，不要咬下唇。",
            ["l"] = "词尾 /l/ 舌尖抵住上齿龈保持清晰，避免吞音。",
            ["ʃ"] = "双唇略向前突出，舌前部抬近硬腭，轻柔吐气发 /ʃ/。",
            ["sh"] = "双唇略向前突出，舌前部抬近硬腭，轻柔吐气发 /ʃ/。",
            ["ʒ"] = "口型同 /ʃ/ 但声带振动，发浊音 /ʒ/。",
            ["tʃ"] = "舌尖先抵上齿龈再爆破摩擦，发清脆的 /tʃ/。",
            ["ch"] = "舌尖先抵上齿龈再爆破摩擦，发清脆的 /tʃ/。",
            ["dʒ"] = "口型同 /tʃ/ 但声带振动，发浊音 /dʒ/。",
            ["jh"] = "口型同 /tʃ/ 但声带振动，发浊音 /dʒ/。",
            ["ŋ"] = "舌后部抬起贴软腭，气流从鼻腔送出，发清晰后鼻音 /ŋ/。",
            ["ng"] = "舌后部抬起贴软腭，气流从鼻腔送出，发清晰后鼻音 /ŋ/。",
            ["iː"] = "嘴角向两侧展平，发清晰饱满的长元音 /iː/。",
            ["iy"] = "嘴角向两侧展平，发清晰饱满的长元音 /iː/。",
            ["ɪ"] = "口型比 /iː/ 更放松，短促清晰地发 /ɪ/。",
            ["ih"] = "口型比 /iː/ 更放松，短促清晰地发 /ɪ/。",
            ["uː"] = "双唇收紧呈小圆形，发饱满的长元音 /uː/。",
            ["uw"] = "双唇收紧呈小圆形，发饱满的长元音 /uː/。",
            ["ʊ"] = "双唇微圆放松，发短促的 /ʊ/。",
            ["eɪ"] = "由 /e/ 自然滑向 /ɪ/，双元音滑动要饱满。",
            ["aɪ"] = "由大口 /a/ 清晰滑向 /ɪ/，不要拖泥带水。",
            ["aʊ"] = "由大口 /a/ 滑向圆唇 /ʊ/，嘴型变化要到位。",
            ["oʊ"] = "双唇收圆，由 /o/ 平滑滑向 /ʊ/。",
            ["ɔɪ"] = "由圆唇 /ɔ/ 清晰滑向 /ɪ/。",
            ["ɜː"] = "舌身平放微卷，发平稳的长元音 /ɜː/。",
            ["ɚ"] = "舌尖轻卷，发清晰的儿化央元音 /ɚ/。"
        };

        public static string GetTip(string phoneme)
        {
            if (string.IsNullOrWhiteSpace(phoneme)) return string.Empty;
            string key = phoneme.Trim().Trim('/');
            return Tips.TryGetValue(key, out string tip) ? tip : "放慢语速，听一遍示范音并注意元音饱满与词尾收音。";
        }
    }
}
