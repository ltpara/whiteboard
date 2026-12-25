using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;

namespace SolidGeometry.Core.Rendering
{
    public struct RgbaColor
    {
        public byte R, G, B, A;
        public RgbaColor(byte r, byte g, byte b, byte a = 255) { R = r; G = g; B = b; A = a; }

        public static RgbaColor FromHex(string hex, byte alpha = 255)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length != 7 || hex[0] != '#')
                return new RgbaColor(72, 124, 203, alpha);
            byte r = byte.Parse(hex.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte g = byte.Parse(hex.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte b = byte.Parse(hex.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new RgbaColor(r, g, b, alpha);
        }

        public RgbaColor ScaleBrightness(double factor, byte alpha) => new RgbaColor(
            (byte)Math.Max(0, Math.Min(255, R * factor)),
            (byte)Math.Max(0, Math.Min(255, G * factor)),
            (byte)Math.Max(0, Math.Min(255, B * factor)),
            alpha);

        public RgbaColor Blend(RgbaColor target, double amount, byte alpha)
        {
            double t = Math.Max(0.0, Math.Min(1.0, amount));
            return new RgbaColor(
                (byte)Math.Max(0, Math.Min(255, Math.Round(R + (target.R - R) * t))),
                (byte)Math.Max(0, Math.Min(255, Math.Round(G + (target.G - G) * t))),
                (byte)Math.Max(0, Math.Min(255, Math.Round(B + (target.B - B) * t))),
                alpha);
        }
    }

    public sealed class SolidRenderPolygon
    {
        public int FaceIndex { get; set; }
        public List<Vec2> Points { get; } = new List<Vec2>();
        public RgbaColor Fill { get; set; }
        public RgbaColor GradientStart { get; set; }
        public RgbaColor GradientEnd { get; set; }
        public bool UseGradient { get; set; }
        public double SpecularIntensity { get; set; }
        public bool HasHardEdges { get; set; } = true;
        public RgbaColor? Stroke { get; set; }
        public double StrokeThickness { get; set; }
        public double Depth { get; set; }
        public bool IsFrontFacing { get; set; }
        public bool IsSection { get; set; }
    }

    public sealed class SolidRenderSegment
    {
        public Vec2 Start { get; set; }
        public Vec2 End { get; set; }
        public RgbaColor Color { get; set; }
        public double Thickness { get; set; }
        public bool IsDashed { get; set; }
    }

    public sealed class SolidRenderLabel
    {
        public string Text { get; set; }
        public Vec2 Position { get; set; }
        public RgbaColor Foreground { get; set; }
        public RgbaColor? Background { get; set; }
        public double FontSize { get; set; } = 12;
        public bool IsBadge { get; set; }
    }

    public sealed class SolidRenderHandle
    {
        public int Index { get; set; }
        public Vec2 Position { get; set; }
        public RgbaColor Fill { get; set; }
        public RgbaColor Stroke { get; set; }
        public double Radius { get; set; }
        public string Tag { get; set; }
    }

    public sealed class EdgeSnapResult
    {
        public int EdgeIndex { get; set; }
        public double Parameter { get; set; }
        public Vec2 ScreenPoint { get; set; }
        public double ScreenDistance { get; set; }
        public string Description { get; set; }
    }

    public sealed class SolidRenderScene
    {
        public bool IsDarkBackground { get; set; }
        public bool HasGroundShadow { get; set; }
        public Vec2 ShadowCenter { get; set; }
        public double ShadowRadiusX { get; set; }
        public double ShadowRadiusY { get; set; }
        public double ShadowOpacity { get; set; } = 1.0;
        public bool HasHardEdges { get; set; } = true;
        public List<SolidRenderPolygon> BackFaces { get; } = new List<SolidRenderPolygon>();
        public List<SolidRenderSegment> HiddenEdges { get; } = new List<SolidRenderSegment>();
        public List<SolidRenderPolygon> SectionPolygons { get; } = new List<SolidRenderPolygon>();
        public List<SolidRenderSegment> SectionEdges { get; } = new List<SolidRenderSegment>();
        public List<SolidRenderPolygon> FrontFaces { get; } = new List<SolidRenderPolygon>();
        public List<SolidRenderSegment> VisibleEdges { get; } = new List<SolidRenderSegment>();
        public List<SolidRenderSegment> GridLines { get; } = new List<SolidRenderSegment>();
        public List<SolidRenderLabel> Labels { get; } = new List<SolidRenderLabel>();
        public List<SolidRenderHandle> AnchorHandles { get; } = new List<SolidRenderHandle>();
        public SolidRenderHandle NormalHandle { get; set; }
        public Vec2 NormalHandleOrigin { get; set; }
        public CrossSectionResult Section { get; set; }
        public ViewCamera Camera { get; set; }
    }

    public sealed class ViewCamera
    {
        public const double CameraFocalDistance = 9.2;
        private readonly Quat _orientation;
        private readonly double _scale;
        private readonly double _centerX;
        private readonly double _centerY;
        private readonly double _offsetX;
        private readonly double _offsetY;
        private readonly double _perspectiveStrength;

        public ViewCamera(Quat orientation, double scale, double centerX, double centerY, double offsetX, double offsetY, double perspectiveStrength = 0.0)
        {
            _orientation = orientation.Normalized();
            _scale = scale;
            _centerX = centerX;
            _centerY = centerY;
            _offsetX = offsetX;
            _offsetY = offsetY;
            _perspectiveStrength = Math.Max(0.0, Math.Min(1.0, perspectiveStrength));
        }

        public Quat Orientation => _orientation;
        public double Scale => _scale;
        public double CenterX => _centerX;
        public double CenterY => _centerY;
        public double OffsetX => _offsetX;
        public double OffsetY => _offsetY;
        public double PerspectiveStrength => _perspectiveStrength;

        public (Vec2 Screen, double Depth) Project(Vec3 world)
        {
            Vec3 view = _orientation.Rotate(world);
            // View coordinates: X = right, Y = depth (larger Y = farther behind viewer; camera looks along +Y from -Y), Z = up
            double persp = _perspectiveStrength > 1e-4
                ? CameraFocalDistance / Math.Max(2.5, CameraFocalDistance + view.Y * _perspectiveStrength)
                : 1.0;
            double sx = _offsetX + (view.X - _centerX) * _scale * persp;
            double sy = _offsetY + (-view.Z - _centerY) * _scale * persp;
            return (new Vec2(sx, sy), view.Y);
        }

        public Vec2 ProjectToScreen(Vec3 world) => Project(world).Screen;

        public Vec2 ScreenToView2D(Vec2 screen) =>
            new Vec2((screen.X - _offsetX) / _scale + _centerX, (screen.Y - _offsetY) / _scale + _centerY);

        public bool TryBuildPlaneFromScreenCutLine(Vec2 screenStart, Vec2 screenEnd,
            out Vec3 worldNormal, out double planeOffset)
        {
            worldNormal = Vec3.Zero;
            planeOffset = 0;
            if (_scale <= 0 || double.IsNaN(_scale) || double.IsInfinity(_scale)) return false;
            Vec2 start = new Vec2((screenStart.X - _offsetX) / _scale, (screenStart.Y - _offsetY) / _scale);
            Vec2 end = new Vec2((screenEnd.X - _offsetX) / _scale, (screenEnd.Y - _offsetY) / _scale);
            Vec2 direction = end - start;
            double directionLength = direction.Length;
            if (directionLength < 1e-4 || double.IsNaN(directionLength) || double.IsInfinity(directionLength)) return false;
            Vec2 lineNormal = new Vec2(direction.Y, -direction.X).Normalized();
            double screenOffset = Vec2.Dot(lineNormal, start);
            double strength = _perspectiveStrength > 1e-4 ? _perspectiveStrength : 0;
            // In perspective the cut plane passes through the camera's projection center.
            Vec3 viewNormal = new Vec3(lineNormal.X,
                -screenOffset * strength / CameraFocalDistance, -lineNormal.Y);
            double viewOffset = screenOffset + lineNormal.X * _centerX + lineNormal.Y * _centerY;
            double length = viewNormal.Length;
            worldNormal = _orientation.Conjugate().Rotate(viewNormal / length);
            planeOffset = viewOffset / length;
            return true;
        }

        public Vec3 WorldToViewNormal(Vec3 worldNormal) => _orientation.Rotate(worldNormal);
    }

    public static class SolidSceneBuilder
    {
        private static readonly RgbaColor VisibleEdgeColor = new RgbaColor(24, 52, 92, 245);
        private static readonly RgbaColor HiddenEdgeColor = new RgbaColor(92, 124, 168, 145);
        private static readonly RgbaColor GridLineColor = new RgbaColor(30, 58, 98, 118);
        private static readonly RgbaColor SectionEdgeColor = new RgbaColor(217, 119, 6, 255);
        private static readonly RgbaColor SectionHiddenEdgeColor = new RgbaColor(217, 119, 6, 150);
        private static readonly RgbaColor LabelForeground = new RgbaColor(24, 42, 72, 255);

        private static readonly RgbaColor DarkVisibleEdgeColor = new RgbaColor(224, 244, 255, 248);
        private static readonly RgbaColor DarkHiddenEdgeColor = new RgbaColor(147, 197, 253, 158);
        private static readonly RgbaColor DarkGridLineColor = new RgbaColor(203, 232, 255, 130);
        private static readonly RgbaColor DarkSectionEdgeColor = new RgbaColor(253, 224, 71, 255);
        private static readonly RgbaColor DarkSectionHiddenEdgeColor = new RgbaColor(251, 191, 36, 168);
        private static readonly RgbaColor DarkLabelForeground = new RgbaColor(240, 249, 255, 255);

        private static readonly RgbaColor WarmSunTint = new RgbaColor(255, 252, 244, 255);
        private static readonly RgbaColor CoolSkyBounce = new RgbaColor(125, 185, 255, 255);
        private static readonly RgbaColor DeepShadowTint = new RgbaColor(15, 28, 56, 255);

        public static SolidRenderScene Build(SolidGeometryState state, Rect2D bounds,
            bool includeInteractiveHandles = false, bool isDarkBackground = false)
        {
            var scene = new SolidRenderScene { IsDarkBackground = isDarkBackground };
            if (state == null || bounds.Width <= 2 || bounds.Height <= 2) return scene;

            SolidMesh mesh = SolidMeshCatalog.CreateMesh(state);
            if (mesh.Faces.Count == 0) return scene;

            CrossSectionResult section = CrossSectionSolver.ComputeSection(state, mesh);
            scene.Section = section;

            Quat orientation = state.GetEffectiveOrientation();
            ViewCamera camera = BuildStableCamera(state, mesh, section, orientation, bounds);
            scene.Camera = camera;
            scene.HasHardEdges = mesh.HasHardEdges;

            // Compute dynamic floating ground shadow from projected solid silhouette
            if (state.ShowGroundShadow && state.RenderMode != SolidRenderMode.Wireframe)
            {
                ComputeGroundShadow(scene, state, mesh, camera, bounds);
            }

            // P1: If 3D split mode is active, render the two clipped convex halves cleanly separated (works on all solids!)
            if (section.IsValid && state.SectionSplitGap > 1e-4 && (state.Kind != SolidGeometryKind.Cube || state.UnfoldProgress <= 1e-4))
            {
                SplitCubeResult split = CrossSectionSolver.BuildSplitCubeMeshes(mesh, section, state.SectionSplitGap);
                if (split != null)
                {
                    RenderSplitHalves(scene, state, split, camera);
                    if (state.ShowVertexLabels && mesh.VertexLabels.Count > 0)
                    {
                        RgbaColor splitLabelFg = isDarkBackground ? DarkLabelForeground : LabelForeground;
                        Vec3 center = new Vec3(
                            mesh.VertexLabels.Average(v => v.Position.X),
                            mesh.VertexLabels.Average(v => v.Position.Y),
                            mesh.VertexLabels.Average(v => v.Position.Z));
                        Vec2 center2D = camera.ProjectToScreen(center);
                        double halfShift = state.SectionSplitGap * 0.55;
                        foreach (SolidVertexLabel label in mesh.VertexLabels)
                        {
                            double signedDist = Vec3.Dot(label.Position - section.Centroid, section.PlaneNormal);
                            Vec3 shiftedPos = label.Position + section.PlaneNormal * (signedDist >= 0 ? halfShift : -halfShift);
                            Vec2 pt = camera.ProjectToScreen(shiftedPos);
                            Vec2 outDir = (pt - center2D).Normalized();
                            if (outDir.LengthSquared < 0.01) outDir = new Vec2(0.7, -0.7);
                            scene.Labels.Add(new SolidRenderLabel
                            {
                                Text = label.Text,
                                Position = pt + outDir * 13.0,
                                Foreground = splitLabelFg,
                                FontSize = 12,
                                IsBadge = false
                            });
                        }
                    }
                    AddSectionCaptionAndHandles(scene, state, section, camera, bounds, includeInteractiveHandles);
                    return scene;
                }
            }

            RgbaColor visEdgeCol = isDarkBackground ? DarkVisibleEdgeColor : VisibleEdgeColor;
            RgbaColor hidEdgeCol = isDarkBackground ? DarkHiddenEdgeColor : HiddenEdgeColor;
            RgbaColor gridCol = isDarkBackground ? DarkGridLineColor : GridLineColor;
            RgbaColor secEdgeCol = isDarkBackground ? DarkSectionEdgeColor : SectionEdgeColor;
            RgbaColor secHidEdgeCol = isDarkBackground ? DarkSectionHiddenEdgeColor : SectionHiddenEdgeColor;
            RgbaColor labelFgCol = isDarkBackground ? DarkLabelForeground : LabelForeground;

            // Standard 6-layer rendering
            var faceFrontMap = new Dictionary<int, bool>();
            bool hasInternalSection = section.IsValid && section.WorldPolygon.Count >= 3;
            double effectiveOpacity = state.RenderMode == SolidRenderMode.Solid
                ? 1.0
                : state.RenderMode == SolidRenderMode.Wireframe
                    ? 0.0
                    : hasInternalSection
                        ? Math.Min(state.FillOpacity, 0.34)
                        : SolidGeometryState.Clamp(state.FillOpacity, 0.1, 1.0);
            byte faceAlpha = (byte)Math.Round(effectiveOpacity * 255.0);

            bool drawFaceFill = state.RenderMode != SolidRenderMode.Wireframe;

            foreach (SolidMeshFace face in mesh.Faces)
            {
                var projected = face.Vertices.Select(camera.Project).ToList();
                double avgDepth = projected.Average(p => p.Depth);
                Vec3 viewNormal = camera.WorldToViewNormal(face.ComputeNormal());
                // Camera is at -Y looking toward +Y, so outward normal facing viewer has viewNormal.Y < 0
                bool isFront = viewNormal.Y < 1e-4;
                if (state.Kind == SolidGeometryKind.Cube && state.UnfoldProgress > 1e-4)
                    isFront = true; // Unfolded flat faces are always visible from either side
                faceFrontMap[face.FaceIndex] = isFront;

                if (drawFaceFill)
                {
                    byte baseFaceAlpha = isDarkBackground && state.RenderMode == SolidRenderMode.Translucent
                        ? (byte)Math.Max((int)faceAlpha, hasInternalSection ? 105 : 155)
                        : faceAlpha;
                    byte effectiveAlpha = isFront
                        ? baseFaceAlpha
                        : (byte)Math.Max(26, (int)Math.Round(baseFaceAlpha * 0.72));
                    RgbaColor baseHex = RgbaColor.FromHex(state.GetFaceColorHex(face.FaceIndex), effectiveAlpha);
                    if (isDarkBackground)
                        baseHex = baseHex.Blend(new RgbaColor(125, 211, 252, 255), 0.24, effectiveAlpha);
                    ComputeStudioShading(baseHex, viewNormal, isFront, effectiveAlpha,
                        out RgbaColor gradStart, out RgbaColor midFill, out RgbaColor gradEnd, out double specular);

                    // For curved smooth solids (Sphere, Cylinder, Cone), blend Blinn-Phong specular smoothly into
                    // the face color and avoid per-quad gradient seams so curved shells look liquid-smooth.
                    RgbaColor smoothFill = !mesh.HasHardEdges && specular > 0.02
                        ? midFill.Blend(WarmSunTint, Math.Min(0.62, specular * 0.72), effectiveAlpha)
                        : midFill;

                    var poly = new SolidRenderPolygon
                    {
                        FaceIndex = face.FaceIndex,
                        Fill = mesh.HasHardEdges ? midFill : smoothFill,
                        GradientStart = gradStart,
                        GradientEnd = gradEnd,
                        UseGradient = mesh.HasHardEdges,
                        SpecularIntensity = mesh.HasHardEdges ? specular : 0.0,
                        HasHardEdges = mesh.HasHardEdges,
                        Stroke = (mesh.HasHardEdges || effectiveAlpha < 245) ? (RgbaColor?)null : smoothFill,
                        StrokeThickness = (mesh.HasHardEdges || effectiveAlpha < 245) ? 0 : 0.45,
                        Depth = avgDepth,
                        IsFrontFacing = isFront
                    };
                    poly.Points.AddRange(projected.Select(p => p.Screen));
                    if (isFront) scene.FrontFaces.Add(poly);
                    else scene.BackFaces.Add(poly);
                }

                // Grid lines on subdivided faces (e.g. StackedCubes)
                if ((face.UDivisions > 1 || face.VDivisions > 1) && face.Vertices.Count == 4 && isFront)
                {
                    Vec3 v0 = face.Vertices[0], v1 = face.Vertices[1], v2 = face.Vertices[2], v3 = face.Vertices[3];
                    for (int i = 1; i < face.UDivisions; i++)
                    {
                        double t = (double)i / face.UDivisions;
                        scene.GridLines.Add(new SolidRenderSegment
                        {
                            Start = camera.ProjectToScreen(Vec3.Lerp(v0, v1, t)),
                            End = camera.ProjectToScreen(Vec3.Lerp(v3, v2, t)),
                            Color = gridCol,
                            Thickness = 0.9
                        });
                    }
                    for (int i = 1; i < face.VDivisions; i++)
                    {
                        double t = (double)i / face.VDivisions;
                        scene.GridLines.Add(new SolidRenderSegment
                        {
                            Start = camera.ProjectToScreen(Vec3.Lerp(v0, v3, t)),
                            End = camera.ProjectToScreen(Vec3.Lerp(v1, v2, t)),
                            Color = gridCol,
                            Thickness = 0.9
                        });
                    }
                }
            }

            // Sort painter's order: larger Y (farther) drawn first -> descending Depth
            scene.BackFaces.Sort((a, b) => b.Depth.CompareTo(a.Depth));
            scene.FrontFaces.Sort((a, b) => b.Depth.CompareTo(a.Depth));

            // Edges: split into VisibleEdges (solid) and HiddenEdges (dashed)
            foreach (SolidTopologyEdge edge in mesh.Edges)
            {
                bool fA = faceFrontMap.TryGetValue(edge.FaceA, out bool aFront) && aFront;
                bool fB = edge.FaceB >= 0 && faceFrontMap.TryGetValue(edge.FaceB, out bool bFront) && bFront;
                bool visible = fA || fB || edge.FaceB < 0;
                Vec2 s = camera.ProjectToScreen(edge.Start);
                Vec2 e = camera.ProjectToScreen(edge.End);

                if (visible)
                {
                    scene.VisibleEdges.Add(new SolidRenderSegment
                    {
                        Start = s,
                        End = e,
                        Color = visEdgeCol,
                        Thickness = mesh.HasHardEdges ? 1.8 : 1.25,
                        IsDashed = false
                    });
                }
                else if (state.ShowHiddenEdges && state.RenderMode != SolidRenderMode.Solid)
                {
                    scene.HiddenEdges.Add(new SolidRenderSegment
                    {
                        Start = s,
                        End = e,
                        Color = hidEdgeCol,
                        Thickness = 1.15,
                        IsDashed = true
                    });
                }
            }

            // Layer 3: Internal cross-section polygon and edges
            if (section.IsValid && section.WorldPolygon.Count >= 3)
            {
                RgbaColor secBase = RgbaColor.FromHex(state.SectionColorHex, 212);
                RgbaColor secStart = secBase.Blend(WarmSunTint, 0.42, 224);
                RgbaColor secEnd = secBase.Blend(new RgbaColor(194, 65, 12, 255), 0.30, 205);
                var secPoly = new SolidRenderPolygon
                {
                    FaceIndex = -1,
                    Fill = secBase,
                    GradientStart = secStart,
                    GradientEnd = secEnd,
                    UseGradient = true,
                    SpecularIntensity = 0.28,
                    HasHardEdges = true,
                    Stroke = null,
                    IsSection = true
                };
                foreach (Vec3 p in section.WorldPolygon)
                    secPoly.Points.Add(camera.ProjectToScreen(p));
                scene.SectionPolygons.Add(secPoly);

                for (int i = 0; i < section.WorldPolygon.Count; i++)
                {
                    Vec2 a = secPoly.Points[i];
                    Vec2 b = secPoly.Points[(i + 1) % secPoly.Points.Count];
                    int faceIdx = i < section.EdgeFaceIndices.Count ? section.EdgeFaceIndices[i] : -1;
                    bool onFrontFace = faceIdx < 0 || (faceFrontMap.TryGetValue(faceIdx, out bool ff) && ff);
                    scene.SectionEdges.Add(new SolidRenderSegment
                    {
                        Start = a,
                        End = b,
                        Color = onFrontFace ? secEdgeCol : secHidEdgeCol,
                        Thickness = onFrontFace ? 2.1 : 1.4,
                        IsDashed = !onFrontFace
                    });
                }

                AddSectionCaptionAndHandles(scene, state, section, camera, bounds, includeInteractiveHandles);
            }

            // Layer 6: Vertex labels (A-D1)
            if (state.ShowVertexLabels && mesh.VertexLabels.Count > 0 && state.UnfoldProgress <= 1e-4)
            {
                Vec3 center = new Vec3(
                    mesh.VertexLabels.Average(v => v.Position.X),
                    mesh.VertexLabels.Average(v => v.Position.Y),
                    mesh.VertexLabels.Average(v => v.Position.Z));
                Vec2 center2D = camera.ProjectToScreen(center);

                foreach (SolidVertexLabel label in mesh.VertexLabels)
                {
                    Vec2 pt = camera.ProjectToScreen(label.Position);
                    Vec2 outDir = (pt - center2D).Normalized();
                    if (outDir.LengthSquared < 0.01) outDir = new Vec2(0.7, -0.7);
                    scene.Labels.Add(new SolidRenderLabel
                    {
                        Text = label.Text,
                        Position = pt + outDir * 13.0,
                        Foreground = labelFgCol,
                        FontSize = 12,
                        IsBadge = false
                    });
                }
            }

            return scene;
        }

        private static void RenderSplitHalves(SolidRenderScene scene, SolidGeometryState state, SplitCubeResult split, ViewCamera camera)
        {
            byte alpha = state.RenderMode == SolidRenderMode.Solid ? (byte)255 :
                state.RenderMode == SolidRenderMode.Wireframe ? (byte)0 :
                (byte)Math.Round(SolidGeometryState.Clamp(state.FillOpacity, 0.1, 1.0) * 255.0);

            var halves = new[] { split.PositiveHalf, split.NegativeHalf }
                .Where(m => m != null && m.Faces != null && m.Faces.Any(f => f.Vertices != null && f.Vertices.Count >= 3))
                .OrderByDescending(m => m.Faces
                    .Where(f => f.Vertices != null && f.Vertices.Count >= 3)
                    .SelectMany(f => f.Vertices)
                    .Average(v => camera.Project(v).Depth))
                .ToList();

            foreach (SolidMesh half in halves)
            {
                var frontMap = new Dictionary<int, bool>();
                foreach (SolidMeshFace face in half.Faces)
                {
                    if (face.Vertices == null || face.Vertices.Count < 3) continue;
                    var projected = face.Vertices.Select(camera.Project).ToList();
                    Vec3 vn = camera.WorldToViewNormal(face.ComputeNormal());
                    bool isFront = vn.Y < 1e-4;
                    frontMap[face.FaceIndex] = isFront;

                    if (state.RenderMode != SolidRenderMode.Wireframe)
                    {
                        byte faceAlphaVal = face.IsSectionCap ? (byte)222 : (isFront ? alpha : (byte)Math.Max(22, (int)Math.Round(alpha * 0.72)));
                        RgbaColor baseColor = face.IsSectionCap
                            ? RgbaColor.FromHex(state.SectionColorHex, faceAlphaVal)
                            : RgbaColor.FromHex(state.GetFaceColorHex(face.FaceIndex), faceAlphaVal);
                        ComputeStudioShading(baseColor, vn, isFront, faceAlphaVal,
                            out RgbaColor gradStart, out RgbaColor midFill, out RgbaColor gradEnd, out double specular);
                        var poly = new SolidRenderPolygon
                        {
                            FaceIndex = face.IsSectionCap ? -1 : face.FaceIndex,
                            Fill = midFill,
                            GradientStart = gradStart,
                            GradientEnd = gradEnd,
                            UseGradient = true,
                            SpecularIntensity = face.IsSectionCap ? Math.Max(0.25, specular) : specular,
                            HasHardEdges = true,
                            Depth = projected.Average(p => p.Depth),
                            IsFrontFacing = isFront,
                            IsSection = face.IsSectionCap
                        };
                        poly.Points.AddRange(projected.Select(p => p.Screen));
                        if (isFront) scene.FrontFaces.Add(poly);
                        else scene.BackFaces.Add(poly);
                    }
                }

                foreach (SolidTopologyEdge edge in half.Edges)
                {
                    bool vis = (frontMap.TryGetValue(edge.FaceA, out bool a) && a) ||
                        (edge.FaceB >= 0 && frontMap.TryGetValue(edge.FaceB, out bool b) && b) ||
                        edge.FaceB < 0;
                    var seg = new SolidRenderSegment
                    {
                        Start = camera.ProjectToScreen(edge.Start),
                        End = camera.ProjectToScreen(edge.End),
                        Color = vis
                            ? (scene.IsDarkBackground ? DarkVisibleEdgeColor : VisibleEdgeColor)
                            : (scene.IsDarkBackground ? DarkHiddenEdgeColor : HiddenEdgeColor),
                        Thickness = vis ? 1.6 : 1.1,
                        IsDashed = !vis
                    };
                    if (vis) scene.VisibleEdges.Add(seg);
                    else if (state.ShowHiddenEdges && state.RenderMode != SolidRenderMode.Solid) scene.HiddenEdges.Add(seg);
                }
            }
            scene.BackFaces.Sort((a, b) => b.Depth.CompareTo(a.Depth));
            scene.FrontFaces.Sort((a, b) => b.Depth.CompareTo(a.Depth));
        }

        private static void AddSectionCaptionAndHandles(SolidRenderScene scene, SolidGeometryState state,
            CrossSectionResult section, ViewCamera camera, Rect2D bounds, bool includeInteractiveHandles)
        {
            string caption = state.SectionMode == SolidSectionMode.Arbitrary
                ? $"任意切面 · {section.ShapeName}"
                : $"水平截面 · {Math.Round(state.SectionPosition * 100)}%" +
                  (string.IsNullOrEmpty(section.ShapeName) ? string.Empty : $" ({section.ShapeName})");

            scene.Labels.Add(new SolidRenderLabel
            {
                Text = caption,
                Position = new Vec2(bounds.Left + 10, bounds.Top + 10),
                Foreground = new RgbaColor(111, 74, 26, 255),
                Background = new RgbaColor(255, 248, 228, 236),
                FontSize = 11.5,
                IsBadge = true
            });

            if (includeInteractiveHandles && state.ShowSectionHandles && state.SectionMode == SolidSectionMode.Arbitrary &&
                state.SectionSplitGap <= 1e-4)
            {
                if (state.Kind == SolidGeometryKind.Cube && state.SectionAnchors?.Count == 3)
                {
                    RgbaColor[] handleColors =
                    {
                        new RgbaColor(235, 87, 87, 255),
                        new RgbaColor(39, 174, 96, 255),
                        new RgbaColor(47, 128, 237, 255)
                    };
                    List<SolidEdgeAnchor> displayAnchors = Math.Abs(state.SectionNormalOffset) > 1e-4
                        ? CrossSectionSolver.MaterializeShiftedAnchors(state.SectionAnchors, state.SectionNormalOffset)
                        : state.SectionAnchors;
                    for (int i = 0; i < 3 && displayAnchors != null && i < displayAnchors.Count; i++)
                    {
                        SolidEdgeAnchor a = displayAnchors[i];
                        Vec3 pt = SolidMeshCatalog.EvaluateCubeEdge(a.EdgeIndex, a.Parameter);
                        scene.AnchorHandles.Add(new SolidRenderHandle
                        {
                            Index = i,
                            Position = camera.ProjectToScreen(pt),
                            Fill = handleColors[i],
                            Stroke = new RgbaColor(255, 255, 255, 255),
                            Radius = 7.5,
                            Tag = $"P{i + 1}"
                        });
                    }
                }

                // Normal translation handle protruding slightly from section centroid (works for all solids!)
                Vec2 origin2D = camera.ProjectToScreen(section.Centroid);
                Vec2 tip2D = camera.ProjectToScreen(section.Centroid + section.PlaneNormal * 0.55);
                if (Vec2.Distance(origin2D, tip2D) < 18)
                {
                    Vec2 dir = (tip2D - origin2D).Normalized();
                    if (dir.LengthSquared < 0.01) dir = new Vec2(0, -1);
                    tip2D = origin2D + dir * 24.0;
                }
                scene.NormalHandleOrigin = origin2D;
                scene.NormalHandle = new SolidRenderHandle
                {
                    Index = -1,
                    Position = tip2D,
                    Fill = new RgbaColor(242, 153, 74, 255),
                    Stroke = new RgbaColor(255, 255, 255, 255),
                    Radius = 6.5,
                    Tag = "平移"
                };
            }
        }

        private static ViewCamera BuildStableCamera(SolidGeometryState state, SolidMesh mesh,
            CrossSectionResult section, Quat orientation, Rect2D bounds)
        {
            double pad = Math.Min(48.0, Math.Min(bounds.Width, bounds.Height) * 0.14);
            double availW = Math.Max(20.0, bounds.Width - pad * 2);
            double bottomReserve = state.ShowGroundShadow ? Math.Min(22.0, bounds.Height * 0.065) : 0.0;
            double availH = Math.Max(20.0, bounds.Height - pad * 2 - bottomReserve);
            double centerY = bounds.CenterY - bottomReserve * 0.35;

            double basePersp = state.UsePerspective ? 1.0 : 0.0;
            double zoom = state.EffectiveZoom;

            // For Cube unfolding, smoothly interpolate reference radius & blend perspective down to flat 2D net
            if (state.Kind == SolidGeometryKind.Cube && state.UnfoldProgress > 1e-4)
            {
                var pts = mesh.Faces.SelectMany(f => f.Vertices).Select(v => orientation.Rotate(v)).ToList();
                double minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X);
                double minY = pts.Min(p => -p.Z), maxY = pts.Max(p => -p.Z);
                double w = Math.Max(3.46, maxX - minX);
                double h = Math.Max(3.46, maxY - minY);
                double scale = Math.Min(availW / w, availH / h) * zoom;
                double unfoldPersp = basePersp * Math.Max(0.0, 1.0 - state.UnfoldProgress);
                return new ViewCamera(orientation, scale, (minX + maxX) * 0.5, (minY + maxY) * 0.5,
                    bounds.CenterX, centerY, unfoldPersp);
            }

            // Use bounding sphere radius for rock-solid rotation without scale jitter
            var vertices = mesh.Faces.SelectMany(f => f.Vertices).ToList();
            if (section != null && section.IsValid) vertices.AddRange(section.WorldPolygon);
            double maxRadius = vertices.Max(v => v.Length);
            double extraFactor = state.SectionSplitGap > 1e-4 ? (1.0 + state.SectionSplitGap * 0.35) : 1.0;
            double perspMargin = basePersp > 0.5 ? 1.12 : 1.0;
            double diameter = Math.Max(1.0, maxRadius * 2.0 * extraFactor * perspMargin);
            double fixedScale = (Math.Min(availW, availH) / diameter) * zoom;
            return new ViewCamera(orientation, fixedScale, 0, 0, bounds.CenterX, centerY, basePersp);
        }

        private static void ComputeGroundShadow(
            SolidRenderScene scene,
            SolidGeometryState state,
            SolidMesh mesh,
            ViewCamera camera,
            Rect2D bounds)
        {
            double minX = double.MaxValue, maxX = double.MinValue;
            double maxY = double.MinValue;
            foreach (SolidMeshFace face in mesh.Faces)
            {
                foreach (Vec3 v in face.Vertices)
                {
                    Vec2 sp = camera.ProjectToScreen(v);
                    if (sp.X < minX) minX = sp.X;
                    if (sp.X > maxX) maxX = sp.X;
                    if (sp.Y > maxY) maxY = sp.Y;
                }
            }
            if (minX > maxX) return;

            double spanX = Math.Max(28.0, maxX - minX);
            double cx = (minX + maxX) * 0.5;
            double cy = Math.Min(bounds.Bottom - 12.0, maxY + Math.Max(8.0, bounds.Height * 0.032));
            double rx = Math.Min(bounds.Width * 0.44, spanX * 0.48);
            double ry = Math.Max(7.0, Math.Min(22.0, rx * 0.19));

            scene.HasGroundShadow = true;
            scene.ShadowCenter = new Vec2(cx, cy);
            scene.ShadowRadiusX = rx;
            scene.ShadowRadiusY = ry;
            scene.ShadowOpacity = state.Kind == SolidGeometryKind.Cube && state.UnfoldProgress > 0.05
                ? Math.Max(0.25, 1.0 - state.UnfoldProgress * 0.65)
                : 1.0;
        }

        private static void ComputeStudioShading(
            RgbaColor baseColor,
            Vec3 viewNormal,
            bool isFront,
            byte alpha,
            out RgbaColor gradStart,
            out RgbaColor midFill,
            out RgbaColor gradEnd,
            out double specular)
        {
            Vec3 n = viewNormal.Normalized();
            if (!isFront) n = new Vec3(-n.X, -n.Y, -n.Z);

            // 3-point studio lighting: warm key light (top-left-front) + cool rim fill (bottom-right)
            Vec3 keyDir = new Vec3(-0.46, -0.72, 0.52).Normalized();
            Vec3 fillDir = new Vec3(0.58, -0.22, -0.35).Normalized();
            Vec3 viewDir = new Vec3(0, -1, 0);

            double ndlKey = Math.Max(0.0, Vec3.Dot(n, keyDir));
            double ndlFill = Math.Max(0.0, Vec3.Dot(n, fillDir));

            // Blinn-Phong specular gloss for crisp acrylic-glass sheen
            Vec3 halfVec = (keyDir + viewDir).Normalized();
            double ndh = Math.Max(0.0, Vec3.Dot(n, halfVec));
            specular = isFront ? Math.Pow(ndh, 18.0) * 0.85 : 0.0;

            // Midtone: sunlit lift + cool sky fill so shadows stay jewel-like instead of muddy grey
            RgbaColor lit = baseColor;
            if (ndlKey > 0.45)
                lit = lit.Blend(WarmSunTint, (ndlKey - 0.45) * 0.48, alpha);
            else
                lit = lit.Blend(DeepShadowTint, (0.45 - ndlKey) * 0.42, alpha);

            if (ndlFill > 0.25)
                lit = lit.Blend(CoolSkyBounce, (ndlFill - 0.25) * 0.22, alpha);

            if (!isFront)
                lit = lit.Blend(CoolSkyBounce, 0.16, alpha);

            midFill = lit;
            gradStart = lit.Blend(WarmSunTint, isFront ? (0.24 + ndlKey * 0.18) : 0.12, alpha);
            gradEnd = lit.Blend(DeepShadowTint, isFront ? (0.14 + (1.0 - ndlKey) * 0.16) : 0.22, alpha);
        }

        // === Hit Testing & Snapping Helpers ===

        public static int HitTestFace(SolidRenderScene scene, Vec2 screenPoint)
        {
            if (scene == null) return -1;
            // Check front faces in reverse painter order (topmost drawn first)
            for (int i = scene.FrontFaces.Count - 1; i >= 0; i--)
            {
                if (!scene.FrontFaces[i].IsSection && scene.FrontFaces[i].FaceIndex >= 0 && PointInPolygon(screenPoint, scene.FrontFaces[i].Points))
                    return scene.FrontFaces[i].FaceIndex;
            }
            for (int i = scene.BackFaces.Count - 1; i >= 0; i--)
            {
                if (!scene.BackFaces[i].IsSection && scene.BackFaces[i].FaceIndex >= 0 && PointInPolygon(screenPoint, scene.BackFaces[i].Points))
                    return scene.BackFaces[i].FaceIndex;
            }
            return -1;
        }

        public static int HitTestAnchorHandle(SolidRenderScene scene, Vec2 screenPoint, double hitRadius = 16.0)
        {
            if (scene == null) return -1;
            int best = -1;
            double bestDist = hitRadius;
            foreach (SolidRenderHandle h in scene.AnchorHandles)
            {
                double d = Vec2.Distance(screenPoint, h.Position);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = h.Index;
                }
            }
            return best;
        }

        public static bool HitTestNormalHandle(SolidRenderScene scene, Vec2 screenPoint, double hitRadius = 16.0)
        {
            if (scene?.NormalHandle == null) return false;
            return Vec2.Distance(screenPoint, scene.NormalHandle.Position) <= hitRadius;
        }

        public static EdgeSnapResult SnapPointToCubeEdge(SolidRenderScene scene, Vec2 screenPoint, double maxDistance = 18.0)
        {
            if (scene?.Camera == null) return null;
            EdgeSnapResult best = null;
            double bestDist = maxDistance;

            for (int e = 0; e < SolidMeshCatalog.CubeEdges.Length; e++)
            {
                var edge = SolidMeshCatalog.CubeEdges[e];
                Vec2 a = scene.Camera.ProjectToScreen(SolidMeshCatalog.CubeVertices[edge.Start]);
                Vec2 b = scene.Camera.ProjectToScreen(SolidMeshCatalog.CubeVertices[edge.End]);
                Vec2 ab = b - a;
                double lenSq = ab.LengthSquared;
                double t = lenSq > 1e-4 ? SolidGeometryState.Clamp(Vec2.Dot(screenPoint - a, ab) / lenSq, 0.0, 1.0) : 0.5;
                Vec2 closest = a + ab * t;
                double dist = Vec2.Distance(screenPoint, closest);
                if (dist <= bestDist)
                {
                    double snappedT = CrossSectionSolver.SnapParameter(t);
                    Vec2 snappedPt = scene.Camera.ProjectToScreen(SolidMeshCatalog.EvaluateCubeEdge(e, snappedT));
                    bestDist = dist;
                    best = new EdgeSnapResult
                    {
                        EdgeIndex = e,
                        Parameter = snappedT,
                        ScreenPoint = snappedPt,
                        ScreenDistance = dist,
                        Description = CrossSectionSolver.DescribeSnapParameter(e, snappedT)
                    };
                }
            }
            return best;
        }

        public static bool PointInPolygon(Vec2 p, IList<Vec2> poly)
        {
            if (poly == null || poly.Count < 3) return false;
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                bool intersect = ((poly[i].Y > p.Y) != (poly[j].Y > p.Y)) &&
                    (p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y + 1e-12) + poly[i].X);
                if (intersect) inside = !inside;
            }
            return inside;
        }
    }
}
