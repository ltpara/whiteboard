using System;
using System.Collections.Generic;
using System.Linq;
using Whiteboard.Core.Models;
using System.Windows.Media;

namespace Whiteboard.App
{
    // All coordinates are relative to the prepared object. No frame writes to a BoardElement.
    internal struct PlaybackPose
    {
        public bool Hidden;
        public double X, Y, Scale, Rotation, Opacity, Reveal, WipeProgress;
        public AnimationWipeDirection WipeDirection;
        public AnimationWipePattern WipePattern;
        public int WipeSpokes;
        public string TextColor, FillColor;
        public static PlaybackPose Initial => new PlaybackPose { Scale = 1, Opacity = 1, Reveal = 1, WipeProgress = 1 };

        public void Apply(BoardAnimation step, double progress, double flyDistanceX, double flyDistanceY)
        {
            double p = progress;
            if (step.IsEntrance) Hidden = false;
            if (step.IsExit && (p >= 1 || step.Effect == AnimationEffect.Disappear)) Hidden = true;
            switch (step.Effect)
            {
                case AnimationEffect.FadeIn: Opacity *= p; break;
                case AnimationEffect.FadeOut: if (p < 1) Opacity *= 1 - p; break;
                case AnimationEffect.FlyIn:
                    ApplyFly(step, (1 - p) * -1, flyDistanceX, flyDistanceY);
                    break;
                case AnimationEffect.FlyOut:
                    if (p < 1) ApplyFly(step, p, flyDistanceX, flyDistanceY);
                    break;
                case AnimationEffect.WipeIn:
                case AnimationEffect.WipeOut:
                    WipeProgress = step.Effect == AnimationEffect.WipeIn ? p : (p < 1 ? 1 - p : 1);
                    WipeDirection = step.WipeDirection;
                    WipePattern = step.WipePattern;
                    WipeSpokes = step.WipeSpokes;
                    Reveal = WipeProgress;
                    break;
                case AnimationEffect.Move:
                    X += step.OffsetX * p;
                    Y += step.OffsetY * p;
                    break;
                case AnimationEffect.Scale:
                    // Repeated zooms must not overflow the visual transform or make it singular.
                    double scaleFrom = step.ScaleFrom ?? 1;
                    Scale = Math.Max(0.001, Math.Min(1000, Scale * (scaleFrom + (step.Scale - scaleFrom) * p)));
                    break;
                case AnimationEffect.Rotate:
                    double degreesFrom = step.DegreesFrom ?? 0;
                    Rotation += degreesFrom + (step.Degrees - degreesFrom) * p;
                    break;
                case AnimationEffect.Flash: if (p < 1) Opacity *= 0.6 + 0.4 * Math.Cos(4 * Math.PI * p); break;
                case AnimationEffect.Shake: if (p < 1) X += 12 * Math.Sin(8 * Math.PI * p) * (1 - p); break;
                case AnimationEffect.Path:
                    double position = p * (step.Path.Count - 1);
                    int segment = Math.Min(step.Path.Count - 2, (int)position);
                    MotionPoint a = step.Path[segment], b = step.Path[segment + 1];
                    X += a.X + (b.X - a.X) * (position - segment);
                    Y += a.Y + (b.Y - a.Y) * (position - segment);
                    break;
                case AnimationEffect.Color:
                    string color = step.ColorJumpProgress < 1
                        ? (p < step.ColorJumpProgress ? step.ColorFrom : step.ColorTo)
                        : InterpolateColor(step.ColorFrom, step.ColorTo, p);
                    if (step.ColorTarget == AnimationColorTarget.Fill) FillColor = color;
                    else TextColor = color;
                    break;
            }
        }

        private void ApplyFly(BoardAnimation step, double progress, double flyDistanceX, double flyDistanceY)
        {
            if (step.OffsetX == 100 && step.OffsetY == 0)
                X += progress * flyDistanceX;
            else
            {
                X += progress * step.OffsetX * flyDistanceX;
                Y += progress * step.OffsetY * flyDistanceY;
            }
        }

        private static string InterpolateColor(string from, string to, double progress)
        {
            if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to)) return to ?? from;
            try
            {
                var start = (Color)ColorConverter.ConvertFromString(from);
                var end = (Color)ColorConverter.ConvertFromString(to);
                byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * Math.Max(0, Math.Min(1, progress)));
                return $"#{Mix(start.A, end.A):X2}{Mix(start.R, end.R):X2}{Mix(start.G, end.G):X2}{Mix(start.B, end.B):X2}";
            }
            catch (FormatException) { return progress >= 1 ? to : from; }
            catch (NotSupportedException) { return progress >= 1 ? to : from; }
        }
    }

    internal sealed class PagePlayback
    {
        private sealed class Cue
        {
            public BoardAnimation Step;
            public int Start;
            public int End => Start + Step.DurationMs;
        }

        private sealed class Group
        {
            public readonly List<Cue> Cues = new List<Cue>();
            public int Duration;
        }

        private readonly List<Group> _groups = new List<Group>();
        private readonly Dictionary<string, PlaybackPose> _poses = new Dictionary<string, PlaybackPose>();
        private readonly Dictionary<string, PlaybackPose> _before = new Dictionary<string, PlaybackPose>();
        private readonly Dictionary<string, int> _visibilityOverrides = new Dictionary<string, int>();
        private readonly double _flyDistanceX;
        private readonly double _flyDistanceY;
        private int _next;
        private Group _playing;
        public bool HasNext => _next < _groups.Count;
        public bool IsRunning => _playing != null;
        public int Elapsed { get; private set; }
        public IEnumerable<string> Targets => _poses.Keys;
        public IEnumerable<string> PlayingTargets => _before.Keys;
        public PlaybackPose Pose(string id) => _poses.TryGetValue(id, out var pose) ? pose : PlaybackPose.Initial;

        public PagePlayback(BoardPage page, double canvasWidth, BoardAnimation single = null, bool preview = false,
            double canvasHeight = 0)
        {
            _flyDistanceX = canvasWidth * 1.5;
            _flyDistanceY = (canvasHeight > 0 ? canvasHeight : canvasWidth * 9 / 16) * 1.5;
            var ids = new HashSet<string>(page.Elements.Select(element => element.Id));
            var seen = new HashSet<string>();
            if (single == null)
                foreach (BoardElement element in page.Elements.Where(e => e.InitiallyHidden))
                    SetHidden(element.Id, true);

            Group group = null;
            Cue previous = null;
            IEnumerable<BoardAnimation> sequence = single == null ? page.Animations : new[] { single };
            foreach (var step in sequence)
            {
                if (step.Trigger == AnimationTrigger.OnClick) group = null;
                if (!ids.Contains(step.TargetId)) continue;
                if (seen.Add(step.TargetId) && step.IsEntrance) SetHidden(step.TargetId, true);
                if (group == null)
                {
                    group = new Group();
                    _groups.Add(group);
                    previous = null;
                }
                int anchor = previous == null ? 0 : step.Trigger == AnimationTrigger.AfterPrevious ? previous.End : previous.Start;
                previous = new Cue { Step = step, Start = anchor + step.DelayMs };
                group.Cues.Add(previous);
                group.Duration = Math.Max(group.Duration, previous.End);
            }
            foreach (var item in _groups)
            {
                var sorted = item.Cues.OrderBy(cue => cue.Start).ToList();
                item.Cues.Clear();
                item.Cues.AddRange(sorted);
            }
            if (HasNext && (preview || single != null || _groups[0].Cues[0].Step.Trigger != AnimationTrigger.OnClick)) Advance();
        }

        public void SetHidden(string id, bool hidden)
        {
            var pose = Pose(id);
            pose.Hidden = hidden;
            _poses[id] = pose;
            if (!_before.TryGetValue(id, out var start)) return;
            start.Hidden = hidden;
            _before[id] = start;
            _visibilityOverrides[id] = Elapsed;
        }

        public void Advance()
        {
            if (IsRunning) { Seek(_playing.Duration); return; }
            if (!HasNext) return;
            _playing = _groups[_next++];
            foreach (var cue in _playing.Cues) _before[cue.Step.TargetId] = Pose(cue.Step.TargetId);
            Seek(0);
        }

        // Recompute the group from its starting poses, independent of the number of rendered frames.
        public void Seek(int milliseconds)
        {
            if (!IsRunning) return;
            Elapsed = Math.Min(_playing.Duration, Math.Max(0, milliseconds));
            foreach (var pair in _before) _poses[pair.Key] = pair.Value;
            foreach (var cue in _playing.Cues)
            {
                if (cue.Start > Elapsed) break;
                BoardAnimation step = cue.Step;
                if ((step.IsEntrance || step.IsExit) && _visibilityOverrides.TryGetValue(step.TargetId, out int changed) &&
                    cue.Start <= changed) continue;
                double progress = Elapsed >= cue.End ? 1 : (Elapsed - cue.Start) / (double)step.DurationMs;
                var pose = _poses[step.TargetId];
                pose.Apply(step, progress, _flyDistanceX, _flyDistanceY);
                _poses[step.TargetId] = pose;
            }
            if (Elapsed < _playing.Duration) return;
            _playing = null;
            _before.Clear();
            _visibilityOverrides.Clear();
        }
    }
}
