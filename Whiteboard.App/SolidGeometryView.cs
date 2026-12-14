using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class SolidGeometryView
    {
        private static readonly Color BaseColor = Color.FromRgb(72, 124, 203);
        private static readonly Color EdgeColor = Color.FromRgb(34, 61, 103);
        private static readonly Color SectionColor = Color.FromArgb(190, 250, 181, 84);
        private static readonly Typeface LabelTypeface = new Typeface("Segoe UI");

        public static void Draw(DrawingContext drawing, BoardSolidGeometry geometry, Rect bounds)
        {
            if (drawing == null || geometry == null || bounds.Width <= 0 || bounds.Height <= 0) return;

            List<Face> faces = CreateFaces(geometry);
            if (faces.Count == 0) return;
            var points = faces.SelectMany(face => face.Points).ToList();
            List<WorldPoint> section = geometry.SectionEnabled ? CreateSection(faces, geometry.SectionPosition) : new List<WorldPoint>();
            points.AddRange(section);
            ViewProjection projection = new ViewProjection(geometry, points, bounds);

            foreach (Face face in faces.OrderBy(face => face.Points.Average(point => projection.Project(point).Depth)))
            {
                List<ProjectedPoint> projected = face.Points.Select(projection.Project).ToList();
                Geometry faceGeometry = CreatePolygon(projected);
                drawing.DrawGeometry(CreateFaceBrush(face), new Pen(new SolidColorBrush(EdgeColor), 1.2), faceGeometry);
                if (face.Udivisions > 1 || face.Vdivisions > 1)
                    DrawGrid(drawing, face, projection);
            }

            if (section.Count >= 3)
            {
                List<ProjectedPoint> projected = section.Select(projection.Project).ToList();
                Geometry sectionGeometry = CreatePolygon(projected);
                drawing.DrawGeometry(new SolidColorBrush(SectionColor),
                    new Pen(new SolidColorBrush(Color.FromRgb(189, 113, 35)), 1.5), sectionGeometry);
                DrawSectionCaption(drawing, bounds, geometry.SectionPosition);
            }
        }

        private static List<Face> CreateFaces(BoardSolidGeometry geometry)
        {
            if (geometry.Kind == SolidGeometryKind.Cylinder) return CreateCylinderFaces();
            if (geometry.Kind == SolidGeometryKind.TriangularPrism) return CreateTriangularPrismFaces();
            if (geometry.Kind == SolidGeometryKind.StackedCubes)
                return CreateBoxFaces(geometry.StackColumns, geometry.StackRows, geometry.StackLayers,
                    geometry.StackColumns, geometry.StackRows, geometry.StackLayers);
            if (geometry.Kind == SolidGeometryKind.Cuboid)
                return CreateBoxFaces(2.6, 1.8, 1.45, 1, 1, 1);
            return CreateBoxFaces(2, 2, 2, 1, 1, 1);
        }

        private static List<Face> CreateBoxFaces(double width, double depth, double height,
            int columns, int rows, int layers)
        {
            double x = width / 2, y = depth / 2, z = height / 2;
            return new List<Face>
            {
                new Face(new[] { P(-x, -y, -z), P(x, -y, -z), P(x, -y, z), P(-x, -y, z) }, columns, layers),
                new Face(new[] { P(-x, y, -z), P(x, y, -z), P(x, y, z), P(-x, y, z) }, columns, layers),
                new Face(new[] { P(x, -y, -z), P(x, y, -z), P(x, y, z), P(x, -y, z) }, rows, layers),
                new Face(new[] { P(-x, -y, -z), P(-x, y, -z), P(-x, y, z), P(-x, -y, z) }, rows, layers),
                new Face(new[] { P(-x, -y, z), P(x, -y, z), P(x, y, z), P(-x, y, z) }, columns, rows),
                new Face(new[] { P(-x, -y, -z), P(x, -y, -z), P(x, y, -z), P(-x, y, -z) }, columns, rows)
            };
        }

        private static List<Face> CreateCylinderFaces()
        {
            const int segments = 24;
            const double radius = 0.95;
            const double halfHeight = 1.2;
            var bottom = new List<WorldPoint>();
            var top = new List<WorldPoint>();
            for (int index = 0; index < segments; index++)
            {
                double angle = Math.PI * 2 * index / segments;
                double x = Math.Cos(angle) * radius;
                double y = Math.Sin(angle) * radius;
                bottom.Add(P(x, y, -halfHeight));
                top.Add(P(x, y, halfHeight));
            }

            var faces = new List<Face> { new Face(bottom), new Face(top) };
            for (int index = 0; index < segments; index++)
            {
                int next = (index + 1) % segments;
                faces.Add(new Face(new[] { bottom[index], bottom[next], top[next], top[index] }));
            }
            return faces;
        }

        private static List<Face> CreateTriangularPrismFaces()
        {
            WorldPoint a = P(-1.15, -0.85, -0.95);
            WorldPoint b = P(1.15, -0.85, -0.95);
            WorldPoint c = P(0, -0.85, 1.05);
            WorldPoint d = P(-1.15, 0.85, -0.95);
            WorldPoint e = P(1.15, 0.85, -0.95);
            WorldPoint f = P(0, 0.85, 1.05);
            return new List<Face>
            {
                new Face(new[] { a, b, c }),
                new Face(new[] { d, f, e }),
                new Face(new[] { a, d, e, b }),
                new Face(new[] { b, e, f, c }),
                new Face(new[] { c, f, d, a })
            };
        }

        private static List<WorldPoint> CreateSection(IEnumerable<Face> faces, double position)
        {
            double minimumZ = faces.SelectMany(face => face.Points).Min(point => point.Z);
            double maximumZ = faces.SelectMany(face => face.Points).Max(point => point.Z);
            double sectionZ = minimumZ + (maximumZ - minimumZ) * position;
            var intersections = new List<WorldPoint>();

            foreach (Face face in faces)
            {
                for (int index = 0; index < face.Points.Count; index++)
                {
                    WorldPoint first = face.Points[index];
                    WorldPoint second = face.Points[(index + 1) % face.Points.Count];
                    bool crosses = (first.Z < sectionZ && second.Z > sectionZ) ||
                        (second.Z < sectionZ && first.Z > sectionZ);
                    if (!crosses) continue;
                    double amount = (sectionZ - first.Z) / (second.Z - first.Z);
                    AddUnique(intersections, new WorldPoint(
                        first.X + (second.X - first.X) * amount,
                        first.Y + (second.Y - first.Y) * amount,
                        sectionZ));
                }
            }

            if (intersections.Count < 3) return new List<WorldPoint>();
            double centerX = intersections.Average(point => point.X);
            double centerY = intersections.Average(point => point.Y);
            return intersections.OrderBy(point => Math.Atan2(point.Y - centerY, point.X - centerX)).ToList();
        }

        private static void AddUnique(List<WorldPoint> points, WorldPoint candidate)
        {
            if (points.Any(point => DistanceSquared(point, candidate) < 0.000001)) return;
            points.Add(candidate);
        }

        private static double DistanceSquared(WorldPoint first, WorldPoint second)
        {
            double x = first.X - second.X;
            double y = first.Y - second.Y;
            double z = first.Z - second.Z;
            return x * x + y * y + z * z;
        }

        private static Brush CreateFaceBrush(Face face)
        {
            if (face.Points.Count < 3) return new SolidColorBrush(BaseColor);
            WorldPoint first = face.Points[0];
            WorldPoint second = face.Points[1];
            WorldPoint third = face.Points[2];
            double ax = second.X - first.X;
            double ay = second.Y - first.Y;
            double az = second.Z - first.Z;
            double bx = third.X - first.X;
            double by = third.Y - first.Y;
            double bz = third.Z - first.Z;
            double nx = ay * bz - az * by;
            double ny = az * bx - ax * bz;
            double nz = ax * by - ay * bx;
            double normalLength = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (normalLength > 0)
            {
                nx /= normalLength;
                ny /= normalLength;
                nz /= normalLength;
            }
            double lightDot = Math.Abs(nx * -0.4 + ny * -0.6 + nz * 0.7);
            double brightness = 0.56 + Math.Min(0.42, lightDot * 0.42);
            return new SolidColorBrush(Color.FromRgb(
                (byte)(BaseColor.R * brightness),
                (byte)(BaseColor.G * brightness),
                (byte)(BaseColor.B * brightness)));
        }

        private static void DrawGrid(DrawingContext drawing, Face face, ViewProjection projection)
        {
            if (face.Points.Count != 4) return;
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(130, 25, 47, 83)), 0.9);
            WorldPoint first = face.Points[0];
            WorldPoint second = face.Points[1];
            WorldPoint third = face.Points[2];
            WorldPoint fourth = face.Points[3];
            for (int index = 1; index < face.Udivisions; index++)
            {
                double amount = (double)index / face.Udivisions;
                WorldPoint start = Interpolate(first, second, amount);
                WorldPoint end = Interpolate(fourth, third, amount);
                DrawLine(drawing, projection, start, end, pen);
            }
            for (int index = 1; index < face.Vdivisions; index++)
            {
                double amount = (double)index / face.Vdivisions;
                WorldPoint start = Interpolate(first, fourth, amount);
                WorldPoint end = Interpolate(second, third, amount);
                DrawLine(drawing, projection, start, end, pen);
            }
        }

        private static void DrawLine(DrawingContext drawing, ViewProjection projection,
            WorldPoint first, WorldPoint second, Pen pen)
        {
            ProjectedPoint start = projection.Project(first);
            ProjectedPoint end = projection.Project(second);
            drawing.DrawLine(pen, new Point(start.X, start.Y), new Point(end.X, end.Y));
        }

        private static WorldPoint Interpolate(WorldPoint first, WorldPoint second, double amount) =>
            new WorldPoint(first.X + (second.X - first.X) * amount,
                first.Y + (second.Y - first.Y) * amount,
                first.Z + (second.Z - first.Z) * amount);

        private static Geometry CreatePolygon(IList<ProjectedPoint> points)
        {
            var polygon = new StreamGeometry();
            using (StreamGeometryContext context = polygon.Open())
            {
                context.BeginFigure(new Point(points[0].X, points[0].Y), true, true);
                for (int index = 1; index < points.Count; index++)
                    context.LineTo(new Point(points[index].X, points[index].Y), true, false);
            }
            polygon.Freeze();
            return polygon;
        }

        private static void DrawSectionCaption(DrawingContext drawing, Rect bounds, double position)
        {
            string text = "水平截面 · " + Math.Round(position * 100).ToString(CultureInfo.InvariantCulture) + "%";
            var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                LabelTypeface, 11, new SolidColorBrush(Color.FromRgb(111, 74, 26)), 1.0);
            Rect background = new Rect(bounds.Left + 8, bounds.Top + 8, formatted.Width + 14, formatted.Height + 8);
            drawing.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(230, 255, 248, 228)), null,
                background, 4, 4);
            drawing.DrawText(formatted, new Point(background.Left + 7, background.Top + 4));
        }

        private static WorldPoint P(double x, double y, double z) => new WorldPoint(x, y, z);

        private sealed class Face
        {
            public Face(IEnumerable<WorldPoint> points, int udivisions = 1, int vdivisions = 1)
            {
                Points = points.ToList();
                Udivisions = udivisions;
                Vdivisions = vdivisions;
            }

            public List<WorldPoint> Points { get; }
            public int Udivisions { get; }
            public int Vdivisions { get; }
        }

        private sealed class ViewProjection
        {
            private readonly double _yaw;
            private readonly double _pitch;
            private readonly double _scale;
            private readonly double _centerX;
            private readonly double _centerY;
            private readonly double _offsetX;
            private readonly double _offsetY;

            public ViewProjection(BoardSolidGeometry geometry, IList<WorldPoint> points, Rect bounds)
            {
                _yaw = geometry.YawDegrees * Math.PI / 180;
                _pitch = geometry.PitchDegrees * Math.PI / 180;
                List<ProjectedPoint> projected = points.Select(ProjectWithoutScale).ToList();
                double minimumX = projected.Min(point => point.X);
                double maximumX = projected.Max(point => point.X);
                double minimumY = projected.Min(point => point.Y);
                double maximumY = projected.Max(point => point.Y);
                double width = Math.Max(0.01, maximumX - minimumX);
                double height = Math.Max(0.01, maximumY - minimumY);
                _scale = Math.Min(Math.Max(1, bounds.Width - 54) / width, Math.Max(1, bounds.Height - 54) / height);
                _centerX = (minimumX + maximumX) / 2;
                _centerY = (minimumY + maximumY) / 2;
                _offsetX = bounds.Left + bounds.Width / 2;
                _offsetY = bounds.Top + bounds.Height / 2 + 5;
            }

            public ProjectedPoint Project(WorldPoint point)
            {
                ProjectedPoint projected = ProjectWithoutScale(point);
                return new ProjectedPoint(
                    _offsetX + (projected.X - _centerX) * _scale,
                    _offsetY + (projected.Y - _centerY) * _scale,
                    projected.Depth);
            }

            private ProjectedPoint ProjectWithoutScale(WorldPoint point)
            {
                double cosYaw = Math.Cos(_yaw), sinYaw = Math.Sin(_yaw);
                double cosPitch = Math.Cos(_pitch), sinPitch = Math.Sin(_pitch);
                double horizontalX = point.X * cosYaw - point.Y * sinYaw;
                double horizontalDepth = point.X * sinYaw + point.Y * cosYaw;
                return new ProjectedPoint(horizontalX,
                    horizontalDepth * sinPitch - point.Z * cosPitch,
                    horizontalDepth * cosPitch + point.Z * sinPitch);
            }
        }

        private sealed class ProjectedPoint
        {
            public ProjectedPoint(double x, double y, double depth)
            { X = x; Y = y; Depth = depth; }
            public double X { get; }
            public double Y { get; }
            public double Depth { get; }
        }

        private struct WorldPoint
        {
            public WorldPoint(double x, double y, double z) { X = x; Y = y; Z = z; }
            public double X { get; }
            public double Y { get; }
            public double Z { get; }
        }
    }

    internal sealed class SolidGeometryThumbnailView : FrameworkElement
    {
        private readonly BoardSolidGeometry _geometry;

        public SolidGeometryThumbnailView(BoardSolidGeometry geometry)
        {
            _geometry = (geometry ?? new BoardSolidGeometry()).Clone();
            Width = BoardSolidGeometry.DrawingWidth;
            Height = BoardSolidGeometry.DefaultElementHeight;
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            SolidGeometryView.Draw(drawingContext, _geometry,
                new Rect(0, BoardSolidGeometry.HeaderHeight, Width, BoardSolidGeometry.DrawingHeight));
        }
    }
}
