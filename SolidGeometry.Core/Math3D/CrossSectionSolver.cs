using System;
using System.Collections.Generic;
using System.Linq;
using SolidGeometry.Core.Models;

namespace SolidGeometry.Core.Math3D
{
    public sealed class CrossSectionResult
    {
        public bool IsValid { get; set; }
        public Vec3 PlaneNormal { get; set; }
        public double PlaneOffset { get; set; }
        public Vec3 Centroid { get; set; }
        public List<Vec3> WorldPolygon { get; } = new List<Vec3>();
        public List<Vec2> Local2DPolygon { get; } = new List<Vec2>();
        public List<int> EdgeFaceIndices { get; } = new List<int>();
        public List<double> EdgeLengths { get; } = new List<double>();
        public string ShapeName { get; set; } = string.Empty;
        public bool IsCurvedBoundary { get; set; }
        public double CurvedRadius { get; set; }
        public double ReferenceRadius { get; set; }
    }

    public sealed class SplitCubeResult
    {
        public SolidMesh PositiveHalf { get; set; }
        public SolidMesh NegativeHalf { get; set; }
    }

    public static class CrossSectionSolver
    {
        private const double Epsilon = 1e-4;

        public static CrossSectionResult ComputeSection(SolidGeometryState state, SolidMesh mesh)
        {
            var empty = new CrossSectionResult { IsValid = false };
            if (state == null || mesh == null || !state.SectionEnabled || state.SectionMode == SolidSectionMode.None)
                return empty;
            if (state.Kind == SolidGeometryKind.Cube && state.UnfoldProgress > 1e-4)
                return empty;

            if (state.SectionMode == SolidSectionMode.Arbitrary)
            {
                if (state.TryGetSectionPlane(out Vec3 storedNormal, out double storedBaseOffset))
                    return ComputePlaneSectionByEquation(mesh, storedNormal,
                        storedBaseOffset + state.SectionNormalOffset, state.Kind);
                if (state.SectionAnchors == null || state.SectionAnchors.Count != 3)
                    return empty;
                Vec3 p1 = SolidMeshCatalog.EvaluateCubeEdge(state.SectionAnchors[0].EdgeIndex, state.SectionAnchors[0].Parameter);
                Vec3 p2 = SolidMeshCatalog.EvaluateCubeEdge(state.SectionAnchors[1].EdgeIndex, state.SectionAnchors[1].Parameter);
                Vec3 p3 = SolidMeshCatalog.EvaluateCubeEdge(state.SectionAnchors[2].EdgeIndex, state.SectionAnchors[2].Parameter);
                return ComputePlaneSection(mesh, p1, p2, p3, state.SectionNormalOffset, state.Kind);
            }

            // Horizontal section (works for all solids)
            if (state.Kind == SolidGeometryKind.Sphere)
            {
                const double sphereR = 1.15;
                double zSphere = -sphereR + (2.0 * sphereR) * state.SectionPosition;
                return ComputePlaneSectionByEquation(mesh, Vec3.UnitZ, zSphere, state.Kind);
            }

            var allPoints = mesh.Faces.SelectMany(f => f.Vertices).ToList();
            if (allPoints.Count == 0) return empty;
            double minZ = allPoints.Min(p => p.Z);
            double maxZ = allPoints.Max(p => p.Z);
            double z = minZ + (maxZ - minZ) * state.SectionPosition;
            return ComputePlaneSectionByEquation(mesh, Vec3.UnitZ, z, state.Kind);
        }

        public static CrossSectionResult ComputePlaneSection(SolidMesh mesh, Vec3 p1, Vec3 p2, Vec3 p3,
            double normalOffset = 0.0, bool isCube = true) =>
            ComputePlaneSection(mesh, p1, p2, p3, normalOffset, isCube ? SolidGeometryKind.Cube : SolidGeometryKind.Cuboid);

        public static CrossSectionResult ComputePlaneSection(SolidMesh mesh, Vec3 p1, Vec3 p2, Vec3 p3,
            double normalOffset, SolidGeometryKind kind)
        {
            Vec3 normal = Vec3.Cross(p2 - p1, p3 - p1);
            if (normal.Length < 1e-5)
                return new CrossSectionResult { IsValid = false };
            normal = normal.Normalized();
            // Stabilize normal sign so split/offset direction doesn't randomly flip
            if (normal.Z < -1e-4 || (Math.Abs(normal.Z) <= 1e-4 && normal.Y < -1e-4) ||
                (Math.Abs(normal.Z) <= 1e-4 && Math.Abs(normal.Y) <= 1e-4 && normal.X < 0))
            {
                normal = -normal;
            }
            double d = Vec3.Dot(normal, p1) + normalOffset;
            return ComputePlaneSectionByEquation(mesh, normal, d, kind);
        }

        public static CrossSectionResult ComputePlaneSectionByEquation(SolidMesh mesh, Vec3 normal, double d, bool isCube) =>
            ComputePlaneSectionByEquation(mesh, normal, d, isCube ? SolidGeometryKind.Cube : SolidGeometryKind.Cuboid);

        public static CrossSectionResult ComputePlaneSectionByEquation(SolidMesh mesh, Vec3 normal, double d, SolidGeometryKind kind)
        {
            var result = new CrossSectionResult
            {
                PlaneNormal = normal.Normalized(),
                PlaneOffset = d
            };
            Vec3 n = result.PlaneNormal;

            // Analytical exact circle cross-section for Sphere (R = 1.15, matching SolidMeshCatalog & Solid3DSceneBuilder):
            // Any plane intersecting a sphere mathematically produces a perfect circle, never a jagged polygon.
            if (kind == SolidGeometryKind.Sphere)
            {
                const double sphereRadius = 1.15;
                if (Math.Abs(d) >= sphereRadius - 0.03)
                    return result;

                double circleRadius = Math.Sqrt(Math.Max(0.0, sphereRadius * sphereRadius - d * d));
                if (circleRadius < 0.05)
                    return result;

                Vec3 center = n * d;
                Vec3 refAxisS = Math.Abs(n.Z) < 0.9 ? Vec3.UnitZ : Vec3.UnitX;
                Vec3 uS = Vec3.Cross(refAxisS, n).Normalized();
                Vec3 vS = Vec3.Cross(n, uS).Normalized();

                const int segments = 48;
                result.Centroid = center;
                for (int i = 0; i < segments; i++)
                {
                    double theta = Math.PI * 2.0 * i / segments;
                    double lx = circleRadius * Math.Cos(theta);
                    double ly = circleRadius * Math.Sin(theta);
                    result.Local2DPolygon.Add(new Vec2(lx, ly));
                    result.WorldPolygon.Add(center + uS * lx + vS * ly);
                }
                for (int i = 0; i < segments; i++)
                {
                    Vec3 a = result.WorldPolygon[i];
                    Vec3 b = result.WorldPolygon[(i + 1) % segments];
                    result.EdgeLengths.Add(Vec3.Distance(a, b));
                    result.EdgeFaceIndices.Add(-1);
                }

                result.IsCurvedBoundary = true;
                result.CurvedRadius = circleRadius;
                result.ReferenceRadius = sphereRadius;
                result.ShapeName = Math.Abs(d) < 1e-3 ? "大圆" : "圆形";
                result.IsValid = true;
                return result;
            }

            bool isCube = kind == SolidGeometryKind.Cube;
            var intersections = new List<Vec3>();

            foreach (SolidMeshFace face in mesh.Faces)
            {
                int count = face.Vertices.Count;
                for (int i = 0; i < count; i++)
                {
                    Vec3 a = face.Vertices[i];
                    Vec3 b = face.Vertices[(i + 1) % count];
                    double sa = Vec3.Dot(n, a) - d;
                    double sb = Vec3.Dot(n, b) - d;

                    if (Math.Abs(sa) < Epsilon) AddUnique(intersections, a);
                    if (Math.Abs(sb) < Epsilon) AddUnique(intersections, b);
                    if ((sa < -Epsilon && sb > Epsilon) || (sb < -Epsilon && sa > Epsilon))
                    {
                        double t = sa / (sa - sb);
                        AddUnique(intersections, Vec3.Lerp(a, b, t));
                    }
                }
            }

            if (intersections.Count < 3) return result;

            Vec3 centroid = new Vec3(
                intersections.Average(p => p.X),
                intersections.Average(p => p.Y),
                intersections.Average(p => p.Z));
            result.Centroid = centroid;

            // Construct orthonormal basis (u, v) on the section plane
            Vec3 refAxis = Math.Abs(n.Z) < 0.9 ? Vec3.UnitZ : Vec3.UnitX;
            Vec3 u = Vec3.Cross(refAxis, n).Normalized();
            Vec3 v = Vec3.Cross(n, u).Normalized();

            var ordered = intersections
                .Select(pt =>
                {
                    Vec3 rel = pt - centroid;
                    double lx = Vec3.Dot(rel, u);
                    double ly = Vec3.Dot(rel, v);
                    return (Point: pt, Local: new Vec2(lx, ly), Angle: Math.Atan2(ly, lx));
                })
                .OrderBy(item => item.Angle)
                .ToList();

            // Filter nearly collinear redundant vertices on straight boundary
            var cleaned = new List<(Vec3 Point, Vec2 Local)>();
            for (int i = 0; i < ordered.Count; i++)
            {
                Vec2 prev = ordered[(i - 1 + ordered.Count) % ordered.Count].Local;
                Vec2 curr = ordered[i].Local;
                Vec2 next = ordered[(i + 1) % ordered.Count].Local;
                Vec2 d1 = (curr - prev).Normalized();
                Vec2 d2 = (next - curr).Normalized();
                if (Math.Abs(Vec2.Cross(d1, d2)) > 1e-3 || ordered.Count <= 3)
                    cleaned.Add((ordered[i].Point, ordered[i].Local));
            }
            if (cleaned.Count < 3) return result;

            foreach (var item in cleaned)
            {
                result.WorldPolygon.Add(item.Point);
                result.Local2DPolygon.Add(item.Local);
            }

            for (int i = 0; i < cleaned.Count; i++)
            {
                Vec3 a = cleaned[i].Point;
                Vec3 b = cleaned[(i + 1) % cleaned.Count].Point;
                result.EdgeLengths.Add(Vec3.Distance(a, b));
                result.EdgeFaceIndices.Add(isCube ? FindCubeFaceContainingMidpoint((a + b) * 0.5) : -1);
            }

            result.ShapeName = ClassifySectionPolygon(result.Local2DPolygon, kind, out bool isCurved);
            result.IsCurvedBoundary = isCurved;
            if (isCurved && result.Local2DPolygon.Count >= 3)
            {
                double minX = result.Local2DPolygon.Min(p => p.X), maxX = result.Local2DPolygon.Max(p => p.X);
                double minY = result.Local2DPolygon.Min(p => p.Y), maxY = result.Local2DPolygon.Max(p => p.Y);
                result.CurvedRadius = ((maxX - minX) + (maxY - minY)) * 0.25;
                result.ReferenceRadius = kind == SolidGeometryKind.Cylinder ? 0.95 : (kind == SolidGeometryKind.Cone ? 1.05 : 1.0);
            }
            result.IsValid = true;
            return result;
        }

        public static string ClassifySectionPolygon(IList<Vec2> poly) =>
            ClassifySectionPolygon(poly, SolidGeometryKind.Cube, out _);

        public static string ClassifySectionPolygon(IList<Vec2> poly, SolidGeometryKind kind, out bool isCurvedBoundary)
        {
            isCurvedBoundary = false;
            if (poly == null || poly.Count < 3) return string.Empty;
            if (kind == SolidGeometryKind.Sphere)
            {
                isCurvedBoundary = true;
                return "圆形";
            }
            int n = poly.Count;
            double[] lengths = new double[n];
            double[] angles = new double[n];
            for (int i = 0; i < n; i++)
            {
                Vec2 prev = poly[(i - 1 + n) % n];
                Vec2 curr = poly[i];
                Vec2 next = poly[(i + 1) % n];
                lengths[i] = Vec2.Distance(curr, next);
                Vec2 e1 = (prev - curr).Normalized();
                Vec2 e2 = (next - curr).Normalized();
                double dot = Math.Max(-1.0, Math.Min(1.0, Vec2.Dot(e1, e2)));
                angles[i] = Math.Acos(dot) * 180.0 / Math.PI;
            }

            double minLen = lengths.Min();
            double maxLen = lengths.Max();
            double avgLen = lengths.Average();
            bool allEqualSides = maxLen > 1e-6 && (maxLen - minLen) / maxLen < 0.035;
            bool allRightAngles = angles.All(a => Math.Abs(a - 90.0) < 2.5);

            if (n == 3)
            {
                if (allEqualSides) return "正三角形";
                bool hasRight = angles.Any(a => Math.Abs(a - 90.0) < 2.5);
                bool hasIso = NearlyEqual(lengths[0], lengths[1]) || NearlyEqual(lengths[1], lengths[2]) || NearlyEqual(lengths[2], lengths[0]);
                if (hasRight && hasIso) return "等腰直角三角形";
                if (hasRight) return "直角三角形";
                if (hasIso) return "等腰三角形";
                return "三角形";
            }

            if (n == 4)
            {
                if (allRightAngles && allEqualSides) return "正方形";
                if (allRightAngles) return "矩形";
                if (allEqualSides) return "菱形";

                Vec2 v0 = (poly[1] - poly[0]).Normalized();
                Vec2 v1 = (poly[2] - poly[1]).Normalized();
                Vec2 v2 = (poly[3] - poly[2]).Normalized();
                Vec2 v3 = (poly[0] - poly[3]).Normalized();
                bool p02 = Math.Abs(Vec2.Cross(v0, v2)) < 0.04;
                bool p13 = Math.Abs(Vec2.Cross(v1, v3)) < 0.04;
                if (p02 && p13) return "平行四边形";
                if (p02) return NearlyEqual(lengths[1], lengths[3]) ? "等腰梯形" : "梯形";
                if (p13) return NearlyEqual(lengths[0], lengths[2]) ? "等腰梯形" : "梯形";
                return "四边形";
            }

            if (n == 5) return "五边形";
            if (n == 6) return allEqualSides ? "正六边形" : "六边形";

            bool curvedSolid = kind == SolidGeometryKind.Cylinder || kind == SolidGeometryKind.Cone;
            if (n >= 10 || (curvedSolid && n >= 7))
            {
                isCurvedBoundary = true;
                bool hasFlatBaseChord = avgLen > 1e-6 && maxLen / avgLen >= 2.2;
                if (hasFlatBaseChord)
                    return kind == SolidGeometryKind.Cone ? "圆锥曲线截面" : "拱形截面";

                return EstimateBoundaryAxisRatio(poly) <= 1.003 ? "圆形" : "椭圆";
            }
            return $"{n}边形";
        }

        private static double EstimateBoundaryAxisRatio(IList<Vec2> poly)
        {
            if (poly == null || poly.Count < 3) return double.PositiveInfinity;
            double meanX = poly.Average(p => p.X), meanY = poly.Average(p => p.Y);
            double xx = 0, yy = 0, xy = 0;
            foreach (Vec2 point in poly)
            {
                double x = point.X - meanX, y = point.Y - meanY;
                xx += x * x; yy += y * y; xy += x * y;
            }
            xx /= poly.Count; yy /= poly.Count; xy /= poly.Count;
            double trace = xx + yy;
            double discriminant = Math.Sqrt(Math.Max(0, (xx - yy) * (xx - yy) + 4 * xy * xy));
            double major = (trace + discriminant) * 0.5;
            double minor = (trace - discriminant) * 0.5;
            if (minor <= 1e-10) return double.PositiveInfinity;
            return Math.Sqrt(Math.Max(1.0, major / minor));
        }

        /// <summary>
        /// Returns 3 canonical cube edge anchors for classic teaching section presets,
        /// adapted to the solid kind so every preset plane strictly intersects the solid.
        /// </summary>
        public static List<SolidEdgeAnchor> CreatePresetAnchors(string presetName, SolidGeometryKind kind = SolidGeometryKind.Cube)
        {
            switch (presetName)
            {
                // === Sphere presets (every plane cutting a sphere produces a circle) ===
                case "SphereHorizontalGreat":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(8, 0.5),
                        new SolidEdgeAnchor(9, 0.5),
                        new SolidEdgeAnchor(10, 0.5)
                    };
                case "SphereVerticalGreat":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.5),
                        new SolidEdgeAnchor(2, 0.5),
                        new SolidEdgeAnchor(4, 0.5)
                    };
                case "SphereTiltedGreat":
                    // Passes strictly through origin (0,0,0) with tilted normal (1,-1,1)/sqrt(3)
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.5),
                        new SolidEdgeAnchor(1, 0.5),
                        new SolidEdgeAnchor(10, 0.5)
                    };
                case "SphereOffsetSmall":
                    // Tilted off-center small circle (d ≈ 0.54, r ≈ 0.88R)
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(8, 0.78),
                        new SolidEdgeAnchor(9, 0.58),
                        new SolidEdgeAnchor(10, 0.78)
                    };
                case "SphereHighLatSmall":
                    // Near-pole horizontal small circle (z = +0.78, r ≈ 0.73R)
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(8, 0.89),
                        new SolidEdgeAnchor(9, 0.89),
                        new SolidEdgeAnchor(10, 0.89)
                    };

                // === Cylinder presets ===
                case "CylinderHorizontalCircle":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(8, 0.5),
                        new SolidEdgeAnchor(9, 0.5),
                        new SolidEdgeAnchor(10, 0.5)
                    };
                case "CylinderAxialRect":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.5),
                        new SolidEdgeAnchor(2, 0.5),
                        new SolidEdgeAnchor(4, 0.5)
                    };
                case "CylinderTiltedEllipse":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(8, 0.35),
                        new SolidEdgeAnchor(9, 0.65),
                        new SolidEdgeAnchor(10, 0.55)
                    };
                case "CylinderVerticalRect":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.75),
                        new SolidEdgeAnchor(2, 0.25),
                        new SolidEdgeAnchor(4, 0.75)
                    };
                case "CylinderArch":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.5),
                        new SolidEdgeAnchor(1, 0.5),
                        new SolidEdgeAnchor(10, 0.5)
                    };

                // === Cone presets ===
                case "ConeAxialTriangle":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.5),
                        new SolidEdgeAnchor(2, 0.5),
                        new SolidEdgeAnchor(4, 0.5)
                    };
                case "ConeHorizontalCircle":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(8, 0.5),
                        new SolidEdgeAnchor(9, 0.5),
                        new SolidEdgeAnchor(10, 0.5)
                    };
                case "ConeTiltedEllipse":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(8, 0.42),
                        new SolidEdgeAnchor(9, 0.58),
                        new SolidEdgeAnchor(10, 0.50)
                    };
                case "ConeParabola":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.425),
                        new SolidEdgeAnchor(2, 0.575),
                        new SolidEdgeAnchor(4, 0.87)
                    };
                case "ConeHyperbola":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.725),
                        new SolidEdgeAnchor(2, 0.275),
                        new SolidEdgeAnchor(4, 0.725)
                    };

                // === Polyhedra presets ===
                case "BoxHorizontalRectangle":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(8, 0.5),
                        new SolidEdgeAnchor(9, 0.5),
                        new SolidEdgeAnchor(10, 0.5)
                    };
                case "BoxVerticalRectangle":
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.5),
                        new SolidEdgeAnchor(2, 0.5),
                        new SolidEdgeAnchor(4, 0.5)
                    };
                case "EquilateralTriangle":
                    if (kind == SolidGeometryKind.Sphere)
                        return CreatePresetAnchors("SphereTiltedGreat", kind);
                    if (kind == SolidGeometryKind.TriangularPyramid || kind == SolidGeometryKind.SquarePyramid)
                    {
                        // Horizontal mid-cut on pyramids gives a clean triangle / square without missing the tapered apex
                        return new List<SolidEdgeAnchor>
                        {
                            new SolidEdgeAnchor(8, 0.55),
                            new SolidEdgeAnchor(9, 0.55),
                            new SolidEdgeAnchor(10, 0.55)
                        };
                    }
                    if (kind == SolidGeometryKind.TriangularPrism)
                    {
                        // Vertical Y=0 cut across triangular prism gives a clean triangle
                        return new List<SolidEdgeAnchor>
                        {
                            new SolidEdgeAnchor(1, 0.5),
                            new SolidEdgeAnchor(3, 0.5),
                            new SolidEdgeAnchor(5, 0.5)
                        };
                    }
                    // Cut corner A1 on cube/cuboid: midpoints of A1-B1 (4), D1-A1 (7), A-A1 (8)
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(4, 0.5),
                        new SolidEdgeAnchor(7, 0.5),
                        new SolidEdgeAnchor(8, 0.5)
                    };
                case "RegularHexagon":
                    // Classic regular hexagon through 6 edge midpoints: A-B(0), B-C(1), C-C1(10)
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.5),
                        new SolidEdgeAnchor(1, 0.5),
                        new SolidEdgeAnchor(10, 0.5)
                    };
                case "DiagonalRectangle":
                    // Diagonal plane A-B-C1-D1
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.0),
                        new SolidEdgeAnchor(0, 1.0),
                        new SolidEdgeAnchor(6, 0.5)
                    };
                case "Pentagon":
                    // Classic symmetric pentagon cut: midpoints of A-B(0), B-C(1) and vertex D1(edge 11, t=1.0)
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(0, 0.5),
                        new SolidEdgeAnchor(1, 0.5),
                        new SolidEdgeAnchor(11, 1.0)
                    };
                case "Trapezoid":
                    if (kind == SolidGeometryKind.Sphere)
                        return CreatePresetAnchors("SphereOffsetSmall", kind);
                    // Isosceles trapezoid through A1-B1 midpoints and bottom diagonal
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(4, 0.5),
                        new SolidEdgeAnchor(7, 0.5),
                        new SolidEdgeAnchor(1, 0.0)
                    };
                default:
                    // Horizontal mid-section
                    return new List<SolidEdgeAnchor>
                    {
                        new SolidEdgeAnchor(8, 0.5),
                        new SolidEdgeAnchor(9, 0.5),
                        new SolidEdgeAnchor(10, 0.5)
                    };
            }
        }

        /// <summary>
        /// Computes the valid normal-offset interval [MinOffset, MaxOffset] for the given solid kind
        /// so the plane always intersects the solid cleanly and never vanishes.
        /// </summary>
        public static (double MinOffset, double MaxOffset) GetValidNormalOffsetRange(
            IList<SolidEdgeAnchor> anchors, SolidGeometryKind kind = SolidGeometryKind.Cube)
        {
            if (anchors == null || anchors.Count != 3) return (-1.0, 1.0);
            Vec3 p1 = SolidMeshCatalog.EvaluateCubeEdge(anchors[0].EdgeIndex, anchors[0].Parameter);
            Vec3 p2 = SolidMeshCatalog.EvaluateCubeEdge(anchors[1].EdgeIndex, anchors[1].Parameter);
            Vec3 p3 = SolidMeshCatalog.EvaluateCubeEdge(anchors[2].EdgeIndex, anchors[2].Parameter);
            Vec3 normal = Vec3.Cross(p2 - p1, p3 - p1);
            if (normal.Length < 1e-5) return (-0.5, 0.5);
            normal = normal.Normalized();
            if (normal.Z < -1e-4 || (Math.Abs(normal.Z) <= 1e-4 && normal.Y < -1e-4) ||
                (Math.Abs(normal.Z) <= 1e-4 && Math.Abs(normal.Y) <= 1e-4 && normal.X < 0))
                normal = -normal;

            double baseD = Vec3.Dot(normal, p1);
            double minD;
            double maxD;
            if (kind == SolidGeometryKind.Sphere)
            {
                const double sphereR = 1.15;
                minD = -(sphereR - 0.10);
                maxD = sphereR - 0.10;
            }
            else if (kind == SolidGeometryKind.Cube)
            {
                double support = Math.Abs(normal.X) + Math.Abs(normal.Y) + Math.Abs(normal.Z);
                double margin = Math.Min(0.12, support * 0.10);
                minD = -support + margin;
                maxD = support - margin;
            }
            else
            {
                SolidMesh mesh = SolidMeshCatalog.CreateMesh(SolidGeometryState.CreateDefault(kind));
                var dots = mesh.Faces.SelectMany(f => f.Vertices).Select(v => Vec3.Dot(normal, v)).ToList();
                if (dots.Count == 0) return (-0.8, 0.8);
                double lo = dots.Min();
                double hi = dots.Max();
                double margin = Math.Min(0.12, (hi - lo) * 0.08);
                minD = lo + margin;
                maxD = hi - margin;
            }

            double minOffset = SolidGeometryState.Clamp(minD - baseD, -1.45, 1.45);
            double maxOffset = SolidGeometryState.Clamp(maxD - baseD, -1.45, 1.45);
            if (minOffset > maxOffset)
            {
                double mid = (minOffset + maxOffset) * 0.5;
                return (mid, mid);
            }
            return (minOffset, maxOffset);
        }

        public static (double MinOffset, double MaxOffset) GetValidNormalOffsetRange(SolidGeometryState state)
        {
            if (state == null || !state.TryGetSectionPlane(out Vec3 normal, out double baseOffset))
                return GetValidNormalOffsetRange(state?.SectionAnchors, state?.Kind ?? SolidGeometryKind.Cube);

            SolidMesh mesh = SolidMeshCatalog.CreateMesh(state);
            List<double> projections = mesh.Faces.SelectMany(face => face.Vertices)
                .Select(point => Vec3.Dot(normal, point)).ToList();
            if (projections.Count == 0) return (-1.0, 1.0);

            double lo = projections.Min();
            double hi = projections.Max();
            double margin = Math.Min(0.12, Math.Max(0.01, (hi - lo) * 0.08));
            double minOffset = SolidGeometryState.Clamp(lo + margin - baseOffset, -1.45, 1.45);
            double maxOffset = SolidGeometryState.Clamp(hi - margin - baseOffset, -1.45, 1.45);
            return minOffset <= maxOffset ? (minOffset, maxOffset) : ((minOffset + maxOffset) * 0.5, (minOffset + maxOffset) * 0.5);
        }

        public static bool TryRotateArbitrarySectionPlane(SolidGeometryState state,
            double deltaPitchDeg, double deltaYawDeg, out Vec3 normal, out double offset,
            out List<SolidEdgeAnchor> cubeAnchors)
        {
            normal = Vec3.Zero;
            offset = 0;
            cubeAnchors = null;
            if (state == null || state.SectionMode != SolidSectionMode.Arbitrary) return false;

            SolidMesh mesh = SolidMeshCatalog.CreateMesh(state);
            CrossSectionResult current = ComputeSection(state, mesh);
            if (!current.IsValid) return false;

            normal = RotateSectionNormal(current.PlaneNormal, deltaPitchDeg, deltaYawDeg);
            offset = Vec3.Dot(normal, current.Centroid);
            if (!ComputePlaneSectionByEquation(mesh, normal, offset, state.Kind).IsValid) return false;

            if (state.Kind == SolidGeometryKind.Cube)
            {
                cubeAnchors = PickThreeBestEdgeAnchorsOnPlane(normal, offset);
                if (cubeAnchors == null) return false;
            }
            return true;
        }

        /// <summary>
        /// Rotates an existing arbitrary cutting plane around its current centroid by delta pitch/yaw degrees
        /// and re-materializes 3 well-spaced cube edge anchors on the rotated plane.
        /// </summary>
        public static List<SolidEdgeAnchor> RotateArbitrarySectionPlane(
            IList<SolidEdgeAnchor> anchors,
            double normalOffset,
            double deltaPitchDeg,
            double deltaYawDeg,
            SolidGeometryKind kind = SolidGeometryKind.Cube)
        {
            if (anchors == null || anchors.Count != 3) return null;
            var probeState = new SolidGeometryState { Kind = kind };
            SolidMesh solidMesh = SolidMeshCatalog.CreateMesh(probeState);
            Vec3 p1 = SolidMeshCatalog.EvaluateCubeEdge(anchors[0].EdgeIndex, anchors[0].Parameter);
            Vec3 p2 = SolidMeshCatalog.EvaluateCubeEdge(anchors[1].EdgeIndex, anchors[1].Parameter);
            Vec3 p3 = SolidMeshCatalog.EvaluateCubeEdge(anchors[2].EdgeIndex, anchors[2].Parameter);
            CrossSectionResult current = ComputePlaneSection(solidMesh, p1, p2, p3, normalOffset, kind);
            if (!current.IsValid)
            {
                // Fallback to cube intersection if the solid didn't intersect at current offset
                SolidMesh cube = SolidMeshCatalog.CreateCubeMesh();
                current = ComputePlaneSection(cube, p1, p2, p3, normalOffset, SolidGeometryKind.Cube);
                if (!current.IsValid) return null;
            }

            Vec3 newNormal = RotateSectionNormal(current.PlaneNormal, deltaPitchDeg, deltaYawDeg);
            double newD = Vec3.Dot(newNormal, current.Centroid);
            double cubeSupport = Math.Abs(newNormal.X) + Math.Abs(newNormal.Y) + Math.Abs(newNormal.Z);
            double minD = -cubeSupport + 0.08;
            double maxD = cubeSupport - 0.08;

            if (kind == SolidGeometryKind.Sphere)
            {
                const double sphereBound = 1.05;
                minD = Math.Max(minD, -sphereBound);
                maxD = Math.Min(maxD, sphereBound);
            }
            else if (kind != SolidGeometryKind.Cube && solidMesh?.Faces != null)
            {
                double lo = double.PositiveInfinity;
                double hi = double.NegativeInfinity;
                foreach (SolidMeshFace face in solidMesh.Faces)
                {
                    foreach (Vec3 v in face.Vertices)
                    {
                        double proj = Vec3.Dot(newNormal, v);
                        if (proj < lo) lo = proj;
                        if (proj > hi) hi = proj;
                    }
                }
                if (lo < hi)
                {
                    double margin = Math.Min(0.10, (hi - lo) * 0.12);
                    minD = Math.Max(minD, lo + margin);
                    maxD = Math.Min(maxD, hi - margin);
                }
            }

            if (minD > maxD)
            {
                double mid = (minD + maxD) * 0.5;
                minD = maxD = mid;
            }

            newD = SolidGeometryState.Clamp(newD, minD, maxD);
            return PickThreeBestEdgeAnchorsOnPlane(newNormal, newD);
        }

        private static Vec3 RotateSectionNormal(Vec3 normal, double deltaPitchDeg, double deltaYawDeg)
        {
            Quat yaw = Quat.FromAxisAngle(Vec3.UnitZ, deltaYawDeg * Math.PI / 180.0);
            Quat pitch = Quat.FromAxisAngle(Vec3.UnitX, deltaPitchDeg * Math.PI / 180.0);
            Vec3 rotated = (yaw * pitch).Rotate(normal).Normalized();
            if (rotated.Z < -1e-4 || (Math.Abs(rotated.Z) <= 1e-4 && rotated.Y < -1e-4) ||
                (Math.Abs(rotated.Z) <= 1e-4 && Math.Abs(rotated.Y) <= 1e-4 && rotated.X < 0))
                rotated = -rotated;
            return rotated;
        }

        /// <summary>
        /// Projects a normal-shifted arbitrary cutting plane back onto 3 well-spaced cube edge anchors
        /// so anchor handles always sit exactly on the shifted section boundary without drifting.
        /// </summary>
        public static List<SolidEdgeAnchor> MaterializeShiftedAnchors(IList<SolidEdgeAnchor> anchors, double normalOffset)
        {
            if (anchors == null || anchors.Count != 3) return null;
            if (Math.Abs(normalOffset) <= 1e-4)
                return anchors.Select(a => a.Clone()).ToList();

            Vec3 p1 = SolidMeshCatalog.EvaluateCubeEdge(anchors[0].EdgeIndex, anchors[0].Parameter);
            Vec3 p2 = SolidMeshCatalog.EvaluateCubeEdge(anchors[1].EdgeIndex, anchors[1].Parameter);
            Vec3 p3 = SolidMeshCatalog.EvaluateCubeEdge(anchors[2].EdgeIndex, anchors[2].Parameter);
            Vec3 normal = Vec3.Cross(p2 - p1, p3 - p1);
            if (normal.Length < 1e-5) return anchors.Select(a => a.Clone()).ToList();
            normal = normal.Normalized();
            if (normal.Z < -1e-4 || (Math.Abs(normal.Z) <= 1e-4 && normal.Y < -1e-4) ||
                (Math.Abs(normal.Z) <= 1e-4 && Math.Abs(normal.Y) <= 1e-4 && normal.X < 0))
                normal = -normal;

            double d = Vec3.Dot(normal, p1) + normalOffset;
            return PickThreeBestEdgeAnchorsOnPlane(normal, d) ?? anchors.Select(a => a.Clone()).ToList();
        }

        private static List<SolidEdgeAnchor> PickThreeBestEdgeAnchorsOnPlane(Vec3 worldNormal, double d)
        {
            var edgeHits = new List<(SolidEdgeAnchor Anchor, Vec3 Point)>();
            for (int e = 0; e < SolidMeshCatalog.CubeEdges.Length; e++)
            {
                var edge = SolidMeshCatalog.CubeEdges[e];
                Vec3 a = SolidMeshCatalog.CubeVertices[edge.Start];
                Vec3 b = SolidMeshCatalog.CubeVertices[edge.End];
                double sa = Vec3.Dot(worldNormal, a) - d;
                double sb = Vec3.Dot(worldNormal, b) - d;
                if (Math.Abs(sa) < Epsilon)
                    edgeHits.Add((new SolidEdgeAnchor(e, 0.0), a));
                else if (Math.Abs(sb) < Epsilon)
                    edgeHits.Add((new SolidEdgeAnchor(e, 1.0), b));
                else if ((sa < 0 && sb > 0) || (sb < 0 && sa > 0))
                {
                    double t = sa / (sa - sb);
                    edgeHits.Add((new SolidEdgeAnchor(e, t), Vec3.Lerp(a, b, t)));
                }
            }

            var unique = new List<(SolidEdgeAnchor Anchor, Vec3 Point)>();
            foreach (var hit in edgeHits)
            {
                if (!unique.Any(u => Vec3.DistanceSquared(u.Point, hit.Point) < 1e-4))
                    unique.Add(hit);
            }
            if (unique.Count < 3) return null;

            double bestArea = 0;
            List<SolidEdgeAnchor> best = null;
            for (int i = 0; i < unique.Count; i++)
            {
                for (int j = i + 1; j < unique.Count; j++)
                {
                    for (int k = j + 1; k < unique.Count; k++)
                    {
                        double area = Vec3.Cross(unique[j].Point - unique[i].Point, unique[k].Point - unique[i].Point).Length;
                        if (area > bestArea)
                        {
                            bestArea = area;
                            best = new List<SolidEdgeAnchor>
                            {
                                unique[i].Anchor.Clone(),
                                unique[j].Anchor.Clone(),
                                unique[k].Anchor.Clone()
                            };
                        }
                    }
                }
            }
            return bestArea > 1e-4 ? best : null;
        }

        /// <summary>
        /// Builds 3 cube edge anchors from a 2D cut line drawn across the cube in view space.
        /// The cutting plane contains the cut line and is parallel to the viewing direction.
        /// </summary>
        public static List<SolidEdgeAnchor> BuildAnchorsFromViewCutLine(Quat orientation, Vec2 cutStartView, Vec2 cutEndView)
        {
            if (!TryBuildPlaneFromViewCutLine(orientation, cutStartView, cutEndView,
                out Vec3 worldNormal, out double d)) return null;
            return PickThreeBestEdgeAnchorsOnPlane(worldNormal, d);
        }

        public static bool TryBuildPlaneFromViewCutLine(Quat orientation, Vec2 cutStartView, Vec2 cutEndView,
            out Vec3 worldNormal, out double planeOffset)
        {
            worldNormal = Vec3.Zero;
            planeOffset = 0;
            Vec2 dir2D = cutEndView - cutStartView;
            if (dir2D.Length < 1e-4) return false;
            Vec3 viewNormal = new Vec3(dir2D.Y, 0, dir2D.X).Normalized();
            Vec3 viewPointOnPlane = new Vec3(cutStartView.X, 0, -cutStartView.Y);
            Quat inv = orientation.Conjugate();
            worldNormal = inv.Rotate(viewNormal).Normalized();
            Vec3 worldPoint = inv.Rotate(viewPointOnPlane);
            planeOffset = Vec3.Dot(worldNormal, worldPoint);
            return worldNormal.Length > 1e-6;
        }

        public static List<SolidEdgeAnchor> BuildAnchorsFromPlane(Vec3 normal, double planeOffset)
        {
            double length = normal.Length;
            if (length < 1e-6 || double.IsNaN(length) || double.IsInfinity(length)) return null;
            return PickThreeBestEdgeAnchorsOnPlane(normal / length, planeOffset / length);
        }

        /// <summary>
        /// Solves smooth dragging of a cube edge anchor along its edge and seamlessly across vertices onto adjacent edges.
        /// Uses both endpoint overflow and 2D proximity to adjacent edges so acute projected angles still cross cleanly.
        /// </summary>
        public static SolidEdgeAnchor SolveDraggedAnchor(
            IList<SolidEdgeAnchor> currentAnchors,
            int draggedIndex,
            Vec2 pointerScreen,
            Func<Vec3, Vec2> projectToScreen,
            bool enableSnapping = true)
        {
            SolidEdgeAnchor anchor = currentAnchors[draggedIndex];
            var edge = SolidMeshCatalog.CubeEdges[anchor.EdgeIndex];
            Vec2 a2 = projectToScreen(SolidMeshCatalog.CubeVertices[edge.Start]);
            Vec2 b2 = projectToScreen(SolidMeshCatalog.CubeVertices[edge.End]);
            Vec2 ab = b2 - a2;
            double lenSq = ab.LengthSquared;
            double rawT = lenSq > 1e-4 ? Vec2.Dot(pointerScreen - a2, ab) / lenSq : anchor.Parameter;
            double clampedT = SolidGeometryState.Clamp(rawT, 0.0, 1.0);
            Vec2 closestOnCurrent = a2 + ab * clampedT;
            double distCurrent = Vec2.Distance(pointerScreen, closestOnCurrent);

            int candidateEdge = anchor.EdgeIndex;
            double candidateT = clampedT;

            // Check adjacent edges sharing Start or End vertex when pointer moves off current edge or past endpoints
            bool checkAdjacent = rawT < -0.05 || rawT > 1.05 || distCurrent > 10.0;
            if (checkAdjacent)
            {
                double bestDist = rawT < -0.05 || rawT > 1.05 ? double.MaxValue : distCurrent * 0.65;
                int bestEdge = -1;
                double bestT = 0;

                for (int e = 0; e < SolidMeshCatalog.CubeEdges.Length; e++)
                {
                    if (e == anchor.EdgeIndex) continue;
                    var adj = SolidMeshCatalog.CubeEdges[e];
                    bool sharesStart = adj.Start == edge.Start || adj.End == edge.Start;
                    bool sharesEnd = adj.Start == edge.End || adj.End == edge.End;
                    if (!sharesStart && !sharesEnd) continue;

                    // If pointer clearly overflowed one endpoint, restrict to edges sharing that endpoint
                    if (rawT < -0.05 && !sharesStart) continue;
                    if (rawT > 1.05 && !sharesEnd) continue;

                    Vec2 pA = projectToScreen(SolidMeshCatalog.CubeVertices[adj.Start]);
                    Vec2 pB = projectToScreen(SolidMeshCatalog.CubeVertices[adj.End]);
                    Vec2 d = pB - pA;
                    double dLenSq = d.LengthSquared;
                    if (dLenSq < 1e-4) continue;
                    double adjT = SolidGeometryState.Clamp(Vec2.Dot(pointerScreen - pA, d) / dLenSq, 0.02, 0.98);
                    double dist = Vec2.Distance(pointerScreen, pA + d * adjT);
                    if (dist < bestDist && dist < 36.0 &&
                        WouldBeNonCollinear(currentAnchors, draggedIndex, new SolidEdgeAnchor(e, adjT)))
                    {
                        bestDist = dist;
                        bestEdge = e;
                        bestT = adjT;
                    }
                }

                if (bestEdge >= 0)
                {
                    candidateEdge = bestEdge;
                    candidateT = bestT;
                }
            }

            if (enableSnapping)
            {
                candidateT = SnapParameter(candidateT);
            }

            var proposed = new SolidEdgeAnchor(candidateEdge, candidateT);
            return WouldBeNonCollinear(currentAnchors, draggedIndex, proposed) ? proposed : anchor.Clone();
        }

        public static double SnapParameter(double t)
        {
            double[] snapPoints = { 0.0, 1.0 / 3.0, 0.5, 2.0 / 3.0, 1.0 };
            foreach (double sp in snapPoints)
            {
                if (Math.Abs(t - sp) < 0.045) return sp;
            }
            return SolidGeometryState.Clamp(t, 0.0, 1.0);
        }

        public static string DescribeSnapParameter(int edgeIndex, double t)
        {
            string edgeName = SolidMeshCatalog.GetCubeEdgeName(edgeIndex);
            var e = SolidMeshCatalog.CubeEdges[edgeIndex];
            if (Math.Abs(t) < 0.01) return "顶点 " + SolidMeshCatalog.CubeVertexNames[e.Start];
            if (Math.Abs(t - 1.0) < 0.01) return "顶点 " + SolidMeshCatalog.CubeVertexNames[e.End];
            if (Math.Abs(t - 0.5) < 0.01) return $"棱 {edgeName} 中点 (1/2)";
            if (Math.Abs(t - 1.0 / 3.0) < 0.01) return $"棱 {edgeName} (1/3)";
            if (Math.Abs(t - 2.0 / 3.0) < 0.01) return $"棱 {edgeName} (2/3)";
            return $"棱 {edgeName} ({Math.Round(t * 100)}%)";
        }

        /// <summary>
        /// Splits the cube along the section plane into two closed convex half-meshes using Sutherland-Hodgman clipping.
        /// </summary>
        public static SplitCubeResult BuildSplitCubeMeshes(SolidMesh cubeMesh, CrossSectionResult section, double splitGap)
        {
            if (cubeMesh == null || section == null || !section.IsValid || splitGap <= 1e-4)
                return null;

            Vec3 n = section.PlaneNormal;
            double d = section.PlaneOffset;
            double shift = splitGap * 0.62;

            SolidMesh positive = ClipMeshToHalfSpace(cubeMesh, n, d, keepPositive: true, section.WorldPolygon, n * shift);
            SolidMesh negative = ClipMeshToHalfSpace(cubeMesh, n, d, keepPositive: false, section.WorldPolygon, -n * shift);
            return new SplitCubeResult { PositiveHalf = positive, NegativeHalf = negative };
        }

        private static SolidMesh ClipMeshToHalfSpace(SolidMesh source, Vec3 n, double d, bool keepPositive,
            List<Vec3> sectionPoly, Vec3 translation)
        {
            var mesh = new SolidMesh();
            foreach (SolidMeshFace face in source.Faces)
            {
                List<Vec3> clipped = ClipPolygonByPlane(face.Vertices, n, d, keepPositive);
                if (clipped.Count >= 3)
                {
                    mesh.Faces.Add(new SolidMeshFace(face.FaceIndex, clipped.Select(p => p + translation)));
                }
            }

            if (sectionPoly != null && sectionPoly.Count >= 3)
            {
                // Cap polygon must face outward from this half-space:
                // For positive half (n·x >= d), cap normal must be -n; for negative half, cap normal must be +n.
                Vec3 capNormal = ComputeNormal(sectionPoly);
                bool needReverse = keepPositive ? Vec3.Dot(capNormal, n) > 0 : Vec3.Dot(capNormal, n) < 0;
                IEnumerable<Vec3> capVerts = needReverse ? sectionPoly.AsEnumerable().Reverse() : sectionPoly;
                int capFaceIndex = mesh.Faces.Count > 0
                    ? Math.Max(mesh.Faces.Max(f => f.FaceIndex) + 1, 10000)
                    : 10000;
                mesh.Faces.Add(new SolidMeshFace(capFaceIndex, capVerts.Select(p => p + translation), isSectionCap: true));
            }

            SolidMeshCatalog.BuildEdgesFromFaces(mesh);
            return mesh;
        }

        private static List<Vec3> ClipPolygonByPlane(List<Vec3> polygon, Vec3 n, double d, bool keepPositive)
        {
            var output = new List<Vec3>();
            if (polygon == null || polygon.Count < 3) return output;

            double Sign(Vec3 p) => keepPositive ? (Vec3.Dot(n, p) - d) : (d - Vec3.Dot(n, p));

            for (int i = 0; i < polygon.Count; i++)
            {
                Vec3 a = polygon[i];
                Vec3 b = polygon[(i + 1) % polygon.Count];
                double sa = Sign(a);
                double sb = Sign(b);
                bool aIn = sa >= -Epsilon;
                bool bIn = sb >= -Epsilon;

                if (aIn && bIn)
                {
                    AddUnique(output, b);
                }
                else if (aIn && !bIn)
                {
                    double denom = sa - sb;
                    double t = Math.Abs(denom) < 1e-12 ? 0.5 : SolidGeometryState.Clamp(sa / denom, 0.0, 1.0);
                    AddUnique(output, Vec3.Lerp(a, b, t));
                }
                else if (!aIn && bIn)
                {
                    double denom = sa - sb;
                    double t = Math.Abs(denom) < 1e-12 ? 0.5 : SolidGeometryState.Clamp(sa / denom, 0.0, 1.0);
                    AddUnique(output, Vec3.Lerp(a, b, t));
                    AddUnique(output, b);
                }
            }
            return output;
        }

        private static bool WouldBeNonCollinear(IList<SolidEdgeAnchor> anchors, int replaceIdx, SolidEdgeAnchor proposed)
        {
            Vec3[] pts = new Vec3[3];
            for (int i = 0; i < 3; i++)
            {
                SolidEdgeAnchor a = i == replaceIdx ? proposed : anchors[i];
                pts[i] = SolidMeshCatalog.EvaluateCubeEdge(a.EdgeIndex, a.Parameter);
            }
            return Vec3.Cross(pts[1] - pts[0], pts[2] - pts[0]).Length > 1e-3;
        }

        private static int FindCubeFaceContainingMidpoint(Vec3 mid)
        {
            if (Math.Abs(mid.Z + 1.0) < 0.02) return 0; // Bottom
            if (Math.Abs(mid.Y + 1.0) < 0.02) return 1; // Front
            if (Math.Abs(mid.X - 1.0) < 0.02) return 2; // Right
            if (Math.Abs(mid.Y - 1.0) < 0.02) return 3; // Back
            if (Math.Abs(mid.X + 1.0) < 0.02) return 4; // Left
            if (Math.Abs(mid.Z - 1.0) < 0.02) return 5; // Top
            return -1;
        }

        private static Vec3 ComputeNormal(List<Vec3> verts)
        {
            Vec3 normal = Vec3.Zero;
            for (int i = 0; i < verts.Count; i++)
            {
                Vec3 c = verts[i];
                Vec3 next = verts[(i + 1) % verts.Count];
                normal.X += (c.Y - next.Y) * (c.Z + next.Z);
                normal.Y += (c.Z - next.Z) * (c.X + next.X);
                normal.Z += (c.X - next.X) * (c.Y + next.Y);
            }
            return normal.Normalized();
        }

        private static void AddUnique(List<Vec3> list, Vec3 point)
        {
            if (list.Any(p => Vec3.DistanceSquared(p, point) < 1e-6)) return;
            list.Add(point);
        }

        private static bool NearlyEqual(double a, double b)
        {
            double max = Math.Max(Math.Abs(a), Math.Abs(b));
            return max < 1e-6 || Math.Abs(a - b) / max < 0.035;
        }
    }
}
