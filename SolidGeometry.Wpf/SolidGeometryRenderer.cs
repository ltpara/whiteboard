using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Rendering;

namespace SolidGeometry.Wpf
{
    public static class SolidGeometryRenderer
    {
        private static readonly Typeface LabelTypeface = new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"),
            FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Typeface SmallTypeface = new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly DashStyle HiddenDashStyle = new DashStyle(new double[] { 4.5, 3.5 }, 0);
        private static readonly DashStyle GuideDashStyle = new DashStyle(new double[] { 2.5, 3.0 }, 0);

        public static SolidRenderScene Draw(DrawingContext drawing, SolidGeometryState state, Rect bounds,
            bool includeInteractiveHandles = false, bool isDarkBackground = false)
        {
            if (drawing == null || state == null || bounds.Width <= 2 || bounds.Height <= 2)
                return new SolidRenderScene();

            var rect2D = new Rect2D(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            SolidRenderScene scene = SolidSceneBuilder.Build(state, rect2D, includeInteractiveHandles, isDarkBackground);
            DrawScene(drawing, scene);
            return scene;
        }

        public static void DrawScene(DrawingContext drawing, SolidRenderScene scene)
        {
            if (drawing == null || scene == null) return;

            // Layer 0: Soft floating studio ground shadow
            if (scene.HasGroundShadow && scene.ShadowRadiusX > 4 && scene.ShadowRadiusY > 2)
            {
                DrawGroundShadow(drawing, scene);
            }

            // Layer 1: Back faces (cooler translucent depth)
            foreach (SolidRenderPolygon poly in scene.BackFaces)
                DrawPolygon(drawing, poly);

            // Layer 2: Hidden dashed edges
            foreach (SolidRenderSegment seg in scene.HiddenEdges)
                DrawSegment(drawing, seg, addRimCatchlight: false);

            // Layer 3: Internal cross-section crystal fill, subtle diagonal hatch, and glowing edges
            foreach (SolidRenderPolygon poly in scene.SectionPolygons)
                DrawPolygon(drawing, poly);
            foreach (SolidRenderSegment seg in scene.SectionEdges)
                DrawSectionEdge(drawing, seg);

            // Layer 4: Front acrylic-glass faces & stacked cube grid lines
            foreach (SolidRenderPolygon poly in scene.FrontFaces)
                DrawPolygon(drawing, poly);
            foreach (SolidRenderSegment seg in scene.GridLines)
                DrawSegment(drawing, seg, addRimCatchlight: false);

            // Layer 5: Visible solid edges with subtle glass catchlight on hard-edged solids
            foreach (SolidRenderSegment seg in scene.VisibleEdges)
                DrawSegment(drawing, seg, addRimCatchlight: scene.HasHardEdges, isDarkBackground: scene.IsDarkBackground);

            // Layer 6: Labels & interactive 3D handles
            foreach (SolidRenderLabel label in scene.Labels)
                DrawLabel(drawing, label, scene.IsDarkBackground);

            if (scene.NormalHandle != null)
            {
                DrawNormalArrowAndHandle(drawing, ToPoint(scene.NormalHandleOrigin), scene.NormalHandle);
            }

            foreach (SolidRenderHandle handle in scene.AnchorHandles)
                DrawHandle(drawing, handle);
        }

        /// <summary>
        /// Draws only the floating studio ground shadow layer (placed underneath the GPU Viewport3D).
        /// </summary>
        public static void DrawGroundShadowOnly(DrawingContext drawing, SolidRenderScene scene)
        {
            if (drawing == null || scene == null) return;
            if (scene.HasGroundShadow && scene.ShadowRadiusX > 4 && scene.ShadowRadiusY > 2)
                DrawGroundShadow(drawing, scene);
        }

        /// <summary>
        /// Draws crisp anti-aliased vector edges, hidden dashes, section contour glow &amp; hatch,
        /// interactive 3D handles, and halo vertex labels on top of the GPU Viewport3D surface.
        /// </summary>
        public static void DrawOverlayOnly(DrawingContext drawing, SolidRenderScene scene, bool isWireframe)
        {
            if (drawing == null || scene == null) return;

            // Hidden dashed edges
            foreach (SolidRenderSegment seg in scene.HiddenEdges)
                DrawSegment(drawing, seg, addRimCatchlight: false);

            // Subtle crystal diagonal hatch inside cross-section & glowing amber contour edges
            foreach (SolidRenderPolygon poly in scene.SectionPolygons)
            {
                if (poly.Points.Count < 3) continue;
                List<Point> pts = poly.Points.Select(ToPoint).ToList();
                Geometry geo = CreateStreamPolygon(pts);
                DrawClippedSectionHatch(drawing, geo, pts);
            }
            foreach (SolidRenderSegment seg in scene.SectionEdges)
                DrawSectionEdge(drawing, seg);

            // Subdivided cube grid lines (e.g. StackedCubes)
            foreach (SolidRenderSegment seg in scene.GridLines)
                DrawSegment(drawing, seg, addRimCatchlight: false);

            // Visible edges: crisp glass-bevel contour on polyhedra; soft subtle rim guide on curved shells
            foreach (SolidRenderSegment seg in scene.VisibleEdges)
            {
                if (!scene.HasHardEdges && !isWireframe)
                {
                    var subtle = new SolidRenderSegment
                    {
                        Start = seg.Start,
                        End = seg.End,
                        Color = new RgbaColor(seg.Color.R, seg.Color.G, seg.Color.B, 110),
                        Thickness = 1.0,
                        IsDashed = seg.IsDashed
                    };
                    DrawSegment(drawing, subtle, addRimCatchlight: false, isDarkBackground: false);
                }
                else
                {
                    DrawSegment(drawing, seg, addRimCatchlight: scene.HasHardEdges, isDarkBackground: scene.IsDarkBackground);
                }
            }

            // Vertex labels & section badge
            foreach (SolidRenderLabel label in scene.Labels)
                DrawLabel(drawing, label, scene.IsDarkBackground);

            // Interactive normal arrow & 3D control handles
            if (scene.NormalHandle != null)
                DrawNormalArrowAndHandle(drawing, ToPoint(scene.NormalHandleOrigin), scene.NormalHandle);

            foreach (SolidRenderHandle handle in scene.AnchorHandles)
                DrawHandle(drawing, handle);
        }

        private static void DrawGroundShadow(DrawingContext drawing, SolidRenderScene scene)
        {
            Point center = ToPoint(scene.ShadowCenter);
            double op = Math.Max(0.15, Math.Min(1.0, scene.ShadowOpacity));

            if (scene.IsDarkBackground)
            {
                // Sleek luminous holographic floor stage for dark green smart nano-blackboards
                byte glowA = (byte)Math.Round(52 * op);
                var haloBrush = new RadialGradientBrush
                {
                    GradientOrigin = new Point(0.5, 0.5),
                    Center = new Point(0.5, 0.5),
                    RadiusX = 0.5,
                    RadiusY = 0.5
                };
                haloBrush.GradientStops.Add(new GradientStop(Color.FromArgb(glowA, 56, 189, 248), 0.0));
                haloBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(glowA / 2), 56, 189, 248), 0.55));
                haloBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 56, 189, 248), 1.0));
                haloBrush.Freeze();
                drawing.DrawEllipse(haloBrush, null, center, scene.ShadowRadiusX * 1.25, scene.ShadowRadiusY * 1.35);

                byte darkCoreA = (byte)Math.Round(105 * op);
                var darkCore = new RadialGradientBrush
                {
                    GradientOrigin = new Point(0.5, 0.5),
                    Center = new Point(0.5, 0.5),
                    RadiusX = 0.5,
                    RadiusY = 0.5
                };
                darkCore.GradientStops.Add(new GradientStop(Color.FromArgb(darkCoreA, 4, 18, 14), 0.0));
                darkCore.GradientStops.Add(new GradientStop(Color.FromArgb(0, 4, 18, 14), 1.0));
                darkCore.Freeze();
                drawing.DrawEllipse(darkCore, null, center, scene.ShadowRadiusX * 0.78, scene.ShadowRadiusY * 0.78);

                var ringPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)Math.Round(80 * op), 125, 211, 252)), 1.0);
                ringPen.Freeze();
                drawing.DrawEllipse(null, ringPen, center, scene.ShadowRadiusX * 0.96, scene.ShadowRadiusY * 0.96);
                return;
            }

            // Outer ambient penumbra (light whiteboard)
            byte outerA = (byte)Math.Round(34 * op);
            byte midA = (byte)Math.Round(16 * op);
            var penumbraBrush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            penumbraBrush.GradientStops.Add(new GradientStop(Color.FromArgb(outerA, 15, 32, 64), 0.0));
            penumbraBrush.GradientStops.Add(new GradientStop(Color.FromArgb(midA, 30, 58, 102), 0.55));
            penumbraBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 30, 58, 102), 1.0));
            penumbraBrush.Freeze();
            drawing.DrawEllipse(penumbraBrush, null, center, scene.ShadowRadiusX * 1.18, scene.ShadowRadiusY * 1.25);

            // Tighter soft core shadow
            byte coreA = (byte)Math.Round(46 * op);
            var coreBrush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            coreBrush.GradientStops.Add(new GradientStop(Color.FromArgb(coreA, 15, 23, 42), 0.0));
            coreBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(coreA / 2), 15, 23, 42), 0.55));
            coreBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 15, 23, 42), 1.0));
            coreBrush.Freeze();
            drawing.DrawEllipse(coreBrush, null, center, scene.ShadowRadiusX * 0.72, scene.ShadowRadiusY * 0.72);
        }

        /// <summary>
        /// Draws GB/T standard three-view orthographic projections (Front, Left, Top) with modern frosted card styling
        /// and alignment guide lines.
        /// </summary>
        public static void DrawThreeViews(DrawingContext drawing, SolidGeometryState state, Rect bounds)
        {
            if (drawing == null || state == null || bounds.Width < 60 || bounds.Height < 60) return;

            // Modern frosted studio card with subtle top accent bar
            var cardBg = new LinearGradientBrush(
                Color.FromArgb(248, 255, 255, 255),
                Color.FromArgb(248, 245, 249, 255),
                new Point(0, 0), new Point(0, 1));
            cardBg.Freeze();
            drawing.DrawRoundedRectangle(
                cardBg,
                new Pen(new SolidColorBrush(Color.FromRgb(203, 218, 238)), 1.1),
                bounds, 10, 10);

            var headerRect = new Rect(bounds.Left + 1, bounds.Top + 1, Math.Max(0, bounds.Width - 2), 26);
            drawing.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb(220, 239, 246, 255)),
                null,
                headerRect, 9, 9);

            ThreeViewsResult result = ThreeViewsSolver.ComputeThreeViews(state);
            double pad = 10;
            double headerH = 30;
            double hGap = 18;
            double vGap = 26;
            double bottomLabelH = 18;
            double availW = Math.Max(20, bounds.Width - pad * 2 - hGap);
            double availH = Math.Max(20, bounds.Height - pad * 2 - headerH - vGap - bottomLabelH);

            // Calculate shared scale so Front, Left, and Top use identical unit scaling (长对正、高平齐、宽相等)
            double frontW = Math.Max(0.5, result.FrontView.Bounds.Width);
            double frontH = Math.Max(0.5, result.FrontView.Bounds.Height);
            double leftW = Math.Max(0.5, result.LeftView.Bounds.Width);
            double topH = Math.Max(0.5, result.TopView.Bounds.Height);

            double totalWorldW = frontW + leftW;
            double totalWorldH = frontH + topH;
            double scale = Math.Min((availW - 12) / totalWorldW, (availH - 12) / totalWorldH);
            if (scale <= 0.1) return;

            double frontPixelW = frontW * scale;
            double frontPixelH = frontH * scale;
            double leftPixelW = leftW * scale;
            double topPixelH = topH * scale;

            double contentW = frontPixelW + hGap + leftPixelW;
            double contentH = frontPixelH + vGap + topPixelH;
            double originX = bounds.Left + (bounds.Width - contentW) * 0.5;
            double originY = bounds.Top + headerH + (bounds.Height - headerH - bottomLabelH - contentH) * 0.5;

            var frontRect = new Rect(originX, originY, frontPixelW, frontPixelH);
            var leftRect = new Rect(originX + frontPixelW + hGap, originY, leftPixelW, frontPixelH);
            var topRect = new Rect(originX, originY + frontPixelH + vGap, frontPixelW, topPixelH);

            // Title bar
            drawing.DrawEllipse(new SolidColorBrush(Color.FromRgb(37, 99, 235)), null,
                new Point(bounds.Left + 14, bounds.Top + 14), 3.5, 3.5);
            var titleText = CreateFormattedText("三视图联动 · 主 / 左 / 俯", 11.5, Color.FromRgb(30, 58, 102), true);
            drawing.DrawText(titleText, new Point(bounds.Left + 23, bounds.Top + 6));

            // GB/T Alignment guide lines (长对正 / 高平齐)
            var guidePen = new Pen(new SolidColorBrush(Color.FromArgb(140, 99, 132, 181)), 0.95) { DashStyle = GuideDashStyle };
            drawing.DrawLine(guidePen, new Point(frontRect.Right, frontRect.Top), new Point(leftRect.Left, leftRect.Top));
            drawing.DrawLine(guidePen, new Point(frontRect.Right, frontRect.Bottom), new Point(leftRect.Left, leftRect.Bottom));
            drawing.DrawLine(guidePen, new Point(frontRect.Left, frontRect.Bottom), new Point(topRect.Left, topRect.Top));
            drawing.DrawLine(guidePen, new Point(frontRect.Right, frontRect.Bottom), new Point(topRect.Right, topRect.Top));

            DrawSingleOrthoView(drawing, result.FrontView, frontRect, scale, state);
            DrawSingleOrthoView(drawing, result.LeftView, leftRect, scale, state);
            DrawSingleOrthoView(drawing, result.TopView, topRect, scale, state);
        }

        private static void DrawSingleOrthoView(DrawingContext drawing, OrthographicViewData view, Rect targetRect,
            double scale, SolidGeometryState state)
        {
            if (view == null) return;
            double cx = view.Bounds.X + view.Bounds.Width * 0.5;
            double cy = view.Bounds.Y + view.Bounds.Height * 0.5;
            double ox = targetRect.Left + targetRect.Width * 0.5;
            double oy = targetRect.Top + targetRect.Height * 0.5;

            Point Map(Vec2 p) => new Point(ox + (p.X - cx) * scale, oy + (p.Y - cy) * scale);

            if (view.FilledFaces != null && view.FilledFaces.Count > 0)
            {
                foreach (OrthographicFilledFace face in view.FilledFaces)
                {
                    if (face.Points.Count < 3) continue;
                    string hex = face.FaceIndex >= 0 ? state.GetFaceColorHex(face.FaceIndex) : state.BaseColorHex;
                    byte alpha = face.FaceIndex >= 0 && state.FaceColors != null &&
                        state.FaceColors.Any(fc => fc.FaceIndex == face.FaceIndex) ? (byte)175 : (byte)92;
                    RgbaColor c = RgbaColor.FromHex(hex, alpha);
                    var fillBrush = new LinearGradientBrush(
                        ToWpfColor(c.Blend(new RgbaColor(255, 255, 255, 255), 0.25, alpha)),
                        ToWpfColor(c.Blend(new RgbaColor(15, 23, 42, 255), 0.14, alpha)),
                        new Point(0, 0), new Point(1, 1));
                    fillBrush.Freeze();
                    Geometry geo = CreateStreamPolygon(face.Points.Select(Map).ToList());
                    drawing.DrawGeometry(fillBrush, null, geo);
                }
            }
            else
            {
                RgbaColor c = RgbaColor.FromHex(state.BaseColorHex, 92);
                var fillBrush = new LinearGradientBrush(
                    ToWpfColor(c.Blend(new RgbaColor(255, 255, 255, 255), 0.25, 92)),
                    ToWpfColor(c.Blend(new RgbaColor(15, 23, 42, 255), 0.14, 92)),
                    new Point(0, 0), new Point(1, 1));
                fillBrush.Freeze();
                foreach (List<Vec2> poly in view.FilledPolygons)
                {
                    if (poly.Count < 3) continue;
                    Geometry geo = CreateStreamPolygon(poly.Select(Map).ToList());
                    drawing.DrawGeometry(fillBrush, null, geo);
                }
            }

            var solidPen = new Pen(new SolidColorBrush(Color.FromRgb(26, 54, 93)), 1.55)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            var dashedPen = new Pen(new SolidColorBrush(Color.FromRgb(100, 128, 168)), 1.05) { DashStyle = HiddenDashStyle };
            var sectionPen = new Pen(new SolidColorBrush(Color.FromRgb(217, 119, 6)), 1.8)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };

            foreach (ProjectedViewSegment seg in view.Segments)
            {
                Pen pen = seg.IsSection ? sectionPen : (seg.IsDashed ? dashedPen : solidPen);
                drawing.DrawLine(pen, Map(seg.Start), Map(seg.End));
            }

            var lbl = CreateFormattedText(view.Title, 9.8, Color.FromRgb(51, 65, 85), true);
            var pillRect = new Rect(
                targetRect.Left + (targetRect.Width - lbl.Width) * 0.5 - 5,
                targetRect.Bottom + 2,
                lbl.Width + 10,
                lbl.Height + 3);
            drawing.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(215, 241, 245, 249)), null, pillRect, 5, 5);
            drawing.DrawText(lbl, new Point(pillRect.Left + 5, pillRect.Top + 1.5));
        }

        /// <summary>
        /// Draws the extracted true-scale 2D cross-section polygon with luminous crystal styling,
        /// shape name, and relative edge length badges.
        /// </summary>
        public static void DrawExtractedSection2D(DrawingContext drawing, CrossSectionResult section,
            string sectionColorHex, Rect bounds)
        {
            if (drawing == null || section == null || !section.IsValid || section.Local2DPolygon.Count < 3) return;

            var cardBg = new LinearGradientBrush(
                Color.FromArgb(250, 255, 253, 248),
                Color.FromArgb(250, 255, 247, 232),
                new Point(0, 0), new Point(0, 1));
            cardBg.Freeze();
            drawing.DrawRoundedRectangle(
                cardBg,
                new Pen(new SolidColorBrush(Color.FromRgb(245, 198, 120)), 1.2),
                bounds, 10, 10);

            var headerRect = new Rect(bounds.Left + 1, bounds.Top + 1, Math.Max(0, bounds.Width - 2), 26);
            drawing.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(225, 254, 243, 199)), null, headerRect, 9, 9);

            drawing.DrawEllipse(new SolidColorBrush(Color.FromRgb(217, 119, 6)), null,
                new Point(bounds.Left + 14, bounds.Top + 14), 3.5, 3.5);
            string titleText = section.IsCurvedBoundary
                ? $"取出截面 · {section.ShapeName}"
                : $"取出截面 · {section.ShapeName} ({section.Local2DPolygon.Count}边形)";
            var title = CreateFormattedText(titleText,
                11.5, Color.FromRgb(120, 53, 15), true);
            drawing.DrawText(title, new Point(bounds.Left + 23, bounds.Top + 6));

            double minX = section.Local2DPolygon.Min(p => p.X);
            double maxX = section.Local2DPolygon.Max(p => p.X);
            double minY = section.Local2DPolygon.Min(p => p.Y);
            double maxY = section.Local2DPolygon.Max(p => p.Y);
            double w = Math.Max(0.1, maxX - minX);
            double h = Math.Max(0.1, maxY - minY);
            double pad = 28;
            double topOffset = 30;
            double scale = Math.Min(Math.Max(10, bounds.Width - pad * 2) / w, Math.Max(10, bounds.Height - topOffset - pad) / h);
            double cx = (minX + maxX) * 0.5;
            double cy = (minY + maxY) * 0.5;
            double ox = bounds.Left + bounds.Width * 0.5;
            double oy = bounds.Top + topOffset + (bounds.Height - topOffset) * 0.5;

            List<Point> pts = section.Local2DPolygon
                .Select(p => new Point(ox + (p.X - cx) * scale, oy - (p.Y - cy) * scale))
                .ToList();

            Geometry geo = CreateStreamPolygon(pts);
            RgbaColor secBase = RgbaColor.FromHex(sectionColorHex, 205);
            var secBrush = new LinearGradientBrush(
                ToWpfColor(secBase.Blend(new RgbaColor(255, 252, 240, 255), 0.42, 215)),
                ToWpfColor(secBase.Blend(new RgbaColor(194, 65, 12, 255), 0.25, 198)),
                new Point(0.1, 0.05), new Point(0.9, 0.95));
            secBrush.Freeze();

            var glowPen = new Pen(new SolidColorBrush(Color.FromArgb(60, 245, 158, 11)), 5.0)
            {
                LineJoin = PenLineJoin.Round
            };
            var edgePen = new Pen(new SolidColorBrush(Color.FromRgb(180, 83, 9)), 2.1)
            {
                LineJoin = PenLineJoin.Round
            };
            drawing.DrawGeometry(secBrush, glowPen, geo);
            DrawClippedSectionHatch(drawing, geo, pts);
            drawing.DrawGeometry(null, edgePen, geo);

            // For curved cross-sections (e.g. Sphere circle / Cylinder ellipse), show a clean radius label
            // instead of 48 tiny overlapping polygon edge badges.
            if (section.IsCurvedBoundary)
            {
                if (section.CurvedRadius > 1e-3 && section.ReferenceRadius > 1e-3 &&
                    (section.ShapeName == "圆形" || section.ShapeName == "大圆"))
                {
                    Point centerPt = new Point(ox, oy);
                    Point edgePt = new Point(ox + section.CurvedRadius * scale, oy);
                    var radPen = new Pen(new SolidColorBrush(Color.FromRgb(180, 83, 9)), 1.3)
                    {
                        DashStyle = DashStyles.Dash
                    };
                    drawing.DrawLine(radPen, centerPt, edgePt);
                    drawing.DrawEllipse(new SolidColorBrush(Color.FromRgb(180, 83, 9)), null, centerPt, 2.8, 2.8);

                    double ratio = section.CurvedRadius / section.ReferenceRadius;
                    var rTxt = CreateFormattedText($"r = {ratio.ToString("0.00", CultureInfo.InvariantCulture)}R",
                        9.5, Color.FromRgb(120, 53, 15), true);
                    Point mid = new Point((centerPt.X + edgePt.X) * 0.5, centerPt.Y - 12);
                    var pill = new Rect(mid.X - rTxt.Width * 0.5 - 4, mid.Y - rTxt.Height * 0.5 - 1.5,
                        rTxt.Width + 8, rTxt.Height + 3);
                    drawing.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)),
                        new Pen(new SolidColorBrush(Color.FromArgb(140, 217, 119, 6)), 0.8), pill, 4, 4);
                    drawing.DrawText(rTxt, new Point(pill.Left + 4, pill.Top + 1.5));
                }
                return;
            }

            // Edge length badges (cube edge length = 1.0a)
            for (int i = 0; i < pts.Count; i++)
            {
                Point a = pts[i];
                Point b = pts[(i + 1) % pts.Count];
                Point mid = new Point((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5);
                double lenInEdgeUnits = (i < section.EdgeLengths.Count ? section.EdgeLengths[i] : 0) * 0.5;
                var lenTxt = CreateFormattedText(lenInEdgeUnits.ToString("0.00", CultureInfo.InvariantCulture) + "a",
                    9.5, Color.FromRgb(120, 53, 15), true);
                var pill = new Rect(mid.X - lenTxt.Width * 0.5 - 4, mid.Y - lenTxt.Height * 0.5 - 1.5,
                    lenTxt.Width + 8, lenTxt.Height + 3);
                drawing.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
                    new Pen(new SolidColorBrush(Color.FromArgb(140, 217, 119, 6)), 0.8), pill, 4, 4);
                drawing.DrawText(lenTxt, new Point(pill.Left + 4, pill.Top + 1.5));
            }
        }

        private static void DrawPolygon(DrawingContext drawing, SolidRenderPolygon poly)
        {
            if (poly.Points.Count < 3) return;
            List<Point> pts = poly.Points.Select(ToPoint).ToList();
            Geometry geo = CreateStreamPolygon(pts);

            Brush fill = null;
            if (poly.Fill.A > 0)
            {
                if (poly.UseGradient)
                {
                    var lg = new LinearGradientBrush
                    {
                        StartPoint = new Point(0.08, 0.04),
                        EndPoint = new Point(0.92, 0.96)
                    };
                    lg.GradientStops.Add(new GradientStop(ToWpfColor(poly.GradientStart), 0.0));
                    lg.GradientStops.Add(new GradientStop(ToWpfColor(poly.Fill), 0.52));
                    lg.GradientStops.Add(new GradientStop(ToWpfColor(poly.GradientEnd), 1.0));
                    lg.Freeze();
                    fill = lg;
                }
                else
                {
                    fill = new SolidColorBrush(ToWpfColor(poly.Fill));
                }
            }

            Pen pen = poly.Stroke.HasValue && poly.StrokeThickness > 0
                ? new Pen(new SolidColorBrush(ToWpfColor(poly.Stroke.Value)), poly.StrokeThickness)
                : null;

            drawing.DrawGeometry(fill, pen, geo);

            // Delicate diagonal crystal hatch inside internal cross-section faces
            if (poly.IsSection && poly.Fill.A > 20)
            {
                DrawClippedSectionHatch(drawing, geo, pts);
            }

            // Blinn-Phong acrylic-glass specular sheen overlay on sunlit front faces
            if (poly.IsFrontFacing && poly.SpecularIntensity > 0.08 && poly.Fill.A > 20)
            {
                byte specA = (byte)Math.Min(115, Math.Round(poly.SpecularIntensity * 120.0));
                if (specA >= 10)
                {
                    var specBrush = new LinearGradientBrush
                    {
                        StartPoint = new Point(0.0, 0.0),
                        EndPoint = new Point(0.75, 0.85)
                    };
                    specBrush.GradientStops.Add(new GradientStop(Color.FromArgb(specA, 255, 255, 255), 0.0));
                    specBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(specA / 3), 255, 255, 255), 0.42));
                    specBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.85));
                    specBrush.Freeze();
                    drawing.DrawGeometry(specBrush, null, geo);
                }
            }

            // Whisper-thin inner beveled glass catchlight on hard-edged front faces
            if (poly.IsFrontFacing && poly.HasHardEdges && !poly.IsSection && poly.Fill.A > 30)
            {
                var bevelPen = new Pen(new SolidColorBrush(Color.FromArgb(58, 255, 255, 255)), 0.9)
                {
                    LineJoin = PenLineJoin.Round
                };
                bevelPen.Freeze();
                drawing.DrawGeometry(null, bevelPen, geo);
            }
        }

        private static void DrawClippedSectionHatch(DrawingContext drawing, Geometry clipGeo, IList<Point> pts)
        {
            double minX = double.MaxValue, maxX = double.MinValue;
            double minY = double.MaxValue, maxY = double.MinValue;
            foreach (Point p in pts)
            {
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Y > maxY) maxY = p.Y;
            }
            double w = maxX - minX;
            double h = maxY - minY;
            if (w < 8 || h < 8) return;

            var hatchPen = new Pen(new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)), 1.0);
            hatchPen.Freeze();

            drawing.PushClip(clipGeo);
            try
            {
                const double spacing = 10.0;
                for (double offset = -h; offset <= w + h; offset += spacing)
                {
                    drawing.DrawLine(hatchPen, new Point(minX + offset, minY), new Point(minX + offset - h, maxY));
                }
            }
            finally
            {
                drawing.Pop();
            }
        }

        private static void DrawSectionEdge(DrawingContext drawing, SolidRenderSegment seg)
        {
            Point s = ToPoint(seg.Start);
            Point e = ToPoint(seg.End);

            if (!seg.IsDashed)
            {
                var glowPen = new Pen(new SolidColorBrush(Color.FromArgb(72, 251, 146, 60)), seg.Thickness + 3.2)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                drawing.DrawLine(glowPen, s, e);
            }

            var pen = new Pen(new SolidColorBrush(ToWpfColor(seg.Color)), seg.Thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            if (seg.IsDashed) pen.DashStyle = HiddenDashStyle;
            drawing.DrawLine(pen, s, e);
        }

        private static void DrawSegment(DrawingContext drawing, SolidRenderSegment seg, bool addRimCatchlight, bool isDarkBackground = false)
        {
            Point s = ToPoint(seg.Start);
            Point e = ToPoint(seg.End);

            if (isDarkBackground && addRimCatchlight && !seg.IsDashed)
            {
                var cyanGlowPen = new Pen(new SolidColorBrush(Color.FromArgb(62, 56, 189, 248)), seg.Thickness + 2.4)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                drawing.DrawLine(cyanGlowPen, s, e);
            }

            var pen = new Pen(new SolidColorBrush(ToWpfColor(seg.Color)), seg.Thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            if (seg.IsDashed) pen.DashStyle = HiddenDashStyle;
            drawing.DrawLine(pen, s, e);

            // Subtle icy rim catchlight along crisp visible edges
            if (!isDarkBackground && addRimCatchlight && !seg.IsDashed && seg.Thickness >= 1.4)
            {
                var rimPen = new Pen(new SolidColorBrush(Color.FromArgb(62, 240, 249, 255)), 0.65)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                drawing.DrawLine(rimPen, s, e);
            }
        }

        private static void DrawLabel(DrawingContext drawing, SolidRenderLabel label, bool isDarkBackground = false)
        {
            if (string.IsNullOrEmpty(label.Text)) return;
            var formatted = CreateFormattedText(label.Text, label.FontSize, ToWpfColor(label.Foreground), true);
            if (label.IsBadge && label.Background.HasValue)
            {
                var bgRect = new Rect(label.Position.X, label.Position.Y, formatted.Width + 18, formatted.Height + 8);
                var bgBrush = new LinearGradientBrush(
                    Color.FromArgb(245, 255, 251, 235),
                    Color.FromArgb(245, 254, 243, 199),
                    new Point(0, 0), new Point(0, 1));
                bgBrush.Freeze();
                drawing.DrawRoundedRectangle(bgBrush,
                    new Pen(new SolidColorBrush(Color.FromRgb(245, 158, 11)), 1.15), bgRect, 8, 8);
                drawing.DrawText(formatted, new Point(bgRect.Left + 9, bgRect.Top + 4));
            }
            else
            {
                // Soft frosted circular halo behind vertex letters (A, B, C, D1...) for crisp readability
                Point center = ToPoint(label.Position);
                double r = Math.Max(9.5, Math.Max(formatted.Width, formatted.Height) * 0.56);
                Brush haloFill = isDarkBackground
                    ? new SolidColorBrush(Color.FromArgb(215, 14, 42, 34))
                    : new SolidColorBrush(Color.FromArgb(210, 255, 255, 255));
                Pen haloPen = isDarkBackground
                    ? new Pen(new SolidColorBrush(Color.FromArgb(165, 125, 211, 252)), 1.0)
                    : new Pen(new SolidColorBrush(Color.FromArgb(95, 148, 163, 184)), 0.8);
                drawing.DrawEllipse(haloFill, haloPen, center, r, r);
                drawing.DrawText(formatted, new Point(center.X - formatted.Width * 0.5, center.Y - formatted.Height * 0.5));
            }
        }

        private static void DrawNormalArrowAndHandle(DrawingContext drawing, Point originPt, SolidRenderHandle handle)
        {
            Point tipPt = ToPoint(handle.Position);
            var glowPen = new Pen(new SolidColorBrush(Color.FromArgb(75, 249, 115, 22)), 5.2)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            var linePen = new Pen(new SolidColorBrush(Color.FromRgb(234, 88, 12)), 2.3)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            drawing.DrawLine(glowPen, originPt, tipPt);
            drawing.DrawLine(linePen, originPt, tipPt);

            // Origin dot on section centroid
            drawing.DrawEllipse(new SolidColorBrush(Color.FromRgb(234, 88, 12)), new Pen(Brushes.White, 1.5), originPt, 3.8, 3.8);

            // Filled triangular arrowhead
            Vector dir = tipPt - originPt;
            if (dir.Length > 6)
            {
                dir.Normalize();
                Vector perp = new Vector(-dir.Y, dir.X);
                Point arrowBase = tipPt - dir * 11.5;
                var head = CreateStreamPolygon(new[] { tipPt, arrowBase + perp * 4.8, arrowBase - perp * 4.8 });
                drawing.DrawGeometry(new SolidColorBrush(Color.FromRgb(234, 88, 12)), null, head);
            }

            DrawHandle(drawing, handle);
        }

        private static void DrawHandle(DrawingContext drawing, SolidRenderHandle handle)
        {
            Point c = ToPoint(handle.Position);
            double radius = Math.Max(handle.Radius, 8.8);
            Color baseCol = ToWpfColor(handle.Fill);

            // Outer soft glow halo
            drawing.DrawEllipse(
                new SolidColorBrush(Color.FromArgb(62, baseCol.R, baseCol.G, baseCol.B)),
                null, c, radius + 4.5, radius + 4.5);

            // Glossy radial-gradient core with crisp white rim
            var coreGrad = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.32, 0.28),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.6,
                RadiusY = 0.6
            };
            coreGrad.GradientStops.Add(new GradientStop(ToWpfColor(handle.Fill.Blend(new RgbaColor(255, 255, 255, 255), 0.45, 255)), 0.0));
            coreGrad.GradientStops.Add(new GradientStop(baseCol, 0.65));
            coreGrad.GradientStops.Add(new GradientStop(ToWpfColor(handle.Fill.Blend(new RgbaColor(15, 23, 42, 255), 0.28, 255)), 1.0));
            coreGrad.Freeze();

            drawing.DrawEllipse(coreGrad, new Pen(Brushes.White, 2.2), c, radius, radius);

            if (!string.IsNullOrEmpty(handle.Tag))
            {
                if (handle.Index >= 0)
                {
                    var txt = CreateFormattedText(handle.Tag, 8.5, Colors.White, true);
                    drawing.DrawText(txt, new Point(c.X - txt.Width * 0.5, c.Y - txt.Height * 0.5));
                }
                else
                {
                    var txt = CreateFormattedText(handle.Tag, 10.0, Color.FromRgb(154, 52, 18), true);
                    var pill = new Rect(c.X + radius + 6, c.Y - txt.Height * 0.5 - 2.5, txt.Width + 12, txt.Height + 5);
                    drawing.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(242, 255, 247, 237)),
                        new Pen(new SolidColorBrush(Color.FromRgb(249, 115, 22)), 1.1), pill, 6, 6);
                    drawing.DrawText(txt, new Point(pill.Left + 6, pill.Top + 2.5));
                }
            }
        }

        private static Geometry CreateStreamPolygon(IList<Point> points)
        {
            var geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(points[0], true, true);
                for (int i = 1; i < points.Count; i++)
                    ctx.LineTo(points[i], true, false);
            }
            geo.Freeze();
            return geo;
        }

        private static FormattedText CreateFormattedText(string text, double size, Color color, bool bold)
        {
            return new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                bold ? LabelTypeface : SmallTypeface, size, new SolidColorBrush(color), 1.0);
        }

        private static Point ToPoint(Vec2 v) => new Point(v.X, v.Y);
        private static Color ToWpfColor(RgbaColor c) => Color.FromArgb(c.A, c.R, c.G, c.B);
    }
}
