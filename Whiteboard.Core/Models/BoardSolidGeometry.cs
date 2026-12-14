using System;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public enum SolidGeometryKind
    {
        [EnumMember] Cube,
        [EnumMember] Cuboid,
        [EnumMember] Cylinder,
        [EnumMember] TriangularPrism,
        [EnumMember] StackedCubes
    }

    [DataContract]
    public sealed class BoardSolidGeometry
    {
        public const double DrawingWidth = 420;
        public const double DrawingHeight = 318;
        public const double HeaderHeight = 76;
        public const double DefaultElementHeight = HeaderHeight + DrawingHeight;

        [DataMember(Order = 0)] public SolidGeometryKind Kind { get; set; }
        [DataMember(Order = 1)] public double YawDegrees { get; set; } = 35;
        [DataMember(Order = 2)] public double PitchDegrees { get; set; } = 22;
        [DataMember(Order = 3)] public bool SectionEnabled { get; set; }
        [DataMember(Order = 4)] public double SectionPosition { get; set; } = 0.5;
        [DataMember(Order = 5)] public int StackColumns { get; set; } = 2;
        [DataMember(Order = 6)] public int StackRows { get; set; } = 2;
        [DataMember(Order = 7)] public int StackLayers { get; set; } = 2;

        public BoardSolidGeometry Clone() => new BoardSolidGeometry
        {
            Kind = Kind,
            YawDegrees = YawDegrees,
            PitchDegrees = PitchDegrees,
            SectionEnabled = SectionEnabled,
            SectionPosition = SectionPosition,
            StackColumns = StackColumns,
            StackRows = StackRows,
            StackLayers = StackLayers
        };

        public void SetKind(SolidGeometryKind kind)
        {
            if (!Enum.IsDefined(typeof(SolidGeometryKind), kind))
                throw new ArgumentOutOfRangeException(nameof(kind));
            Kind = kind;
        }

        public void SetRotation(double yawDegrees, double pitchDegrees)
        {
            if (!IsFinite(yawDegrees) || !IsFinite(pitchDegrees))
                throw new ArgumentOutOfRangeException(nameof(yawDegrees));
            YawDegrees = NormalizeYaw(yawDegrees);
            PitchDegrees = Clamp(pitchDegrees, -70, 70);
        }

        public void Rotate(double yawDelta, double pitchDelta)
        {
            SetRotation(YawDegrees + yawDelta, PitchDegrees + pitchDelta);
        }

        public void SetSectionEnabled(bool enabled) => SectionEnabled = enabled;

        public void SetSectionPosition(double position)
        {
            if (!IsFinite(position) || position < 0.1 || position > 0.9)
                throw new ArgumentOutOfRangeException(nameof(position));
            SectionPosition = position;
        }

        public void SetStackDimensions(int columns, int rows, int layers)
        {
            if (columns < 1 || columns > 5) throw new ArgumentOutOfRangeException(nameof(columns));
            if (rows < 1 || rows > 5) throw new ArgumentOutOfRangeException(nameof(rows));
            if (layers < 1 || layers > 5) throw new ArgumentOutOfRangeException(nameof(layers));
            StackColumns = columns;
            StackRows = rows;
            StackLayers = layers;
        }

        public void Validate()
        {
            if (!Enum.IsDefined(typeof(SolidGeometryKind), Kind) ||
                !IsFinite(YawDegrees) || YawDegrees < 0 || YawDegrees >= 360 ||
                !IsFinite(PitchDegrees) || PitchDegrees < -70 || PitchDegrees > 70 ||
                !IsFinite(SectionPosition) || SectionPosition < 0.1 || SectionPosition > 0.9 ||
                StackColumns < 1 || StackColumns > 5 ||
                StackRows < 1 || StackRows > 5 ||
                StackLayers < 1 || StackLayers > 5)
                throw new InvalidOperationException("立体几何的形状、旋转、截面或堆叠尺寸无效。");
        }

        private static double NormalizeYaw(double value)
        {
            value %= 360;
            return value < 0 ? value + 360 : value;
        }

        private static double Clamp(double value, double minimum, double maximum) =>
            Math.Max(minimum, Math.Min(maximum, value));

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
