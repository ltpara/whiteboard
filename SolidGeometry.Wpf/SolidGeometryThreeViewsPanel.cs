using System.Windows;
using System.Windows.Media;
using SolidGeometry.Core.Models;

namespace SolidGeometry.Wpf
{
    /// <summary>
    /// Standalone GB/T three-view orthographic projection panel (Front, Left, Top views).
    /// </summary>
    public sealed class SolidGeometryThreeViewsPanel : FrameworkElement
    {
        private SolidGeometryState _state;

        public SolidGeometryThreeViewsPanel(SolidGeometryState state = null)
        {
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            SnapsToDevicePixels = true;
            MinWidth = 148;
            MinHeight = 148;
        }

        public void SetState(SolidGeometryState state)
        {
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            SolidGeometryRenderer.DrawThreeViews(drawingContext, _state, new Rect(0, 0, ActualWidth, ActualHeight));
        }
    }
}
