using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal partial class PathEditor : Window
    {
        private readonly List<Point> _vertices = new List<Point>();
        private readonly VectorKind _kind;
        private List<Point> _previous;
        internal VectorShape Result { get; private set; }
        internal Rect Bounds { get; private set; }
        private bool Free => _kind == VectorKind.FreeCurve;

        internal PathEditor(VectorKind kind, string title)
        {
            InitializeComponent();
            _kind = kind;
            Title = title;
            Undo.Content = Free ? "撤回重画" : "撤回顶点";
            Hint.Text = Free ? "按住并拖动绘制一条曲线。重新绘制会替换上一条。" : kind == VectorKind.Polygon ?
                "依次点击至少三个顶点，自动连接首尾。可撤回上一个顶点。" : "依次点击各个转折点，至少需要两个点。";
            Outline.Fill = kind == VectorKind.Polygon ? new SolidColorBrush(Color.FromArgb(80, 95, 170, 240)) : null;
            Draw();
        }

        private void Begin(object sender, MouseButtonEventArgs e)
        {
            if (Free)
            {
                _previous = _vertices.ToList();
                _vertices.Clear();
                Surface.CaptureMouse();
            }
            Append(e.GetPosition(Surface));
            e.Handled = true;
        }
        private void Update(object sender, MouseEventArgs e)
        {
            if (Surface.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) Append(e.GetPosition(Surface));
        }
        private void Finish(object sender, MouseButtonEventArgs e)
        {
            if (!Surface.IsMouseCaptured) return;
            Append(e.GetPosition(Surface));
            Surface.ReleaseMouseCapture();
        }
        private void Resized(object sender, SizeChangedEventArgs e)
        {
            if (e.PreviousSize.Width <= 0 || e.PreviousSize.Height <= 0) return;
            var scale = new ScaleTransform(e.NewSize.Width / e.PreviousSize.Width, e.NewSize.Height / e.PreviousSize.Height);
            for (int i = 0; i < _vertices.Count; i++) _vertices[i] = scale.Transform(_vertices[i]);
            if (_previous != null) _previous = _previous.Select(p => scale.Transform(p)).ToList();
            Draw();
        }
        internal void Append(Point point)
        {
            point.X = Math.Max(0, Math.Min(Surface.ActualWidth, point.X));
            point.Y = Math.Max(0, Math.Min(Surface.ActualHeight, point.Y));
            if (_vertices.Count >= 2048 || (_vertices.Count > 0 && (point - _vertices.Last()).LengthSquared < 4)) return;
            _vertices.Add(point);
            Draw();
        }
        private void Draw()
        {
            Undo.IsEnabled = Free ? _previous != null : _vertices.Count > 0;
            var dots = new GeometryGroup();
            if (!Free || _vertices.Count == 1)
                foreach (var p in _vertices) dots.Children.Add(new EllipseGeometry(p, 3.5, 3.5));
            Nodes.Data = dots;
            Outline.Data = null;
            Apply.IsEnabled = false;
            Result = null;
            if (_vertices.Count < 2) return;
            var bounds = Rect.Empty;
            foreach (var p in _vertices) bounds.Union(p);
            bounds.Width = Math.Max(1, bounds.Width);
            bounds.Height = Math.Max(1, bounds.Height);
            Bounds = bounds;
            var candidate = new VectorShape { Kind = _kind, Points = _vertices.Select(p => new MotionPoint
                { X = (p.X - bounds.X) / bounds.Width, Y = (p.Y - bounds.Y) / bounds.Height }).ToList() };
            Outline.Data = VectorView.Build(candidate, bounds);
            if (_kind == VectorKind.Polygon && (_vertices.Count < 3 || Outline.Data.GetArea() < 4)) return;
            Result = candidate;
            Apply.IsEnabled = true;
        }
        private void Undo_Click(object sender, RoutedEventArgs e)
        {
            if (Free && _previous != null) { _vertices.Clear(); _vertices.AddRange(_previous); _previous = null; }
            else if (_vertices.Count > 0) _vertices.RemoveAt(_vertices.Count - 1);
            Draw();
        }
        private void Clear_Click(object sender, RoutedEventArgs e) { _vertices.Clear(); _previous = null; Draw(); }
        private void Apply_Click(object sender, RoutedEventArgs e) { if (Result != null) DialogResult = true; }
    }
}
