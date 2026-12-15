using System;
using System.Windows;
using System.Windows.Media;
using SolidGeometry.Core.Models;
using SolidGeometry.Wpf;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class SolidGeometryView
    {
        public static void Draw(DrawingContext drawing, BoardSolidGeometry geometry, Rect bounds)
        {
            if (drawing == null || geometry == null || bounds.Width <= 2 || bounds.Height <= 2) return;
            SolidGeometryState state = geometry.ToCoreState();

            if (state.ShowThreeViews && bounds.Width >= 240)
            {
                double sideWidth = Math.Min(172.0, bounds.Width * 0.42);
                double gap = 6.0;
                var mainRect = new Rect(bounds.X, bounds.Y, Math.Max(40, bounds.Width - sideWidth - gap), bounds.Height);
                var viewsRect = new Rect(mainRect.Right + gap, bounds.Y + 4, sideWidth, Math.Max(40, bounds.Height - 8));
                SolidGeometryRenderer.Draw(drawing, state, mainRect, includeInteractiveHandles: false);
                SolidGeometryRenderer.DrawThreeViews(drawing, state, viewsRect);
            }
            else
            {
                SolidGeometryRenderer.Draw(drawing, state, bounds, includeInteractiveHandles: false);
            }
        }
    }

    internal sealed class SolidGeometryThumbnailView : FrameworkElement
    {
        private readonly BoardSolidGeometry _geometry;

        public SolidGeometryThumbnailView(BoardSolidGeometry geometry, double width = BoardSolidGeometry.DrawingWidth,
            double height = BoardSolidGeometry.DefaultElementHeight)
        {
            _geometry = (geometry ?? new BoardSolidGeometry()).Clone();
            Width = Math.Max(BoardSolidGeometry.MinimumWidth, width);
            Height = Math.Max(BoardSolidGeometry.MinimumHeight, height);
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            SolidGeometryView.Draw(drawingContext, _geometry, new Rect(0, 0, Width, Height));
        }
    }
}
