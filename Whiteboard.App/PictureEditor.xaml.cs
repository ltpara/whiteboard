using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal partial class PictureEditor : Window
    {
        private readonly BitmapSource _source, _preview;
        private readonly Size _frame;
        private bool _ready, _picking;
        private Point _anchor;
        internal PictureSettings Draft { get; }

        internal PictureEditor(BoardElement element, BitmapSource source)
        {
            InitializeComponent();
            _frame = new Size(Math.Max(1, element.Width), Math.Max(1, element.Height));
            _source = source;
            Original.Source = source;
            // Limit the pixel work while adjusting the color key. Apply always uses the full resolution.
            double scale = Math.Min(1, 1000d / Math.Max(source.PixelWidth, source.PixelHeight));
            if (scale < 1)
            {
                _preview = new TransformedBitmap(source, new ScaleTransform(scale, scale));
                _preview.Freeze();
            }
            else _preview = source;
            Draft = element.Picture?.Clone() ?? new PictureSettings();
            CircleMode.IsChecked = Draft.Circle;
            Thickness.Value = Draft.BorderWidth;
            Radius.Value = Draft.CornerRadius;
            Shadow.IsChecked = Draft.Shadow;
            Reflection.IsChecked = Draft.Reflection;
            Tolerance.Value = Draft.Tolerance;
            _ready = true;
            Refresh();
        }

        private void Refresh()
        {
            if (!_ready) return;
            Hint.Text = _picking ? "点击上方原图中要去除的颜色" : "在原图上拖动框选。重新拖动可调整范围。";
            Sample.Content = _picking ? "取消取色" : "从图取色";
            BorderSwatch.Background = new SolidColorBrush(PictureView.Parse(Draft.BorderColor));
            BorderLabel.Text = "边框  " + Draft.BorderWidth + " px";
            Radius.IsEnabled = !Draft.Circle;
            RadiusLabel.Text = Draft.Circle ? "圆形裁剪不使用圆角" : "圆角  " + Draft.CornerRadius + " px";
            bool keyed = Draft.TransparentColor != null;
            KeySwatch.Background = keyed ? new SolidColorBrush(PictureView.Parse(Draft.TransparentColor)) : Brushes.Transparent;
            ResetKey.IsEnabled = Tolerance.IsEnabled = keyed;
            ToleranceLabel.Text = keyed ? Draft.TransparentColor + "   容差 " + Draft.Tolerance : "未取色";
            var crop = PictureView.Crop(_source, Draft);
            double sx = CropArea.ActualWidth / _source.PixelWidth, sy = CropArea.ActualHeight / _source.PixelHeight;
            var rect = new Rect(crop.X * sx, crop.Y * sy, crop.Width * sx, crop.Height * sy);
            Outline.Data = Draft.Circle ? (Geometry)new EllipseGeometry(rect) : new RectangleGeometry(rect);
            Shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(CropArea.RenderSize)), Outline.Data);
            RefreshPreview();
        }

        private void RefreshPreview()
        {
            if (!_ready || PreviewArea.ActualWidth < 2 || PreviewArea.ActualHeight < 2) return;
            double extra = Draft.Shadow ? 14 : 0;
            double scale = Math.Min(PreviewArea.ActualWidth / (_frame.Width + 2 * extra),
                PreviewArea.ActualHeight / (_frame.Height * (Draft.Reflection ? 1.4 : 1) + 2 * extra + 4));
            PreviewHost.Margin = new Thickness(0, 0, 0, Draft.Reflection ? _frame.Height * .4 * scale : 0);
            PreviewHost.Width = _frame.Width * scale;
            PreviewHost.Height = _frame.Height * scale;
            PreviewHost.Child = new PictureView(_preview, Draft, scale);
        }

        private void PreviewArea_SizeChanged(object sender, SizeChangedEventArgs e) => RefreshPreview();
        private void CropArea_SizeChanged(object sender, SizeChangedEventArgs e) => Refresh();
        private void SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => SettingsChanged(sender, e);
        private void SettingsChanged(object sender, RoutedEventArgs e)
        {
            if (!_ready) return;
            Draft.Circle = CircleMode.IsChecked == true;
            Draft.BorderWidth = Thickness.Value;
            Draft.CornerRadius = Radius.Value;
            Draft.Shadow = Shadow.IsChecked == true;
            Draft.Reflection = Reflection.IsChecked == true;
            Draft.Tolerance = (int)Tolerance.Value;
            Refresh();
        }

        private Point Relative(MouseEventArgs e)
        {
            var p = e.GetPosition(CropArea);
            return new Point(Math.Min(1, Math.Max(0, p.X / CropArea.ActualWidth)), Math.Min(1, Math.Max(0, p.Y / CropArea.ActualHeight)));
        }

        private void StartDrag(object sender, MouseButtonEventArgs e)
        {
            _anchor = Relative(e);
            if (_picking) Pick(_anchor);
            else CropArea.CaptureMouse();
            e.Handled = true;
        }
        private void Drag(object sender, MouseEventArgs e)
        {
            if (CropArea.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) SelectArea(_anchor, Relative(e));
        }
        private void EndDrag(object sender, MouseButtonEventArgs e)
        {
            if (!CropArea.IsMouseCaptured) return;
            CropArea.ReleaseMouseCapture();
            SelectArea(_anchor, Relative(e));
        }

        internal void SelectArea(Point start, Point end)
        {
            var area = Rect.Intersect(new Rect(start, end), new Rect(0, 0, 1, 1));
            if (area.IsEmpty || area.Width * _source.PixelWidth < .999999 || area.Height * _source.PixelHeight < .999999) return;
            Draft.X = area.X; Draft.Y = area.Y; Draft.Width = area.Width; Draft.Height = area.Height;
            Refresh();
        }

        internal void Pick(Point point)
        {
            int x = Math.Max(0, Math.Min(_source.PixelWidth - 1, (int)(point.X * _source.PixelWidth)));
            int y = Math.Max(0, Math.Min(_source.PixelHeight - 1, (int)(point.Y * _source.PixelHeight)));
            var pixel = new byte[4];
            new FormatConvertedBitmap(_source, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
            if (pixel[3] != 0) Draft.TransparentColor = $"#{pixel[2]:X2}{pixel[1]:X2}{pixel[0]:X2}";
            _picking = false;
            Refresh();
        }

        private void ResetCrop_Click(object sender, RoutedEventArgs e)
        {
            RectangleMode.IsChecked = true;
            Draft.Circle = false;
            Draft.X = Draft.Y = 0; Draft.Width = Draft.Height = 1;
            Refresh();
        }
        private void Sample_Click(object sender, RoutedEventArgs e) { _picking = !_picking; Refresh(); }
        private void ResetKey_Click(object sender, RoutedEventArgs e) { Draft.TransparentColor = null; _picking = false; Refresh(); }
        private void BorderColor_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = System.Drawing.ColorTranslator.FromHtml(Draft.BorderColor) })
            {
                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                var color = dialog.Color;
                Draft.BorderColor = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
                if (Thickness.Value == 0) Thickness.Value = 2;
                Refresh();
            }
        }
        private void Apply_Click(object sender, RoutedEventArgs e) { Draft.Validate(); DialogResult = true; }
    }
}
