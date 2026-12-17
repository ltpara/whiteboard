using System;
using System.Collections.Generic;
using System.Linq;
using SolidGeometry.Core.Models;

namespace SolidGeometry.Core.Math3D
{
    public sealed class ProjectedViewSegment
    {
        public ProjectedViewSegment(Vec2 start, Vec2 end, bool isDashed, bool isSection = false)
        {
            Start = start;
            End = end;
            IsDashed = isDashed;
            IsSection = isSection;
        }

        public Vec2 Start { get; }
        public Vec2 End { get; }
        public bool IsDashed { get; }
        public bool IsSection { get; }
    }

    public sealed class OrthographicFilledFace
    {
        public OrthographicFilledFace(int faceIndex, List<Vec2> points)
        {
            FaceIndex = faceIndex;
            Points = points ?? new List<Vec2>();
        }

        public int FaceIndex { get; }
        public List<Vec2> Points { get; }
    }

    public sealed class OrthographicViewData
    {
        public string Title { get; set; }
        public List<List<Vec2>> FilledPolygons { get; } = new List<List<Vec2>>();
        public List<OrthographicFilledFace> FilledFaces { get; } = new List<OrthographicFilledFace>();
        public List<ProjectedViewSegment> Segments { get; } = new List<ProjectedViewSegment>();
        public Rect2D Bounds { get; set; }
    }

    public sealed class ThreeViewsResult
    {
        public OrthographicViewData FrontView { get; set; }
        public OrthographicViewData LeftView { get; set; }
        public OrthographicViewData TopView { get; set; }
    }

    public static class ThreeViewsSolver
    {
        public static ThreeViewsResult ComputeThreeViews(SolidGeometryState state)
        {
            // Three views always represent the closed solid (even while unfolding, show closed solid projection)
            SolidGeometryState closed = state.Clone();
            closed.UnfoldProgress = 0;
            SolidMesh mesh = SolidMeshCatalog.CreateMesh(closed);
            CrossSectionResult section = CrossSectionSolver.ComputeSection(closed, mesh);

            return new ThreeViewsResult
            {
                // Front: looking along +Y (viewer at -Y), horizontal = +X, vertical = +Z (screen Y = -Z)
                FrontView = BuildView("主视图", mesh, section, p => new Vec2(p.X, -p.Z), p => -p.Y, new Vec3(0, -1, 0), closed),
                // Left: looking along +X (viewer at -X), horizontal = -Y (so front is right, back is left per GB/T), vertical = +Z
                LeftView = BuildView("左视图", mesh, section, p => new Vec2(-p.Y, -p.Z), p => -p.X, new Vec3(-1, 0, 0), closed),
                // Top: looking along -Z (viewer at +Z), horizontal = +X (aligned with FrontView!), vertical = -Y (front is bottom)
                TopView = BuildView("俯视图", mesh, section, p => new Vec2(p.X, -p.Y), p => p.Z, new Vec3(0, 0, 1), closed)
            };
        }

        private static OrthographicViewData BuildView(
            string title,
            SolidMesh mesh,
            CrossSectionResult section,
            Func<Vec3, Vec2> project,
            Func<Vec3, double> depthOf,
            Vec3 viewDirectionTowardCamera,
            SolidGeometryState state)
        {
            var data = new OrthographicViewData { Title = title };
            var all2D = new List<Vec2>();

            // Build face visibility lookup
            var faceVisible = new Dictionary<int, bool>();
            foreach (SolidMeshFace face in mesh.Faces)
            {
                Vec3 normal = face.ComputeNormal();
                bool visible = Vec3.Dot(normal, viewDirectionTowardCamera) > 1e-3;
                faceVisible[face.FaceIndex] = visible;

                List<Vec2> poly = face.Vertices.Select(project).ToList();
                all2D.AddRange(poly);
                if (visible)
                {
                    data.FilledPolygons.Add(poly);
                    data.FilledFaces.Add(new OrthographicFilledFace(face.FaceIndex, poly));
                    // Also add stacked cube grid divisions
                    if ((face.UDivisions > 1 || face.VDivisions > 1) && face.Vertices.Count == 4)
                    {
                        Vec3 v0 = face.Vertices[0], v1 = face.Vertices[1], v2 = face.Vertices[2], v3 = face.Vertices[3];
                        for (int i = 1; i < face.UDivisions; i++)
                        {
                            double t = (double)i / face.UDivisions;
                            data.Segments.Add(new ProjectedViewSegment(
                                project(Vec3.Lerp(v0, v1, t)), project(Vec3.Lerp(v3, v2, t)), isDashed: false));
                        }
                        for (int i = 1; i < face.VDivisions; i++)
                        {
                            double t = (double)i / face.VDivisions;
                            data.Segments.Add(new ProjectedViewSegment(
                                project(Vec3.Lerp(v0, v3, t)), project(Vec3.Lerp(v1, v2, t)), isDashed: false));
                        }
                    }
                }
            }

            if (mesh.HasHardEdges)
            {
                foreach (SolidTopologyEdge edge in mesh.Edges)
                {
                    Vec2 s = project(edge.Start);
                    Vec2 e = project(edge.End);
                    if (Vec2.DistanceSquared(s, e) < 1e-6) continue;
                    bool visA = faceVisible.TryGetValue(edge.FaceA, out bool va) && va;
                    bool visB = edge.FaceB >= 0 && faceVisible.TryGetValue(edge.FaceB, out bool vb) && vb;
                    bool visible = visA || visB;
                    data.Segments.Add(new ProjectedViewSegment(s, e, isDashed: !visible));
                }
            }
            else
            {
                // Smooth solids (Cylinder / Cone / Sphere): compute clean outer 2D silhouette hull
                if (all2D.Count >= 3)
                {
                    List<Vec2> hull = ComputeConvexHull(all2D);
                    data.FilledPolygons.Clear();
                    data.FilledPolygons.Add(hull);
                    data.FilledFaces.Clear();
                    data.FilledFaces.Add(new OrthographicFilledFace(-1, hull));
                    for (int i = 0; i < hull.Count; i++)
                    {
                        data.Segments.Add(new ProjectedViewSegment(hull[i], hull[(i + 1) % hull.Count], isDashed: false));
                    }
                    // For Cone top view, add center apex dot cross/marker via tiny segment
                    if (state.Kind == SolidGeometryKind.Cone && title == "俯视图")
                    {
                        data.Segments.Add(new ProjectedViewSegment(new Vec2(-0.08, 0), new Vec2(0.08, 0), isDashed: false));
                        data.Segments.Add(new ProjectedViewSegment(new Vec2(0, -0.08), new Vec2(0, 0.08), isDashed: false));
                    }
                }
            }

            // Overlay active section projection lines
            if (section != null && section.IsValid && section.WorldPolygon.Count >= 3)
            {
                for (int i = 0; i < section.WorldPolygon.Count; i++)
                {
                    Vec2 a = project(section.WorldPolygon[i]);
                    Vec2 b = project(section.WorldPolygon[(i + 1) % section.WorldPolygon.Count]);
                    if (Vec2.DistanceSquared(a, b) > 1e-6)
                        data.Segments.Add(new ProjectedViewSegment(a, b, isDashed: false, isSection: true));
                }
            }

            if (all2D.Count > 0)
            {
                double minX = all2D.Min(p => p.X);
                double maxX = all2D.Max(p => p.X);
                double minY = all2D.Min(p => p.Y);
                double maxY = all2D.Max(p => p.Y);
                data.Bounds = new Rect2D(minX, minY, Math.Max(0.01, maxX - minX), Math.Max(0.01, maxY - minY));
            }
            return data;
        }

        private static List<Vec2> ComputeConvexHull(List<Vec2> points)
        {
            var sorted = points.OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
            if (sorted.Count <= 3) return sorted;

            var lower = new List<Vec2>();
            foreach (Vec2 p in sorted)
            {
                while (lower.Count >= 2 && Vec2.Cross(lower[lower.Count - 1] - lower[lower.Count - 2], p - lower[lower.Count - 2]) <= 0)
                    lower.RemoveAt(lower.Count - 1);
                lower.Add(p);
            }

            var upper = new List<Vec2>();
            for (int i = sorted.Count - 1; i >= 0; i--)
            {
                Vec2 p = sorted[i];
                while (upper.Count >= 2 && Vec2.Cross(upper[upper.Count - 1] - upper[upper.Count - 2], p - upper[upper.Count - 2]) <= 0)
                    upper.RemoveAt(upper.Count - 1);
                upper.Add(p);
            }

            lower.RemoveAt(lower.Count - 1);
            upper.RemoveAt(upper.Count - 1);
            lower.AddRange(upper);
            return lower;
        }
    }
}
