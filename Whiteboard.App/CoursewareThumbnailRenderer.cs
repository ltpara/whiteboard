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
                    element.Left + element.Width / 2, element.Top + element.Height / 2));

            if (element.Type == BoardElementType.Text)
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
                drawing.DrawImage(GetImage(element.AssetId, assets, bitmapCache), bounds);
            }
            else if (element.Type == BoardElementType.Table)
            {
                DrawTable(drawing, element, bounds);
            }
            else if (element.Type == BoardElementType.Line || element.Type == BoardElementType.Arrow)
            {
                DrawLine(drawing, element, bounds);
            }
            else if (element.Type == BoardElementType.Ellipse)
            {
                drawing.DrawEllipse(ToBrush(element.FillColor, Brushes.LightBlue),
                    new Pen(Brushes.SlateGray, 1.5), new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2),
                    bounds.Width / 2, bounds.Height / 2);
            }
            else if (element.Type == BoardElementType.Rectangle)
            {
                drawing.DrawRectangle(ToBrush(element.FillColor, Brushes.LightBlue),
                    new Pen(Brushes.SlateGray, 1.5), bounds);
            }

            if (rotated) drawing.Pop();
        }

        private static void DrawTable(DrawingContext drawing, BoardElement element, Rect bounds)
        {
            string normalized = (element.Content ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
            string[][] rows = normalized.Split('\n').Select(row => row.Split('|')).ToArray();
            int rowCount = Math.Max(1, rows.Length);
            int columnCount = Math.Max(1, rows.Max(row => row.Length));
            double cellWidth = bounds.Width / columnCount;
            double cellHeight = bounds.Height / rowCount;
            var gridPen = new Pen(new SolidColorBrush(Color.FromRgb(140, 151, 165)), 1);
            Brush textBrush = ToBrush(element.TextColor, Brushes.Black);

            for (int row = 0; row < rowCount; row++)
            {
                for (int column = 0; column < columnCount; column++)
                {
                    Rect cell = new Rect(bounds.X + column * cellWidth, bounds.Y + row * cellHeight,
                        cellWidth, cellHeight);
                    drawing.DrawRectangle(Brushes.White, gridPen, cell);
                    string value = row < rows.Length && column < rows[row].Length ? rows[row][column] : string.Empty;
                    var text = new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal,
                            row == 0 ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                        Math.Max(1, element.FontSize), textBrush, 1);
                    text.MaxTextWidth = Math.Max(1, cell.Width - 4);
                    text.MaxTextHeight = Math.Max(1, cell.Height - 2);
                    text.Trimming = TextTrimming.CharacterEllipsis;
                    drawing.PushClip(new RectangleGeometry(cell));
                    drawing.DrawText(text, new Point(cell.X + 2, cell.Y + 1));
                    drawing.Pop();
                }
            }
        }

        private static void DrawLine(DrawingContext drawing, BoardElement element, Rect bounds)
        {
            double inset = Math.Min(2, Math.Min(bounds.Width, bounds.Height) * 0.08);
            Point start = new Point(bounds.X + inset, bounds.Bottom - inset);
            Point end = new Point(bounds.Right - inset, bounds.Y + inset);
            Brush color = ToBrush(element.FillColor, Brushes.DarkSlateGray);
            var pen = new Pen(color, element.StrokeThickness > 0 ? element.StrokeThickness : 3)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            drawing.DrawLine(pen, start, end);

            if (element.Type != BoardElementType.Arrow) return;
            Vector direction = end - start;
            double length = direction.Length;
            if (length < 0.001) return;
            direction.Normalize();
            double headLength = Math.Min(18, length * 0.35);
            double halfWidth = headLength * 0.48;
            Point basePoint = end - direction * headLength;
            Vector perpendicular = new Vector(-direction.Y, direction.X) * halfWidth;
            drawing.DrawLine(pen, basePoint + perpendicular, end);
            drawing.DrawLine(pen, end, basePoint - perpendicular);
        }

        private static void DrawStroke(DrawingContext drawing, BoardStroke stroke)
        {
            if (stroke.Points == null || stroke.Points.Count == 0) return;
            Brush color = ToBrush(stroke.Color, Brushes.Black);
            if (stroke.Points.Count == 1)
            {
                BoardStrokePoint point = stroke.Points[0];
                drawing.DrawEllipse(color, null, new Point(point.X, point.Y), stroke.Thickness / 2, stroke.Thickness / 2);
                return;
            }

            var geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                BoardStrokePoint first = stroke.Points[0];
                context.BeginFigure(new Point(first.X, first.Y), false, false);
                context.PolyLineTo(stroke.Points.Skip(1).Select(point => new Point(point.X, point.Y)).ToList(), true, false);
            }
            geometry.Freeze();
            var pen = new Pen(color, stroke.Thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            drawing.DrawGeometry(null, pen, geometry);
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
