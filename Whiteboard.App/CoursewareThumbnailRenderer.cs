using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class CoursewareThumbnailRenderer
    {
        public static ImageSource Render(BoardDocument document, BoardPage page, int pixelWidth, int pixelHeight)
        {
            if (document == null) throw new ArgumentNullException("document");
            if (page == null) throw new ArgumentNullException("page");

            return Render(new BoardDocumentPreview
            {
                CanvasWidth = document.CanvasWidth,
                CanvasHeight = document.CanvasHeight,
                PageCount = document.Pages == null ? 0 : document.Pages.Count,
                FirstPage = page,
                Assets = document.Assets
            }, pixelWidth, pixelHeight);
        }

        public static ImageSource Render(BoardDocumentPreview preview, int pixelWidth, int pixelHeight)
        {
            if (preview == null || preview.FirstPage == null)
                throw new ArgumentNullException("preview");
            if (pixelWidth < 1 || pixelHeight < 1 || preview.CanvasWidth <= 0 || preview.CanvasHeight <= 0)
                throw new ArgumentOutOfRangeException("pixelWidth");

            double scale = Math.Min(pixelWidth / preview.CanvasWidth, pixelHeight / preview.CanvasHeight);
            double offsetX = (pixelWidth - preview.CanvasWidth * scale) / 2;
            double offsetY = (pixelHeight - preview.CanvasHeight * scale) / 2;
            var pageRect = new Rect(offsetX, offsetY, preview.CanvasWidth * scale, preview.CanvasHeight * scale);
            var bitmapCache = new Dictionary<string, BitmapSource>(StringComparer.Ordinal);
            var assets = (preview.Assets ?? new List<BoardAsset>())
                .Where(asset => asset != null && !string.IsNullOrWhiteSpace(asset.Id))
                .GroupBy(asset => asset.Id, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

            var visual = new DrawingVisual();
            using (DrawingContext drawing = visual.RenderOpen())
            {
                drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(240, 244, 249)), null,
                    new Rect(0, 0, pixelWidth, pixelHeight));
                drawing.DrawRectangle(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(216, 224, 234)), 1), pageRect);
                drawing.PushClip(new RectangleGeometry(pageRect));
                drawing.PushTransform(new MatrixTransform(new Matrix(scale, 0, 0, scale, offsetX, offsetY)));

                DrawPageBackground(drawing, preview, assets, bitmapCache);
                foreach (BoardElement element in preview.FirstPage.Elements ?? new List<BoardElement>())
                    if (element != null) DrawElement(drawing, element, assets, bitmapCache);
                foreach (BoardStroke stroke in preview.FirstPage.Strokes ?? new List<BoardStroke>())
                    if (stroke != null) DrawStroke(drawing, stroke);

                drawing.Pop();
                drawing.Pop();
            }

            var result = new RenderTargetBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
            result.Render(visual);
            result.Freeze();
            return result;
        }

        private static void DrawPageBackground(DrawingContext drawing, BoardDocumentPreview preview,
            IDictionary<string, BoardAsset> assets, IDictionary<string, BitmapSource> bitmapCache)
        {
            Rect bounds = new Rect(0, 0, preview.CanvasWidth, preview.CanvasHeight);
            if (!string.IsNullOrWhiteSpace(preview.FirstPage.BackgroundAssetId))
            {
                BitmapSource image = GetImage(preview.FirstPage.BackgroundAssetId, assets, bitmapCache);
                drawing.DrawRectangle(new ImageBrush(image)
                {
                    Stretch = Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = AlignmentY.Center
                }, null, bounds);
            }
            else
            {
                drawing.DrawRectangle(ToBrush(preview.FirstPage.BackgroundColor, Brushes.White), null, bounds);
            }
        }

        private static void DrawElement(DrawingContext drawing, BoardElement element,
            IDictionary<string, BoardAsset> assets, IDictionary<string, BitmapSource> bitmapCache)
        {
            Rect bounds = new Rect(element.Left, element.Top, Math.Max(0, element.Width), Math.Max(0, element.Height));
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            bool rotated = Math.Abs(element.Rotation) > 0.01;
            if (rotated)
                drawing.PushTransform(new RotateTransform(element.Rotation,
                    element.Left + element.Width * element.PivotX, element.Top + element.Height * element.PivotY));

            if (element.ObjectMask)
                drawing.DrawRectangle(null, new Pen(Brushes.LightGray, 1) { DashStyle = DashStyles.Dash }, bounds);
            else if (element.Type == BoardElementType.Chart)
            {
                drawing.PushOpacity(element.Opacity);
                BoardChartView.Draw(drawing, element.Chart, bounds);
                drawing.Pop();
            }
            else if (element.Type == BoardElementType.FunctionGraph)
            {
                drawing.PushOpacity(element.Opacity);
                FunctionGraphView.DrawGraph(drawing, element, bounds);
                drawing.Pop();
            }
            else if (element.Type == BoardElementType.SolidGeometry)
            {
                drawing.PushOpacity(element.Opacity);
                var geometryBounds = new Rect(bounds.X, bounds.Y + BoardSolidGeometry.HeaderHeight,
                    bounds.Width, Math.Max(0, bounds.Height - BoardSolidGeometry.HeaderHeight));
                SolidGeometryView.Draw(drawing, element.SolidGeometry, geometryBounds);
                drawing.Pop();
            }
            else if (element.Type == BoardElementType.DynamicGeometry)
            {
                drawing.PushOpacity(element.Opacity);
                var geometryBounds = new Rect(bounds.X, bounds.Y + BoardDynamicGeometry.HeaderHeight,
                    bounds.Width, Math.Max(0, bounds.Height - BoardDynamicGeometry.HeaderHeight));
                DynamicGeometryView.Draw(drawing, element.DynamicGeometry, geometryBounds, false);
                drawing.Pop();
            }
            else if (element.Type == BoardElementType.Formula)
            {
                drawing.PushOpacity(element.Opacity);
                FormulaView.DrawFormula(drawing, element, bounds);
                drawing.Pop();
            }
            else if (element.Type == BoardElementType.Text)
            {
                var text = RichTextAdapter.CreateView(element);
                RichTextAdapter.AlignView(text, element);
                FrameworkElement host = TextPresentation.Create(element, text);
                host.Measure(bounds.Size);
                host.Arrange(new Rect(bounds.Size));
                host.UpdateLayout();
                var effects = (element.RichText ?? BoardRichText.FromPlainText(element)).Paragraphs.SelectMany(p => p.Runs)
                    .Select(r => r.Effects ?? element.TextEffects).Where(fx => fx != null).ToList();
                double reflectionHeight = effects.Any(fx => fx.ReflectionOpacity > 0) ?
                    bounds.Height + effects.Max(fx => fx.ReflectionDistance) : 0;
                double effectInset = effects.Count == 0 ? 0 : effects.Max(fx => Math.Max(fx.ShadowBlur, fx.OutlineWidth) +
                    fx.ShadowDistance + Math.Abs(Math.Tan(fx.Skew * Math.PI / 180)) * bounds.Height);
                var viewBox = new Rect(-effectInset, -effectInset,
                    bounds.Width + effectInset * 2, bounds.Height + reflectionHeight + effectInset * 2);
                drawing.DrawRectangle(new VisualBrush(host) { Stretch = Stretch.Fill,
                    ViewboxUnits = BrushMappingMode.Absolute, Viewbox = viewBox }, null,
                    new Rect(bounds.X + viewBox.X, bounds.Y + viewBox.Y, viewBox.Width, viewBox.Height));
            }
            else if (element.Type == BoardElementType.Image)
            {
                var picture = PictureView.KeyColor(GetImage(element.AssetId, assets, bitmapCache), element.Picture);
                drawing.PushOpacity(element.Opacity);
                PictureView.Draw(drawing, picture, element.Picture, bounds);
                drawing.Pop();
            }
            else if (element.MindMap != null)
            {
                drawing.PushOpacity(element.Opacity);
                new MindMapView(element, id => GetImage(id, assets, bitmapCache)).Draw(drawing, bounds);
                drawing.Pop();
            }
            else if (element.Type == BoardElementType.Table)
            {
                TableSurface.Draw(drawing, element, element.Table ?? BoardTable.FromLegacy(element.Content), bounds, 1);
            }
            else if (element.Type == BoardElementType.Line || element.Type == BoardElementType.Arrow)
            {
                DrawLine(drawing, element, bounds);
            }
            else if (element.Type == BoardElementType.Video)
            {
                drawing.DrawRectangle(Brushes.Black, null, bounds);
                if (element.ImageAssetId != null)
                {
                    var image = GetImage(element.ImageAssetId, assets, bitmapCache);
                    double scale = Math.Min(bounds.Width / image.Width, bounds.Height / image.Height);
                    var size = new Size(image.Width * scale, image.Height * scale);
                    drawing.DrawImage(image, new Rect(new Point(bounds.X + (bounds.Width - size.Width) / 2,
                        bounds.Y + (bounds.Height - size.Height) / 2), size));
                }
                var center = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
                double radius = Math.Min(28, Math.Min(bounds.Width, bounds.Height) / 5);
                drawing.DrawEllipse(Brushes.SteelBlue, null, center, radius, radius);
                var triangle = new StreamGeometry();
                using (var path = triangle.Open())
                {
                    path.BeginFigure(new Point(center.X - radius * .28, center.Y - radius * .5), true, true);
                    path.LineTo(new Point(center.X + radius * .54, center.Y), true, false);
                    path.LineTo(new Point(center.X - radius * .28, center.Y + radius * .5), true, false);
                }
                drawing.DrawGeometry(Brushes.White, null, triangle);
            }
            else if (element.Type == BoardElementType.Audio || element.IsExternalResource)
            {
                drawing.DrawRoundedRectangle(Brushes.AliceBlue, new Pen(Brushes.SteelBlue, 1), bounds, 8, 8);
                var icon = new FormattedText(element.Type == BoardElementType.Attachment ? "附件" : element.Type == BoardElementType.WebLink ? "网页" : "▶  音频", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface("Microsoft YaHei"), 16, Brushes.SteelBlue, 1.0);
                drawing.DrawText(icon, new Point(bounds.Left + 8, bounds.Top + (bounds.Height - icon.Height) / 2));
            }
            else if (element.IsShape)
            {
                drawing.PushOpacity(element.Opacity);
                VectorView.Draw(drawing, element, bounds);
                drawing.Pop();
            }
            if (rotated) drawing.Pop();
        }

        private static void DrawLine(DrawingContext drawing, BoardElement element, Rect bounds)
        {
            Point start = BoardLineGeometryBuilder.GetStart(element, bounds.Width, bounds.Height);
            Point end = BoardLineGeometryBuilder.GetEnd(element, bounds.Width, bounds.Height);
            start.Offset(bounds.X, bounds.Y);
            end.Offset(bounds.X, bounds.Y);
            Brush color = ToBrush(element.FillColor, Brushes.DarkSlateGray);
            var pen = new Pen(color, element.StrokeThickness > 0 ? element.StrokeThickness : 3)
            {
                DashStyle = BoardLineGeometryBuilder.GetDashStyle(element.LineDashStyle),
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            drawing.DrawLine(pen, start, end);

            var headPen = new Pen(color, pen.Thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            DrawLineHead(drawing, element, bounds, headPen, color, true);
            DrawLineHead(drawing, element, bounds, headPen, color, false);
        }

        private static void DrawLineHead(DrawingContext drawing, BoardElement element, Rect bounds,
            Pen pen, Brush color, bool atStart)
        {
            BoardLineHeadStyle style = atStart ? element.LineStartHead : element.LineEndHead;
            if (style == BoardLineHeadStyle.None) return;
            Geometry geometry = BoardLineGeometryBuilder.CreateArrowHeadGeometry(element, bounds, atStart);
            drawing.DrawGeometry(style == BoardLineHeadStyle.Triangle ? color : null, pen, geometry);
        }

        private static void DrawStroke(DrawingContext drawing, BoardStroke stroke)
        {
            if (stroke.Points == null || stroke.Points.Count == 0) return;
            Brush color = ToBrush(stroke.Color, Brushes.Black);
            drawing.DrawGeometry(color, null, StrokeGeometryBuilder.Create(stroke));
        }

        private static BitmapSource GetImage(string assetId, IDictionary<string, BoardAsset> assets,
            IDictionary<string, BitmapSource> bitmapCache)
        {
            BitmapSource image;
            if (bitmapCache.TryGetValue(assetId, out image)) return image;
            BoardAsset asset;
            if (string.IsNullOrWhiteSpace(assetId) || !assets.TryGetValue(assetId, out asset) || asset.Data == null)
                throw new InvalidDataException("预览引用的图片资源不存在。");

            var bitmap = new BitmapImage();
            using (var stream = new MemoryStream(asset.Data, false))
            {
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
            }
            bitmap.Freeze();
            bitmapCache.Add(assetId, bitmap);
            return bitmap;
        }

        private static Brush ToBrush(string value, Brush fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            try
            {
                Brush brush = new BrushConverter().ConvertFromString(value) as Brush;
                return brush ?? fallback;
            }
            catch
            {
                return fallback;
            }
        }
    }
}
