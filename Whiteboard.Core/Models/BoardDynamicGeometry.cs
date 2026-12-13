using System;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public enum DynamicGeometryConstraint
    {
        [EnumMember] Free,
        [EnumMember] RightAngleAtA,
        [EnumMember] IsoscelesAtA
    }

    [DataContract]
    public sealed class BoardDynamicGeometry
    {
        public const double DrawingWidth = 420;
        public const double DrawingHeight = 292;
        public const double MinimumSideLength = 12;
        public const double DefaultElementHeight = 330;
        public const double HeaderHeight = 38;

        [DataMember(Order = 0)] public DynamicGeometryConstraint Constraint { get; set; }
        [DataMember(Order = 1)] public MotionPoint A { get; set; } = new MotionPoint { X = 62, Y = 238 };
        [DataMember(Order = 2)] public MotionPoint B { get; set; } = new MotionPoint { X = 344, Y = 238 };
        [DataMember(Order = 3)] public MotionPoint C { get; set; } = new MotionPoint { X = 132, Y = 46 };

        public BoardDynamicGeometry Clone() => new BoardDynamicGeometry
        {
            Constraint = Constraint,
            A = Copy(A),
            B = Copy(B),
            C = Copy(C)
        };

        public void SetConstraint(DynamicGeometryConstraint constraint)
        {
            if (!Enum.IsDefined(typeof(DynamicGeometryConstraint), constraint))
                throw new ArgumentOutOfRangeException(nameof(constraint));
            BoardDynamicGeometry before = Clone();
            Constraint = constraint;
            if (constraint == DynamicGeometryConstraint.RightAngleAtA)
                ConstrainRightAngleFromB();
            else if (constraint == DynamicGeometryConstraint.IsoscelesAtA)
                ConstrainEqualSidesFromB();
            FitIntoDrawingArea();
            RestoreIfInvalid(before);
        }

        public void MovePoint(string name, double x, double y)
        {
            BoardDynamicGeometry before = Clone();
            MotionPoint point = GetPoint(name);
            if (!IsFinite(x) || !IsFinite(y)) throw new ArgumentOutOfRangeException(nameof(x));
            double oldX = point.X, oldY = point.Y;
            x = Clamp(x, 0, DrawingWidth);
            y = Clamp(y, 0, DrawingHeight);
            point.X = x;
            point.Y = y;

            if (name == "A")
            {
                double dx = x - oldX, dy = y - oldY;
                B.X += dx; B.Y += dy;
                C.X += dx; C.Y += dy;
            }
            else if (Constraint == DynamicGeometryConstraint.RightAngleAtA)
            {
                if (name == "B") ConstrainRightAngleFromB();
                else ConstrainRightAngleFromC(oldX, oldY);
            }
            else if (Constraint == DynamicGeometryConstraint.IsoscelesAtA)
            {
                if (name == "B") ConstrainEqualSidesFromB();
                else ConstrainEqualSidesFromC();
            }

            FitIntoDrawingArea();
            RestoreIfInvalid(before);
        }

        public DynamicGeometryMeasurements Measure()
        {
            double ab = Distance(A, B), bc = Distance(B, C), ca = Distance(C, A);
            return new DynamicGeometryMeasurements(ab, bc, ca,
                Angle(A, B, C), Angle(B, A, C), Angle(C, A, B));
        }

        public void Validate()
        {
            if (!Enum.IsDefined(typeof(DynamicGeometryConstraint), Constraint) ||
                !ValidPoint(A) || !ValidPoint(B) || !ValidPoint(C))
                throw new InvalidOperationException("动态几何的控制点或约束无效。");
            double ab = Distance(A, B), bc = Distance(B, C), ca = Distance(C, A);
            if (ab < MinimumSideLength || bc < MinimumSideLength || ca < MinimumSideLength)
                throw new InvalidOperationException("动态几何的顶点不能重合或过度接近。");
            double twiceArea = Math.Abs((B.X - A.X) * (C.Y - A.Y) - (B.Y - A.Y) * (C.X - A.X));
            if (twiceArea < MinimumSideLength * MinimumSideLength * 0.1)
                throw new InvalidOperationException("动态三角形不能退化为一条直线。");
            if (Constraint == DynamicGeometryConstraint.RightAngleAtA &&
                Math.Abs(Dot(A, B, A, C)) > Math.Max(1, ab * ca * 0.0001))
                throw new InvalidOperationException("动态几何的 A 点直角约束不成立。");
            if (Constraint == DynamicGeometryConstraint.IsoscelesAtA && Math.Abs(ab - ca) > 0.02)
                throw new InvalidOperationException("动态几何的 AB = AC 约束不成立。");
        }

        public static double Distance(MotionPoint first, MotionPoint second)
        {
            double dx = second.X - first.X, dy = second.Y - first.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public static double Angle(MotionPoint vertex, MotionPoint first, MotionPoint second)
        {
            double ax = first.X - vertex.X, ay = first.Y - vertex.Y;
            double bx = second.X - vertex.X, by = second.Y - vertex.Y;
            double denominator = Math.Sqrt(ax * ax + ay * ay) * Math.Sqrt(bx * bx + by * by);
            if (denominator < 1e-9) return 0;
            double cosine = Clamp((ax * bx + ay * by) / denominator, -1, 1);
            return Math.Acos(cosine) * 180 / Math.PI;
        }

        private void ConstrainRightAngleFromB()
        {
            double vx = B.X - A.X, vy = B.Y - A.Y;
            double length = Math.Sqrt(vx * vx + vy * vy);
            if (length < MinimumSideLength) return;
            double radius = Math.Max(MinimumSideLength, Distance(A, C));
            double px = -vy / length, py = vx / length;
            double sign = ((C.X - A.X) * px + (C.Y - A.Y) * py) < 0 ? -1 : 1;
            C.X = A.X + px * radius * sign;
            C.Y = A.Y + py * radius * sign;
        }

        private void ConstrainRightAngleFromC(double oldX, double oldY)
        {
            double vx = B.X - A.X, vy = B.Y - A.Y;
            double length = Math.Sqrt(vx * vx + vy * vy);
            if (length < MinimumSideLength) return;
            double px = -vy / length, py = vx / length;
            double dx = C.X - A.X, dy = C.Y - A.Y;
            double projection = dx * px + dy * py;
            if (Math.Abs(projection) < MinimumSideLength)
            {
                double oldProjection = (oldX - A.X) * px + (oldY - A.Y) * py;
                double sign = oldProjection < 0 ? -1 : 1;
                projection = sign * Math.Max(MinimumSideLength, Distance(A, C));
            }
            C.X = A.X + px * projection;
            C.Y = A.Y + py * projection;
        }

        private void ConstrainEqualSidesFromB()
        {
            double radius = Distance(A, B);
            if (radius < MinimumSideLength) return;
            double dx = C.X - A.X, dy = C.Y - A.Y;
            double length = Math.Sqrt(dx * dx + dy * dy);
            double cross = (B.X - A.X) * dy - (B.Y - A.Y) * dx;
            if (length < 1e-9) { dx = 0; dy = -1; length = 1; }
            if (Math.Abs(cross) < radius * radius * 0.001)
            {
                double ux = (B.X - A.X) / radius, uy = (B.Y - A.Y) / radius;
                double sign = cross < 0 ? -1 : 1;
                const double halfAngle = Math.PI / 3;
                dx = ux * Math.Cos(halfAngle) - sign * uy * Math.Sin(halfAngle);
                dy = uy * Math.Cos(halfAngle) + sign * ux * Math.Sin(halfAngle);
                length = 1;
            }
            C.X = A.X + dx / length * radius;
            C.Y = A.Y + dy / length * radius;
        }

        private void ConstrainEqualSidesFromC()
        {
            double radius = Distance(A, B);
            if (radius < MinimumSideLength) return;
            double dx = C.X - A.X, dy = C.Y - A.Y;
            double length = Math.Sqrt(dx * dx + dy * dy);
            if (length < 1e-9) { dx = 0; dy = -1; length = 1; }
            C.X = A.X + dx / length * radius;
            C.Y = A.Y + dy / length * radius;
        }

        private void RestoreIfInvalid(BoardDynamicGeometry before)
        {
            try { Validate(); }
            catch (InvalidOperationException)
            {
                Constraint = before.Constraint;
                A = Copy(before.A);
                B = Copy(before.B);
                C = Copy(before.C);
            }
        }

        private void FitIntoDrawingArea()
        {
            double minX = Math.Min(A.X, Math.Min(B.X, C.X));
            double maxX = Math.Max(A.X, Math.Max(B.X, C.X));
            double minY = Math.Min(A.Y, Math.Min(B.Y, C.Y));
            double maxY = Math.Max(A.Y, Math.Max(B.Y, C.Y));
            double spanX = maxX - minX, spanY = maxY - minY;
            double scale = Math.Min(1, Math.Min(spanX <= 0 ? 1 : DrawingWidth / spanX,
                spanY <= 0 ? 1 : DrawingHeight / spanY));
            if (scale < 1)
            {
                double centerX = (minX + maxX) / 2, centerY = (minY + maxY) / 2;
                ScalePoint(A, centerX, centerY, scale);
                ScalePoint(B, centerX, centerY, scale);
                ScalePoint(C, centerX, centerY, scale);
            }
            minX = Math.Min(A.X, Math.Min(B.X, C.X));
            maxX = Math.Max(A.X, Math.Max(B.X, C.X));
            minY = Math.Min(A.Y, Math.Min(B.Y, C.Y));
            maxY = Math.Max(A.Y, Math.Max(B.Y, C.Y));
            double shiftX = minX < 0 ? -minX : maxX > DrawingWidth ? DrawingWidth - maxX : 0;
            double shiftY = minY < 0 ? -minY : maxY > DrawingHeight ? DrawingHeight - maxY : 0;
            foreach (MotionPoint item in new[] { A, B, C })
            { item.X += shiftX; item.Y += shiftY; }
        }

        private static void ScalePoint(MotionPoint point, double centerX, double centerY, double scale)
        {
            point.X = centerX + (point.X - centerX) * scale;
            point.Y = centerY + (point.Y - centerY) * scale;
        }

        private MotionPoint GetPoint(string name) => name == "A" ? A : name == "B" ? B : name == "C" ? C :
            throw new ArgumentOutOfRangeException(nameof(name));
        private static MotionPoint Copy(MotionPoint point) => point == null ? null : new MotionPoint { X = point.X, Y = point.Y };
        private static bool ValidPoint(MotionPoint point) => point != null && IsFinite(point.X) && IsFinite(point.Y) &&
            point.X >= 0 && point.X <= DrawingWidth && point.Y >= 0 && point.Y <= DrawingHeight;
        private static double Dot(MotionPoint firstStart, MotionPoint firstEnd, MotionPoint secondStart, MotionPoint secondEnd) =>
            (firstEnd.X - firstStart.X) * (secondEnd.X - secondStart.X) +
            (firstEnd.Y - firstStart.Y) * (secondEnd.Y - secondStart.Y);
        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(maximum, value));
    }

    public sealed class DynamicGeometryMeasurements
    {
        public DynamicGeometryMeasurements(double ab, double bc, double ca, double angleA, double angleB, double angleC)
        { AB = ab; BC = bc; CA = ca; AngleA = angleA; AngleB = angleB; AngleC = angleC; }
        public double AB { get; }
        public double BC { get; }
        public double CA { get; }
        public double AngleA { get; }
        public double AngleB { get; }
        public double AngleC { get; }
    }
}
