using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    public enum ShapeGradientKind
    {
        Linear,
        Radial
    }

    [DataContract]
    public sealed class ShapeGradientStop
    {
        [DataMember(Order = 0)] public double Offset { get; set; }
        [DataMember(Order = 1)] public string Color { get; set; }

        public ShapeGradientStop Clone() => (ShapeGradientStop)MemberwiseClone();

        public void Validate()
        {
            if (double.IsNaN(Offset) || double.IsInfinity(Offset) || Offset < 0 || Offset > 1 ||
                !BoardDocument.IsValidColor(Color))
                throw new InvalidOperationException("渐变色标的位置或颜色无效。");
        }
    }

    [DataContract]
    public sealed class ShapeAppearance
    {
        [DataMember(Order = 0)] public string Outline { get; set; } = "#708090";
        [DataMember(Order = 1)] public double Thickness { get; set; } = 1;
        [DataMember(Order = 2, EmitDefaultValue = false)] public string GradientEnd { get; set; }
        [DataMember(Order = 3)] public bool Horizontal { get; set; }
        [DataMember(Order = 4, EmitDefaultValue = false)] public List<ShapeGradientStop> GradientStops { get; set; }
        [DataMember(Order = 5)] public ShapeGradientKind GradientKind { get; set; }
        [DataMember(Order = 6, EmitDefaultValue = false)] public double? GradientAngle { get; set; }
        // PresentationML radial gradients may move the focus and the end rectangle
        // away from the geometric center. Values are normalized to the shape bounds.
        [DataMember(Order = 7, EmitDefaultValue = false)] public double? RadialCenterX { get; set; }
        [DataMember(Order = 8, EmitDefaultValue = false)] public double? RadialCenterY { get; set; }
        [DataMember(Order = 9, EmitDefaultValue = false)] public double? RadialOriginX { get; set; }
        [DataMember(Order = 10, EmitDefaultValue = false)] public double? RadialOriginY { get; set; }
        [DataMember(Order = 11, EmitDefaultValue = false)] public double? RadialRadiusX { get; set; }
        [DataMember(Order = 12, EmitDefaultValue = false)] public double? RadialRadiusY { get; set; }

        public ShapeAppearance Clone()
        {
            var clone = (ShapeAppearance)MemberwiseClone();
            clone.GradientStops = GradientStops?.Select(stop => stop.Clone()).ToList();
            return clone;
        }

        public void Validate()
        {
            if (!BoardDocument.IsValidColor(Outline) || (GradientEnd != null && !BoardDocument.IsValidColor(GradientEnd)) ||
                !(Thickness >= 0 && Thickness <= 24) ||
                !Enum.IsDefined(typeof(ShapeGradientKind), GradientKind) ||
                (GradientAngle.HasValue && (double.IsNaN(GradientAngle.Value) || double.IsInfinity(GradientAngle.Value) ||
                    GradientAngle.Value < 0 || GradientAngle.Value >= 360)) ||
                (RadialCenterX.HasValue && !InRange(RadialCenterX.Value)) ||
                (RadialCenterY.HasValue && !InRange(RadialCenterY.Value)) ||
                (RadialOriginX.HasValue && !InRange(RadialOriginX.Value)) ||
                (RadialOriginY.HasValue && !InRange(RadialOriginY.Value)) ||
                (RadialRadiusX.HasValue && !PositiveRange(RadialRadiusX.Value)) ||
                (RadialRadiusY.HasValue && !PositiveRange(RadialRadiusY.Value)) ||
                (GradientStops != null && (GradientStops.Count < 2 || GradientStops.Count > 32 ||
                    GradientStops.Any(stop => stop == null))))
                throw new InvalidOperationException("形状边框或渐变设置无效。");

            if (GradientStops == null) return;
            double previousOffset = -1;
            foreach (ShapeGradientStop stop in GradientStops)
            {
                stop.Validate();
                if (stop.Offset < previousOffset)
                    throw new InvalidOperationException("渐变色标必须按位置递增排列。");
                previousOffset = stop.Offset;
            }
        }

        private static bool InRange(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0 && value <= 1;
        private static bool PositiveRange(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value > 0 && value <= 1;
    }
}
