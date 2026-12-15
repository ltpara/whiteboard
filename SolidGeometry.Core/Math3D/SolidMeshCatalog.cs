using System;
using System.Collections.Generic;
using System.Linq;
using SolidGeometry.Core.Models;

namespace SolidGeometry.Core.Math3D
{
    public sealed class SolidMeshFace
    {
        public SolidMeshFace(int faceIndex, IEnumerable<Vec3> vertices, int uDivisions = 1, int vDivisions = 1,
            bool isSectionCap = false, bool isSmooth = false)
        {
            FaceIndex = faceIndex;
            Vertices = vertices.ToList();
            UDivisions = uDivisions;
            VDivisions = vDivisions;
            IsSectionCap = isSectionCap;
            IsSmooth = isSmooth;
        }

        public int FaceIndex { get; }
        public List<Vec3> Vertices { get; }
        public int UDivisions { get; }
        public int VDivisions { get; }
        public bool IsSectionCap { get; }
        public bool IsSmooth { get; }

        public Vec3 ComputeNormal()
        {
            if (Vertices.Count < 3) return Vec3.UnitZ;
            Vec3 normal = Vec3.Zero;
            for (int i = 0; i < Vertices.Count; i++)
            {
                Vec3 curr = Vertices[i];
                Vec3 next = Vertices[(i + 1) % Vertices.Count];
                normal.X += (curr.Y - next.Y) * (curr.Z + next.Z);
                normal.Y += (curr.Z - next.Z) * (curr.X + next.X);
                normal.Z += (curr.X - next.X) * (curr.Y + next.Y);
            }
            return normal.Normalized();
        }
    }

    public sealed class SolidTopologyEdge
    {
        public SolidTopologyEdge(int edgeIndex, Vec3 start, Vec3 end, int faceA, int faceB)
        {
            EdgeIndex = edgeIndex;
            Start = start;
            End = end;
            FaceA = faceA;
            FaceB = faceB;
        }

        public int EdgeIndex { get; }
        public Vec3 Start { get; }
        public Vec3 End { get; }
        public int FaceA { get; }
        public int FaceB { get; }
    }

    public sealed class SolidVertexLabel
    {
        public SolidVertexLabel(string text, Vec3 position)
        {
            Text = text;
            Position = position;
        }

        public string Text { get; }
        public Vec3 Position { get; }
    }

    public sealed class SolidMesh
    {
        public List<SolidMeshFace> Faces { get; } = new List<SolidMeshFace>();
        public List<SolidTopologyEdge> Edges { get; } = new List<SolidTopologyEdge>();
        public List<SolidVertexLabel> VertexLabels { get; } = new List<SolidVertexLabel>();
        public bool HasHardEdges { get; set; } = true;
    }

    public static class SolidMeshCatalog
    {
        // Standard cube vertices [-1, 1]^3:
        // Bottom (Z = -1): 0:A(-1,-1,-1), 1:B(1,-1,-1), 2:C(1,1,-1), 3:D(-1,1,-1)
        // Top    (Z = +1): 4:A1(-1,-1,1), 5:B1(1,-1,1), 6:C1(1,1,1), 7:D1(-1,1,1)
        public static readonly Vec3[] CubeVertices =
        {
            new Vec3(-1, -1, -1), // 0: A
            new Vec3( 1, -1, -1), // 1: B
            new Vec3( 1,  1, -1), // 2: C
            new Vec3(-1,  1, -1), // 3: D
            new Vec3(-1, -1,  1), // 4: A1
            new Vec3( 1, -1,  1), // 5: B1
            new Vec3( 1,  1,  1), // 6: C1
            new Vec3(-1,  1,  1)  // 7: D1
        };

        public static readonly string[] CubeVertexNames =
        {
            "A", "B", "C", "D", "A₁", "B₁", "C₁", "D₁"
        };

        // 6 faces with strictly OUTWARD-pointing right-hand CCW vertex order:
        // 0: Bottom (Z=-1, normal 0,0,-1)
        // 1: Front  (Y=-1, normal 0,-1,0)
        // 2: Right  (X=+1, normal 1,0,0)
        // 3: Back   (Y=+1, normal 0,1,0)
        // 4: Left   (X=-1, normal -1,0,0)
        // 5: Top    (Z=+1, normal 0,0,1)
        public static readonly int[][] CubeFaceVertexIndices =
        {
            new[] { 0, 3, 2, 1 }, // 0: Bottom (A-D-C-B) -> normal (0,0,-1)
            new[] { 0, 1, 5, 4 }, // 1: Front  (A-B-B1-A1) -> normal (0,-1,0)
            new[] { 1, 2, 6, 5 }, // 2: Right  (B-C-C1-B1) -> normal (1,0,0)
            new[] { 2, 3, 7, 6 }, // 3: Back   (C-D-D1-C1) -> normal (0,1,0)
            new[] { 3, 0, 4, 7 }, // 4: Left   (D-A-A1-D1) -> normal (-1,0,0)
            new[] { 4, 5, 6, 7 }  // 5: Top    (A1-B1-C1-D1) -> normal (0,0,1)
        };

        // 12 fixed cube edges: (StartVertex, EndVertex, AdjacentFaceA, AdjacentFaceB)
        public static readonly (int Start, int End, int FaceA, int FaceB)[] CubeEdges =
        {
            (0, 1, 0, 1), // 0: A-B
            (1, 2, 0, 2), // 1: B-C
            (2, 3, 0, 3), // 2: C-D
            (3, 0, 0, 4), // 3: D-A
            (4, 5, 5, 1), // 4: A1-B1
            (5, 6, 5, 2), // 5: B1-C1
            (6, 7, 5, 3), // 6: C1-D1
            (7, 4, 5, 4), // 7: D1-A1
            (0, 4, 1, 4), // 8: A-A1
            (1, 5, 1, 2), // 9: B-B1
            (2, 6, 2, 3), // 10: C-C1
            (3, 7, 3, 4)  // 11: D-D1
        };

        public static Vec3 EvaluateCubeEdge(int edgeIndex, double t)
        {
            var e = CubeEdges[edgeIndex];
            return Vec3.Lerp(CubeVertices[e.Start], CubeVertices[e.End], t);
        }

        public static string GetCubeEdgeName(int edgeIndex)
        {
            var e = CubeEdges[edgeIndex];
            return CubeVertexNames[e.Start] + CubeVertexNames[e.End];
        }

        public static SolidMesh CreateMesh(SolidGeometryState state)
        {
            if (state == null) state = new SolidGeometryState();
            switch (state.Kind)
            {
                case SolidGeometryKind.Cube:
                    if (state.UnfoldProgress > 1e-5)
                        return CubeUnfoldSolver.BuildUnfoldedMesh(state.CubeNetPattern, state.UnfoldProgress);
                    return CreateCubeMesh();
                case SolidGeometryKind.Cuboid:
                    return CreateBoxMesh(2.6, 1.8, 1.45, 1, 1, 1, true);
                case SolidGeometryKind.StackedCubes:
                    return CreateBoxMesh(state.StackColumns, state.StackRows, state.StackLayers,
                        state.StackColumns, state.StackRows, state.StackLayers, false);
                case SolidGeometryKind.Cylinder:
                    return CreateCylinderMesh();
                case SolidGeometryKind.TriangularPrism:
                    return CreateTriangularPrismMesh();
                case SolidGeometryKind.Cone:
                    return CreateConeMesh();
                case SolidGeometryKind.Sphere:
                    return CreateSphereMesh();
                case SolidGeometryKind.TriangularPyramid:
                    return CreateTriangularPyramidMesh();
                case SolidGeometryKind.SquarePyramid:
                    return CreateSquarePyramidMesh();
                default:
                    return CreateCubeMesh();
            }
        }

        public static SolidMesh CreateCubeMesh()
        {
            var mesh = new SolidMesh();
            for (int f = 0; f < 6; f++)
            {
                int[] idx = CubeFaceVertexIndices[f];
                mesh.Faces.Add(new SolidMeshFace(f, idx.Select(i => CubeVertices[i])));
            }
            for (int e = 0; e < CubeEdges.Length; e++)
            {
                var edge = CubeEdges[e];
                mesh.Edges.Add(new SolidTopologyEdge(e, CubeVertices[edge.Start], CubeVertices[edge.End], edge.FaceA, edge.FaceB));
            }
            for (int v = 0; v < CubeVertices.Length; v++)
            {
                mesh.VertexLabels.Add(new SolidVertexLabel(CubeVertexNames[v], CubeVertices[v]));
            }
            return mesh;
        }

        private static SolidMesh CreateBoxMesh(double width, double depth, double height,
            int columns, int rows, int layers, bool includeLabels)
        {
            double hx = width * 0.5, hy = depth * 0.5, hz = height * 0.5;
            Vec3[] verts =
            {
                new Vec3(-hx, -hy, -hz),
                new Vec3( hx, -hy, -hz),
                new Vec3( hx,  hy, -hz),
                new Vec3(-hx,  hy, -hz),
                new Vec3(-hx, -hy,  hz),
                new Vec3( hx, -hy,  hz),
                new Vec3( hx,  hy,  hz),
                new Vec3(-hx,  hy,  hz)
            };
            int[] uDivs = { columns, columns, rows, columns, rows, columns };
            int[] vDivs = { rows, layers, layers, layers, layers, rows };
            var mesh = new SolidMesh();
            for (int f = 0; f < 6; f++)
            {
                int[] idx = CubeFaceVertexIndices[f];
                mesh.Faces.Add(new SolidMeshFace(f, idx.Select(i => verts[i]), uDivs[f], vDivs[f]));
            }
            for (int e = 0; e < CubeEdges.Length; e++)
            {
                var edge = CubeEdges[e];
                mesh.Edges.Add(new SolidTopologyEdge(e, verts[edge.Start], verts[edge.End], edge.FaceA, edge.FaceB));
            }
            if (includeLabels)
            {
                for (int v = 0; v < verts.Length; v++)
                    mesh.VertexLabels.Add(new SolidVertexLabel(CubeVertexNames[v], verts[v]));
            }
            return mesh;
        }

        private static SolidMesh CreateCylinderMesh()
        {
            const int segments = 28;
            const double radius = 0.95;
            const double halfHeight = 1.2;
            var bottom = new List<Vec3>();
            var top = new List<Vec3>();
            for (int i = 0; i < segments; i++)
            {
                double a = Math.PI * 2.0 * i / segments;
                double x = Math.Cos(a) * radius;
                double y = Math.Sin(a) * radius;
                bottom.Add(new Vec3(x, y, -halfHeight));
                top.Add(new Vec3(x, y, halfHeight));
            }

            var mesh = new SolidMesh { HasHardEdges = false };
            // Bottom face reversed so normal points -Z
            mesh.Faces.Add(new SolidMeshFace(0, bottom.AsEnumerable().Reverse()));
            // Top face CCW so normal points +Z
            mesh.Faces.Add(new SolidMeshFace(1, top));
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                mesh.Faces.Add(new SolidMeshFace(2 + i, new[] { bottom[i], bottom[next], top[next], top[i] }, isSmooth: true));
            }
            // Add top & bottom rim edges
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                mesh.Edges.Add(new SolidTopologyEdge(i, bottom[i], bottom[next], 0, 2 + i));
                mesh.Edges.Add(new SolidTopologyEdge(segments + i, top[i], top[next], 1, 2 + i));
            }
            mesh.VertexLabels.Add(new SolidVertexLabel("O", new Vec3(0, 0, -halfHeight)));
            mesh.VertexLabels.Add(new SolidVertexLabel("O₁", new Vec3(0, 0, halfHeight)));
            return mesh;
        }

        private static SolidMesh CreateConeMesh()
        {
            const int segments = 28;
            const double radius = 1.05;
            const double bottomZ = -1.1;
            const double apexZ = 1.25;
            Vec3 apex = new Vec3(0, 0, apexZ);
            var ring = new List<Vec3>();
            for (int i = 0; i < segments; i++)
            {
                double a = Math.PI * 2.0 * i / segments;
                ring.Add(new Vec3(Math.Cos(a) * radius, Math.Sin(a) * radius, bottomZ));
            }

            var mesh = new SolidMesh { HasHardEdges = false };
            mesh.Faces.Add(new SolidMeshFace(0, ring.AsEnumerable().Reverse()));
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                mesh.Faces.Add(new SolidMeshFace(1 + i, new[] { ring[i], ring[next], apex }, isSmooth: true));
                mesh.Edges.Add(new SolidTopologyEdge(i, ring[i], ring[next], 0, 1 + i));
            }
            mesh.VertexLabels.Add(new SolidVertexLabel("S", apex));
            mesh.VertexLabels.Add(new SolidVertexLabel("O", new Vec3(0, 0, bottomZ)));
            return mesh;
        }

        private static SolidMesh CreateSphereMesh()
        {
            const int latSteps = 10;
            const int lonSteps = 20;
            const double radius = 1.15;
            var mesh = new SolidMesh { HasHardEdges = false };
            int faceIdx = 0;

            for (int lat = 0; lat < latSteps; lat++)
            {
                double phi0 = -Math.PI * 0.5 + Math.PI * lat / latSteps;
                double phi1 = -Math.PI * 0.5 + Math.PI * (lat + 1) / latSteps;
                for (int lon = 0; lon < lonSteps; lon++)
                {
                    double theta0 = Math.PI * 2.0 * lon / lonSteps;
                    double theta1 = Math.PI * 2.0 * (lon + 1) / lonSteps;

                    Vec3 p00 = SpherePoint(radius, phi0, theta0);
                    Vec3 p10 = SpherePoint(radius, phi0, theta1);
                    Vec3 p11 = SpherePoint(radius, phi1, theta1);
                    Vec3 p01 = SpherePoint(radius, phi1, theta0);

                    if (lat == 0)
                        mesh.Faces.Add(new SolidMeshFace(faceIdx++, new[] { p00, p11, p01 }, isSmooth: true));
                    else if (lat == latSteps - 1)
                        mesh.Faces.Add(new SolidMeshFace(faceIdx++, new[] { p00, p10, p11 }, isSmooth: true));
                    else
                        mesh.Faces.Add(new SolidMeshFace(faceIdx++, new[] { p00, p10, p11, p01 }, isSmooth: true));
                }
            }
            // Equator guide edges
            for (int lon = 0; lon < lonSteps; lon++)
            {
                double t0 = Math.PI * 2.0 * lon / lonSteps;
                double t1 = Math.PI * 2.0 * (lon + 1) / lonSteps;
                mesh.Edges.Add(new SolidTopologyEdge(lon, SpherePoint(radius, 0, t0), SpherePoint(radius, 0, t1),
                    (latSteps / 2 - 1) * lonSteps + lon, (latSteps / 2) * lonSteps + lon));
            }
            mesh.VertexLabels.Add(new SolidVertexLabel("O", Vec3.Zero));
            return mesh;
        }

        private static Vec3 SpherePoint(double r, double phi, double theta) =>
            new Vec3(r * Math.Cos(phi) * Math.Cos(theta), r * Math.Cos(phi) * Math.Sin(theta), r * Math.Sin(phi));

        private static SolidMesh CreateTriangularPrismMesh()
        {
            Vec3 a = new Vec3(-1.15, -0.85, -0.95);
            Vec3 b = new Vec3( 1.15, -0.85, -0.95);
            Vec3 c = new Vec3( 0.0,  -0.85,  1.05);
            Vec3 d = new Vec3(-1.15,  0.85, -0.95);
            Vec3 e = new Vec3( 1.15,  0.85, -0.95);
            Vec3 f = new Vec3( 0.0,   0.85,  1.05);

            var mesh = new SolidMesh();
            mesh.Faces.Add(new SolidMeshFace(0, new[] { a, b, c }));          // Front (-Y)
            mesh.Faces.Add(new SolidMeshFace(1, new[] { d, f, e }));          // Back (+Y)
            mesh.Faces.Add(new SolidMeshFace(2, new[] { a, d, e, b }));       // Bottom (-Z)
            mesh.Faces.Add(new SolidMeshFace(3, new[] { b, e, f, c }));       // Right-slope
            mesh.Faces.Add(new SolidMeshFace(4, new[] { c, f, d, a }));       // Left-slope

            BuildEdgesFromFaces(mesh);
            mesh.VertexLabels.Add(new SolidVertexLabel("A", a));
            mesh.VertexLabels.Add(new SolidVertexLabel("B", b));
            mesh.VertexLabels.Add(new SolidVertexLabel("C", c));
            mesh.VertexLabels.Add(new SolidVertexLabel("A₁", d));
            mesh.VertexLabels.Add(new SolidVertexLabel("B₁", e));
            mesh.VertexLabels.Add(new SolidVertexLabel("C₁", f));
            return mesh;
        }

        private static SolidMesh CreateTriangularPyramidMesh()
        {
            const double r = 1.2;
            const double bz = -0.9;
            Vec3 a = new Vec3(-r * 0.866, -r * 0.5, bz);
            Vec3 b = new Vec3( r * 0.866, -r * 0.5, bz);
            Vec3 c = new Vec3(0, r, bz);
            Vec3 s = new Vec3(0, 0, 1.25);

            var mesh = new SolidMesh();
            mesh.Faces.Add(new SolidMeshFace(0, new[] { a, c, b })); // Bottom (-Z)
            mesh.Faces.Add(new SolidMeshFace(1, new[] { a, b, s })); // Front
            mesh.Faces.Add(new SolidMeshFace(2, new[] { b, c, s })); // Right
            mesh.Faces.Add(new SolidMeshFace(3, new[] { c, a, s })); // Left
            BuildEdgesFromFaces(mesh);
            mesh.VertexLabels.Add(new SolidVertexLabel("A", a));
            mesh.VertexLabels.Add(new SolidVertexLabel("B", b));
            mesh.VertexLabels.Add(new SolidVertexLabel("C", c));
            mesh.VertexLabels.Add(new SolidVertexLabel("S", s));
            return mesh;
        }

        private static SolidMesh CreateSquarePyramidMesh()
        {
            const double h = 1.05;
            const double bz = -0.95;
            Vec3 a = new Vec3(-h, -h, bz);
            Vec3 b = new Vec3( h, -h, bz);
            Vec3 c = new Vec3( h,  h, bz);
            Vec3 d = new Vec3(-h,  h, bz);
            Vec3 s = new Vec3(0, 0, 1.25);

            var mesh = new SolidMesh();
            mesh.Faces.Add(new SolidMeshFace(0, new[] { a, d, c, b })); // Bottom (-Z)
            mesh.Faces.Add(new SolidMeshFace(1, new[] { a, b, s }));    // Front
            mesh.Faces.Add(new SolidMeshFace(2, new[] { b, c, s }));    // Right
            mesh.Faces.Add(new SolidMeshFace(3, new[] { c, d, s }));    // Back
            mesh.Faces.Add(new SolidMeshFace(4, new[] { d, a, s }));    // Left
            BuildEdgesFromFaces(mesh);
            mesh.VertexLabels.Add(new SolidVertexLabel("A", a));
            mesh.VertexLabels.Add(new SolidVertexLabel("B", b));
            mesh.VertexLabels.Add(new SolidVertexLabel("C", c));
            mesh.VertexLabels.Add(new SolidVertexLabel("D", d));
            mesh.VertexLabels.Add(new SolidVertexLabel("S", s));
            return mesh;
        }

        public static void BuildEdgesFromFaces(SolidMesh mesh)
        {
            var edgeMap = new Dictionary<string, (Vec3 Start, Vec3 End, int FaceA, int FaceB)>();
            foreach (SolidMeshFace face in mesh.Faces)
            {
                int count = face.Vertices.Count;
                for (int i = 0; i < count; i++)
                {
                    Vec3 p1 = face.Vertices[i];
                    Vec3 p2 = face.Vertices[(i + 1) % count];
                    string k1 = KeyOf(p1);
                    string k2 = KeyOf(p2);
                    string key = string.CompareOrdinal(k1, k2) <= 0 ? k1 + "|" + k2 : k2 + "|" + k1;
                    if (edgeMap.TryGetValue(key, out var existing))
                    {
                        edgeMap[key] = (existing.Start, existing.End, existing.FaceA, face.FaceIndex);
                    }
                    else
                    {
                        edgeMap[key] = (p1, p2, face.FaceIndex, -1);
                    }
                }
            }

            int idx = 0;
            foreach (var entry in edgeMap.Values)
            {
                mesh.Edges.Add(new SolidTopologyEdge(idx++, entry.Start, entry.End, entry.FaceA, entry.FaceB));
            }
        }

        private static string KeyOf(Vec3 p) =>
            $"{Math.Round(p.X * 1000)},{Math.Round(p.Y * 1000)},{Math.Round(p.Z * 1000)}";
    }
}
