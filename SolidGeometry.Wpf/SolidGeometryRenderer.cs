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
        private static readonly DashStyle HiddenDashStyle = new DashStyle(new double[] { 4, 3 }, 0);
        private static readonly DashStyle GuideDashStyle = new DashStyle(new double[] { 2, 3 }, 0);

        public static SolidRenderScene Draw(DrawingContext drawing, SolidGeometryState state, Rect bounds,
            bool includeInteractiveHandles = false)
        {
            if (drawing == null || state == null || bounds.Width <= 2 || bounds.Height <= 2)
                return new SolidRenderScene();

            var rect2D = new Rect2D(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            SolidRenderScene scene = SolidSceneBuilder.Build(state, rect2D, includeInteractiveHandles);
            DrawScene(drawing, scene);
            return scene;
        }

        public static void DrawScene(DrawingContext drawing, SolidRenderScene scene)
        {
            if (drawing == null || scene == null) return;

            // Layer 1: Back faces
            foreach (SolidRenderPolygon poly in scene.BackFaces)
                DrawPolygon(drawing, poly);

            // Layer 2: Hidden dashed edges
            foreach (SolidRenderSegment seg in scene.HiddenEdges)
                DrawSegment(drawing, seg);

            // Layer 3: Internal cross-section fill and edges
            foreach (SolidRenderPolygon poly in scene.SectionPolygons)
                DrawPolygon(drawing, poly);
            foreach (SolidRenderSegment seg in scene.SectionEdges)
                DrawSegment(drawing, seg);

            // Layer 4: Front faces & stacked cube grid lines
            foreach (SolidRenderPolygon poly in scene.FrontFaces)
                DrawPolygon(drawing, poly);
            foreach (SolidRenderSegment seg in scene.GridLines)
                DrawSegment(drawing, seg);

            // Layer 5: Visible solid edges
            foreach (SolidRenderSegment seg in scene.VisibleEdges)
                DrawSegment(drawing, seg);

            // Layer 6: Labels & interactive handles
            foreach (SolidRenderLabel label in scene.Labels)
                DrawLabel(drawing, label);

            if (scene.NormalHandle != null)
            {
                Point originPt = ToPoint(scene.NormalHandleOrigin);
                Point tipPt = ToPoint(scene.NormalHandle.Position);
                var linePen = new Pen(new SolidColorBrush(Color.FromRgb(230, 126, 34)), 2.2);
                drawing.DrawLine(linePen, originPt, tipPt);
                // Draw subtle arrowhead at normal handle
                Vector dir = tipPt - originPt;
                if (dir.Length > 4)
                {
                    dir.Normalize();
                    Vector perp = new Vector(-dir.Y, dir.X);
                    Point arrowBase = tipPt - dir * 11.0;
                    drawing.DrawLine(linePen, tipPt, arrowBase + perp * 4.5);
                    drawing.DrawLine(linePen, tipPt, arrowBase - perp * 4.5);
                }
                DrawHandle(drawing, scene.NormalHandle);
            }

            foreach (SolidRenderHandle handle in scene.AnchorHandles)
                DrawHandle(drawing, handle);
        }

        /// <summary>
        /// Draws GB/T standard three-view orthographic projections (Front, Left, Top) with alignment guide lines.
        /// </summary>
        public static void DrawThreeViews(DrawingContext drawing, SolidGeometryState state, Rect bounds)
        {
            if (drawing == null || state == null || bounds.Width < 60 || bounds.Height < 60) return;

            // Background card
            drawing.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb(245, 248, 250, 253)),
                new Pen(new SolidColorBrush(Color.FromRgb(215, 224, 236)), 1.0),
                bounds, 8, 8);

            ThreeViewsResult result = ThreeViewsSolver.ComputeThreeViews(state);
            double pad = 10;
            double headerH = 24;
            double hGap = 16;
            double vGap = 24;
            double bottomLabelH = 16;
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
            var titleText = CreateFormattedText("三视图（主 · 左 · 俯）", 11.5, Color.FromRgb(45, 62, 88), true);
            drawing.DrawText(titleText, new Point(bounds.Left + 10, bounds.Top + 5));

            // GB/T Alignment guide lines (长对正 / 高平齐)
            var guidePen = new Pen(new SolidColorBrush(Color.FromArgb(140, 148, 163, 184)), 0.9) { DashStyle = GuideDashStyle };
            // Horizontal guides between Front and Left (高平齐)
            drawing.DrawLine(guidePen, new Point(frontRect.Right, frontRect.Top), new Point(leftRect.Left, leftRect.Top));
            drawing.DrawLine(guidePen, new Point(frontRect.Right, frontRect.Bottom), new Point(leftRect.Left, leftRect.Bottom));
            // Vertical guides between Front and Top (长对正)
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
                        state.FaceColors.Any(fc => fc.FaceIndex == face.FaceIndex) ? (byte)165 : (byte)75;
                    var fillBrush = new SolidColorBrush(ToWpfColor(RgbaColor.FromHex(hex, alpha)));
                    Geometry geo = CreateStreamPolygon(face.Points.Select(Map).ToList());
                    drawing.DrawGeometry(fillBrush, null, geo);
                }
            }
            else
            {
                Color fillRgb = ToWpfColor(RgbaColor.FromHex(state.BaseColorHex, 75));
                var fillBrush = new SolidColorBrush(fillRgb);
                foreach (List<Vec2> poly in view.FilledPolygons)
                {
                    if (poly.Count < 3) continue;
                    Geometry geo = CreateStreamPolygon(poly.Select(Map).ToList());
                    drawing.DrawGeometry(fillBrush, null, geo);
                }
            }

            var solidPen = new Pen(new SolidColorBrush(Color.FromRgb(30, 58, 102)), 1.4);
            var dashedPen = new Pen(new SolidColorBrush(Color.FromRgb(94, 118, 152)), 1.0) { DashStyle = HiddenDashStyle };
            var sectionPen = new Pen(new SolidColorBrush(Color.FromRgb(217, 119, 6)), 1.6);

            foreach (ProjectedViewSegment seg in view.Segments)
            {
                Pen pen = seg.IsSection ? sectionPen : (seg.IsDashed ? dashedPen : solidPen);
                drawing.DrawLine(pen, Map(seg.Start), Map(seg.End));
            }

            var lbl = CreateFormattedText(view.Title, 10, Color.FromRgb(82, 98, 122), false);
            drawing.DrawText(lbl, new Point(targetRect.Left + (targetRect.Width - lbl.Width) * 0.5, targetRect.Bottom + 1));
        }

        /// <summary>
        /// Draws the extracted true-scale 2D cross-section polygon with shape name and relative edge length badges.
        /// </summary>
        public static void DrawExtractedSection2D(DrawingContext drawing, CrossSectionResult section,
            string sectionColorHex, Rect bounds)
        {
            if (drawing == null || section == null || !section.IsValid || section.Local2DPolygon.Count < 3) return;

            drawing.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb(248, 255, 252, 245)),
                new Pen(new SolidColorBrush(Color.FromRgb(234, 197, 132)), 1.2),
                bounds, 8, 8);

            var title = CreateFormattedText($"取出截面 · {section.ShapeName} ({section.Local2DPolygon.Count}边形)",
                11.5, Color.FromRgb(120, 68, 18), true);
            drawing.DrawText(title, new Point(bounds.Left + 10, bounds.Top + 6));

            double minX = section.Local2DPolygon.Min(p => p.X);
            double maxX = section.Local2DPolygon.Max(p => p.X);
            double minY = section.Local2DPolygon.Min(p => p.Y);
            double maxY = section.Local2DPolygon.Max(p => p.Y);
            double w = Math.Max(0.1, maxX - minX);
            double h = Math.Max(0.1, maxY - minY);
            double pad = 26;
            double topOffset = 26;
            double scale = Math.Min(Math.Max(10, bounds.Width - pad * 2) / w, Math.Max(10, bounds.Height - topOffset - pad) / h);
            double cx = (minX + maxX) * 0.5;
            double cy = (minY + maxY) * 0.5;
            double ox = bounds.Left + bounds.Width * 0.5;
            double oy = bounds.Top + topOffset + (bounds.Height - topOffset) * 0.5;

            List<Point> pts = section.Local2DPolygon
                .Select(p => new Point(ox + (p.X - cx) * scale, oy - (p.Y - cy) * scale))
                .ToList();

            Geometry geo = CreateStreamPolygon(pts);
            Color fill = ToWpfColor(RgbaColor.FromHex(sectionColorHex, 185));
            drawing.DrawGeometry(new SolidColorBrush(fill), new Pen(new SolidColorBrush(Color.FromRgb(186, 98, 18)), 2.0), geo);

            // Draw edge lengths (normalized to cube edge length = 1.0, since cube coords are [-1,1] so length 2.0 == 1a)
            for (int i = 0; i < pts.Count; i++)
            {
                Point a = pts[i];
                Point b = pts[(i + 1) % pts.Count];
                Point mid = new Point((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5);
                double lenInEdgeUnits = (i < section.EdgeLengths.Count ? section.EdgeLengths[i] : 0) * 0.5;
                var lenTxt = CreateFormattedText(lenInEdgeUnits.ToString("0.00", CultureInfo.InvariantCulture) + "a",
                    9.5, Color.FromRgb(110, 62, 16), false);
                drawing.DrawText(lenTxt, new Point(mid.X - lenTxt.Width * 0.5, mid.Y - lenTxt.Height * 0.5));
            }
        }

        private static void DrawPolygon(DrawingContext drawing, SolidRenderPolygon poly)
        {
            if (poly.Points.Count < 3) return;
            Geometry geo = CreateStreamPolygon(poly.Points.Select(ToPoint).ToList());
            Brush fill = poly.Fill.A > 0 ? new SolidColorBrush(ToWpfColor(poly.Fill)) : null;
            Pen pen = poly.Stroke.HasValue && poly.StrokeThickness > 0
                ? new Pen(new SolidColorBrush(ToWpfColor(poly.Stroke.Value)), poly.StrokeThickness)
                : null;
            drawing.DrawGeometry(fill, pen, geo);
        }

        private static void DrawSegment(DrawingContext drawing, SolidRenderSegment seg)
        {
            var pen = new Pen(new SolidColorBrush(ToWpfColor(seg.Color)), seg.Thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            if (seg.IsDashed) pen.DashStyle = HiddenDashStyle;
            drawing.DrawLine(pen, ToPoint(seg.Start), ToPoint(seg.End));
        }

        private static void DrawLabel(DrawingContext drawing, SolidRenderLabel label)
        {
            if (string.IsNullOrEmpty(label.Text)) return;
            var formatted = CreateFormattedText(label.Text, label.FontSize, ToWpfColor(label.Foreground), label.IsBadge);
            if (label.IsBadge && label.Background.HasValue)
            {
                var bgRect = new Rect(label.Position.X, label.Position.Y, formatted.Width + 14, formatted.Height + 6);
                drawing.DrawRoundedRectangle(new SolidColorBrush(ToWpfColor(label.Background.Value)),
                    new Pen(new SolidColorBrush(Color.FromArgb(140, 200, 145, 60)), 0.9), bgRect, 5, 5);
                drawing.DrawText(formatted, new Point(bgRect.Left + 7, bgRect.Top + 3));
            }
            else
            {
                drawing.DrawText(formatted, new Point(label.Position.X - formatted.Width * 0.5, label.Position.Y - formatted.Height * 0.5));
            }
        }

        private static void DrawHandle(DrawingContext drawing, SolidRenderHandle handle)
        {
            Point c = ToPoint(handle.Position);
            double radius = Math.Max(handle.Radius, 8.5);
            drawing.DrawEllipse(
                new SolidColorBrush(ToWpfColor(handle.Fill)),
                new Pen(new SolidColorBrush(ToWpfColor(handle.Stroke)), 2.0),
                c, radius, radius);

            if (!string.IsNullOrEmpty(handle.Tag))
            {
                if (handle.Index >= 0)
                {
                    var txt = CreateFormattedText(handle.Tag, 8.5, Colors.White, true);
                    drawing.DrawText(txt, new Point(c.X - txt.Width * 0.5, c.Y - txt.Height * 0.5));
                }
                else
                {
                    var txt = CreateFormattedText(handle.Tag, 9.5, Color.FromRgb(180, 83, 9), true);
                    var pill = new Rect(c.X + radius + 4, c.Y - txt.Height * 0.5 - 2, txt.Width + 8, txt.Height + 4);
                    drawing.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(230, 255, 247, 237)),
                        new Pen(new SolidColorBrush(Color.FromRgb(251, 146, 60)), 0.9), pill, 4, 4);
                    drawing.DrawText(txt, new Point(pill.Left + 4, pill.Top + 2));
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
