using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class StrokeGeometryBuilder
    {
        private const int MaximumSubdivisionsPerSegment = 6;
        private const int RoundJoinSegments = 8;
        private const double MaximumSampleSpacing = 8;

        public static Geometry Create(BoardStroke stroke, double coordinateScale = 1)
        {
            if (stroke == null) throw new ArgumentNullException(nameof(stroke));
            if (!IsFinite(coordinateScale) || coordinateScale <= 0)
                throw new ArgumentOutOfRangeException(nameof(coordinateScale));

            List<Sample> samples = CreateSamples(stroke);
            if (samples.Count == 0) return Geometry.Empty;

            if (samples.Count == 1)
            {
                Sample sample = samples[0];
                double radius = sample.Width * coordinateScale / 2;
                var dot = new EllipseGeometry(Scale(sample.Position, coordinateScale), radius, radius);
                dot.Freeze();
                return dot;
            }

            var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (StreamGeometryContext context = geometry.Open())
            {
                for (int index = 1; index < samples.Count; index++)
                    AddSegment(context, samples[index - 1], samples[index], coordinateScale);

                foreach (Sample sample in samples)
                    AddRoundJoin(context, sample, coordinateScale);
            }

            geometry.Freeze();
            return geometry;
        }

        internal static IList<Point> GetSmoothedCenterline(BoardStroke stroke)
        {
            return CreateSamples(stroke).ConvertAll(sample => sample.Position);
        }

        internal static double GetPressureWidthFactor(double pressure)
        {
            return 0.25 + 1.5 * Math.Max(0, Math.Min(1, pressure));
        }

        private static List<Sample> CreateSamples(BoardStroke stroke)
        {
            var samples = new List<Sample>();
            if (stroke.Points == null || stroke.Points.Count == 0) return samples;

            if (stroke.Points.Count == 1)
            {
                samples.Add(CreateSample(stroke, stroke.Points[0]));
                return samples;
            }

            for (int segment = 0; segment < stroke.Points.Count - 1; segment++)
            {
                BoardStrokePoint first = stroke.Points[segment];
                BoardStrokePoint second = stroke.Points[segment + 1];
                BoardStrokePoint previous = stroke.Points[Math.Max(0, segment - 1)];
                BoardStrokePoint next = stroke.Points[Math.Min(stroke.Points.Count - 1, segment + 2)];
                double distance = Distance(first, second);
                int subdivisions = Math.Max(2, Math.Min(MaximumSubdivisionsPerSegment,
                    (int)Math.Ceiling(distance / MaximumSampleSpacing)));

                for (int step = 0; step < subdivisions; step++)
                {
                    double amount = step / (double)subdivisions;
                    samples.Add(Interpolate(stroke, previous, first, second, next, amount));
                }
            }

            samples.Add(CreateSample(stroke, stroke.Points[stroke.Points.Count - 1]));
            return samples;
        }

        private static Sample Interpolate(BoardStroke stroke, BoardStrokePoint p0, BoardStrokePoint p1,
            BoardStrokePoint p2, BoardStrokePoint p3, double amount)
        {
            double pressure = stroke.PressureSensitive
                ? Clamp(Interpolate(p0.Pressure, p1.Pressure, p2.Pressure, p3.Pressure, amount), 0, 1)
                : 1;
            double width = stroke.Thickness * (stroke.PressureSensitive ? GetPressureWidthFactor(pressure) : 1);
            return new Sample(
                new Point(Interpolate(p0.X, p1.X, p2.X, p3.X, amount),
                    Interpolate(p0.Y, p1.Y, p2.Y, p3.Y, amount)),
                width);
        }

        private static Sample CreateSample(BoardStroke stroke, BoardStrokePoint point)
        {
            double pressure = stroke.PressureSensitive ? Clamp(point.Pressure, 0, 1) : 1;
            double width = stroke.Thickness * (stroke.PressureSensitive ? GetPressureWidthFactor(pressure) : 1);
            return new Sample(new Point(point.X, point.Y), width);
        }

        private static double Interpolate(double p0, double p1, double p2, double p3, double amount)
        {
            double squared = amount * amount;
            double cubed = squared * amount;
            return 0.5 * ((2 * p1) + (-p0 + p2) * amount +
                (2 * p0 - 5 * p1 + 4 * p2 - p3) * squared +
                (-p0 + 3 * p1 - 3 * p2 + p3) * cubed);
        }

        private static void AddSegment(StreamGeometryContext context, Sample first, Sample second, double scale)
        {
            Vector direction = second.Position - first.Position;
            if (direction.LengthSquared < 0.000001) return;
            direction.Normalize();
            Vector normal = new Vector(-direction.Y, direction.X);
            double firstRadius = first.Width * scale / 2;
            double secondRadius = second.Width * scale / 2;
            Point firstUpper = Scale(first.Position, scale) + normal * firstRadius;
            Point secondUpper = Scale(second.Position, scale) + normal * secondRadius;
            Point secondLower = Scale(second.Position, scale) - normal * secondRadius;
            Point firstLower = Scale(first.Position, scale) - normal * firstRadius;

            context.BeginFigure(firstUpper, true, true);
            context.LineTo(secondUpper, true, true);
            context.LineTo(secondLower, true, true);
            context.LineTo(firstLower, true, true);
        }

        private static void AddRoundJoin(StreamGeometryContext context, Sample sample, double scale)
        {
            double radius = sample.Width * scale / 2;
            Point center = Scale(sample.Position, scale);
            const double fullTurn = Math.PI * 2;
            var first = new Point(center.X + radius, center.Y);
            context.BeginFigure(first, true, true);
            for (int index = 1; index < RoundJoinSegments; index++)
            {
                double angle = -fullTurn * index / RoundJoinSegments;
                context.LineTo(new Point(center.X + Math.Cos(angle) * radius,
                    center.Y + Math.Sin(angle) * radius), true, true);
            }
        }

        private static Point Scale(Point point, double scale)
        {
            return new Point(point.X * scale, point.Y * scale);
        }

        private static double Distance(BoardStrokePoint first, BoardStrokePoint second)
        {
            double x = second.X - first.X;
            double y = second.Y - first.Y;
            return Math.Sqrt(x * x + y * y);
        }

        private static double Clamp(double value, double minimum, double maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private struct Sample
        {
            public Sample(Point position, double width)
            {
                Position = position;
                Width = width;
            }

            public Point Position { get; }
            public double Width { get; }
        }
    }
}
