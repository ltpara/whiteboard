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
        private readonly ClassroomActivityRunState _run = new ClassroomActivityRunState();
        private readonly HashSet<string> _matchedPairIds = new HashSet<string>(StringComparer.Ordinal);

        public MatchActivitySession(BoardMatchActivity activity, Random random = null)
        {
            if (activity == null || activity.Pairs == null || activity.Pairs.Count < 2 || activity.Pairs.Count > 12 ||
                activity.Theme < 0 || activity.Theme > 3 ||
                activity.Pairs.Any(pair => pair == null || string.IsNullOrWhiteSpace(pair.Id) ||
                    pair.Id.Length > 64 || string.IsNullOrWhiteSpace(pair.Prompt) ||
                    string.IsNullOrWhiteSpace(pair.Answer) || pair.Prompt.Length > 200 || pair.Answer.Length > 200) ||
                activity.Pairs.Select(pair => pair.Id).Distinct(StringComparer.Ordinal).Count() != activity.Pairs.Count)
                throw new ArgumentException("配对活动数据无效。", nameof(activity));

            _activity = activity.Clone();
            _random = random ?? new Random();
            Restart();
        }

        public BoardMatchActivity Activity => _activity;
        public IList<BoardMatchPair> Pairs => _activity.Pairs;
        public IList<BoardMatchPair> ShuffledAnswers { get; private set; }
        public int CompletedPairCount => _matchedPairIds.Count;
        public int Score => _run.Score;
        public int Total => _activity.Pairs.Count;
        public TimeSpan Elapsed => _run.Elapsed;
        public string Feedback => _run.Feedback;
        public bool? Correct => _run.Correct;
        public bool Complete => CompletedPairCount == Total;

        public bool IsMatched(string pairId) => _matchedPairIds.Contains(pairId ?? string.Empty);

        public void Restart()
        {
            _matchedPairIds.Clear();
            _run.Restart();
            var answers = _activity.Pairs.ToList();
            ExerciseSession.Shuffle(answers, _random);
            ShuffledAnswers = answers;
        }

        public MatchAttemptResult TryMatch(string promptPairId, string answerPairId)
        {
            if (string.IsNullOrWhiteSpace(promptPairId) || string.IsNullOrWhiteSpace(answerPairId) ||
                !_activity.Pairs.Any(pair => pair.Id == promptPairId) ||
                !_activity.Pairs.Any(pair => pair.Id == answerPairId))
            {
                _run.Report("这两项不对应，再试一次。", false);
                return MatchAttemptResult.Incorrect;
            }
            if (_matchedPairIds.Contains(promptPairId)) return MatchAttemptResult.AlreadyMatched;
            if (!string.Equals(promptPairId, answerPairId, StringComparison.Ordinal))
            {
                _run.Report("这两项不对应，再试一次。", false);
                return MatchAttemptResult.Incorrect;
            }

            _matchedPairIds.Add(promptPairId);
            _run.AddPoint();
            bool completed = _matchedPairIds.Count == _activity.Pairs.Count;
            _run.Report(completed ? "全部配对完成！可以重新开始再玩一次。" : "匹配正确。", true);
            if (completed) _run.Pause();
            return completed ? MatchAttemptResult.Completed : MatchAttemptResult.Correct;
        }
    }
}
