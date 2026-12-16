using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Feedback
{
    public sealed class GrammarFeedbackRequest
    {
        public string OriginalText { get; }
        public string ConversationContext { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }

        public GrammarFeedbackRequest(string originalText, string conversationContext,
            Guid sessionId = default(Guid), Guid turnId = default(Guid))
        {
            OriginalText = originalText ?? string.Empty;
            ConversationContext = conversationContext ?? string.Empty;
            SessionId = sessionId == Guid.Empty ? Guid.NewGuid() : sessionId;
            TurnId = turnId == Guid.Empty ? Guid.NewGuid() : turnId;
        }
    }

    public sealed class GrammarCorrection
    {
        public int StartIndex { get; }
        public int Length { get; }
        public string OriginalFragment { get; }
        public string SuggestedFragment { get; }
        public string Category { get; }
        public string Explanation { get; }

        public GrammarCorrection(int startIndex, int length, string originalFragment,
            string suggestedFragment, string category, string explanation)
        {
            if (startIndex < 0) throw new ArgumentOutOfRangeException(nameof(startIndex));
            if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
            StartIndex = startIndex;
            Length = length;
            OriginalFragment = originalFragment ?? string.Empty;
            SuggestedFragment = suggestedFragment ?? string.Empty;
            Category = category ?? string.Empty;
            Explanation = explanation ?? string.Empty;
        }
    }

    public sealed class GrammarFeedbackResult
    {
        private readonly GrammarCorrection[] _corrections;

        public string OriginalText { get; }
        public IReadOnlyList<GrammarCorrection> Corrections => Array.AsReadOnly(_corrections);
        public string CorrectedText { get; }
        public Guid SessionId { get; }
        public Guid TurnId { get; }
        public TimeSpan Elapsed { get; }

        public GrammarFeedbackResult(GrammarFeedbackRequest request, IEnumerable<GrammarCorrection> corrections,
            string correctedText, TimeSpan elapsed)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            OriginalText = request.OriginalText;
            _corrections = corrections == null ? Array.Empty<GrammarCorrection>() : new List<GrammarCorrection>(corrections).ToArray();
            CorrectedText = correctedText ?? request.OriginalText;
            SessionId = request.SessionId;
            TurnId = request.TurnId;
            Elapsed = elapsed;
        }
    }

    public interface IGrammarFeedbackService
    {
        Task<GrammarFeedbackResult> ReviewAsync(GrammarFeedbackRequest request, CancellationToken cancellationToken);
    }

    public static class GrammarCorrectionValidator
    {
        public static IReadOnlyList<GrammarCorrection> KeepMatchingRanges(
            string originalText, IEnumerable<GrammarCorrection> corrections)
        {
            string source = originalText ?? string.Empty;
            if (corrections == null) return Array.Empty<GrammarCorrection>();

            var valid = new List<GrammarCorrection>();
            foreach (GrammarCorrection correction in corrections)
            {
                if (correction == null || correction.StartIndex > source.Length ||
                    correction.Length > source.Length - correction.StartIndex)
                    continue;

                string fragment = source.Substring(correction.StartIndex, correction.Length);
                if (!string.Equals(fragment, correction.OriginalFragment, StringComparison.Ordinal))
                    continue;

                bool overlaps = false;
                foreach (GrammarCorrection accepted in valid)
                {
                    int acceptedEnd = accepted.StartIndex + accepted.Length;
                    int candidateEnd = correction.StartIndex + correction.Length;
                    if (correction.StartIndex < acceptedEnd && accepted.StartIndex < candidateEnd)
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (!overlaps) valid.Add(correction);
            }

            valid.Sort((left, right) =>
            {
                int cmp = left.StartIndex.CompareTo(right.StartIndex);
                return cmp != 0 ? cmp : left.Length.CompareTo(right.Length);
            });
            return valid.AsReadOnly();
        }

        public static string Apply(string originalText, IEnumerable<GrammarCorrection> corrections)
        {
            string source = originalText ?? string.Empty;
            IReadOnlyList<GrammarCorrection> valid = KeepMatchingRanges(source, corrections);
            string result = source;
            for (int index = valid.Count - 1; index >= 0; index--)
            {
                GrammarCorrection correction = valid[index];
                result = result.Remove(correction.StartIndex, correction.Length)
                    .Insert(correction.StartIndex, correction.SuggestedFragment);
            }

            return result;
        }
    }
}
