using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    // The image frame remains independent of the cropped pixels, so resizing never rewrites the asset.
    internal sealed class PictureView : Image
    {
        private readonly PictureSettings _settings;
        private readonly double _scale;

        public PictureView(BitmapSource source, PictureSettings settings, double scale = 1)
        {
            _settings = settings;
            _scale = scale;
            Stretch = Stretch.Fill;
            Source = KeyColor(source, settings);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (Source is BitmapSource bitmap) Draw(dc, bitmap, _settings, new Rect(RenderSize), _scale);
        }

        internal static Rect Fit(Size source, Rect frame)
        {
            double scale = Math.Min(frame.Width / source.Width, frame.Height / source.Height);
            double w = scale * source.Width, h = scale * source.Height;
            return new Rect(frame.X + (frame.Width - w) / 2, frame.Y + (frame.Height - h) / 2, w, h);
        }

        internal static Rect Crop(BitmapSource source, PictureSettings settings)
        {
            double w = source.PixelWidth, h = source.PixelHeight;
            if (settings == null) return new Rect(0, 0, w, h);
            var area = new Rect(w * settings.X, h * settings.Y, w * settings.Width, h * settings.Height);
            if (!settings.Circle) return area;
            double side = Math.Min(area.Width, area.Height);
            return new Rect(area.X + (area.Width - side) / 2, area.Y + (area.Height - side) / 2, side, side);
        }

        // All surfaces use this drawing path, including home thumbnails and the exported PNG.
        internal static void Draw(DrawingContext dc, BitmapSource source, PictureSettings settings, Rect frame, double scale = 1)
        {
            if (source == null || frame.Width <= 0 || frame.Height <= 0) return;
            var crop = Crop(source, settings);
            var bounds = Fit(crop.Size, frame);
            if (settings == null) { dc.DrawImage(source, bounds); return; }
            double radius = Math.Min(Math.Min(bounds.Width, bounds.Height) / 2, settings.CornerRadius * scale);
            Geometry Outline(Rect rect, double r) => settings.Circle ? (Geometry)new EllipseGeometry(rect) :
                new RectangleGeometry(rect, Math.Max(0, r), Math.Max(0, r));
            var shape = Outline(bounds, radius);
            var image = new ImageBrush(source) { ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                Viewbox = new Rect(crop.X / source.PixelWidth, crop.Y / source.PixelHeight,
                    crop.Width / source.PixelWidth, crop.Height / source.PixelHeight), Stretch = Stretch.Fill };
            if (settings.FlipX || settings.FlipY)
                image.RelativeTransform = new ScaleTransform(settings.FlipX ? -1 : 1, settings.FlipY ? -1 : 1, .5, .5);
            double border = Math.Min(settings.BorderWidth * scale, Math.Min(bounds.Width, bounds.Height) / 2);
            var drawing = new DrawingGroup();
            using (var part = drawing.Open())
            {
                part.DrawGeometry(image, null, shape);
                if (border > 0)
                {
                    var inset = Rect.Inflate(bounds, -border / 2, -border / 2);
                    var pen = new Pen(new SolidColorBrush(Parse(settings.BorderColor)), border);
                    part.DrawGeometry(null, pen, Outline(inset, radius - border / 2));
                }
            }
            if (settings.Shadow)
            {
                var shadow = new SolidColorBrush(Color.FromArgb(12, 15, 30, 50));
                for (int i = 6; i >= 0; i--)
                {
                    var rect = Rect.Inflate(bounds, i * scale, i * scale);
                    rect.Offset(3 * scale, 5 * scale);
                    dc.DrawGeometry(shadow, null, Outline(rect, radius + i * scale));
                }
            }
            dc.DrawDrawing(drawing);
            if (settings.Reflection)
            {
                double top = bounds.Bottom + 3 * scale;
                dc.PushClip(new RectangleGeometry(new Rect(bounds.Left, top, bounds.Width, bounds.Height * .4)));
                dc.PushOpacityMask(new LinearGradientBrush(Color.FromArgb(105, 255, 255, 255), Colors.Transparent,
                    new Point(bounds.Left, top), new Point(bounds.Left, top + bounds.Height * .4)) { MappingMode = BrushMappingMode.Absolute });
                dc.PushTransform(new MatrixTransform(1, 0, 0, -1, 0, top + bounds.Bottom));
                dc.DrawDrawing(drawing);
                dc.Pop(); dc.Pop(); dc.Pop();
            }
        }

        internal static Color Parse(string rgb) => (Color)ColorConverter.ConvertFromString(rgb);

        // Cache only the most recent color key for a frozen image. Changing a slider must not retain a copy per value.
        private sealed class FilterCache
        {
            public string Color;
            public int Tolerance;
            public WeakReference<BitmapSource> Result;
        }
        private static readonly ConditionalWeakTable<BitmapSource, FilterCache> Filters = new ConditionalWeakTable<BitmapSource, FilterCache>();

        internal static BitmapSource KeyColor(BitmapSource source, PictureSettings settings)
        {
            if (source == null || settings?.TransparentColor == null) return source;
            var cache = Filters.GetOrCreateValue(source);
            if (source.IsFrozen && cache.Color == settings.TransparentColor && cache.Tolerance == settings.Tolerance &&
                cache.Result != null && cache.Result.TryGetTarget(out var cached)) return cached;
            int w = source.PixelWidth, h = source.PixelHeight;
            if ((long)w * h > 25000000) throw new InvalidOperationException("图片超过 2500 万像素。");
            var pixels = new int[w * h];
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            bgra.CopyPixels(pixels, w * 4, 0);
            RemoveColor(pixels, pixels.Length, Parse(settings.TransparentColor), settings.Tolerance);
            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
            result.Freeze();
            cache.Color = settings.TransparentColor;
            cache.Tolerance = settings.Tolerance;
            cache.Result = new WeakReference<BitmapSource>(result);
            return result;
        }

        internal static void RemoveColor(int[] pixels, int count, Color color, int tolerance)
        {
            for (int i = 0; i < count; i++)
            {
                int value = pixels[i];
                if (Math.Abs((value & 255) - color.B) <= tolerance && Math.Abs(((value >> 8) & 255) - color.G) <= tolerance &&
                    Math.Abs(((value >> 16) & 255) - color.R) <= tolerance) pixels[i] = 0;
            }
        }
    }
}
