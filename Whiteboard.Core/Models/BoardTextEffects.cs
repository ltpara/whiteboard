using System;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    public enum BoardTextDirection { Horizontal, VerticalRightToLeft, VerticalLeftToRight }
    public enum BoardTextTexture { None, Diagonal, CrossHatch, Speckle }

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
        [DataMember(Order = 14, EmitDefaultValue = false)] public string HaloColor { get; set; }
        [DataMember(Order = 15, EmitDefaultValue = false)] public double HaloRadius { get; set; }
        [DataMember(Order = 16, EmitDefaultValue = false)] public double HaloOpacity { get; set; }
        [DataMember(Order = 17, EmitDefaultValue = false)] public BoardTextTexture Texture { get; set; }
        [DataMember(Order = 18, EmitDefaultValue = false)] public string TextureColor { get; set; }
        [DataMember(Order = 19, EmitDefaultValue = false)] public string PerspectiveColor { get; set; }
        [DataMember(Order = 20, EmitDefaultValue = false)] public double PerspectiveAngle { get; set; }
        [DataMember(Order = 21, EmitDefaultValue = false)] public double PerspectiveDepth { get; set; }
        [DataMember(Order = 22, EmitDefaultValue = false)] public double PerspectiveBlur { get; set; }
        [DataMember(Order = 23, EmitDefaultValue = false)] public double PerspectiveOpacity { get; set; }
        [DataMember(Order = 24, EmitDefaultValue = false)] public string GradientMiddleColor { get; set; }
        [DataMember(Order = 25, EmitDefaultValue = false)] public string FillColor { get; set; }

        public BoardTextEffects Clone() => (BoardTextEffects)MemberwiseClone();

        public bool HasDecoration => ShadowColor != null || OutlineColor != null && OutlineWidth > 0 ||
            ReflectionOpacity > 0 && ReflectionLength > 0 || Skew != 0 ||
            HaloColor != null && HaloRadius > 0 && HaloOpacity > 0 ||
            PerspectiveColor != null && PerspectiveDepth > 0 && PerspectiveOpacity > 0;

        public bool Equals(BoardTextEffects other) => other != null && Opacity == other.Opacity &&
            ShadowColor == other.ShadowColor && ShadowAngle == other.ShadowAngle && ShadowBlur == other.ShadowBlur &&
            ShadowDistance == other.ShadowDistance && ShadowOpacity == other.ShadowOpacity &&
            ReflectionOpacity == other.ReflectionOpacity && ReflectionLength == other.ReflectionLength &&
            ReflectionDistance == other.ReflectionDistance && OutlineColor == other.OutlineColor &&
            OutlineWidth == other.OutlineWidth && GradientColor == other.GradientColor && Skew == other.Skew && Masked == other.Masked &&
            HaloColor == other.HaloColor && HaloRadius == other.HaloRadius && HaloOpacity == other.HaloOpacity &&
            Texture == other.Texture && TextureColor == other.TextureColor &&
            PerspectiveColor == other.PerspectiveColor && PerspectiveAngle == other.PerspectiveAngle &&
            PerspectiveDepth == other.PerspectiveDepth && PerspectiveBlur == other.PerspectiveBlur &&
            PerspectiveOpacity == other.PerspectiveOpacity && GradientMiddleColor == other.GradientMiddleColor && FillColor == other.FillColor;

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
                !BoardRichText.InRange(HaloRadius, 0, 100) || !BoardRichText.InRange(HaloOpacity, 0, 1) ||
                !BoardRichText.InRange(PerspectiveAngle, 0, 180) || !BoardRichText.InRange(PerspectiveDepth, 0, 1) ||
                !BoardRichText.InRange(PerspectiveBlur, 0, 100) || !BoardRichText.InRange(PerspectiveOpacity, 0, 1) ||
                !Enum.IsDefined(typeof(BoardTextTexture), Texture) ||
                Texture != BoardTextTexture.None && !BoardRichText.ValidColor(TextureColor) ||
                ShadowColor != null && !BoardRichText.ValidColor(ShadowColor) ||
                OutlineColor != null && !BoardRichText.ValidColor(OutlineColor) ||
                GradientColor != null && !BoardRichText.ValidColor(GradientColor) ||
                HaloColor != null && !BoardRichText.ValidColor(HaloColor) ||
                PerspectiveColor != null && !BoardRichText.ValidColor(PerspectiveColor) ||
                GradientMiddleColor != null && !BoardRichText.ValidColor(GradientMiddleColor) ||
                FillColor != null && !BoardRichText.ValidColor(FillColor))
                throw new InvalidOperationException("文字效果参数无效。");
        }
    }
}
