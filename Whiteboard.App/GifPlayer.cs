using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Whiteboard.App
{
    // WIC exposes GIF frames as patches. Composite only the current frame and keep at most one restore buffer.
    internal sealed class GifPlayer : IDisposable
    {
        private readonly MemoryStream _source;
        private readonly GifBitmapDecoder _decoder;
        private readonly int _width, _height, _background;
        private readonly int[] _canvas;
        private int[] _patch, _restore, _filtered;
        private readonly Color? _keyColor;
        private readonly int _tolerance;
        private int _index, _remainingLoops, _delay, _disposal;
        private Int32Rect _area;
        public WriteableBitmap Image { get; }
        public bool Finished { get; private set; }
        public long Pixels => (long)_width * _height;

        public static GifPlayer Open(byte[] data, long pixelBudget, Color? key = null, int tolerance = 0)
        {
            var stream = new MemoryStream(data, false);
            try
            {
                var decoder = new GifBitmapDecoder(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
                if (decoder.Frames.Count < 2) { stream.Dispose(); return null; }
                var info = decoder.Metadata;
                int width = Read(info, "/logscrdesc/Width"), height = Read(info, "/logscrdesc/Height");
                if (width < 1 || height < 1 || (long)width * height > pixelBudget)
                    throw new InvalidDataException("动图的画面尺寸超过本页播放上限。");
                return new GifPlayer(stream, decoder, width, height, key, tolerance);
            }
            catch { stream.Dispose(); throw; }
        }

        private GifPlayer(MemoryStream source, GifBitmapDecoder decoder, int width, int height, Color? key, int tolerance)
        {
            _source = source;
            _keyColor = key;
            _tolerance = tolerance;
            _decoder = decoder;
            _width = width;
            _height = height;
            _canvas = new int[width * height];
            Image = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
            var info = decoder.Metadata;
            if (info.GetQuery("/appext/application") is byte[] app &&
                (Encoding.ASCII.GetString(app) == "NETSCAPE2.0" || Encoding.ASCII.GetString(app) == "ANIMEXTS1.0") &&
                info.GetQuery("/appext/data") is byte[] loops && loops.Length >= 4 && loops[0] == 3 && loops[1] == 1)
            {
                _remainingLoops = loops[2] | (loops[3] << 8);
                if (_remainingLoops == 0) _remainingLoops = -1;
            }
            var colors = decoder.Palette?.Colors;
            int background = Read(info, "/logscrdesc/BackgroundColorIndex");
            if (colors != null && background < colors.Count && Read(decoder.Frames[0].Metadata as BitmapMetadata, "/grctlext/TransparencyFlag") == 0)
            {
                var color = colors[background];
                _background = (255 << 24) | color.R << 16 | color.G << 8 | color.B;
            }
            ResetCanvas();
            DrawFrame();
        }

        private static int Read(BitmapMetadata metadata, string key) => Convert.ToInt32(metadata?.GetQuery(key));

        private void ResetCanvas()
        {
            if (_background == 0) Array.Clear(_canvas, 0, _canvas.Length);
            else for (int i = 0; i < _canvas.Length; i++) _canvas[i] = _background;
        }

        private void DrawFrame()
        {
            var frame = _decoder.Frames[_index];
            var meta = frame.Metadata as BitmapMetadata;
            _area = new Int32Rect(Read(meta, "/imgdesc/Left"), Read(meta, "/imgdesc/Top"), frame.PixelWidth, frame.PixelHeight);
            if (_area.X + _area.Width > _width || _area.Y + _area.Height > _height)
                throw new InvalidDataException("动图帧超出画面范围。");
            _disposal = Read(meta, "/grctlext/Disposal");
            int delay = Read(meta, "/grctlext/Delay");
            _delay += delay < 2 ? 100 : delay * 10;
            if (_disposal == 3)
            {
                if (_restore == null) _restore = new int[_canvas.Length];
                Array.Copy(_canvas, _restore, _canvas.Length);
            }
            int count = _area.Width * _area.Height;
            if (_patch == null || _patch.Length < count) _patch = new int[count];
            var rgba = new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);
            rgba.CopyPixels(_patch, _area.Width * 4, 0);
            for (int y = 0, i = 0; y < _area.Height; y++)
            {
                int offset = (y + _area.Y) * _width + _area.X;
                for (int x = 0; x < _area.Width; x++, i++)
                    if ((_patch[i] & 0xff000000) != 0) _canvas[offset + x] = _patch[i];
            }
            if (_keyColor.HasValue)
            {
                if (_filtered == null) _filtered = new int[_canvas.Length];
                Array.Copy(_canvas, _filtered, _canvas.Length);
                PictureView.RemoveColor(_filtered, _filtered.Length, _keyColor.Value, _tolerance);
            }
            Image.WritePixels(new Int32Rect(0, 0, _width, _height), _filtered ?? _canvas, _width * 4, 0);
        }

        public void Advance(int elapsedMs)
        {
            if (Finished) return;
            _delay -= elapsedMs;
            // Limit catch-up work after a busy dispatcher frame or a suspended computer.
            for (int n = 0; n < 4 && _delay <= 0; n++)
            {
                if (++_index == _decoder.Frames.Count)
                {
                    if (_remainingLoops == 0) { Finished = true; return; }
                    if (_remainingLoops > 0) _remainingLoops--;
                    _index = 0;
                    ResetCanvas();
                }
                else if (_disposal == 2)
                {
                    for (int y = _area.Y; y < _area.Y + _area.Height; y++)
                        for (int x = _area.X; x < _area.X + _area.Width; x++) _canvas[y * _width + x] = _background;
                }
                else if (_disposal == 3) Array.Copy(_restore, _canvas, _canvas.Length);
                DrawFrame();
            }
            if (_delay <= 0) _delay = 1;
        }

        public void Dispose() => _source.Dispose();
    }
}
