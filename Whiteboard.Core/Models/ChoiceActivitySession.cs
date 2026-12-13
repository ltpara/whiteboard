using System;
using System.Collections.Generic;
using System.Linq;

namespace Whiteboard.Core.Models
{
    /// <summary>A transient play-through of a saved multi-question choice activity.</summary>
    public sealed class ChoiceActivitySession
    {
        private readonly Random _random;
        private readonly ClassroomActivityRunState _run = new ClassroomActivityRunState();
        private readonly List<BoardChoiceOption> _options = new List<BoardChoiceOption>();

        public BoardChoiceActivity Activity { get; }
        public int Index { get; private set; }
        public int Total => Activity.Questions.Count;
        public int Score => _run.Score;
        public TimeSpan Elapsed => _run.Elapsed;
        public string Feedback => _run.Feedback;
        public bool? Correct => _run.Correct;
        public bool Answered { get; private set; }
        public bool Complete { get; private set; }
        public BoardChoiceQuestion CurrentQuestion => Activity.Questions[Index];
        public IReadOnlyList<BoardChoiceOption> ShuffledOptions => _options;

        public ChoiceActivitySession(BoardChoiceActivity activity, Random random = null)
        {
            if (activity == null) throw new ArgumentNullException(nameof(activity));
            Activity = activity.Clone();
            _random = random ?? new Random();
            Restart();
        }

        public bool Choose(string optionId)
        {
            if (Answered || Complete) return false;
            BoardChoiceOption selected = CurrentQuestion.Options.FirstOrDefault(option => option.Id == optionId);
            if (selected == null) return false;
            bool correct = selected.Id == CurrentQuestion.CorrectOptionId;
            string answer = CurrentQuestion.Options.First(option => option.Id == CurrentQuestion.CorrectOptionId).Text;
            _run.Report(correct ? "回答正确" : "再接再厉。正确答案是：" + answer, correct);
            if (correct) _run.AddPoint();
            _run.Pause();
            Answered = true;
            return true;
        }

        public bool Next()
        {
            if (!Answered || Complete) return false;
            if (Index + 1 >= Total)
            {
                Complete = true;
                _run.Report("可以重新开始，再挑战一次。", null);
                return true;
            }
            Index++;
            Answered = false;
            _run.ClearFeedback();
            _run.Continue();
            ShuffleOptions();
            return true;
        }

        public void Restart()
        {
            Index = 0;
            Answered = Complete = false;
            _run.Restart();
            ShuffleOptions();
        }

        private void ShuffleOptions()
        {
            _options.Clear();
            _options.AddRange(CurrentQuestion.Options);
            ExerciseSession.Shuffle(_options, _random);
        }
    }
}
