using System;
using System.Collections.Generic;
using System.Linq;

namespace Whiteboard.Core.Models
{
    public enum MatchAttemptResult
    {
        Incorrect,
        Correct,
        Completed,
        AlreadyMatched
    }

    public sealed class MatchActivitySession
    {
        private readonly BoardMatchActivity _activity;
        private readonly Random _random;
        private readonly HashSet<string> _matchedPairIds = new HashSet<string>(StringComparer.Ordinal);

        public MatchActivitySession(BoardMatchActivity activity, Random random = null)
        {
            if (activity == null || activity.Pairs == null || activity.Pairs.Count < 2 || activity.Pairs.Count > 12 ||
                activity.Pairs.Any(pair => pair == null || string.IsNullOrWhiteSpace(pair.Id) ||
                    pair.Id.Length > 64 || string.IsNullOrWhiteSpace(pair.Prompt) ||
                    string.IsNullOrWhiteSpace(pair.Answer) || pair.Prompt.Length > 200 || pair.Answer.Length > 200) ||
                activity.Pairs.Select(pair => pair.Id).Distinct(StringComparer.Ordinal).Count() != activity.Pairs.Count)
                throw new ArgumentException("配对活动数据无效。", "activity");

            _activity = activity.Clone();
            _random = random ?? new Random();
            Restart();
        }

        public IList<BoardMatchPair> Pairs
        {
            get { return _activity.Pairs; }
        }

        public IList<BoardMatchPair> ShuffledAnswers { get; private set; }

        public int CompletedPairCount
        {
            get { return _matchedPairIds.Count; }
        }

        public bool IsMatched(string pairId)
        {
            return _matchedPairIds.Contains(pairId ?? string.Empty);
        }

        public void Restart()
        {
            _matchedPairIds.Clear();
            var answers = _activity.Pairs.ToList();
            for (int index = answers.Count - 1; index > 0; index--)
            {
                int swapIndex = _random.Next(index + 1);
                BoardMatchPair temporary = answers[index];
                answers[index] = answers[swapIndex];
                answers[swapIndex] = temporary;
            }
            ShuffledAnswers = answers;
        }

        public MatchAttemptResult TryMatch(string promptPairId, string answerPairId)
        {
            if (string.IsNullOrWhiteSpace(promptPairId) || string.IsNullOrWhiteSpace(answerPairId) ||
                !_activity.Pairs.Any(pair => pair.Id == promptPairId) ||
                !_activity.Pairs.Any(pair => pair.Id == answerPairId))
                return MatchAttemptResult.Incorrect;
            if (_matchedPairIds.Contains(promptPairId))
                return MatchAttemptResult.AlreadyMatched;
            if (!string.Equals(promptPairId, answerPairId, StringComparison.Ordinal))
                return MatchAttemptResult.Incorrect;

            _matchedPairIds.Add(promptPairId);
            return _matchedPairIds.Count == _activity.Pairs.Count
                ? MatchAttemptResult.Completed : MatchAttemptResult.Correct;
        }
    }
}
