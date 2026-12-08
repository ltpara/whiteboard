using System;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    public enum BoardTextDirection { Horizontal, VerticalRightToLeft, VerticalLeftToRight }

    [DataContract]
    public sealed class BoardTextEffects : IEquatable<BoardTextEffects>
    {
        [DataMember(Order = 0)] public double Opacity { get; set; } = 1;
        [DataMember(Order = 1)] public string ShadowColor { get; set; }
        [DataMember(Order = 2)] public double ShadowAngle { get; set; } = 315;
        [DataMember(Order = 3)] public double ShadowBlur { get; set; } = 4;
        [DataMember(Order = 4)] public double ShadowDistance { get; set; } = 4;
        [DataMember(Order = 5)] public double ShadowOpacity { get; set; } = 0.5;
        [DataMember(Order = 6)] public double ReflectionOpacity { get; set; }
        [DataMember(Order = 7)] public double ReflectionLength { get; set; } = 0.5;
        [DataMember(Order = 8)] public double ReflectionDistance { get; set; }
        [DataMember(Order = 9)] public string OutlineColor { get; set; }
        [DataMember(Order = 10)] public double OutlineWidth { get; set; } = 1;
        [DataMember(Order = 11)] public string GradientColor { get; set; }
        [DataMember(Order = 12)] public double Skew { get; set; }
        [DataMember(Order = 13)] public bool Masked { get; set; }

        public BoardTextEffects Clone() => (BoardTextEffects)MemberwiseClone();

        public bool HasDecoration => ShadowColor != null || OutlineColor != null && OutlineWidth > 0 ||
            ReflectionOpacity > 0 && ReflectionLength > 0 || Skew != 0;

        public bool Equals(BoardTextEffects other) => other != null && Opacity == other.Opacity &&
            ShadowColor == other.ShadowColor && ShadowAngle == other.ShadowAngle && ShadowBlur == other.ShadowBlur &&
            ShadowDistance == other.ShadowDistance && ShadowOpacity == other.ShadowOpacity &&
            ReflectionOpacity == other.ReflectionOpacity && ReflectionLength == other.ReflectionLength &&
            ReflectionDistance == other.ReflectionDistance && OutlineColor == other.OutlineColor &&
            OutlineWidth == other.OutlineWidth && GradientColor == other.GradientColor && Skew == other.Skew && Masked == other.Masked;

        public override bool Equals(object obj) => Equals(obj as BoardTextEffects);
        public override int GetHashCode() => Opacity.GetHashCode() ^ (ShadowColor?.GetHashCode() ?? 0) ^
            ReflectionOpacity.GetHashCode() ^ (OutlineColor?.GetHashCode() ?? 0) ^ (GradientColor?.GetHashCode() ?? 0);

        public void Validate()
        {
            if (!BoardRichText.InRange(Opacity, 0, 1) || !BoardRichText.InRange(ShadowAngle, 0, 360) ||
                !BoardRichText.InRange(ShadowBlur, 0, 100) || !BoardRichText.InRange(ShadowDistance, 0, 100) ||
                !BoardRichText.InRange(ShadowOpacity, 0, 1) || !BoardRichText.InRange(ReflectionOpacity, 0, 1) ||
                !BoardRichText.InRange(ReflectionLength, 0, 1) || !BoardRichText.InRange(ReflectionDistance, 0, 100) ||
                !BoardRichText.InRange(OutlineWidth, 0, 10) || !BoardRichText.InRange(Skew, -45, 45) ||
                ShadowColor != null && !BoardRichText.ValidColor(ShadowColor) ||
                OutlineColor != null && !BoardRichText.ValidColor(OutlineColor) ||
                GradientColor != null && !BoardRichText.ValidColor(GradientColor))
                throw new InvalidOperationException("文字效果参数无效。");
        }
    }
}
