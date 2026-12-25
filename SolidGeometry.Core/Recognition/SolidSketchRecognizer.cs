using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;

namespace SolidGeometry.Core.Recognition
{
    public sealed class SketchStroke2D
    {
        public List<Vec2> Points { get; } = new List<Vec2>();

        public SketchStroke2D() { }
        public SketchStroke2D(IEnumerable<Vec2> points)
        {
            if (points != null) Points.AddRange(points);
        }
    }

    public sealed class SolidRecognitionCandidate
    {
        public SolidGeometryKind Kind { get; set; }
        public double Confidence { get; set; }
        public string DisplayName { get; set; }
    }

    public sealed class SolidRecognitionResult
    {
        public bool IsRecognized { get; set; }
        public bool IsRejected2DPrimitive { get; set; }
        public SolidGeometryKind BestKind { get; set; }
        public double Confidence { get; set; }
        public Rect2D BoundingBox { get; set; }
        public List<SolidRecognitionCandidate> Candidates { get; } = new List<SolidRecognitionCandidate>();
    }

    public enum PlaneShape2DKind
    {
        None = 0,
        Line = 1,
        Circle = 2,
        Ellipse = 3,
        Square = 4,
        Rectangle = 5,
        Triangle = 6,
        Diamond = 7,
        Parallelogram = 8,
        Trapezoid = 9,
        Pentagon = 10,
        Hexagon = 11
    }

    public sealed class PlaneShape2DResult
    {
        public bool IsRecognized { get; set; }
        public PlaneShape2DKind Kind { get; set; }
        public double Confidence { get; set; }
        public string DisplayName { get; set; } = string.Empty;
        public Rect2D BoundingBox { get; set; }
        public Vec2 LineStart { get; set; }
        public Vec2 LineEnd { get; set; }
    }

    public static class SolidSketchRecognizer
    {
        public const double DefaultConfidenceThreshold = 0.55;

        public static string GetPlane2DDisplayName(PlaneShape2DKind kind)
        {
            switch (kind)
            {
                case PlaneShape2DKind.Line: return "直线";
                case PlaneShape2DKind.Circle: return "圆形";
                case PlaneShape2DKind.Ellipse: return "椭圆";
                case PlaneShape2DKind.Square: return "正方形";
                case PlaneShape2DKind.Rectangle: return "矩形";
                case PlaneShape2DKind.Triangle: return "三角形";
                case PlaneShape2DKind.Diamond: return "菱形";
                case PlaneShape2DKind.Parallelogram: return "平行四边形";
                case PlaneShape2DKind.Trapezoid: return "梯形";
                case PlaneShape2DKind.Pentagon: return "正五边形";
                case PlaneShape2DKind.Hexagon: return "正六边形";
                default: return "平面图形";
            }
        }

        public static string GetKindDisplayName(SolidGeometryKind kind)
        {
            switch (kind)
            {
                case SolidGeometryKind.Cube: return "正方体";
                case SolidGeometryKind.Cuboid: return "长方体";
                case SolidGeometryKind.Cylinder: return "圆柱";
                case SolidGeometryKind.TriangularPrism: return "三棱柱";
                case SolidGeometryKind.StackedCubes: return "单位立方体堆叠";
                case SolidGeometryKind.Cone: return "圆锥";
                case SolidGeometryKind.Sphere: return "球体";
                case SolidGeometryKind.TriangularPyramid: return "三棱锥";
                case SolidGeometryKind.SquarePyramid: return "四棱锥";
                default: return "立体图形";
            }
        }

        public static SolidRecognitionResult Recognize(IReadOnlyList<SketchStroke2D> rawStrokes,
            double confidenceThreshold = DefaultConfidenceThreshold,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var empty = new SolidRecognitionResult { IsRecognized = false };
            if (rawStrokes == null || rawStrokes.Count == 0) return empty;

            var allRawPoints = rawStrokes.Where(s => s?.Points != null).SelectMany(s => s.Points).ToList();
            if (allRawPoints.Count < 2) return empty;

            double minX = allRawPoints.Min(p => p.X);
            double maxX = allRawPoints.Max(p => p.X);
            double minY = allRawPoints.Min(p => p.Y);
            double maxY = allRawPoints.Max(p => p.Y);
            double width = maxX - minX;
            double height = maxY - minY;
            double diag = Math.Sqrt(width * width + height * height);
            var bounds = new Rect2D(minX, minY, Math.Max(1.0, width), Math.Max(1.0, height));

            // Thin 1D strips (horizontal/vertical lines) or tiny strokes can NEVER be 3D solids
            if (allRawPoints.Count < 8 || diag < 35.0 || width < 20.0 || height < 20.0)
            {
                return new SolidRecognitionResult
                {
                    IsRecognized = false,
                    IsRejected2DPrimitive = diag >= 16.0,
                    BoundingBox = bounds
                };
            }

            double scale = Math.Max(width, height);
            Vec2 origin = new Vec2(minX, minY);

            // Normalize strokes into [0, 1] scale preserving aspect ratio
            var strokes = new List<AnalyzedStroke>();
            foreach (SketchStroke2D raw in rawStrokes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (raw?.Points == null || raw.Points.Count < 2) continue;
                var normPts = raw.Points.Select(p => new Vec2((p.X - origin.X) / scale, (p.Y - origin.Y) / scale)).ToList();
                var resampled = Resample(normPts, 0.025, cancellationToken);
                if (resampled.Count < 2) continue;
                strokes.Add(AnalyzeStroke(resampled));
            }
            if (strokes.Count == 0) return empty;

            var features = ExtractGlobalFeatures(strokes, width / height, width / scale, height / scale);
            cancellationToken.ThrowIfCancellationRequested();

            // Reject trivial single/empty 2D primitives (single line, 2D circle/oval, plain rectangle/triangle/hexagon with no 3D depth)
            if (IsTrivial2DPrimitive(strokes, features))
                return new SolidRecognitionResult
                {
                    IsRecognized = false,
                    IsRejected2DPrimitive = true,
                    BoundingBox = bounds
                };

            var scores = new Dictionary<SolidGeometryKind, double>
            {
                [SolidGeometryKind.Cube] = ScoreCube(features),
                [SolidGeometryKind.Cuboid] = ScoreCuboid(features),
                [SolidGeometryKind.Cylinder] = ScoreCylinder(features),
                [SolidGeometryKind.Cone] = ScoreCone(features),
                [SolidGeometryKind.Sphere] = ScoreSphere(features),
                [SolidGeometryKind.TriangularPrism] = ScoreTriangularPrism(features),
                [SolidGeometryKind.TriangularPyramid] = ScoreTriangularPyramid(features),
                [SolidGeometryKind.SquarePyramid] = ScoreSquarePyramid(features)
            };

            var ranked = scores
                .OrderByDescending(kv => kv.Value)
                .Select(kv => new SolidRecognitionCandidate
                {
                    Kind = kv.Key,
                    Confidence = SolidGeometryState.Clamp(kv.Value, 0.0, 0.99),
                    DisplayName = GetKindDisplayName(kv.Key)
                })
                .ToList();

            var result = new SolidRecognitionResult
            {
                BoundingBox = bounds,
                BestKind = ranked[0].Kind,
                Confidence = ranked[0].Confidence,
                IsRecognized = ranked[0].Confidence >= confidenceThreshold
            };
            result.Candidates.AddRange(ranked.Take(4));
            return result;
        }

        private static bool IsTrivial2DPrimitive(List<AnalyzedStroke> strokes, GlobalFeatures f)
        {
            if (strokes.Count == 1)
            {
                AnalyzedStroke s = strokes[0];
                // Single open straight/curved line, arc, L/V/Z bend (no closed loop and too few segments for 3D)
                if (!s.IsClosed && s.Segments.Count <= 5) return true;
                if (s.Segments.Count <= 3) return true;
                // Single nearly-straight open stroke (path length close to endpoint chord)
                double sPath = ComputePathLength(s.Points);
                double sChord = Vec2.Distance(s.Points[0], s.Points[s.Points.Count - 1]);
                if (sChord > 0.25 && sPath / sChord < 1.35) return true;
                // Single circle or ellipse alone is always 2D (needs inner equator arc for sphere, or side edges for cylinder/cone)
                if (s.IsCircle || s.IsFlatEllipse) return true;
                // Single plain rectangle or plain triangle with no extra interior/depth segments
                if ((s.IsRectLike || s.IsTriangleLike) && s.Segments.Count <= 4) return true;
                // Single empty outer boundary loop (wobbly 2D circle, oval, tall ellipse, plain hexagon, etc.) with no interior 3D edges
                if (s.IsSimpleEmptyLoop && !f.HasInternalYJunction && !f.HasStrongPyramidApex)
                    return true;
                // Any single stroke lacking genuine interior 3D structure cannot be a 3D solid
                if (!f.HasInteriorStructure && s.Segments.Count < 7)
                    return true;
            }

            if (f.AllSegments.Count <= 2 && f.FlatEllipses.Count == 0 && f.Circles.Count == 0 && f.HorizontalArcs.Count == 0)
                return true;

            // Multi-stroke hollow 2D circle/oval (e.g. drawn as 2 arcs) with no interior structure and no 3D side/apex topology
            if (IsCombinedHollow2DEllipse(strokes, f))
                return true;

            return false;
        }

        /// <summary>
        /// Hard geometric gate: returns false for 1D lines, open arcs, tiny strokes, or hollow 2D primitives
        /// so an AI fallback can NEVER misclassify a line or flat 2D drawing into a 3D solid.
        /// </summary>
        public static bool CanPotentiallyBe3DSolid(IReadOnlyList<SketchStroke2D> rawStrokes)
        {
            if (rawStrokes == null || rawStrokes.Count == 0) return false;
            var allRawPoints = rawStrokes.Where(s => s?.Points != null).SelectMany(s => s.Points).ToList();
            if (allRawPoints.Count < 8) return false;

            double minX = allRawPoints.Min(p => p.X);
            double maxX = allRawPoints.Max(p => p.X);
            double minY = allRawPoints.Min(p => p.Y);
            double maxY = allRawPoints.Max(p => p.Y);
            double width = maxX - minX;
            double height = maxY - minY;
            double diag = Math.Sqrt(width * width + height * height);
            if (diag < 35.0 || width < 20.0 || height < 20.0) return false;

            // Single stroke must actually have >= 6 simplified segments and interior traversal to be a 1-stroke 3D drawing
            if (rawStrokes.Count == 1)
            {
                var pts = rawStrokes[0].Points;
                double rawChord = Vec2.Distance(pts[0], pts[pts.Count - 1]);
                double rawLen = ComputePathLength(pts);
                if (rawChord > 15.0 && rawLen / rawChord < 1.40) return false;
            }

            SolidRecognitionResult check = Recognize(rawStrokes);
            return !check.IsRejected2DPrimitive;
        }

        private static bool IsCombinedHollow2DEllipse(List<AnalyzedStroke> strokes, GlobalFeatures f)
        {
            if (f.HasInternalYJunction || f.HasStrongPyramidApex || f.HasConeVShape) return false;
            if (f.RectCount > 0 || f.TriangleCount > 0) return false;
            if (CountPairedVerticalSides(f.VerticalSegments, f.NormWidth) >= 2 &&
                (f.FlatEllipses.Count > 0 || f.HorizontalArcs.Count > 0))
                return false;

            var allPts = strokes.SelectMany(s => s.Points).ToList();
            if (allPts.Count < 10) return false;

            double rx = Math.Max(0.05, f.NormWidth * 0.5);
            double ry = Math.Max(0.05, f.NormHeight * 0.5);
            Vec2 c = new Vec2(rx, ry);

            int interiorCount = 0;
            double radialErrSum = 0;
            foreach (Vec2 p in allPts)
            {
                double nx = (p.X - c.X) / rx;
                double ny = (p.Y - c.Y) / ry;
                double r = Math.Sqrt(nx * nx + ny * ny);
                if (r < 0.58) interiorCount++;
                radialErrSum += Math.Abs(r - 1.0);
            }

            double interiorRatio = interiorCount / (double)allPts.Count;
            double meanErr = radialErrSum / allPts.Count;
            return interiorRatio < 0.05 && meanErr < 0.22;
        }

        // === Scoring Rules ===

        private static double ScoreSphere(GlobalFeatures f)
        {
            if (f.Circles.Count == 0) return 0.05;
            AnalyzedStroke mainCircle = f.Circles.OrderByDescending(c => c.BBoxArea).First();
            if (mainCircle.BBoxWidth < 0.55 || mainCircle.BBoxHeight < 0.55) return 0.1;

            // Need at least one inner curve/flat ellipse/arc inside the outer circle
            int innerCurves = 0;
            foreach (AnalyzedStroke s in f.Strokes)
            {
                if (ReferenceEquals(s, mainCircle)) continue;
                bool inside = s.Center.X >= mainCircle.MinX - 0.08 && s.Center.X <= mainCircle.MaxX + 0.08 &&
                    s.Center.Y >= mainCircle.MinY - 0.08 && s.Center.Y <= mainCircle.MaxY + 0.08;
                if (inside && (s.IsFlatEllipse || s.IsCurvedArc || s.CurvatureScore > 0.25))
                    innerCurves++;
            }
            if (innerCurves == 0) return 0.15;

            double score = 0.72 + Math.Min(0.22, innerCurves * 0.14);
            if (f.VerticalSegments.Count >= 2) score -= 0.35; // Likely cylinder
            if (f.RectCount >= 1) score -= 0.4;
            return score;
        }

        private static double ScoreCylinder(GlobalFeatures f)
        {
            double score = 0.0;
            int flatCount = f.FlatEllipses.Count;
            int horizArcCount = f.HorizontalArcs.Count;
            int vertSides = CountPairedVerticalSides(f.VerticalSegments, f.NormWidth);

            if (flatCount >= 2 && vertSides >= 2)
                score = 0.92;
            else if (flatCount == 1 && horizArcCount >= 1 && vertSides >= 2)
                score = 0.86;
            else if (flatCount >= 1 && vertSides >= 2)
            {
                // Ensure the flat ellipse is near top or bottom (not middle)
                AnalyzedStroke e = f.FlatEllipses[0];
                bool nearTop = e.Center.Y < f.NormHeight * 0.42;
                bool nearBottom = e.Center.Y > f.NormHeight * 0.58;
                if (nearTop || nearBottom) score = 0.74;
            }
            else if (horizArcCount >= 2 && vertSides >= 2)
            {
                score = 0.68;
            }

            // Penalize if clearly a cone (converging slanted sides and no top ellipse)
            if (f.HasTopApexConvergence && flatCount <= 1 && vertSides < 2)
                score -= 0.4;
            // Penalize if sharp box with rectangles
            if (f.RectCount >= 1 && flatCount == 0)
                score -= 0.45;
            return score;
        }

        private static double ScoreCone(GlobalFeatures f)
        {
            double score = 0.0;
            bool hasBottomCurve = f.FlatEllipses.Any(e => e.Center.Y > f.NormHeight * 0.52) ||
                f.HorizontalArcs.Any(a => a.Center.Y > f.NormHeight * 0.52);
            bool hasTopEllipse = f.FlatEllipses.Any(e => e.Center.Y < f.NormHeight * 0.42);
            if (hasTopEllipse) return 0.08;

            if (hasBottomCurve && f.HasConeVShape)
                score = 0.90;
            else if (hasBottomCurve && f.TriangleCount >= 1)
                score = 0.82;
            else if (hasBottomCurve && f.SlantedSegments.Count >= 2)
                score = 0.76;

            // Penalize if 2 vertical sides exist (cylinder)
            if (CountPairedVerticalSides(f.VerticalSegments, f.NormWidth) >= 2 && !f.HasConeVShape)
                score -= 0.38;
            return score;
        }

        private static double ScoreCube(GlobalFeatures f)
        {
            double boxScore = ScoreBoxTopology(f);
            if (boxScore <= 0.1) return boxScore;

            // Differentiate Cube vs Cuboid by aspect ratio of front face or overall bounding box
            double aspect = f.PrimaryRectAspect > 0 ? f.PrimaryRectAspect : f.AspectRatio;
            if (aspect >= 0.74 && aspect <= 1.34 && f.AspectRatio >= 0.70 && f.AspectRatio <= 1.38)
                return Math.Min(0.95, boxScore + 0.08);
            return Math.Max(0.15, boxScore - 0.24);
        }

        private static double ScoreCuboid(GlobalFeatures f)
        {
            double boxScore = ScoreBoxTopology(f);
            if (boxScore <= 0.1) return boxScore;

            double aspect = f.PrimaryRectAspect > 0 ? f.PrimaryRectAspect : f.AspectRatio;
            bool elongated = aspect < 0.74 || aspect > 1.34 || f.AspectRatio < 0.70 || f.AspectRatio > 1.38;
            if (elongated)
                return Math.Min(0.95, boxScore + 0.08);
            return Math.Max(0.15, boxScore - 0.16);
        }

        private static double ScoreBoxTopology(GlobalFeatures f)
        {
            if (f.FlatEllipses.Count >= 1) return 0.06;
            // Rounded hand-drawn hexagon outline + clear internal Y-junction (3 straight rays meeting at center) -> Cube!
            if (f.Circles.Count == 1 && f.HasInternalYJunction && f.TotalArcs == 0 && f.AllSegments.Count >= 3)
                return 0.84;
            if (f.Circles.Count >= 1) return 0.06;

            double score = 0.0;
            // Pattern 1: 2 offset rectangles (+ optional connecting slanted segments)
            if (f.RectCount >= 2)
            {
                score = Math.Max(score, f.SlantedSegments.Count >= 1 ? 0.88 : 0.78);
            }
            // Pattern 2: 1 rectangle + depth slanted edges / horizontal+vertical extra edges
            if (f.RectCount == 1 && f.SlantedSegments.Count >= 2 && f.AllSegments.Count >= 6)
            {
                score = Math.Max(score, 0.86);
            }
            // Pattern 3: Hexagon outer silhouette + internal Y junction (3 rays meeting near center)
            if (f.HasInternalYJunction && f.AllSegments.Count >= 7)
            {
                score = Math.Max(score, 0.87);
            }
            // Pattern 4: General line-drawn cube (requires interior 3D structure so hollow 2D outlines never match)
            if (f.HasInteriorStructure &&
                f.HorizontalSegments.Count >= 2 && f.VerticalSegments.Count >= 2 && f.SlantedSegments.Count >= 2 &&
                f.AllSegments.Count >= 7)
            {
                score = Math.Max(score, 0.80 + Math.Min(0.08, (f.AllSegments.Count - 7) * 0.02));
            }
            // Pattern 5: Isometric cube drawn with 3 parallel direction families (vertical + 2 oblique families)
            if (f.VerticalSegments.Count >= 3 && f.SlantedLeftUpSegments.Count >= 2 && f.SlantedRightUpSegments.Count >= 2)
            {
                score = Math.Max(score, 0.86);
            }

            if (f.TriangleCount >= 2 && f.RectCount == 0) score -= 0.42;
            if (f.HasStrongPyramidApex && f.HorizontalSegments.Count <= 2 && f.VerticalSegments.Count <= 1) score -= 0.35;
            return Math.Max(0.0, score);
        }

        private static double ScoreTriangularPrism(GlobalFeatures f)
        {
            if (f.FlatEllipses.Count >= 1 || f.Circles.Count >= 1) return 0.05;
            double score = 0.0;

            // Pattern 1: 2 triangles + parallel connecting edges
            if (f.TriangleCount >= 2)
            {
                score = f.ParallelLinkPairs >= 1 ? 0.90 : 0.80;
            }
            // Pattern 2: 1 triangle + >= 2 parallel connecting edges + >= 1 closing edge
            else if (f.TriangleCount == 1 && f.ParallelLinkPairs >= 1 && f.AllSegments.Count >= 6)
            {
                score = 0.80;
            }
            // Pattern 3: Upright triangular prism (3 vertical segments + slanted top/bottom triangle lines, no rectangles)
            else if (f.VerticalSegments.Count >= 3 && f.RectCount == 0 && f.TriangleCount >= 1)
            {
                score = 0.78;
            }

            if (f.RectCount >= 2) score -= 0.45;
            if (f.HasStrongPyramidApex && f.TriangleCount <= 1 && f.ParallelLinkPairs == 0) score -= 0.35;
            return Math.Max(0.0, score);
        }

        private static double ScoreTriangularPyramid(GlobalFeatures f)
        {
            if (f.FlatEllipses.Count >= 1 || f.Circles.Count >= 1) return 0.05;
            if (!f.HasStrongPyramidApex) return 0.1;

            double score = 0.0;
            if (f.ApexRayCount == 3 && f.RectCount == 0 && f.AllSegments.Count >= 5 && f.AllSegments.Count <= 8)
                score = 0.85;
            else if (f.ApexRayCount >= 3 && f.TriangleCount >= 1 && f.RectCount == 0 && f.ParallelLinkPairs == 0)
                score = 0.78;

            if (f.RectCount >= 1) score -= 0.35;
            return Math.Max(0.0, score);
        }

        private static double ScoreSquarePyramid(GlobalFeatures f)
        {
            if (f.FlatEllipses.Count >= 1 || f.Circles.Count >= 1) return 0.05;
            if (!f.HasStrongPyramidApex) return 0.1;

            double score = 0.0;
            if (f.ApexRayCount >= 4 && f.AllSegments.Count >= 7)
                score = 0.86;
            else if (f.ApexRayCount >= 3 && f.HasBottomQuadBase)
                score = 0.82;
            return Math.Max(0.0, score);
        }

        // === Feature Extraction & Primitive Fitting ===

        private sealed class Segment2D
        {
            public Vec2 Start, End;
            public double Length;
            public double AngleDeg; // [0, 180)
            public Vec2 Mid => (Start + End) * 0.5;
        }

        private sealed class AnalyzedStroke
        {
            public List<Vec2> Points;
            public List<Segment2D> Segments = new List<Segment2D>();
            public double MinX, MaxX, MinY, MaxY;
            public double BBoxWidth => MaxX - MinX;
            public double BBoxHeight => MaxY - MinY;
            public double BBoxArea => BBoxWidth * BBoxHeight;
            public Vec2 Center => new Vec2((MinX + MaxX) * 0.5, (MinY + MaxY) * 0.5);
            public bool IsClosed;
            public bool IsCircle;
            public bool IsFlatEllipse;
            public bool IsCurvedArc;
            public bool IsHorizontalArc;
            public bool IsRectLike;
            public bool IsTriangleLike;
            public bool IsSimpleEmptyLoop;
            public double CurvatureScore;
        }

        private sealed class GlobalFeatures
        {
            public List<AnalyzedStroke> Strokes = new List<AnalyzedStroke>();
            public List<Segment2D> AllSegments = new List<Segment2D>();
            public List<Segment2D> HorizontalSegments = new List<Segment2D>();
            public List<Segment2D> VerticalSegments = new List<Segment2D>();
            public List<Segment2D> SlantedSegments = new List<Segment2D>();
            public List<Segment2D> SlantedLeftUpSegments = new List<Segment2D>();
            public List<Segment2D> SlantedRightUpSegments = new List<Segment2D>();
            public List<AnalyzedStroke> Circles = new List<AnalyzedStroke>();
            public List<AnalyzedStroke> FlatEllipses = new List<AnalyzedStroke>();
            public List<AnalyzedStroke> HorizontalArcs = new List<AnalyzedStroke>();
            public int RectCount;
            public int TriangleCount;
            public int TotalArcs;
            public double AspectRatio;
            public double NormWidth;
            public double NormHeight;
            public double PrimaryRectAspect;
            public bool HasInternalYJunction;
            public bool HasInteriorStructure;
            public bool HasTopApexConvergence;
            public bool HasConeVShape;
            public bool HasStrongPyramidApex;
            public int ApexRayCount;
            public int ParallelLinkPairs;
            public bool HasBottomQuadBase;
        }

        private static AnalyzedStroke AnalyzeStroke(List<Vec2> pts)
        {
            var s = new AnalyzedStroke
            {
                Points = pts,
                MinX = pts.Min(p => p.X),
                MaxX = pts.Max(p => p.X),
                MinY = pts.Min(p => p.Y),
                MaxY = pts.Max(p => p.Y)
            };

            double pathLen = ComputePathLength(pts);
            double endDist = Vec2.Distance(pts[0], pts[pts.Count - 1]);
            double bboxDiag = Math.Sqrt(s.BBoxWidth * s.BBoxWidth + s.BBoxHeight * s.BBoxHeight);
            s.IsClosed = bboxDiag > 0.08 && (endDist < Math.Max(0.16, bboxDiag * 0.28) && pathLen > bboxDiag * 1.8);

            // Detect whether this single stroke is just a hollow 2D perimeter loop (circle, oval, polygon) with no interior traversal
            if (bboxDiag > 0.08 && s.BBoxWidth > 0.05 && s.BBoxHeight > 0.05)
            {
                double rxLoop = s.BBoxWidth * 0.5;
                double ryLoop = s.BBoxHeight * 0.5;
                Vec2 cLoop = s.Center;
                double interiorFrac = pts.Count(p =>
                {
                    double nx = (p.X - cLoop.X) / Math.Max(0.01, rxLoop);
                    double ny = (p.Y - cLoop.Y) / Math.Max(0.01, ryLoop);
                    return Math.Sqrt(nx * nx + ny * ny) < 0.58;
                }) / (double)pts.Count;
                double approxPerimeter = 2.0 * (s.BBoxWidth + s.BBoxHeight);
                bool nearlyClosed = endDist < Math.Max(0.24, bboxDiag * 0.36) && pathLen > bboxDiag * 1.5;
                if (nearlyClosed && interiorFrac < 0.05 && pathLen <= approxPerimeter * 1.38)
                    s.IsSimpleEmptyLoop = true;
            }

            // Simplify to polyline segments via RDP first so sharp polygonal corners disqualify circle/ellipse fits
            double rdpEps = Math.Max(0.028, bboxDiag * 0.042);
            List<Vec2> simplified = SimplifyRdp(pts, rdpEps);
            for (int i = 0; i < simplified.Count - 1; i++)
            {
                Vec2 a = simplified[i];
                Vec2 b = simplified[i + 1];
                double len = Vec2.Distance(a, b);
                if (len < 0.045) continue;
                double angle = Math.Atan2(b.Y - a.Y, b.X - a.X) * 180.0 / Math.PI;
                if (angle < 0) angle += 180.0;
                if (angle >= 180.0) angle -= 180.0;
                s.Segments.Add(new Segment2D { Start = a, End = b, Length = len, AngleDeg = angle });
            }

            // Evaluate ellipse/circle fit error on closed strokes (excluding sharp polygons like hexagons/squares)
            if (s.IsClosed && s.BBoxWidth > 0.06 && s.BBoxHeight > 0.04)
            {
                double rx = s.BBoxWidth * 0.5;
                double ry = s.BBoxHeight * 0.5;
                Vec2 c = s.Center;
                double meanErr = pts.Average(p =>
                {
                    double nx = (p.X - c.X) / Math.Max(0.01, rx);
                    double ny = (p.Y - c.Y) / Math.Max(0.01, ry);
                    return Math.Abs(Math.Sqrt(nx * nx + ny * ny) - 1.0);
                });

                double ratio = Math.Min(rx, ry) / Math.Max(rx, ry);
                double cornerOccupancy = pts.Count(p =>
                    Math.Abs(p.X - c.X) > rx * 0.72 && Math.Abs(p.Y - c.Y) > ry * 0.72) / (double)pts.Count;
                // Smooth minor hand jitter before fine RDP so jittered hexagons keep <=8 straight segments,
                // while smooth circles/ellipses still decompose into 11+ gently curved segments.
                List<Vec2> smoothed = SmoothPoints(pts);
                List<Vec2> finePoly = SimplifyRdp(smoothed, Math.Max(0.016, bboxDiag * 0.022));
                int fineSegments = Math.Max(0, finePoly.Count - 1);
                int fineSharpCorners = CountSharpCorners(finePoly, 45.0);
                bool looksLikePolygon = (fineSegments <= 8 && fineSharpCorners >= 3) ||
                    (fineSegments <= 10 && fineSharpCorners >= 4 && meanErr > 0.022);

                if (!looksLikePolygon && meanErr < 0.20 && cornerOccupancy < 0.20)
                {
                    if (ratio >= 0.70)
                        s.IsCircle = true;
                    else if (rx > ry && ratio >= 0.12 && ratio < 0.70)
                        s.IsFlatEllipse = true;
                }
            }

            // Check arc curvature on open strokes
            if (!s.IsClosed && endDist > 0.08)
            {
                Vec2 chord = pts[pts.Count - 1] - pts[0];
                double maxDev = pts.Max(p => DistanceToSegment(p, pts[0], pts[pts.Count - 1]));
                s.CurvatureScore = maxDev / Math.Max(0.05, endDist);
                double chordAngle = Math.Abs(Math.Atan2(chord.Y, chord.X) * 180.0 / Math.PI);
                bool horizChord = chordAngle < 25 || chordAngle > 155;
                bool hasSharpCorner = HasSharpCorner(simplified, 82.0);
                // Check single-sided bowing (all interior points lie predominantly on one side of chord)
                double posSide = 0, negSide = 0;
                foreach (Vec2 p in pts)
                {
                    double cross = Vec2.Cross(chord, p - pts[0]);
                    if (cross > 1e-4) posSide += cross;
                    else if (cross < -1e-4) negSide -= cross;
                }
                bool singleSidedArc = (posSide > negSide * 4.0 || negSide > posSide * 4.0) &&
                    s.CurvatureScore >= 0.09 && s.CurvatureScore <= 0.65;
                if ((s.CurvatureScore > 0.12 && !hasSharpCorner) || (singleSidedArc && !HasSharpCorner(simplified, 95.0)))
                {
                    s.IsCurvedArc = true;
                    if (horizChord && s.BBoxWidth > s.BBoxHeight * 1.25)
                        s.IsHorizontalArc = true;
                }
            }

            // Classify closed polygonal strokes (rectangle vs triangle)
            if (s.IsClosed && !s.IsCircle && !s.IsFlatEllipse)
            {
                var polyVerts = ExtractClosedPolygonVertices(simplified);
                if (polyVerts.Count == 4)
                {
                    // Check opposite sides roughly parallel (rectangle / parallelogram)
                    Vec2 e0 = (polyVerts[1] - polyVerts[0]).Normalized();
                    Vec2 e1 = (polyVerts[2] - polyVerts[1]).Normalized();
                    Vec2 e2 = (polyVerts[3] - polyVerts[2]).Normalized();
                    Vec2 e3 = (polyVerts[0] - polyVerts[3]).Normalized();
                    bool opp02 = Math.Abs(Vec2.Cross(e0, e2)) < 0.35;
                    bool opp13 = Math.Abs(Vec2.Cross(e1, e3)) < 0.35;
                    if (opp02 && opp13) s.IsRectLike = true;
                }
                else if (polyVerts.Count == 3)
                {
                    s.IsTriangleLike = true;
                }
            }

            return s;
        }

        private static GlobalFeatures ExtractGlobalFeatures(List<AnalyzedStroke> strokes,
            double aspectRatio, double normW, double normH)
        {
            var f = new GlobalFeatures
            {
                Strokes = strokes,
                AspectRatio = aspectRatio,
                NormWidth = normW,
                NormHeight = normH
            };

            foreach (AnalyzedStroke s in strokes)
            {
                if (s.IsCircle) f.Circles.Add(s);
                if (s.IsFlatEllipse) f.FlatEllipses.Add(s);
                if (s.IsHorizontalArc) f.HorizontalArcs.Add(s);
                if (s.IsCurvedArc) f.TotalArcs++;
                if (s.IsRectLike)
                {
                    f.RectCount++;
                    if (f.PrimaryRectAspect <= 0 && s.BBoxHeight > 0.05)
                        f.PrimaryRectAspect = s.BBoxWidth / s.BBoxHeight;
                }
                if (s.IsTriangleLike) f.TriangleCount++;

                // Collect straight segments from non-ellipse/non-circle strokes
                if (!s.IsCircle && !s.IsFlatEllipse && !s.IsHorizontalArc)
                {
                    foreach (Segment2D seg in s.Segments)
                        f.AllSegments.Add(seg);
                }
            }

            // Merge collinear dashed/broken short strokes (e.g. hand-drawn dashed hidden edges on a blackboard)
            f.AllSegments = MergeCollinearDashedSegments(f.AllSegments);

            foreach (Segment2D seg in f.AllSegments)
            {
                if (seg.AngleDeg <= 22 || seg.AngleDeg >= 158)
                    f.HorizontalSegments.Add(seg);
                else if (seg.AngleDeg >= 68 && seg.AngleDeg <= 112)
                    f.VerticalSegments.Add(seg);
                else
                {
                    f.SlantedSegments.Add(seg);
                    if (seg.AngleDeg > 22 && seg.AngleDeg < 68)
                        f.SlantedRightUpSegments.Add(seg);
                    else
                        f.SlantedLeftUpSegments.Add(seg);
                }
            }

            // Detect internal Y-junction (3 segments meeting in interior region)
            f.HasInternalYJunction = DetectInternalYJunction(f.AllSegments, normW, normH);

            // Detect genuine interior 3D structure (points or segments crossing inside the outer silhouette)
            var allNormalizedPts = strokes.SelectMany(st => st.Points).ToList();
            if (allNormalizedPts.Count > 0)
            {
                double rxAll = Math.Max(0.05, normW * 0.5);
                double ryAll = Math.Max(0.05, normH * 0.5);
                Vec2 cAll = new Vec2(rxAll, ryAll);
                double interiorPointFrac = allNormalizedPts.Count(p =>
                {
                    double nx = (p.X - cAll.X) / rxAll;
                    double ny = (p.Y - cAll.Y) / ryAll;
                    return Math.Sqrt(nx * nx + ny * ny) < 0.62;
                }) / (double)allNormalizedPts.Count;
                f.HasInteriorStructure = f.HasInternalYJunction || interiorPointFrac >= 0.06;
            }

            // Detect top apex convergence (cone or pyramid)
            var (apexCount, hasConeV) = DetectTopApex(f.AllSegments, normW, normH);
            f.ApexRayCount = apexCount;
            f.HasTopApexConvergence = apexCount >= 2;
            f.HasConeVShape = hasConeV;
            f.HasStrongPyramidApex = apexCount >= 3;

            // Count parallel link pairs (helpful for triangular prism)
            f.ParallelLinkPairs = CountParallelLinkPairs(f.AllSegments);

            // Check if bottom region forms a 4-segment quad base (for square pyramid)
            var bottomSegs = f.AllSegments.Where(seg => seg.Mid.Y > normH * 0.56).ToList();
            f.HasBottomQuadBase = bottomSegs.Count >= 4 && f.RectCount >= 1;

            return f;
        }

        private static bool DetectInternalYJunction(List<Segment2D> segments, double normW, double normH)
        {
            var endpoints = segments.SelectMany(s => new[] { s.Start, s.End }).ToList();
            foreach (Vec2 candidate in endpoints)
            {
                // Must lie strictly inside interior region of bounding box
                if (candidate.X < normW * 0.22 || candidate.X > normW * 0.78 ||
                    candidate.Y < normH * 0.22 || candidate.Y > normH * 0.78)
                    continue;

                var dirs = new List<double>();
                foreach (Segment2D seg in segments)
                {
                    if (Vec2.Distance(seg.Start, candidate) < 0.09)
                        dirs.Add(Math.Atan2(seg.End.Y - seg.Start.Y, seg.End.X - seg.Start.X));
                    else if (Vec2.Distance(seg.End, candidate) < 0.09)
                        dirs.Add(Math.Atan2(seg.Start.Y - seg.End.Y, seg.Start.X - seg.End.X));
                }
                if (CountDistinctDirections(dirs, 30.0) >= 3)
                    return true;
            }
            return false;
        }

        private static (int RayCount, bool HasConeV) DetectTopApex(List<Segment2D> segments, double normW, double normH)
        {
            var topEndpoints = segments.SelectMany(s => new[] { s.Start, s.End })
                .Where(p => p.Y < normH * 0.28)
                .ToList();
            int bestRays = 0;
            bool bestConeV = false;

            foreach (Vec2 apex in topEndpoints)
            {
                var downwardDirs = new List<double>();
                foreach (Segment2D seg in segments)
                {
                    Vec2 other;
                    if (Vec2.Distance(seg.Start, apex) < 0.10 && seg.End.Y > apex.Y + normH * 0.30)
                        other = seg.End;
                    else if (Vec2.Distance(seg.End, apex) < 0.10 && seg.Start.Y > apex.Y + normH * 0.30)
                        other = seg.Start;
                    else continue;

                    downwardDirs.Add(Math.Atan2(other.Y - apex.Y, other.X - apex.X));
                }
                int distinct = CountDistinctDirections(downwardDirs, 16.0);
                if (distinct > bestRays) bestRays = distinct;

                if (downwardDirs.Count >= 2)
                {
                    bool hasLeftSlope = downwardDirs.Any(a => a > Math.PI * 0.52 && a < Math.PI * 0.88);
                    bool hasRightSlope = downwardDirs.Any(a => a > Math.PI * 0.12 && a < Math.PI * 0.48);
                    if (hasLeftSlope && hasRightSlope) bestConeV = true;
                }
            }
            return (bestRays, bestConeV);
        }

        private static int CountPairedVerticalSides(List<Segment2D> verticals, double normW)
        {
            var longVerts = verticals.Where(v => v.Length > 0.22).ToList();
            if (longVerts.Count < 2) return longVerts.Count;
            double minX = longVerts.Min(v => v.Mid.X);
            double maxX = longVerts.Max(v => v.Mid.X);
            return (maxX - minX) > normW * 0.35 ? 2 : 1;
        }

        private static int CountParallelLinkPairs(List<Segment2D> segments)
        {
            int pairs = 0;
            for (int i = 0; i < segments.Count; i++)
            {
                for (int j = i + 1; j < segments.Count; j++)
                {
                    double diff = Math.Abs(segments[i].AngleDeg - segments[j].AngleDeg);
                    if (diff > 90) diff = 180 - diff;
                    double lenRatio = Math.Min(segments[i].Length, segments[j].Length) /
                        Math.Max(0.01, Math.Max(segments[i].Length, segments[j].Length));
                    double midDist = Vec2.Distance(segments[i].Mid, segments[j].Mid);
                    if (diff < 14 && lenRatio > 0.72 && midDist > 0.14)
                        pairs++;
                }
            }
            return pairs;
        }

        private static int CountDistinctDirections(List<double> radians, double minSeparationDeg)
        {
            double sepRad = minSeparationDeg * Math.PI / 180.0;
            var kept = new List<double>();
            foreach (double a in radians)
            {
                bool duplicate = kept.Any(k =>
                {
                    double d = Math.Abs(a - k);
                    if (d > Math.PI) d = 2 * Math.PI - d;
                    return d < sepRad;
                });
                if (!duplicate) kept.Add(a);
            }
            return kept.Count;
        }

        private static List<Vec2> ExtractClosedPolygonVertices(List<Vec2> simplified)
        {
            var verts = new List<Vec2>(simplified);
            if (verts.Count >= 2 && Vec2.Distance(verts[0], verts[verts.Count - 1]) < 0.15)
                verts.RemoveAt(verts.Count - 1);
            // Merge consecutive near-collinear edges
            bool changed = true;
            while (changed && verts.Count > 3)
            {
                changed = false;
                for (int i = 0; i < verts.Count; i++)
                {
                    Vec2 prev = verts[(i - 1 + verts.Count) % verts.Count];
                    Vec2 curr = verts[i];
                    Vec2 next = verts[(i + 1) % verts.Count];
                    Vec2 d1 = (curr - prev).Normalized();
                    Vec2 d2 = (next - curr).Normalized();
                    if (Vec2.Dot(d1, d2) > 0.90)
                    {
                        verts.RemoveAt(i);
                        changed = true;
                        break;
                    }
                }
            }
            return verts;
        }

        private static bool HasSharpCorner(List<Vec2> poly, double angleThresholdDeg) =>
            CountSharpCorners(poly, angleThresholdDeg) > 0;

        private static int CountSharpCorners(List<Vec2> poly, double angleThresholdDeg)
        {
            int count = 0;
            for (int i = 1; i < poly.Count - 1; i++)
            {
                Vec2 d1 = (poly[i] - poly[i - 1]).Normalized();
                Vec2 d2 = (poly[i + 1] - poly[i]).Normalized();
                double dot = Math.Max(-1.0, Math.Min(1.0, Vec2.Dot(d1, d2)));
                double turnDeg = Math.Acos(dot) * 180.0 / Math.PI;
                if (turnDeg > angleThresholdDeg) count++;
            }
            return count;
        }

        private static List<Vec2> SmoothPoints(List<Vec2> pts)
        {
            if (pts.Count <= 3) return new List<Vec2>(pts);
            var smoothed = new List<Vec2>(pts.Count) { pts[0] };
            for (int i = 1; i < pts.Count - 1; i++)
                smoothed.Add(pts[i - 1] * 0.25 + pts[i] * 0.5 + pts[i + 1] * 0.25);
            smoothed.Add(pts[pts.Count - 1]);
            return smoothed;
        }

        private static List<Vec2> Resample(List<Vec2> pts, double step,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            var result = new List<Vec2> { pts[0] };
            double accum = 0;
            Vec2 prev = pts[0];
            for (int i = 1; i < pts.Count; i++)
            {
                if ((i & 63) == 0) cancellationToken.ThrowIfCancellationRequested();
                Vec2 curr = pts[i];
                double d = Vec2.Distance(prev, curr);
                if (d < 1e-6) continue;
                while (accum + d >= step)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double t = (step - accum) / d;
                    Vec2 np = prev + (curr - prev) * t;
                    result.Add(np);
                    prev = np;
                    d = Vec2.Distance(prev, curr);
                    accum = 0;
                }
                accum += d;
                prev = curr;
            }
            if (Vec2.Distance(result[result.Count - 1], pts[pts.Count - 1]) > step * 0.25)
                result.Add(pts[pts.Count - 1]);
            return result;
        }

        private static List<Vec2> SimplifyRdp(List<Vec2> pts, double epsilon)
        {
            if (pts.Count <= 2) return new List<Vec2>(pts);
            double maxDist = 0;
            int index = 0;
            for (int i = 1; i < pts.Count - 1; i++)
            {
                double d = DistanceToSegment(pts[i], pts[0], pts[pts.Count - 1]);
                if (d > maxDist)
                {
                    maxDist = d;
                    index = i;
                }
            }
            if (maxDist > epsilon)
            {
                var left = SimplifyRdp(pts.GetRange(0, index + 1), epsilon);
                var right = SimplifyRdp(pts.GetRange(index, pts.Count - index), epsilon);
                left.RemoveAt(left.Count - 1);
                left.AddRange(right);
                return left;
            }
            return new List<Vec2> { pts[0], pts[pts.Count - 1] };
        }

        private static double DistanceToSegment(Vec2 p, Vec2 a, Vec2 b)
        {
            Vec2 ab = b - a;
            double lenSq = ab.LengthSquared;
            if (lenSq < 1e-12) return Vec2.Distance(p, a);
            double t = SolidGeometryState.Clamp(Vec2.Dot(p - a, ab) / lenSq, 0.0, 1.0);
            return Vec2.Distance(p, a + ab * t);
        }

        private static double ComputePathLength(List<Vec2> pts)
        {
            double len = 0;
            for (int i = 1; i < pts.Count; i++)
                len += Vec2.Distance(pts[i - 1], pts[i]);
            return len;
        }

        private static List<Segment2D> MergeCollinearDashedSegments(List<Segment2D> source)
        {
            if (source == null || source.Count <= 1) return source ?? new List<Segment2D>();
            var working = new List<Segment2D>(source);
            bool merged = true;
            int guard = 0;
            while (merged && guard++ < 64)
            {
                merged = false;
                for (int i = 0; i < working.Count && !merged; i++)
                {
                    for (int j = i + 1; j < working.Count; j++)
                    {
                        Segment2D a = working[i];
                        Segment2D b = working[j];
                        // Only merge if at least one segment is relatively short (typical of dashed/broken hand strokes)
                        if (a.Length > 0.36 && b.Length > 0.36) continue;
                        double angleDiff = Math.Abs(a.AngleDeg - b.AngleDeg);
                        if (angleDiff > 90) angleDiff = 180 - angleDiff;
                        if (angleDiff > 12.0) continue;

                        double minEndDist = Math.Min(
                            Math.Min(Vec2.Distance(a.Start, b.Start), Vec2.Distance(a.Start, b.End)),
                            Math.Min(Vec2.Distance(a.End, b.Start), Vec2.Distance(a.End, b.End)));
                        if (minEndDist > 0.14) continue;

                        Vec2 dir = (a.End - a.Start).Normalized();
                        double perpB1 = Math.Abs(Vec2.Cross(dir, b.Start - a.Start));
                        double perpB2 = Math.Abs(Vec2.Cross(dir, b.End - a.Start));
                        if (perpB1 > 0.045 || perpB2 > 0.045) continue;

                        Vec2[] pts = { a.Start, a.End, b.Start, b.End };
                        Vec2 origin = a.Start;
                        Vec2 minPt = pts.OrderBy(p => Vec2.Dot(p - origin, dir)).First();
                        Vec2 maxPt = pts.OrderByDescending(p => Vec2.Dot(p - origin, dir)).First();
                        double newLen = Vec2.Distance(minPt, maxPt);
                        double newAngle = Math.Atan2(maxPt.Y - minPt.Y, maxPt.X - minPt.X) * 180.0 / Math.PI;
                        if (newAngle < 0) newAngle += 180.0;
                        if (newAngle >= 180.0) newAngle -= 180.0;

                        working[i] = new Segment2D { Start = minPt, End = maxPt, Length = newLen, AngleDeg = newAngle };
                        working.RemoveAt(j);
                        merged = true;
                        break;
                    }
                }
            }
            return working;
        }

        /// <summary>
        /// Builds a compact structured geometric summary + 16x16 ASCII raster of hand-drawn strokes
        /// so a local text LLM (Qwen) can assist/refine ambiguous 3D solid recognition offline.
        /// </summary>
        public static string BuildAiFeaturePrompt(IReadOnlyList<SketchStroke2D> rawStrokes, SolidRecognitionResult geoResult)
        {
            if (rawStrokes == null || rawStrokes.Count == 0) return string.Empty;
            var allRawPoints = rawStrokes.Where(s => s?.Points != null).SelectMany(s => s.Points).ToList();
            if (allRawPoints.Count < 4) return string.Empty;

            double minX = allRawPoints.Min(p => p.X);
            double maxX = allRawPoints.Max(p => p.X);
            double minY = allRawPoints.Min(p => p.Y);
            double maxY = allRawPoints.Max(p => p.Y);
            double width = Math.Max(1.0, maxX - minX);
            double height = Math.Max(1.0, maxY - minY);
            double scale = Math.Max(width, height);

            var strokes = new List<AnalyzedStroke>();
            foreach (SketchStroke2D raw in rawStrokes)
            {
                if (raw?.Points == null || raw.Points.Count < 2) continue;
                var normPts = raw.Points.Select(p => new Vec2((p.X - minX) / scale, (p.Y - minY) / scale)).ToList();
                var resampled = Resample(normPts, 0.025);
                if (resampled.Count >= 2) strokes.Add(AnalyzeStroke(resampled));
            }
            GlobalFeatures f = ExtractGlobalFeatures(strokes, width / height, width / scale, height / scale);

            // Render a crisp 16x16 ASCII grid of the boxed strokes
            const int gridSize = 16;
            bool[,] grid = new bool[gridSize, gridSize];
            foreach (SketchStroke2D raw in rawStrokes)
            {
                if (raw?.Points == null) continue;
                for (int i = 0; i < raw.Points.Count; i++)
                {
                    PlotPoint(grid, gridSize, raw.Points[i], minX, minY, width, height);
                    if (i > 0)
                    {
                        Vec2 a = raw.Points[i - 1];
                        Vec2 b = raw.Points[i];
                        int steps = Math.Max(1, (int)Math.Ceiling(Vec2.Distance(a, b) / Math.Max(2.0, scale / 32.0)));
                        for (int s = 1; s < steps; s++)
                            PlotPoint(grid, gridSize, a + (b - a) * (s / (double)steps), minX, minY, width, height);
                    }
                }
            }

            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "Strokes={0}, AspectRatio(W/H)={1:F2}, Circles={2}, FlatEllipses={3}, HorizArcs={4}, Rects={5}, Triangles={6}, ",
                strokes.Count, f.AspectRatio, f.Circles.Count, f.FlatEllipses.Count, f.HorizontalArcs.Count, f.RectCount, f.TriangleCount);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "Segments(total={0}, horiz={1}, vert={2}, slanted={3}), InternalYJunction={4}, TopApexRays={5}, ConeV={6}, ParallelPairs={7}, BottomQuad={8}\n",
                f.AllSegments.Count, f.HorizontalSegments.Count, f.VerticalSegments.Count, f.SlantedSegments.Count,
                f.HasInternalYJunction, f.ApexRayCount, f.HasConeVShape, f.ParallelLinkPairs, f.HasBottomQuadBase);

            if (geoResult?.Candidates != null && geoResult.Candidates.Count > 0)
            {
                sb.Append("GeoCandidates=");
                sb.Append(string.Join(", ", geoResult.Candidates.Take(3)
                    .Select(c => $"{c.Kind}:{c.Confidence.ToString("F2", CultureInfo.InvariantCulture)}")));
                sb.Append('\n');
            }

            sb.AppendLine("Sketch16x16:");
            for (int r = 0; r < gridSize; r++)
            {
                for (int c = 0; c < gridSize; c++)
                    sb.Append(grid[r, c] ? '#' : '.');
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private static void PlotPoint(bool[,] grid, int gridSize, Vec2 p, double minX, double minY, double width, double height)
        {
            int c = (int)Math.Round(((p.X - minX) / width) * (gridSize - 1));
            int r = (int)Math.Round(((p.Y - minY) / height) * (gridSize - 1));
            if (r >= 0 && r < gridSize && c >= 0 && c < gridSize)
                grid[r, c] = true;
        }

        public static bool TryParsePlane2DKindName(string rawName, out PlaneShape2DKind kind)
        {
            kind = PlaneShape2DKind.None;
            if (string.IsNullOrWhiteSpace(rawName)) return false;
            string n = rawName.Trim().ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
            switch (n)
            {
                case "line": case "segment": case "直线": case "线段": kind = PlaneShape2DKind.Line; return true;
                case "circle": case "round": case "圆": case "圆形": kind = PlaneShape2DKind.Circle; return true;
                case "ellipse": case "oval": case "椭圆": case "椭圆形": kind = PlaneShape2DKind.Ellipse; return true;
                case "square": case "正方形": kind = PlaneShape2DKind.Square; return true;
                case "rectangle": case "rect": case "长方形": case "矩形": kind = PlaneShape2DKind.Rectangle; return true;
                case "triangle": case "三角形": kind = PlaneShape2DKind.Triangle; return true;
                case "diamond": case "rhombus": case "菱形": kind = PlaneShape2DKind.Diamond; return true;
                case "parallelogram": case "平行四边形": kind = PlaneShape2DKind.Parallelogram; return true;
                case "trapezoid": case "trapezium": case "梯形": kind = PlaneShape2DKind.Trapezoid; return true;
                case "pentagon": case "五边形": case "正五边形": kind = PlaneShape2DKind.Pentagon; return true;
                case "hexagon": case "六边形": case "正六边形": kind = PlaneShape2DKind.Hexagon; return true;
                default: return false;
            }
        }

        /// <summary>
        /// Recognizes standard 2D plane geometric figures (circle, ellipse, square, rectangle, triangle,
        /// diamond, parallelogram, trapezoid, pentagon, hexagon, straight line) from single- or multi-stroke sketches.
        /// </summary>
        public static PlaneShape2DResult Recognize2DPlaneShape(IReadOnlyList<SketchStroke2D> rawStrokes,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var empty = new PlaneShape2DResult { IsRecognized = false };
            if (rawStrokes == null || rawStrokes.Count == 0) return empty;

            var allRawPoints = rawStrokes.Where(s => s?.Points != null).SelectMany(s => s.Points).ToList();
            if (allRawPoints.Count < 2) return empty;

            double minX = allRawPoints.Min(p => p.X);
            double maxX = allRawPoints.Max(p => p.X);
            double minY = allRawPoints.Min(p => p.Y);
            double maxY = allRawPoints.Max(p => p.Y);
            double width = maxX - minX;
            double height = maxY - minY;
            double diag = Math.Sqrt(width * width + height * height);
            if (diag < 20.0) return empty;

            var bounds = new Rect2D(minX, minY, Math.Max(4.0, width), Math.Max(4.0, height));
            double scale = Math.Max(width, height);
            double aspect = height > 1e-3 ? width / height : 10.0;

            var strokes = new List<AnalyzedStroke>();
            foreach (SketchStroke2D raw in rawStrokes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (raw?.Points == null || raw.Points.Count < 2) continue;
                var normPts = raw.Points.Select(p => new Vec2((p.X - minX) / scale, (p.Y - minY) / scale)).ToList();
                var resampled = Resample(normPts, 0.025, cancellationToken);
                if (resampled.Count >= 2) strokes.Add(AnalyzeStroke(resampled));
            }
            if (strokes.Count == 0) return empty;

            // 1. Single straight line (handles horizontal, vertical, diagonal, slightly hand-shaken lines, and small end-hooks)
            if (strokes.Count == 1)
            {
                var rawPts = rawStrokes.First(raw => raw?.Points != null && raw.Points.Count >= 2).Points;
                Vec2 rawStart = rawPts[0];
                Vec2 rawEnd = rawPts[rawPts.Count - 1];
                double endDistRaw = Vec2.Distance(rawStart, rawEnd);
                double pathLenRaw = ComputePathLength(rawPts);
                if (endDistRaw >= 16.0)
                {
                    double maxDevRaw = rawPts.Max(p => DistanceToSegment(p, rawStart, rawEnd));
                    double meanDevRaw = rawPts.Average(p => DistanceToSegment(p, rawStart, rawEnd));
                    bool straightByDev = (maxDevRaw / endDistRaw < 0.14) ||
                        (meanDevRaw / endDistRaw < 0.055 && pathLenRaw / endDistRaw < 1.18);
                    if (straightByDev && pathLenRaw / endDistRaw < 1.25)
                    {
                        return new PlaneShape2DResult
                        {
                            IsRecognized = true,
                            Kind = PlaneShape2DKind.Line,
                            Confidence = 0.94,
                            DisplayName = GetPlane2DDisplayName(PlaneShape2DKind.Line),
                            BoundingBox = bounds,
                            LineStart = rawStart,
                            LineEnd = rawEnd
                        };
                    }
                }
            }

            if (width < 14.0 || height < 14.0) return empty;

            // 2. Circle / Ellipse check (single smooth loop OR 2-arc hollow ellipse loop)
            GlobalFeatures features = ExtractGlobalFeatures(strokes, aspect, width / scale, height / scale);
            cancellationToken.ThrowIfCancellationRequested();
            bool singleCircleOrEllipse = strokes.Count == 1 && (strokes[0].IsCircle || strokes[0].IsFlatEllipse);
            bool smoothEmptyLoop = false;
            if (!singleCircleOrEllipse && ((strokes.Count == 1 && strokes[0].IsSimpleEmptyLoop) || IsCombinedHollow2DEllipse(strokes, features)))
            {
                // Distinguish smooth curve (circle/ellipse) vs sharp polygon (triangle/rect/diamond/hex)
                double rx = Math.Max(0.05, features.NormWidth * 0.5);
                double ry = Math.Max(0.05, features.NormHeight * 0.5);
                Vec2 c = new Vec2(rx, ry);
                var allNorm = strokes.SelectMany(st => st.Points).ToList();
                double meanErr = allNorm.Average(p =>
                {
                    double nx = (p.X - c.X) / rx;
                    double ny = (p.Y - c.Y) / ry;
                    return Math.Abs(Math.Sqrt(nx * nx + ny * ny) - 1.0);
                });
                double cornerOcc = allNorm.Count(p =>
                    Math.Abs(p.X - c.X) > rx * 0.72 && Math.Abs(p.Y - c.Y) > ry * 0.72) / (double)allNorm.Count;

                int sharpCorners = 0;
                int finePolyVerts = 0;
                if (strokes.Count == 1)
                {
                    var poly = SimplifyRdp(SmoothPoints(strokes[0].Points), 0.025);
                    finePolyVerts = poly.Count;
                    sharpCorners = CountSharpCorners(poly, 45.0);
                }
                else
                {
                    sharpCorners = features.AllSegments.Count >= 3 ? features.AllSegments.Count : 0;
                }

                bool looksPolygonal = strokes.Count == 1
                    ? (strokes[0].IsRectLike || strokes[0].IsTriangleLike ||
                       (finePolyVerts <= 9 && sharpCorners >= 3 && sharpCorners <= 6))
                    : (features.RectCount > 0 || features.TriangleCount > 0 || (sharpCorners >= 3 && sharpCorners <= 6 && cornerOcc > 0.16));

                if (!looksPolygonal && meanErr < 0.22 && cornerOcc < 0.22)
                    smoothEmptyLoop = true;
            }

            if (singleCircleOrEllipse || smoothEmptyLoop)
            {
                PlaneShape2DKind kind = (aspect >= 0.80 && aspect <= 1.25) ? PlaneShape2DKind.Circle : PlaneShape2DKind.Ellipse;
                return new PlaneShape2DResult
                {
                    IsRecognized = true,
                    Kind = kind,
                    Confidence = singleCircleOrEllipse ? 0.93 : 0.86,
                    DisplayName = GetPlane2DDisplayName(kind),
                    BoundingBox = bounds
                };
            }

            // 3. Closed 2D polygons (single-stroke OR multi-stroke 3/4/5/6-gon)
            List<Vec2> polyVerts = Extract2DPolygonVertices(strokes, features);
            if (polyVerts.Count >= 3 && polyVerts.Count <= 6)
            {
                PlaneShape2DKind polyKind = Classify2DPolygon(polyVerts, aspect, features.NormWidth, features.NormHeight);
                if (polyKind != PlaneShape2DKind.None)
                {
                    return new PlaneShape2DResult
                    {
                        IsRecognized = true,
                        Kind = polyKind,
                        Confidence = 0.86,
                        DisplayName = GetPlane2DDisplayName(polyKind),
                        BoundingBox = bounds
                    };
                }
            }

            return empty;
        }

        private static List<Vec2> Extract2DPolygonVertices(List<AnalyzedStroke> strokes, GlobalFeatures f)
        {
            if (strokes.Count == 1)
            {
                double bboxDiag = Math.Sqrt(strokes[0].BBoxWidth * strokes[0].BBoxWidth + strokes[0].BBoxHeight * strokes[0].BBoxHeight);
                List<Vec2> simplified = SimplifyRdp(SmoothPoints(strokes[0].Points), Math.Max(0.032, bboxDiag * 0.048));
                return ExtractClosedPolygonVertices(simplified);
            }

            // Multi-stroke 2D polygon: cluster segment endpoints and order around centroid
            if (f.AllSegments.Count < 3 || f.AllSegments.Count > 10) return new List<Vec2>();
            var endpoints = f.AllSegments.SelectMany(seg => new[] { seg.Start, seg.End }).ToList();
            var clusters = new List<List<Vec2>>();
            foreach (Vec2 pt in endpoints)
            {
                var found = clusters.FirstOrDefault(cl => Vec2.Distance(
                    new Vec2(cl.Average(v => v.X), cl.Average(v => v.Y)), pt) < 0.14);
                if (found != null) found.Add(pt);
                else clusters.Add(new List<Vec2> { pt });
            }

            var centers = clusters
                .Select(cl => new Vec2(cl.Average(v => v.X), cl.Average(v => v.Y)))
                .ToList();
            if (centers.Count < 3 || centers.Count > 8) return new List<Vec2>();

            Vec2 centroid = new Vec2(centers.Average(p => p.X), centers.Average(p => p.Y));
            var ordered = centers
                .OrderBy(p => Math.Atan2(p.Y - centroid.Y, p.X - centroid.X))
                .ToList();
            ordered.Add(ordered[0]);
            return ExtractClosedPolygonVertices(ordered);
        }

        private static PlaneShape2DKind Classify2DPolygon(List<Vec2> verts, double aspect, double normW, double normH)
        {
            int n = verts.Count;
            if (n == 3) return PlaneShape2DKind.Triangle;
            if (n == 5) return PlaneShape2DKind.Pentagon;
            if (n == 6) return PlaneShape2DKind.Hexagon;
            if (n != 4) return PlaneShape2DKind.None;

            Vec2 e0 = (verts[1] - verts[0]).Normalized();
            Vec2 e1 = (verts[2] - verts[1]).Normalized();
            Vec2 e2 = (verts[3] - verts[2]).Normalized();
            Vec2 e3 = (verts[0] - verts[3]).Normalized();

            bool opp02Parallel = Math.Abs(Vec2.Cross(e0, e2)) < 0.30;
            bool opp13Parallel = Math.Abs(Vec2.Cross(e1, e3)) < 0.30;

            double[] lens =
            {
                Vec2.Distance(verts[0], verts[1]),
                Vec2.Distance(verts[1], verts[2]),
                Vec2.Distance(verts[2], verts[3]),
                Vec2.Distance(verts[3], verts[0])
            };
            bool nearlyEqualSides = lens.Max() > 1e-5 && (lens.Max() - lens.Min()) / lens.Max() < 0.25;

            // Check if edges are roughly axis-aligned (Rectangle / Square) vs 45-degree rotated (Diamond)
            Vec2[] edges = { e0, e1, e2, e3 };
            int axisAlignedCount = edges.Count(e =>
            {
                double ang = Math.Abs(Math.Atan2(e.Y, e.X) * 180.0 / Math.PI);
                return ang <= 20 || ang >= 160 || (ang >= 70 && ang <= 110);
            });
            int diagonalCount = edges.Count(e =>
            {
                double ang = Math.Abs(Math.Atan2(e.Y, e.X) * 180.0 / Math.PI);
                return (ang > 22 && ang < 68) || (ang > 112 && ang < 158);
            });

            if (diagonalCount >= 3 && nearlyEqualSides)
                return PlaneShape2DKind.Diamond;

            if (axisAlignedCount >= 3)
                return (aspect >= 0.80 && aspect <= 1.25) ? PlaneShape2DKind.Square : PlaneShape2DKind.Rectangle;

            if (opp02Parallel && opp13Parallel)
                return nearlyEqualSides ? PlaneShape2DKind.Diamond : PlaneShape2DKind.Parallelogram;

            if (opp02Parallel || opp13Parallel)
                return PlaneShape2DKind.Trapezoid;

            return (aspect >= 0.80 && aspect <= 1.25) ? PlaneShape2DKind.Square : PlaneShape2DKind.Rectangle;
        }

        public static bool TryParseSolidKindName(string rawName, out SolidGeometryKind kind)
        {
            kind = SolidGeometryKind.Cube;
            if (string.IsNullOrWhiteSpace(rawName)) return false;
            string n = rawName.Trim().ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
            switch (n)
            {
                case "cube": case "正方体": case "立方体": kind = SolidGeometryKind.Cube; return true;
                case "cuboid": case "rectangularprism": case "box": case "长方体": kind = SolidGeometryKind.Cuboid; return true;
                case "cylinder": case "圆柱": case "圆柱体": kind = SolidGeometryKind.Cylinder; return true;
                case "cone": case "圆锥": case "圆锥体": kind = SolidGeometryKind.Cone; return true;
                case "sphere": case "ball": case "球": case "球体": kind = SolidGeometryKind.Sphere; return true;
                case "triangularprism": case "triprism": case "三棱柱": kind = SolidGeometryKind.TriangularPrism; return true;
                case "triangularpyramid": case "tetrahedron": case "三棱锥": kind = SolidGeometryKind.TriangularPyramid; return true;
                case "squarepyramid": case "pyramid": case "四棱锥": kind = SolidGeometryKind.SquarePyramid; return true;
                default: return false;
            }
        }

        /// <summary>
        /// Fuses local Qwen AI classification with deterministic geometric candidates.
        /// Keeps strong geometric matches reliable while letting Qwen rescue borderline or messy blackboard sketches.
        /// </summary>
        public static SolidRecognitionResult MergeWithAiPrediction(
            SolidRecognitionResult geoResult,
            SolidGeometryKind aiKind,
            double aiConfidence,
            Rect2D fallbackBounds)
        {
            Rect2D bounds = geoResult != null && geoResult.BoundingBox.Width > 1 && geoResult.BoundingBox.Height > 1
                ? geoResult.BoundingBox
                : fallbackBounds;

            double clampedAi = SolidGeometryState.Clamp(aiConfidence, 0.0, 0.96);
            var scoreMap = new Dictionary<SolidGeometryKind, double>();
            if (geoResult?.Candidates != null)
            {
                foreach (SolidRecognitionCandidate c in geoResult.Candidates)
                    scoreMap[c.Kind] = c.Confidence;
            }

            bool geoStrong = geoResult != null && geoResult.IsRecognized && geoResult.Confidence >= 0.82 &&
                (geoResult.Candidates.Count < 2 || geoResult.Confidence - geoResult.Candidates[1].Confidence >= 0.10);

            if (geoStrong)
            {
                if (geoResult.BestKind == aiKind)
                    scoreMap[aiKind] = Math.Min(0.99, Math.Max(scoreMap.TryGetValue(aiKind, out double s) ? s : 0, clampedAi) + 0.04);
                else
                    scoreMap[aiKind] = Math.Max(scoreMap.TryGetValue(aiKind, out double s) ? s : 0, clampedAi * 0.72);
            }
            else if (clampedAi >= 0.52)
            {
                double existing = scoreMap.TryGetValue(aiKind, out double s) ? s : 0.0;
                scoreMap[aiKind] = Math.Max(existing, clampedAi);
            }

            var ranked = scoreMap
                .OrderByDescending(kv => kv.Value)
                .Select(kv => new SolidRecognitionCandidate
                {
                    Kind = kv.Key,
                    Confidence = SolidGeometryState.Clamp(kv.Value, 0.0, 0.99),
                    DisplayName = GetKindDisplayName(kv.Key)
                })
                .ToList();

            if (ranked.Count == 0)
                return geoResult ?? new SolidRecognitionResult { IsRecognized = false, BoundingBox = bounds };

            var merged = new SolidRecognitionResult
            {
                BoundingBox = bounds,
                BestKind = ranked[0].Kind,
                Confidence = ranked[0].Confidence,
                IsRecognized = ranked[0].Confidence >= DefaultConfidenceThreshold
            };
            merged.Candidates.AddRange(ranked.Take(4));
            return merged;
        }
    }
}
