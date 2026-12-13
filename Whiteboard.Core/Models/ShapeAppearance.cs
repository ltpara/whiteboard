using System;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public sealed class ShapeAppearance
    {
        [DataMember(Order = 0)] public string Outline { get; set; } = "#708090";
        [DataMember(Order = 1)] public double Thickness { get; set; } = 1;
        [DataMember(Order = 2, EmitDefaultValue = false)] public string GradientEnd { get; set; }
        [DataMember(Order = 3)] public bool Horizontal { get; set; }

        public ShapeAppearance Clone() => (ShapeAppearance)MemberwiseClone();
        public void Validate()
        {
            if (!BoardDocument.IsValidColor(Outline) || (GradientEnd != null && !BoardDocument.IsValidColor(GradientEnd)) ||
                !(Thickness >= 0 && Thickness <= 24)) throw new InvalidOperationException("形状边框或渐变设置无效。");
        }
    }
}
