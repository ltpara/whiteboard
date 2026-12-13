using System;
using System.Diagnostics;

namespace Whiteboard.Core.Models
{
    /// <summary>Shared transient timing, scoring and feedback state for classroom activities.</summary>
    public sealed class ClassroomActivityRunState
    {
        private readonly Stopwatch _clock = new Stopwatch();

        public int Score { get; private set; }
        public TimeSpan Elapsed => _clock.Elapsed;
        public string Feedback { get; private set; } = string.Empty;
        public bool? Correct { get; private set; }

        public void Restart()
        {
            Score = 0;
            Feedback = string.Empty;
            Correct = null;
            _clock.Restart();
        }

        public void AddPoint() => Score++;

        public void SetScore(int score)
        {
            if (score < 0) throw new ArgumentOutOfRangeException(nameof(score));
            Score = score;
        }

        public void Report(string feedback, bool? correct)
        {
            Feedback = feedback ?? string.Empty;
            Correct = correct;
        }

        public void ClearFeedback() => Report(string.Empty, null);
        public void Pause() => _clock.Stop();
        public void Continue() { if (!_clock.IsRunning) _clock.Start(); }
    }
}
