using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    public enum BoardTransition { None, Fade, Push, Wipe }
    public enum AnimationTrigger { OnClick, WithPrevious, AfterPrevious }
    public enum AnimationColorTarget { Text, Fill }
    public enum AnimationWipeDirection { LeftToRight, RightToLeft, TopToBottom, BottomToTop }
    public enum AnimationWipePattern
    {
        Edge, BlindsHorizontal, BlindsVertical, CheckerboardAcross, CheckerboardDown,
        BarnVertical, BarnHorizontal, BoxIn, BoxOut, DiamondIn, DiamondOut, Wheel
    }
    public enum AnimationEffect
    {
        Appear, FadeIn, FlyIn, WipeIn, Move, Scale, Rotate, Flash, Shake, Path,
        Disappear, FadeOut, FlyOut, WipeOut, Color
    }
    public enum InteractionAction { Show, Hide, Toggle, GoToPage, Return, PlayAudio, CloneSelf }

    [DataContract]
    public sealed class MotionPoint
    {
        [DataMember(Order = 0)] public double X { get; set; }
        [DataMember(Order = 1)] public double Y { get; set; }
    }

    // Page list order is the playback order. Motion coordinates are relative to the object.
    [DataContract]
    public sealed class BoardAnimation
    {
        [DataMember(Order = 0)] public string TargetId { get; set; }
        [DataMember(Order = 1)] public AnimationEffect Effect { get; set; }
        [DataMember(Order = 2)] public AnimationTrigger Trigger { get; set; }
        [DataMember(Order = 3)] public int DurationMs { get; set; } = 500;
        [DataMember(Order = 4)] public int DelayMs { get; set; }
        [DataMember(Order = 5)] public double OffsetX { get; set; } = 100;
        [DataMember(Order = 6)] public double OffsetY { get; set; }
        [DataMember(Order = 7)] public double Scale { get; set; } = 1.25;
        [DataMember(Order = 8)] public double Degrees { get; set; } = 90;
        [DataMember(Order = 9, EmitDefaultValue = false)] public List<MotionPoint> Path { get; set; }
        [DataMember(Order = 10, EmitDefaultValue = false)] public double? ScaleFrom { get; set; }
        [DataMember(Order = 11, EmitDefaultValue = false)] public double? DegreesFrom { get; set; }
        [DataMember(Order = 12, EmitDefaultValue = false)] public string ColorFrom { get; set; }
        [DataMember(Order = 13, EmitDefaultValue = false)] public string ColorTo { get; set; }
        [DataMember(Order = 14, EmitDefaultValue = false)] public AnimationColorTarget ColorTarget { get; set; }
        [DataMember(Order = 15, EmitDefaultValue = false)] public double ColorJumpProgress { get; set; } = 1;
        [DataMember(Order = 16, EmitDefaultValue = false)] public AnimationWipeDirection WipeDirection { get; set; }
        [DataMember(Order = 17, EmitDefaultValue = false)] public AnimationWipePattern WipePattern { get; set; }
        [DataMember(Order = 18, EmitDefaultValue = false)] public int WipeSpokes { get; set; } = 1;

        [OnDeserializing]
        private void SetDefaults(StreamingContext context)
        {
            WipeSpokes = 1;
            ColorJumpProgress = 1;
        }

        public BoardAnimation Clone(IDictionary<string, string> map = null)
        {
            var copy = (BoardAnimation)MemberwiseClone();
            if (map != null && map.TryGetValue(TargetId, out string id)) copy.TargetId = id;
            copy.Path = Path?.Select(p => new MotionPoint { X = p.X, Y = p.Y }).ToList();
            return copy;
        }

        public bool IsEntrance => Effect == AnimationEffect.Appear || Effect == AnimationEffect.FadeIn ||
            Effect == AnimationEffect.FlyIn || Effect == AnimationEffect.WipeIn;

        public bool IsExit => Effect == AnimationEffect.Disappear || Effect == AnimationEffect.FadeOut ||
            Effect == AnimationEffect.FlyOut || Effect == AnimationEffect.WipeOut;

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(TargetId) || !Enum.IsDefined(typeof(AnimationEffect), Effect) ||
                !Enum.IsDefined(typeof(AnimationTrigger), Trigger) || DurationMs < 0 || DurationMs > 60000 ||
                DelayMs < 0 || DelayMs > 60000 || !InRange(OffsetX, 100000) || !InRange(OffsetY, 100000) ||
                !(Scale >= 0.01 && Scale <= 100) || !InRange(Degrees, 3600) ||
                (ScaleFrom.HasValue && !(ScaleFrom.Value >= 0.001 && ScaleFrom.Value <= 100)) ||
                (DegreesFrom.HasValue && !InRange(DegreesFrom.Value, 3600)) ||
                (Effect == AnimationEffect.Color &&
                    (!BoardDocument.IsValidColor(ColorFrom) || !BoardDocument.IsValidColor(ColorTo) ||
                     !Enum.IsDefined(typeof(AnimationColorTarget), ColorTarget) ||
                     double.IsNaN(ColorJumpProgress) || double.IsInfinity(ColorJumpProgress) ||
                     ColorJumpProgress < 0 || ColorJumpProgress > 1)) ||
                !Enum.IsDefined(typeof(AnimationWipeDirection), WipeDirection) ||
                !Enum.IsDefined(typeof(AnimationWipePattern), WipePattern) || WipeSpokes < 1 || WipeSpokes > 8)
                throw new InvalidOperationException("动画的目标、效果、时间或变换参数无效。");
            if ((Effect == AnimationEffect.Path && (Path == null || Path.Count < 2)) ||
                (Path != null && (Path.Count > 2048 || Path.Any(p => p == null || !InRange(p.X, 100000) || !InRange(p.Y, 100000)))))
                throw new InvalidOperationException("自定义路径需要 2 至 2048 个有效坐标点。");
        }

        private static bool InRange(double value, double limit) => value >= -limit && value <= limit;
    }

    [DataContract]
    public sealed class BoardInteraction
    {
        [DataMember(Order = 0)] public InteractionAction Action { get; set; }
        [DataMember(Order = 1, EmitDefaultValue = false)] public string TargetId { get; set; }

        public bool NeedsTarget => Action != InteractionAction.Return && Action != InteractionAction.CloneSelf;

        public BoardInteraction Clone() => (BoardInteraction)MemberwiseClone();

        // A deleted target keeps its ID for undo and for explicit repair in the editor.
        public void Validate()
        {
            if (!Enum.IsDefined(typeof(InteractionAction), Action) ||
                (NeedsTarget && string.IsNullOrWhiteSpace(TargetId)))
                throw new InvalidOperationException("对象关联的操作或目标无效。");
        }

        public void Remap(IDictionary<string, string> elementIds, string sourcePageId, string destinationPageId)
        {
            if (!NeedsTarget) return;
            if (Action == InteractionAction.GoToPage)
            {
                if (TargetId == sourcePageId) TargetId = destinationPageId;
            }
            else if (elementIds.TryGetValue(TargetId, out string id)) TargetId = id;
        }
    }
}
