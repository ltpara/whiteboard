using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;

namespace SolidGeometry.Wpf
{
    /// <summary>
    /// Standalone 2D true-scale extracted cross-section inspection card ("截面取出").
    /// </summary>
    public sealed class SolidGeometrySectionCard : Grid
    {
        private readonly SectionCanvas _canvas;

        public SolidGeometrySectionCard()
        {
            MinWidth = 152;
            MinHeight = 148;
            _canvas = new SectionCanvas();
            Children.Add(_canvas);

            var closeButton = new Button
            {
                Content = "×",
                Width = 22,
                Height = 22,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 4, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(Color.FromRgb(120, 68, 18)),
                FontWeight = FontWeights.Bold,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = "关闭取出截面卡片"
            };
            closeButton.Click += (s, e) => CloseRequested?.Invoke(this, EventArgs.Empty);
            Children.Add(closeButton);
        }

        public event EventHandler CloseRequested;

        public void SetSection(CrossSectionResult section, string sectionColorHex)
        {
            _canvas.Update(section, sectionColorHex);
        }

        private sealed class SectionCanvas : FrameworkElement
        {
            private CrossSectionResult _section;
            private string _colorHex = SolidGeometryState.DefaultSectionColorHex;

            public void Update(CrossSectionResult section, string colorHex)
            {
                _section = section;
                _colorHex = colorHex ?? SolidGeometryState.DefaultSectionColorHex;
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext drawingContext)
            {
                SolidGeometryRenderer.DrawExtractedSection2D(drawingContext, _section, _colorHex,
                    new Rect(0, 0, ActualWidth, ActualHeight));
            }
        }
    }
}
