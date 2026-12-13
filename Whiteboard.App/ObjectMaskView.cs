using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    // Keep the wipe-animation clip on the outer host and the eraser geometry on its child.
    internal sealed class ObjectMaskView : Grid
    {
        public FrameworkElement Content { get; }
        private readonly Rectangle _indicator;

        public ObjectMaskView(FrameworkElement visual, BoardElement element)
        {
            Width = element.Width;
            Height = element.Height;
            Background = Brushes.Transparent;
            Content = visual;
            Content.Width = Content.Height = double.NaN;
            Children.Add(Content);
            _indicator = Placeholder(double.NaN, double.NaN, 0);
            Children.Add(_indicator);
            Reveal(null);
        }

        internal static Rectangle Placeholder(double width, double height, double rotation) => new Rectangle
        {
            Width = width, Height = height, Stroke = Brushes.LightGray, StrokeDashArray = new DoubleCollection { 5, 4 },
            RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(rotation), IsHitTestVisible = false
        };

        public void Reveal(Geometry geometry)
        {
            Content.Clip = geometry ?? Geometry.Empty;
            _indicator.Visibility = geometry == null ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
