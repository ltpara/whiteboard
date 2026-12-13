using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    // Geometry, hit testing, thumbnails and standalone export use the same measured tree.
    internal sealed class MindMapView : FrameworkElement
    {
        private readonly BoardMindMap _map;
        private readonly Func<string, BitmapSource> _image;
        private readonly Dictionary<string, FormattedText> _labels = new Dictionary<string, FormattedText>();
        private readonly Dictionary<string, Rect> _bounds = new Dictionary<string, Rect>();
        private readonly Brush _accent, _tint;
        private static readonly string[] Accents = { "#2458AB", "#08715F", "#7844AF", "#A34617" };
        private static readonly string[] Tints = { "#E4EEFF", "#DAF5EA", "#F0E6FF", "#FFE9D4" };
        private const double MarginSize = 14;
        internal string SelectedId;
        internal string DropTarget;
        internal MindDrop DropPosition;
        internal Size NaturalSize { get; private set; }
        internal IEnumerable<string> VisibleIds => _bounds.Keys;
        private bool Down => _map.Layout == MindLayout.Down;
        private bool Leftwards => _map.Layout == MindLayout.Left;

        internal MindMapView(BoardElement item, Func<string, BitmapSource> image, double scale = 1, HashSet<string> visible = null)
        {
            Width = item.Width * scale;
            Height = item.Height * scale;
            _map = item.MindMap;
            _image = image;
            _accent = RichTextAdapter.Brush(Accents[_map.Theme]);
            _tint = RichTextAdapter.Brush(Tints[_map.Theme]);
            ArrangeTree(visible ?? _map.InitiallyVisible());
        }

        internal void ArrangeTree(HashSet<string> visible)
        {
            _labels.Clear();
            _bounds.Clear();
            var sizes = new Dictionary<string, Size>();
            var spans = new Dictionary<string, double>();
            var levels = new double[BoardMindMap.MaximumLevels];
            var children = _map.Nodes.Where(n => n.ParentId != null && visible.Contains(n.Id)).ToLookup(n => n.ParentId);
            double MeasureBranch(MindNode node, int depth)
            {
                var face = new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal,
                    depth == 0 ? FontWeights.Bold : FontWeights.Medium, FontStretches.Normal);
                var text = new FormattedText(node.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    face, depth == 0 ? 21 : 18, depth == 0 ? Brushes.White : Brushes.MidnightBlue, 1);
                text.MaxTextWidth = Math.Max(100, Math.Min(240, Math.Ceiling(text.WidthIncludingTrailingWhitespace) + 2));
                text.TextAlignment = TextAlignment.Center;
                _labels.Add(node.Id, text);
                var size = new Size(text.MaxTextWidth + (node.PictureId == null ? 32 : 88), Math.Max(node.PictureId == null ? 52 : 68, Math.Ceiling(text.Height) + 24));
                sizes.Add(node.Id, size);
                levels[depth] = Math.Max(levels[depth], Down ? size.Height : size.Width);
                double total = 0;
                foreach (var child in children[node.Id]) total += MeasureBranch(child, depth + 1) + 22;
                return spans[node.Id] = Math.Max(Down ? size.Width : size.Height, total - 22);
            }
            double breadth = MeasureBranch(_map.Root, 0);
            double length = levels.Where(v => v > 0).Sum(v => v + 56) - 56;
            NaturalSize = new Size((Down ? breadth : length) + 2 * MarginSize, (Down ? length : breadth) + 2 * MarginSize);
            void Place(MindNode node, int depth, double along, double center)
            {
                Size size = sizes[node.Id];
                double axis = along + levels[depth] / 2;
                if (Leftwards) axis = length - axis;
                _bounds.Add(node.Id, new Rect(MarginSize + (Down ? center : axis) - size.Width / 2,
                    MarginSize + (Down ? axis : center) - size.Height / 2, size.Width, size.Height));
                double next = center - (children[node.Id].Sum(c => spans[c.Id] + 22) - 22) / 2;
                foreach (var child in children[node.Id])
                {
                    Place(child, depth + 1, along + levels[depth] + 56, next + spans[child.Id] / 2);
                    next += spans[child.Id] + 22;
                }
            }
            Place(_map.Root, 0, 0, breadth / 2);
            InvalidateVisual();
        }

        private Matrix Fit(Rect area)
        {
            double scale = Math.Min(area.Width / NaturalSize.Width, area.Height / NaturalSize.Height);
            return new Matrix(scale, 0, 0, scale, area.X + (area.Width - NaturalSize.Width * scale) / 2,
                area.Y + (area.Height - NaturalSize.Height * scale) / 2);
        }

        internal Rect NodeBounds(string id) => Rect.Transform(_bounds[id], Fit(new Rect(0, 0, Width, Height)));
        internal string HitNode(Point point) => VisibleIds.FirstOrDefault(id => NodeBounds(id).Contains(point));
        internal MindDrop DropAt(string id, Point point)
        {
            if (_map.Root.Id == id) return MindDrop.Child;
            var r = NodeBounds(id);
            double fraction = Down ? (point.X - r.Left) / r.Width : (point.Y - r.Top) / r.Height;
            return fraction < .25 ? MindDrop.Before : fraction > .75 ? MindDrop.After : MindDrop.Child;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var area = new Rect(RenderSize);
            dc.DrawRectangle(Brushes.Transparent, null, area);
            Draw(dc, area, true);
        }

        private Point Port(Rect r, bool exit) => Down ? new Point(r.X + r.Width / 2, exit ? r.Bottom : r.Top)
            : new Point(exit != Leftwards ? r.Right : r.Left, r.Y + r.Height / 2);

        internal void Draw(DrawingContext dc, Rect area, bool editing = false)
        {
            if (area.Width <= 0 || area.Height <= 0) return;
            dc.PushTransform(new MatrixTransform(Fit(area)));
            var connector = new Pen(_accent, 2.5);
            foreach (var node in _map.Nodes)
            {
                if (node.ParentId == null || !_bounds.TryGetValue(node.Id, out Rect r)) continue;
                var from = Port(_bounds[node.ParentId], true);
                var to = Port(r, false);
                var path = new StreamGeometry();
                using (var ctx = path.Open())
                {
                    ctx.BeginFigure(from, false, false);
                    var middle = from + (to - from) * .5;
                    ctx.BezierTo(Down ? new Point(from.X, middle.Y) : new Point(middle.X, from.Y),
                        Down ? new Point(to.X, middle.Y) : new Point(middle.X, to.Y), to, true, false);
                }
                dc.DrawGeometry(null, connector, path);
            }
            foreach (var node in _map.Nodes)
            {
                if (!_bounds.TryGetValue(node.Id, out Rect r)) continue;
                dc.DrawRoundedRectangle(node.ParentId == null ? _accent : _tint, new Pen(_accent, 1.5), r, 12, 12);
                if (node.PictureId != null)
                {
                    var image = _image(node.PictureId);
                    if (image != null)
                    {
                        double ratio = 48d / Math.Max(image.PixelWidth, image.PixelHeight);
                        var size = new Size(image.PixelWidth * ratio, image.PixelHeight * ratio);
                        dc.DrawImage(image, new Rect(new Point(r.Left + 38 - size.Width / 2, r.Top + (r.Height - size.Height) / 2), size));
                    }
                }
                var text = _labels[node.Id];
                dc.DrawText(text, new Point(r.X + (node.PictureId == null ? 16 : 72), r.Y + (r.Height - text.Height) / 2));
                if (_map.Children(node.Id).Any(child => !_bounds.ContainsKey(child.Id)))
                {
                    var p = Port(r, true);
                    dc.DrawEllipse(Brushes.White, connector, p, 9, 9);
                    dc.DrawLine(connector, new Point(p.X - 5, p.Y), new Point(p.X + 5, p.Y));
                    dc.DrawLine(connector, new Point(p.X, p.Y - 5), new Point(p.X, p.Y + 5));
                }
                if (!editing) continue;
                if (node.Id == SelectedId) dc.DrawRoundedRectangle(null, new Pen(Brushes.DodgerBlue, 3), Rect.Inflate(r, 4, 4), 15, 15);
                if (node.Id != DropTarget) continue;
                var marker = new Pen(Brushes.DarkOrange, 5);
                if (DropPosition == MindDrop.Child) dc.DrawRoundedRectangle(null, marker, r, 12, 12);
                else if (Down)
                {
                    double x = DropPosition == MindDrop.Before ? r.Left - 6 : r.Right + 6;
                    dc.DrawLine(marker, new Point(x, r.Top), new Point(x, r.Bottom));
                }
                else
                {
                    double y = DropPosition == MindDrop.Before ? r.Top - 6 : r.Bottom + 6;
                    dc.DrawLine(marker, new Point(r.Left, y), new Point(r.Right, y));
                }
            }
            dc.Pop();
        }

        internal BitmapSource Export()
        {
            double zoom = Math.Min(2, Math.Min(8192 / Math.Max(NaturalSize.Width, NaturalSize.Height),
                Math.Sqrt(20000000 / (NaturalSize.Width * NaturalSize.Height))));
            int w = (int)Math.Ceiling(NaturalSize.Width * zoom), h = (int)Math.Ceiling(NaturalSize.Height * zoom);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var bounds = new Rect(0, 0, w, h);
                dc.DrawRectangle(Brushes.White, null, bounds);
                Draw(dc, bounds);
            }
            var result = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            result.Render(visual);
            result.Freeze();
            return result;
        }
    }
}
