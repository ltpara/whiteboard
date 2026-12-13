using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    public enum VectorKind
    {
        Triangle, Trapezoid, Diamond, Parallelogram, RoundedRectangle, RegularPolygon, Polygon,
        Polyline, Curve, FreeCurve, Arc, DoubleArrow, BlockArrow, CurvedArrow,
        Balloon, Process, Decision, Terminal, Document, Connector, Star, Heart,
        Sector, Semicircle, Angle, RightAngle
    }

    [DataContract]
    public sealed class VectorShape
    {
        [DataMember(Order = 0)] public VectorKind Kind { get; set; }
        [DataMember(Order = 1)] public int Sides { get; set; } = 6;
        [DataMember(Order = 2, EmitDefaultValue = false)] public List<MotionPoint> Points { get; set; }

        public bool IsPath => Kind == VectorKind.Polygon || Kind == VectorKind.Polyline || Kind == VectorKind.FreeCurve;
        public bool IsOpen => Kind == VectorKind.Polyline || Kind == VectorKind.FreeCurve || Kind == VectorKind.Curve ||
            Kind == VectorKind.Arc || Kind == VectorKind.DoubleArrow || Kind == VectorKind.Connector ||
            Kind == VectorKind.Angle || Kind == VectorKind.RightAngle;

        public VectorShape Clone() => new VectorShape
        {
            Kind = Kind, Sides = Sides,
            Points = Points?.Select(p => new MotionPoint { X = p.X, Y = p.Y }).ToList()
        };

        public void Validate()
        {
            if (!Enum.IsDefined(typeof(VectorKind), Kind) || Sides < 3 || Sides > 64)
                throw new InvalidOperationException("图形类型或边数无效。");
            if (!IsPath && Points == null) return;
            if (!IsPath || Points == null || Points.Count < (Kind == VectorKind.Polygon ? 3 : 2) || Points.Count > 2048 ||
                Points.Any(p => p == null || !(p.X >= 0 && p.X <= 1 && p.Y >= 0 && p.Y <= 1)))
                throw new InvalidOperationException("自定义图形的顶点无效。");
        }
    }
}
