using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal enum GeographyView
    {
        WorldMap,
        Globe
    }

    internal static class GeographyProjection
    {
        private const double DegreesToRadians = Math.PI / 180;

        public static List<List<Point>> Project(MapPolygon polygon, GeographyView view,
            double centralLongitude, Rect bounds)
        {
            List<Point> ring = Unwrap(polygon.Points);
            if (ring.Count < 3) return new List<List<Point>>();
            return view == GeographyView.Globe
                ? ProjectGlobe(ring, centralLongitude, bounds)
                : ProjectMap(ring, bounds);
        }

        public static Geometry CountryGeometry(MapCountry country, GeographyView view,
            double centralLongitude, Rect bounds)
        {
            var group = new GeometryGroup { FillRule = FillRule.EvenOdd };
            foreach (MapPolygon polygon in country.Polygons)
            {
                foreach (List<Point> points in Project(polygon, view, centralLongitude, bounds))
                {
                    if (points.Count < 3) continue;
                    var figure = new PathFigure { StartPoint = points[0], IsClosed = true, IsFilled = true };
                    figure.Segments.Add(new PolyLineSegment(points.Skip(1), true));
                    var geometry = new PathGeometry();
                    geometry.Figures.Add(figure);
                    group.Children.Add(geometry);
                }
            }
            group.Freeze();
            return group;
        }

        public static Geometry GridGeometry(GeographyView view, double centralLongitude, Rect bounds)
        {
            var group = new GeometryGroup();
            if (view == GeographyView.WorldMap)
            {
                for (int latitude = -60; latitude <= 60; latitude += 30)
                    AddGridLine(group, new[] { new Point(bounds.Left, bounds.Top + (90 - latitude) / 180 * bounds.Height),
                        new Point(bounds.Right, bounds.Top + (90 - latitude) / 180 * bounds.Height) });
                for (int longitude = -150; longitude <= 180; longitude += 30)
                {
                    double x = bounds.Left + (longitude + 180) / 360 * bounds.Width;
                    AddGridLine(group, new[] { new Point(x, bounds.Top), new Point(x, bounds.Bottom) });
                }
            }
            else
            {
                double rotation = centralLongitude;
                for (int latitude = -60; latitude <= 60; latitude += 30)
                {
                    var run = new List<Point>();
                    for (int longitude = -180; longitude <= 180; longitude += 5)
                        AddVisibleGridPoint(group, run, new Point(longitude + rotation, latitude), rotation, bounds);
                    AddGridLine(group, run);
                }
                for (int longitude = -150; longitude < 180; longitude += 30)
                {
                    var run = new List<Point>();
                    for (int latitude = -87; latitude <= 87; latitude += 3)
                        AddVisibleGridPoint(group, run, new Point(longitude + rotation, latitude), rotation, bounds);
                    AddGridLine(group, run);
                }
            }
            group.Freeze();
            return group;
        }

        public static List<BoardElement> CreateElements(IReadOnlyList<MapCountry> countries,
            GeographyView view, double centralLongitude, double canvasWidth, double canvasHeight)
        {
            if (countries == null || countries.Count == 0)
                throw new ArgumentException("地图中没有国家或地区。", nameof(countries));
            Rect bounds;
            var elements = new List<BoardElement>();
            if (view == GeographyView.Globe)
            {
                double diameter = Math.Min(canvasWidth * .64, canvasHeight * .82);
                bounds = new Rect((canvasWidth - diameter) / 2, (canvasHeight - diameter) / 2,
                    diameter, diameter);
                BoardElement sphere = BoardElement.CreateShape(BoardElementType.Ellipse, bounds.X, bounds.Y);
                sphere.Width = bounds.Width;
                sphere.Height = bounds.Height;
                sphere.FillColor = "#FFF0F7FB";
                sphere.StrokeThickness = 1.5;
                sphere.Appearance = new ShapeAppearance { Outline = "#FF98B6CB", Thickness = 1.5 };
                elements.Add(sphere);
                AddGlobeGrid(elements, centralLongitude, bounds);
            }
            else
            {
                double mapWidth = Math.Min(canvasWidth * .92, canvasHeight * 1.78);
                double mapHeight = mapWidth / 2;
                bounds = new Rect((canvasWidth - mapWidth) / 2, (canvasHeight - mapHeight) / 2,
                    mapWidth, mapHeight);
            }

            foreach (MapCountry country in countries)
            {
                foreach (MapPolygon polygon in country.Polygons)
                {
                    foreach (List<Point> points in Project(polygon, view, centralLongitude, bounds))
                    {
                        BoardElement element = CreateCountryElement(points, country);
                        if (element == null) continue;
                        element.GroupId = country.Code;
                        elements.Add(element);
                    }
                }
            }
            return elements;
        }

        private static List<Point> Unwrap(IReadOnlyList<MapCoordinate> source)
        {
            int count = source.Count;
            if (count > 1 && Math.Abs(source[0].Longitude - source[count - 1].Longitude) < .000001 &&
                Math.Abs(source[0].Latitude - source[count - 1].Latitude) < .000001) count--;
            var result = new List<Point>(count);
            double previousLongitude = source[0].Longitude;
            result.Add(new Point(previousLongitude, source[0].Latitude));
            for (int index = 1; index < count; index++)
            {
                double longitude = source[index].Longitude;
                while (longitude - previousLongitude > 180) longitude -= 360;
                while (longitude - previousLongitude < -180) longitude += 360;
                result.Add(new Point(longitude, source[index].Latitude));
                previousLongitude = longitude;
            }
            return result;
        }

        private static List<List<Point>> ProjectMap(IReadOnlyList<Point> ring, Rect bounds)
        {
            double minimum = ring.Min(point => point.X);
            double maximum = ring.Max(point => point.X);
            int firstCopy = (int)Math.Ceiling((-180 - maximum) / 360);
            int lastCopy = (int)Math.Floor((180 - minimum) / 360);
            var result = new List<List<Point>>();
            for (int copy = firstCopy; copy <= lastCopy; copy++)
            {
                var shifted = ring.Select(point => new Point(point.X + copy * 360, point.Y)).ToList();
                List<Point> clipped = ClipLongitude(shifted, -180, keepGreater: true);
                clipped = ClipLongitude(clipped, 180, keepGreater: false);
                if (clipped.Count < 3) continue;
                result.Add(clipped.Select(point => new Point(
                    bounds.Left + (point.X + 180) / 360 * bounds.Width,
                    bounds.Top + (90 - point.Y) / 180 * bounds.Height)).ToList());
            }
            return result;
        }

        private static List<Point> ClipLongitude(IReadOnlyList<Point> polygon, double boundary,
            bool keepGreater)
        {
            var output = new List<Point>();
            if (polygon.Count == 0) return output;
            Point previous = polygon[polygon.Count - 1];
            bool previousInside = keepGreater ? previous.X >= boundary : previous.X <= boundary;
            foreach (Point current in polygon)
            {
                bool currentInside = keepGreater ? current.X >= boundary : current.X <= boundary;
                if (currentInside != previousInside)
                {
                    double amount = (boundary - previous.X) / (current.X - previous.X);
                    output.Add(new Point(boundary, previous.Y + (current.Y - previous.Y) * amount));
                }
                if (currentInside) output.Add(current);
                previous = current;
                previousInside = currentInside;
            }
            return output;
        }

        private static List<List<Point>> ProjectGlobe(IReadOnlyList<Point> ring,
            double centralLongitude, Rect bounds)
        {
            var projected = new List<Point>();
            for (int index = 0; index < ring.Count; index++)
            {
                Point start = ring[index];
                Point end = ring[(index + 1) % ring.Count];
                if (index == ring.Count - 1)
                    end.X = ClosestLongitude(end.X, start.X);
                Point3D startPoint = ToGlobe(start, centralLongitude);
                Point3D endPoint = ToGlobe(end, centralLongitude);
                bool startVisible = startPoint.Depth >= 0;
                bool endVisible = endPoint.Depth >= 0;
                if (startVisible && endVisible)
                {
                    if (index == 0) projected.Add(ProjectToCircle(startPoint, bounds));
                    projected.Add(ProjectToCircle(endPoint, bounds));
                }
                else if (startVisible)
                {
                    projected.Add(ProjectToCircle(HorizonIntersection(start, end, centralLongitude), bounds));
                }
                else if (endVisible)
                {
                    projected.Add(ProjectToCircle(HorizonIntersection(start, end, centralLongitude), bounds));
                    projected.Add(ProjectToCircle(endPoint, bounds));
                }
            }

            if (projected.Count < 3) return new List<List<Point>>();
            return new List<List<Point>> { projected };
        }

        private static Point3D HorizonIntersection(Point start, Point end, double centralLongitude)
        {
            Point first = start;
            Point second = end;
            bool firstVisible = ToGlobe(first, centralLongitude).Depth >= 0;
            for (int step = 0; step < 32; step++)
            {
                Point middle = new Point((first.X + second.X) / 2, (first.Y + second.Y) / 2);
                if ((ToGlobe(middle, centralLongitude).Depth >= 0) == firstVisible) first = middle;
                else second = middle;
            }
            return ToGlobe(new Point((first.X + second.X) / 2, (first.Y + second.Y) / 2), centralLongitude);
        }

        private static Point3D ToGlobe(Point geographic, double centralLongitude)
        {
            double latitude = geographic.Y * DegreesToRadians;
            double longitude = (geographic.X - centralLongitude) * DegreesToRadians;
            double cosineLatitude = Math.Cos(latitude);
            return new Point3D(
                cosineLatitude * Math.Sin(longitude),
                Math.Sin(latitude),
                cosineLatitude * Math.Cos(longitude));
        }

        private static Point ProjectToCircle(Point3D point, Rect bounds)
        {
            double radius = Math.Min(bounds.Width, bounds.Height) / 2;
            return new Point(bounds.Left + radius + radius * point.X,
                bounds.Top + radius - radius * point.Y);
        }

        private static double ClosestLongitude(double value, double reference)
        {
            while (value - reference > 180) value -= 360;
            while (value - reference < -180) value += 360;
            return value;
        }

        private static void AddVisibleGridPoint(GeometryGroup geometry, List<Point> run,
            Point coordinate, double rotation, Rect bounds)
        {
            Point3D projected = ToGlobe(coordinate, rotation);
            if (projected.Depth >= 0)
            {
                run.Add(ProjectToCircle(projected, bounds));
                return;
            }
            AddGridLine(geometry, run);
            run.Clear();
        }

        private static void AddGridLine(GeometryGroup geometry, IReadOnlyList<Point> points)
        {
            if (points == null || points.Count < 2) return;
            var figure = new PathFigure { StartPoint = points[0], IsClosed = false, IsFilled = false };
            figure.Segments.Add(new PolyLineSegment(points.Skip(1), true));
            var path = new PathGeometry();
            path.Figures.Add(figure);
            geometry.Children.Add(path);
        }

        private static BoardElement CreateCountryElement(IReadOnlyList<Point> points, MapCountry country)
        {
            if (points == null || points.Count < 3) return null;
            double left = points.Min(point => point.X);
            double right = points.Max(point => point.X);
            double top = points.Min(point => point.Y);
            double bottom = points.Max(point => point.Y);
            double width = Math.Max(.1, right - left);
            double height = Math.Max(.1, bottom - top);
            var path = new VectorShape { Kind = VectorKind.Polygon, Points = points.Select(point =>
                new MotionPoint { X = Math.Max(0, Math.Min(1, (point.X - left) / width)),
                    Y = Math.Max(0, Math.Min(1, (point.Y - top) / height)) }).ToList() };
            path.Points.Add(new MotionPoint { X = path.Points[0].X, Y = path.Points[0].Y });
            var element = BoardElement.CreateVector(path, left, top);
            element.Width = width;
            element.Height = height;
            element.FillColor = CountryColor(country.Continent);
            element.StrokeThickness = .55;
            element.Appearance = new ShapeAppearance { Outline = "#FF6D8497", Thickness = .55 };
            return element;
        }

        private static void AddGlobeGrid(ICollection<BoardElement> elements, double rotation, Rect bounds)
        {
            for (int latitude = -60; latitude <= 60; latitude += 30)
            {
                var points = new List<Point>();
                for (int longitude = -180; longitude <= 180; longitude += 5)
                {
                    Point3D point = ToGlobe(new Point(longitude + rotation, latitude), rotation);
                    if (point.Depth >= 0) points.Add(ProjectToCircle(point, bounds));
                    else if (points.Count > 1)
                    {
                        elements.Add(CreateOpenLine(points, "#FF9FB8C9", .45, "globe-grid"));
                        points = new List<Point>();
                    }
                }
                if (points.Count > 1) elements.Add(CreateOpenLine(points, "#FF9FB8C9", .45, "globe-grid"));
            }
            for (int longitude = -150; longitude < 180; longitude += 30)
            {
                var points = new List<Point>();
                for (int latitude = -85; latitude <= 85; latitude += 3)
                {
                    Point3D point = ToGlobe(new Point(longitude + rotation, latitude), rotation);
                    if (point.Depth >= 0) points.Add(ProjectToCircle(point, bounds));
                    else if (points.Count > 1)
                    {
                        elements.Add(CreateOpenLine(points, "#FF9FB8C9", .45, "globe-grid"));
                        points = new List<Point>();
                    }
                }
                if (points.Count > 1) elements.Add(CreateOpenLine(points, "#FF9FB8C9", .45, "globe-grid"));
            }
        }

        private static BoardElement CreateOpenLine(IReadOnlyList<Point> points, string color,
            double thickness, string groupId)
        {
            double left = points.Min(point => point.X);
            double right = points.Max(point => point.X);
            double top = points.Min(point => point.Y);
            double bottom = points.Max(point => point.Y);
            double width = Math.Max(.1, right - left);
            double height = Math.Max(.1, bottom - top);
            var vector = new VectorShape
            {
                Kind = VectorKind.Polyline,
                Points = points.Select(point => new MotionPoint
                {
                    X = Math.Max(0, Math.Min(1, (point.X - left) / width)),
                    Y = Math.Max(0, Math.Min(1, (point.Y - top) / height))
                }).ToList()
            };
            BoardElement element = BoardElement.CreateVector(vector, left, top);
            element.Width = width;
            element.Height = height;
            element.FillColor = color;
            element.StrokeThickness = thickness;
            element.GroupId = groupId;
            return element;
        }

        private static string CountryColor(string continent)
        {
            switch ((continent ?? string.Empty).ToLowerInvariant())
            {
                case "africa": return "#FFF3CF9E";
                case "asia": return "#FFC5DDBD";
                case "europe": return "#FFC8D8EF";
                case "north america": return "#FFF0D2B8";
                case "south america": return "#FFCAE2D6";
                case "oceania": return "#FFE3D0E6";
                default: return "#FFE6E9EC";
            }
        }

        private readonly struct Point3D
        {
            public Point3D(double x, double y, double depth) { X = x; Y = y; Depth = depth; }
            public double X { get; }
            public double Y { get; }
            public double Depth { get; }
        }
    }
}
