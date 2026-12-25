using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Rendering;

namespace SolidGeometry.Wpf
{
    /// <summary>
    /// Builds hardware-accelerated WPF Media3D (DirectX GPU) scenes whose camera projection matches
    /// <see cref="ViewCamera"/> to the sub-pixel, delivering smooth analytical-normal curved shells,
    /// 3-point studio lighting, Blinn-Phong specular highlights, and true 3D Z-buffered cross-sections.
    /// </summary>
    internal static class Solid3DSceneBuilder
    {
        // Pre-built frozen unit-space curved meshes: transformed on the GPU via Transform3DGroup
        // so 60fps rotation/zoom allocates zero vertex buffers for Sphere, Cylinder, and Cone.
        private static readonly MeshGeometry3D CachedSphereMesh = BuildUnitSphereMesh(1.15, latSegments: 32, lonSegments: 48);
        private static readonly MeshGeometry3D CachedCylinderBarrelMesh = BuildUnitCylinderBarrelMesh(0.95, 1.2, segments: 64);
        private static readonly MeshGeometry3D CachedCylinderBottomDisk = BuildUnitDiskMesh(0.95, -1.2, topCap: false, segments: 64);
        private static readonly MeshGeometry3D CachedCylinderTopDisk = BuildUnitDiskMesh(0.95, 1.2, topCap: true, segments: 64);
        private static readonly MeshGeometry3D CachedConeSideMesh = BuildUnitConeSideMesh(1.05, -1.1, 1.25, segments: 64);
        private static readonly MeshGeometry3D CachedConeBottomDisk = BuildUnitDiskMesh(1.05, -1.1, topCap: false, segments: 64);

        private static readonly Light[] DarkStudioLights = CreateFrozenLights(isDark: true);
        private static readonly Light[] LightStudioLights = CreateFrozenLights(isDark: false);

        private static Light[] CreateFrozenLights(bool isDark)
        {
            Light[] lights = isDark
                ? new Light[]
                {
                    new AmbientLight(Color.FromRgb(110, 138, 168)),
                    new DirectionalLight(Color.FromRgb(255, 253, 248), new Vector3D(0.50, 0.74, -0.46)),
                    new DirectionalLight(Color.FromRgb(125, 211, 252), new Vector3D(-0.68, 0.22, 0.40))
                }
                : new Light[]
                {
                    new AmbientLight(Color.FromRgb(88, 106, 134)),
                    new DirectionalLight(Color.FromRgb(255, 251, 242), new Vector3D(0.50, 0.74, -0.46)),
                    new DirectionalLight(Color.FromRgb(105, 162, 238), new Vector3D(-0.68, 0.18, 0.42))
                };
            foreach (Light light in lights) light.Freeze();
            return lights;
        }

        private static Transform3D BuildCameraWorldTransform(ViewCamera cam, double persp)
        {
            Quat q = cam.Orientation.Normalized();
            var transform = new Transform3DGroup();
            transform.Children.Add(new RotateTransform3D(new QuaternionRotation3D(new Quaternion(q.X, q.Y, q.Z, q.W))));
            if (persp > 0.01 && Math.Abs(persp - 1.0) > 1e-4)
                transform.Children.Add(new ScaleTransform3D(1.0, persp, 1.0));
            if (Math.Abs(cam.CenterX) > 1e-6 || Math.Abs(cam.CenterY) > 1e-6)
                transform.Children.Add(new TranslateTransform3D(-cam.CenterX, 0.0, cam.CenterY));
            transform.Freeze();
            return transform;
        }

        public static void PopulateViewport(
            Viewport3D viewport,
            SolidGeometryState state,
            SolidRenderScene scene2D,
            double width,
            double height)
        {
            if (viewport == null || state == null || scene2D?.Camera == null || width <= 4 || height <= 4)
            {
                if (viewport != null) viewport.Children.Clear();
                return;
            }

            ViewCamera cam = scene2D.Camera;
            viewport.Width = width;
            viewport.Height = height;
            viewport.RenderTransform = new TranslateTransform(
                cam.OffsetX - width * 0.5,
                cam.OffsetY - height * 0.5);

            // Configure exact matching camera (+X right, +Y depth into screen, +Z up)
            double persp = cam.PerspectiveStrength;
            double focal = ViewCamera.CameraFocalDistance;
            if (persp > 0.01)
            {
                double fovRad = 2.0 * Math.Atan(width / Math.Max(1e-6, 2.0 * focal * cam.Scale));
                double fovDeg = Math.Max(4.0, Math.Min(120.0, fovRad * 180.0 / Math.PI));
                viewport.Camera = new PerspectiveCamera
                {
                    Position = new Point3D(0, -focal, 0),
                    LookDirection = new Vector3D(0, 1, 0),
                    UpDirection = new Vector3D(0, 0, 1),
                    FieldOfView = fovDeg,
                    NearPlaneDistance = 0.25,
                    FarPlaneDistance = 120.0
                };
            }
            else
            {
                viewport.Camera = new OrthographicCamera
                {
                    Position = new Point3D(0, -25.0, 0),
                    LookDirection = new Vector3D(0, 1, 0),
                    UpDirection = new Vector3D(0, 0, 1),
                    Width = width / Math.Max(1e-6, cam.Scale),
                    NearPlaneDistance = 0.25,
                    FarPlaneDistance = 120.0
                };
            }

            viewport.Children.Clear();
            if (state.RenderMode == SolidRenderMode.Wireframe)
                return;

            var group = new Model3DGroup();
            bool isDark = scene2D.IsDarkBackground;
            AddStudioLights(group, isDark);

            CrossSectionResult section = scene2D.Section;
            bool hasInternalSection = section != null && section.IsValid && section.WorldPolygon.Count >= 3;
            double effectiveOpacity = state.RenderMode == SolidRenderMode.Solid
                ? 1.0
                : hasInternalSection
                    ? (isDark ? Math.Max(0.42, Math.Min(state.FillOpacity, 0.48)) : Math.Min(state.FillOpacity, 0.36))
                    : (isDark ? Math.Max(0.60, SolidGeometryState.Clamp(state.FillOpacity, 0.20, 1.0)) : SolidGeometryState.Clamp(state.FillOpacity, 0.14, 1.0));
            byte frontAlpha = (byte)Math.Round(effectiveOpacity * 255.0);
            byte backAlpha = (byte)Math.Max(isDark ? 48 : 28, (int)Math.Round(frontAlpha * 0.70));
            bool isTranslucent = frontAlpha < 250;

            Point3D MapPoint(Vec3 world)
            {
                Vec3 v = cam.Orientation.Rotate(world);
                double yScaled = persp > 0.01 ? v.Y * persp : v.Y;
                return new Point3D(v.X - cam.CenterX, yScaled, v.Z + cam.CenterY);
            }

            Vector3D MapNormal(Vec3 worldNormal)
            {
                Vec3 vn = cam.Orientation.Rotate(worldNormal).Normalized();
                return new Vector3D(vn.X, vn.Y, vn.Z);
            }

            // 1. 3D Split Halves mode (works on all solids!)
            if (hasInternalSection && state.SectionSplitGap > 1e-4 && (state.Kind != SolidGeometryKind.Cube || state.UnfoldProgress <= 1e-4))
            {
                SolidMesh solidMesh = SolidMeshCatalog.CreateMesh(state);
                SplitCubeResult split = CrossSectionSolver.BuildSplitCubeMeshes(solidMesh, section, state.SectionSplitGap);
                if (split != null)
                {
                    AddSplitHalvesToGroup(group, state, section, split, cam, MapPoint, MapNormal, frontAlpha, backAlpha, isDark);
                    viewport.Children.Add(new ModelVisual3D { Content = group });
                    return;
                }
            }

            // 2. Smooth analytical-normal curved solids (Sphere, Cylinder, Cone) — ZERO polygonal facets & GPU-transformed cached meshes!
            if (state.Kind == SolidGeometryKind.Sphere ||
                state.Kind == SolidGeometryKind.Cylinder ||
                state.Kind == SolidGeometryKind.Cone)
            {
                Transform3D worldTransform = BuildCameraWorldTransform(cam, persp);
                AddSmoothCurvedSolidToGroup(group, state, section, hasInternalSection, worldTransform, MapPoint, MapNormal, frontAlpha, backAlpha, isTranslucent, isDark);
                viewport.Children.Add(new ModelVisual3D { Content = group });
                return;
            }

            // 3. Polyhedral solids (Cube, Cuboid, Prisms, Pyramids, StackedCubes, Unfolding Cube)
            SolidMesh mesh = SolidMeshCatalog.CreateMesh(state);
            AddPolyhedralSolidToGroup(group, state, mesh, section, hasInternalSection, cam, MapPoint, MapNormal, frontAlpha, backAlpha, isDark);
            viewport.Children.Add(new ModelVisual3D { Content = group });
        }

        private static void AddStudioLights(Model3DGroup group, bool isDark)
        {
            Light[] lights = isDark ? DarkStudioLights : LightStudioLights;
            for (int i = 0; i < lights.Length; i++)
                group.Children.Add(lights[i]);
        }

        private static string ResolveCurvedSurfaceColorHex(SolidGeometryState state, int canonicalFaceIndex, int minGroupFaceIndex)
        {
            if (state.FaceColors != null && state.FaceColors.Count > 0)
            {
                SolidFaceColor exact = state.FaceColors.FirstOrDefault(
                    fc => fc.FaceIndex == canonicalFaceIndex && SolidGeometryState.IsValidHexColor(fc.ColorHex));
                if (exact != null) return exact.ColorHex;
                if (minGroupFaceIndex >= 0)
                {
                    SolidFaceColor grouped = state.FaceColors.LastOrDefault(
                        fc => fc.FaceIndex >= minGroupFaceIndex && SolidGeometryState.IsValidHexColor(fc.ColorHex));
                    if (grouped != null) return grouped.ColorHex;
                }
            }
            return state.GetFaceColorHex(canonicalFaceIndex);
        }

        private static (MeshGeometry3D Mesh, Material FrontMat, Material BackMat) CreateCurvedPart(
            MeshGeometry3D mesh,
            string colorHex,
            byte frontAlpha,
            byte backAlpha,
            bool isDark)
        {
            Color rgb = AdjustForTheme(ParseHex(colorHex), isDark);
            Material frontMat = CreateCrystalMaterial(rgb, frontAlpha, specularPower: 58.0, specularOpacity: 0.78, isDark: isDark);
            Material backMat = CreateCrystalMaterial(BlendColor(rgb, Color.FromRgb(96, 165, 250), 0.22), backAlpha, specularPower: 28.0, specularOpacity: 0.28, isDark: isDark);
            return (mesh, frontMat, backMat);
        }

        private static void AddSmoothCurvedSolidToGroup(
            Model3DGroup group,
            SolidGeometryState state,
            CrossSectionResult section,
            bool hasInternalSection,
            Transform3D worldTransform,
            Func<Vec3, Point3D> mapPoint,
            Func<Vec3, Vector3D> mapNormal,
            byte frontAlpha,
            byte backAlpha,
            bool isTranslucent,
            bool isDark)
        {
            (MeshGeometry3D Mesh, Material FrontMat, Material BackMat)[] parts;
            if (state.Kind == SolidGeometryKind.Sphere)
            {
                parts = new[]
                {
                    CreateCurvedPart(CachedSphereMesh, ResolveCurvedSurfaceColorHex(state, 0, 0), frontAlpha, backAlpha, isDark)
                };
            }
            else if (state.Kind == SolidGeometryKind.Cylinder)
            {
                parts = new[]
                {
                    CreateCurvedPart(CachedCylinderBarrelMesh, ResolveCurvedSurfaceColorHex(state, 2, 2), frontAlpha, backAlpha, isDark),
                    CreateCurvedPart(CachedCylinderBottomDisk, state.GetFaceColorHex(0), frontAlpha, backAlpha, isDark),
                    CreateCurvedPart(CachedCylinderTopDisk, state.GetFaceColorHex(1), frontAlpha, backAlpha, isDark)
                };
            }
            else
            {
                parts = new[]
                {
                    CreateCurvedPart(CachedConeSideMesh, ResolveCurvedSurfaceColorHex(state, 1, 1), frontAlpha, backAlpha, isDark),
                    CreateCurvedPart(CachedConeBottomDisk, state.GetFaceColorHex(0), frontAlpha, backAlpha, isDark)
                };
            }

            if (isTranslucent)
            {
                // Pass 1: Back shell (interior depth)
                foreach (var part in parts)
                    group.Children.Add(new GeometryModel3D(part.Mesh, null) { BackMaterial = part.BackMat, Transform = worldTransform });

                // Pass 2: Internal glowing cross-section plate
                if (hasInternalSection)
                    AddSectionPlate(group, state, section, mapPoint, mapNormal);

                // Pass 3: Front glossy glass shell
                foreach (var part in parts)
                    group.Children.Add(new GeometryModel3D(part.Mesh, part.FrontMat) { Transform = worldTransform });
            }
            else
            {
                foreach (var part in parts)
                    group.Children.Add(new GeometryModel3D(part.Mesh, part.FrontMat) { BackMaterial = part.BackMat, Transform = worldTransform });

                if (hasInternalSection)
                    AddSectionPlate(group, state, section, mapPoint, mapNormal);
            }
        }

        private static void AddPolyhedralSolidToGroup(
            Model3DGroup group,
            SolidGeometryState state,
            SolidMesh mesh,
            CrossSectionResult section,
            bool hasInternalSection,
            ViewCamera cam,
            Func<Vec3, Point3D> mapPoint,
            Func<Vec3, Vector3D> mapNormal,
            byte frontAlpha,
            byte backAlpha,
            bool isDark)
        {
            var backEntries = new List<(double Depth, GeometryModel3D Model)>();
            var frontEntries = new List<(double Depth, GeometryModel3D Model)>();
            bool isUnfoldingCube = state.Kind == SolidGeometryKind.Cube && state.UnfoldProgress > 1e-4;

            foreach (SolidMeshFace face in mesh.Faces)
            {
                if (face.Vertices.Count < 3) continue;
                Vec3 worldNormal = face.ComputeNormal();
                Vec3 viewNormal = cam.WorldToViewNormal(worldNormal);
                bool isFront = isUnfoldingCube || viewNormal.Y < 1e-4;
                double avgDepth = face.Vertices.Average(v => cam.Project(v).Depth);

                MeshGeometry3D geo = BuildConvexFaceMesh(face.Vertices, worldNormal, mapPoint, mapNormal);
                Color faceRgb = AdjustForTheme(ParseHex(state.GetFaceColorHex(face.FaceIndex)), isDark);

                if (isUnfoldingCube)
                {
                    Material mat = CreateCrystalMaterial(faceRgb, frontAlpha, specularPower: 40.0, specularOpacity: 0.65, isDark: isDark);
                    Material backM = CreateCrystalMaterial(BlendColor(faceRgb, Color.FromRgb(148, 163, 184), 0.25), frontAlpha, specularPower: 28.0, specularOpacity: 0.32, isDark: isDark);
                    frontEntries.Add((avgDepth, new GeometryModel3D(geo, mat) { BackMaterial = backM }));
                }
                else if (isFront)
                {
                    Material mat = CreateCrystalMaterial(faceRgb, frontAlpha, specularPower: 42.0, specularOpacity: 0.70, isDark: isDark);
                    frontEntries.Add((avgDepth, new GeometryModel3D(geo, mat)));
                }
                else
                {
                    // Render back faces from inside view using flipped normals or BackMaterial
                    Material backMat = CreateCrystalMaterial(BlendColor(faceRgb, Color.FromRgb(96, 165, 250), 0.20), backAlpha, specularPower: 26.0, specularOpacity: 0.24, isDark: isDark);
                    backEntries.Add((avgDepth, new GeometryModel3D(geo, null) { BackMaterial = backMat }));
                }
            }

            // Painter order: farther depth first
            foreach (var item in backEntries.OrderByDescending(x => x.Depth))
                group.Children.Add(item.Model);

            if (hasInternalSection)
                AddSectionPlate(group, state, section, mapPoint, mapNormal);

            foreach (var item in frontEntries.OrderByDescending(x => x.Depth))
                group.Children.Add(item.Model);
        }

        private static void AddSplitHalvesToGroup(
            Model3DGroup group,
            SolidGeometryState state,
            CrossSectionResult section,
            SplitCubeResult split,
            ViewCamera cam,
            Func<Vec3, Point3D> mapPoint,
            Func<Vec3, Vector3D> mapNormal,
            byte frontAlpha,
            byte backAlpha,
            bool isDark)
        {
            double shiftDist = state.SectionSplitGap * 0.62;
            Vec3 shiftVec = section.PlaneNormal * shiftDist;
            var taggedHalves = new[]
                {
                    (Mesh: split.PositiveHalf, Shift: shiftVec),
                    (Mesh: split.NegativeHalf, Shift: -shiftVec)
                }
                .Where(item => item.Mesh != null && item.Mesh.Faces != null &&
                               item.Mesh.Faces.Any(f => f.Vertices != null && f.Vertices.Count >= 3))
                .OrderByDescending(item => item.Mesh.Faces
                    .Where(f => f.Vertices != null && f.Vertices.Count >= 3)
                    .SelectMany(f => f.Vertices)
                    .Average(v => cam.Project(v).Depth))
                .ToList();

            bool isCurvedSolid = state.Kind == SolidGeometryKind.Sphere ||
                                 state.Kind == SolidGeometryKind.Cylinder ||
                                 state.Kind == SolidGeometryKind.Cone;
            Material sectionMat = CreateSectionMaterial(ParseHex(state.SectionColorHex));

            foreach (var entry in taggedHalves)
            {
                SolidMesh half = entry.Mesh;
                Vec3 halfShift = entry.Shift;
                var backItems = new List<(double Depth, GeometryModel3D Model)>();
                var frontItems = new List<(double Depth, GeometryModel3D Model)>();

                foreach (SolidMeshFace face in half.Faces)
                {
                    if (face.Vertices.Count < 3) continue;
                    Vec3 wn = face.ComputeNormal();
                    Vec3 vn = cam.WorldToViewNormal(wn);
                    bool isFront = vn.Y < 1e-4;
                    double avgDepth = face.Vertices.Average(v => cam.Project(v).Depth);

                    MeshGeometry3D geo = (!face.IsSectionCap && isCurvedSolid)
                        ? BuildSmoothSplitFaceMesh(face.Vertices, wn, state.Kind, halfShift, mapPoint, mapNormal)
                        : BuildConvexFaceMesh(face.Vertices, wn, mapPoint, mapNormal);
                    if (face.IsSectionCap)
                    {
                        var model = new GeometryModel3D(geo, sectionMat) { BackMaterial = sectionMat };
                        if (isFront) frontItems.Add((avgDepth, model));
                        else backItems.Add((avgDepth, model));
                    }
                    else
                    {
                        Color faceRgb = AdjustForTheme(ParseHex(state.GetFaceColorHex(face.FaceIndex)), isDark);
                        if (isFront)
                        {
                            Material mat = CreateCrystalMaterial(faceRgb, frontAlpha, specularPower: isCurvedSolid ? 54.0 : 42.0, specularOpacity: 0.72, isDark: isDark);
                            frontItems.Add((avgDepth, new GeometryModel3D(geo, mat)));
                        }
                        else
                        {
                            Material mat = CreateCrystalMaterial(BlendColor(faceRgb, Color.FromRgb(96, 165, 250), 0.20), backAlpha, specularPower: 26.0, specularOpacity: 0.24, isDark: isDark);
                            backItems.Add((avgDepth, new GeometryModel3D(geo, null) { BackMaterial = mat }));
                        }
                    }
                }

                foreach (var item in backItems.OrderByDescending(x => x.Depth))
                    group.Children.Add(item.Model);
                foreach (var item in frontItems.OrderByDescending(x => x.Depth))
                    group.Children.Add(item.Model);
            }
        }

        private static MeshGeometry3D BuildSmoothSplitFaceMesh(
            IReadOnlyList<Vec3> vertices,
            Vec3 flatWorldNormal,
            SolidGeometryKind kind,
            Vec3 halfShift,
            Func<Vec3, Point3D> mapPoint,
            Func<Vec3, Vector3D> mapNormal)
        {
            var mesh = new MeshGeometry3D();
            Vector3D flatMappedN = mapNormal(flatWorldNormal);
            bool isCylinderSide = kind == SolidGeometryKind.Cylinder && Math.Abs(flatWorldNormal.Z) < 0.7;
            bool isConeSide = kind == SolidGeometryKind.Cone && flatWorldNormal.Z > -0.7;
            double coneSlant = Math.Sqrt(1.05 * 1.05 + 2.35 * 2.35);
            double coneNr = 2.35 / coneSlant;
            double coneNz = 1.05 / coneSlant;

            var pts = new Point3D[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
            {
                pts[i] = mapPoint(vertices[i]);
                mesh.Positions.Add(pts[i]);

                Vec3 local = vertices[i] - halfShift;
                Vec3 smoothN = flatWorldNormal;
                if (kind == SolidGeometryKind.Sphere && local.LengthSquared > 1e-6)
                {
                    smoothN = local.Normalized();
                }
                else if (isCylinderSide)
                {
                    Vec3 radial = new Vec3(local.X, local.Y, 0);
                    if (radial.LengthSquared > 1e-6) smoothN = radial.Normalized();
                }
                else if (isConeSide)
                {
                    Vec3 radial = new Vec3(local.X, local.Y, 0);
                    if (radial.LengthSquared > 1e-6)
                    {
                        Vec3 rUnit = radial.Normalized();
                        smoothN = new Vec3(rUnit.X * coneNr, rUnit.Y * coneNr, coneNz).Normalized();
                    }
                }
                mesh.Normals.Add(mapNormal(smoothN));
            }

            Vector3D e1 = pts[1] - pts[0];
            Vector3D e2 = pts[2] - pts[0];
            Vector3D triCross = Vector3D.CrossProduct(e1, e2);
            bool flip = Vector3D.DotProduct(triCross, flatMappedN) < 0;

            for (int i = 1; i < vertices.Count - 1; i++)
            {
                if (flip)
                {
                    mesh.TriangleIndices.Add(0);
                    mesh.TriangleIndices.Add(i + 1);
                    mesh.TriangleIndices.Add(i);
                }
                else
                {
                    mesh.TriangleIndices.Add(0);
                    mesh.TriangleIndices.Add(i);
                    mesh.TriangleIndices.Add(i + 1);
                }
            }

            mesh.Freeze();
            return mesh;
        }

        private static void AddSectionPlate(
            Model3DGroup group,
            SolidGeometryState state,
            CrossSectionResult section,
            Func<Vec3, Point3D> mapPoint,
            Func<Vec3, Vector3D> mapNormal)
        {
            if (section == null || !section.IsValid || section.WorldPolygon.Count < 3) return;
            MeshGeometry3D geo = BuildConvexFaceMesh(section.WorldPolygon, section.PlaneNormal, mapPoint, mapNormal);
            Material secMat = CreateSectionMaterial(ParseHex(state.SectionColorHex));
            group.Children.Add(new GeometryModel3D(geo, secMat) { BackMaterial = secMat });
        }

        private static MeshGeometry3D BuildConvexFaceMesh(
            IReadOnlyList<Vec3> vertices,
            Vec3 worldOutwardNormal,
            Func<Vec3, Point3D> mapPoint,
            Func<Vec3, Vector3D> mapNormal)
        {
            var mesh = new MeshGeometry3D();
            Vector3D n = mapNormal(worldOutwardNormal);

            var pts = new Point3D[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
            {
                pts[i] = mapPoint(vertices[i]);
                mesh.Positions.Add(pts[i]);
                mesh.Normals.Add(n);
            }

            // Ensure outward CCW triangle winding relative to mapped outward normal
            Vector3D e1 = pts[1] - pts[0];
            Vector3D e2 = pts[2] - pts[0];
            Vector3D triCross = Vector3D.CrossProduct(e1, e2);
            bool flip = Vector3D.DotProduct(triCross, n) < 0;

            for (int i = 1; i < vertices.Count - 1; i++)
            {
                if (flip)
                {
                    mesh.TriangleIndices.Add(0);
                    mesh.TriangleIndices.Add(i + 1);
                    mesh.TriangleIndices.Add(i);
                }
                else
                {
                    mesh.TriangleIndices.Add(0);
                    mesh.TriangleIndices.Add(i);
                    mesh.TriangleIndices.Add(i + 1);
                }
            }

            mesh.Freeze();
            return mesh;
        }

        private static MeshGeometry3D BuildUnitSphereMesh(double radius, int latSegments, int lonSegments)
        {
            var mesh = new MeshGeometry3D();
            for (int lat = 0; lat <= latSegments; lat++)
            {
                double phi = -Math.PI * 0.5 + Math.PI * lat / latSegments;
                double cosPhi = Math.Cos(phi);
                double sinPhi = Math.Sin(phi);
                for (int lon = 0; lon <= lonSegments; lon++)
                {
                    double theta = Math.PI * 2.0 * lon / lonSegments;
                    double ux = cosPhi * Math.Cos(theta);
                    double uy = cosPhi * Math.Sin(theta);
                    double uz = sinPhi;
                    mesh.Positions.Add(new Point3D(ux * radius, uy * radius, uz * radius));
                    mesh.Normals.Add(new Vector3D(ux, uy, uz));
                }
            }

            int stride = lonSegments + 1;
            for (int lat = 0; lat < latSegments; lat++)
            {
                for (int lon = 0; lon < lonSegments; lon++)
                {
                    int a = lat * stride + lon;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;

                    mesh.TriangleIndices.Add(a);
                    mesh.TriangleIndices.Add(b);
                    mesh.TriangleIndices.Add(d);

                    mesh.TriangleIndices.Add(a);
                    mesh.TriangleIndices.Add(d);
                    mesh.TriangleIndices.Add(c);
                }
            }

            mesh.Freeze();
            return mesh;
        }

        private static MeshGeometry3D BuildUnitCylinderBarrelMesh(double radius, double halfHeight, int segments)
        {
            var mesh = new MeshGeometry3D();
            for (int i = 0; i <= segments; i++)
            {
                double a = Math.PI * 2.0 * i / segments;
                double cx = Math.Cos(a);
                double sy = Math.Sin(a);
                var n = new Vector3D(cx, sy, 0);

                mesh.Positions.Add(new Point3D(cx * radius, sy * radius, -halfHeight));
                mesh.Normals.Add(n);
                mesh.Positions.Add(new Point3D(cx * radius, sy * radius, halfHeight));
                mesh.Normals.Add(n);
            }

            for (int i = 0; i < segments; i++)
            {
                int b0 = i * 2;
                int t0 = b0 + 1;
                int b1 = b0 + 2;
                int t1 = b0 + 3;

                mesh.TriangleIndices.Add(b0);
                mesh.TriangleIndices.Add(b1);
                mesh.TriangleIndices.Add(t1);

                mesh.TriangleIndices.Add(b0);
                mesh.TriangleIndices.Add(t1);
                mesh.TriangleIndices.Add(t0);
            }

            mesh.Freeze();
            return mesh;
        }

        private static MeshGeometry3D BuildUnitConeSideMesh(double radius, double bottomZ, double apexZ, int segments)
        {
            var mesh = new MeshGeometry3D();
            double h = apexZ - bottomZ;
            double slant = Math.Sqrt(radius * radius + h * h);
            double nr = h / slant;
            double nz = radius / slant;
            var apexPt = new Point3D(0, 0, apexZ);

            for (int i = 0; i <= segments; i++)
            {
                double a = Math.PI * 2.0 * i / segments;
                double cx = Math.Cos(a);
                double sy = Math.Sin(a);
                var n = new Vector3D(cx * nr, sy * nr, nz);
                n.Normalize();

                mesh.Positions.Add(new Point3D(cx * radius, sy * radius, bottomZ));
                mesh.Normals.Add(n);
                mesh.Positions.Add(apexPt);
                mesh.Normals.Add(n);
            }

            for (int i = 0; i < segments; i++)
            {
                int b0 = i * 2;
                int a0 = b0 + 1;
                int b1 = b0 + 2;

                mesh.TriangleIndices.Add(b0);
                mesh.TriangleIndices.Add(b1);
                mesh.TriangleIndices.Add(a0);
            }

            mesh.Freeze();
            return mesh;
        }

        private static MeshGeometry3D BuildUnitDiskMesh(double radius, double z, bool topCap, int segments)
        {
            var mesh = new MeshGeometry3D();
            var n = new Vector3D(0, 0, topCap ? 1 : -1);

            mesh.Positions.Add(new Point3D(0, 0, z));
            mesh.Normals.Add(n);

            for (int i = 0; i <= segments; i++)
            {
                double a = Math.PI * 2.0 * i / segments;
                mesh.Positions.Add(new Point3D(Math.Cos(a) * radius, Math.Sin(a) * radius, z));
                mesh.Normals.Add(n);
            }

            for (int i = 1; i <= segments; i++)
            {
                if (topCap)
                {
                    mesh.TriangleIndices.Add(0);
                    mesh.TriangleIndices.Add(i);
                    mesh.TriangleIndices.Add(i + 1);
                }
                else
                {
                    mesh.TriangleIndices.Add(0);
                    mesh.TriangleIndices.Add(i + 1);
                    mesh.TriangleIndices.Add(i);
                }
            }

            mesh.Freeze();
            return mesh;
        }

        private static Material CreateCrystalMaterial(Color baseRgb, byte alpha, double specularPower, double specularOpacity, bool isDark)
        {
            var mg = new MaterialGroup();
            Color diffCol = Color.FromArgb(alpha, baseRgb.R, baseRgb.G, baseRgb.B);
            mg.Children.Add(new DiffuseMaterial(new SolidColorBrush(diffCol)));

            // Luminous self-glow on dark nano-blackboards so crystal facets glow vibrantly instead of sinking into dark green
            byte emAlpha = isDark
                ? (byte)Math.Max(34, Math.Min(82, alpha / 3))
                : (byte)Math.Max(10, Math.Min(36, alpha / 7));
            mg.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(emAlpha, baseRgb.R, baseRgb.G, baseRgb.B))));

            // Glossy acrylic-glass specular highlight
            byte specAlpha = (byte)Math.Max(28, Math.Min(245, Math.Round(specularOpacity * Math.Max(isDark ? 150 : 110, (int)alpha))));
            mg.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(specAlpha, 255, 255, 255)), specularPower));

            mg.Freeze();
            return mg;
        }

        private static Color AdjustForTheme(Color c, bool isDark)
        {
            if (!isDark) return c;
            // Lift deeper classroom colors into luminous high-contrast crystal tones on dark green chalkboard
            double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
            if (lum < 165)
            {
                return Color.FromRgb(
                    (byte)Math.Min(255, (int)Math.Round(c.R + (255 - c.R) * 0.26)),
                    (byte)Math.Min(255, (int)Math.Round(c.G + (255 - c.G) * 0.34)),
                    (byte)Math.Min(255, (int)Math.Round(c.B + (255 - c.B) * 0.36)));
            }
            return c;
        }

        private static Material CreateSectionMaterial(Color sectionRgb)
        {
            var mg = new MaterialGroup();
            mg.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(215, sectionRgb.R, sectionRgb.G, sectionRgb.B))));
            mg.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(62, 251, 191, 36))));
            mg.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(190, 255, 250, 235)), 48.0));
            mg.Freeze();
            return mg;
        }

        private static Color ParseHex(string hex)
        {
            RgbaColor c = RgbaColor.FromHex(hex, 255);
            return Color.FromRgb(c.R, c.G, c.B);
        }

        private static Color BlendColor(Color a, Color b, double t)
        {
            return Color.FromRgb(
                (byte)Math.Round(a.R + (b.R - a.R) * t),
                (byte)Math.Round(a.G + (b.G - a.G) * t),
                (byte)Math.Round(a.B + (b.B - a.B) * t));
        }
    }
}
