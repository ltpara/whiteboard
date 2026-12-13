using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private readonly List<RulerOverlayControl> _rulerOverlays = new List<RulerOverlayControl>();
        private RulerOverlayControl _lineGestureSnapRuler;
        private int _lineGestureSnapEdge = -1;
        private RulerOverlayControl _strokeGestureSnapRuler;
        private int _strokeGestureSnapEdge = -1;

        private void AddStraightRuler_Click(object sender, RoutedEventArgs e) => AddRulerOverlay(false);
        private void AddTriangleRuler_Click(object sender, RoutedEventArgs e) => AddRulerOverlay(true);

        private void AddRulerOverlay(bool triangle)
        {
            if (_isPreviewMode || _document == null) return;
            SubjectToolsPopup.IsOpen = false;
            if (_activeTool != BoardTool.Select) SetActiveTool(BoardTool.Select);
            SelectOnly(null);
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
            var ruler = new RulerOverlayControl(BoardCanvas, triangle);
            double left = Math.Max(0, (_document.CanvasWidth - ruler.Width) / 2);
            double top = Math.Max(0, (_document.CanvasHeight - ruler.Height) / 2);
            Canvas.SetLeft(ruler, left);
            Canvas.SetTop(ruler, top);
            ruler.Tag = Guid.NewGuid().ToString("N");
            ruler.SetInteractive(_activeTool == BoardTool.Select);
            ruler.CloseRequested += Ruler_CloseRequested;
            _rulerOverlays.Add(ruler);
            BoardCanvas.Children.Add(ruler);
            Panel.SetZIndex(ruler, int.MaxValue);
        }

        private void Ruler_CloseRequested(object sender, EventArgs e)
        {
            var ruler = sender as RulerOverlayControl;
            if (ruler == null) return;
            _rulerOverlays.Remove(ruler);
            BoardCanvas.Children.Remove(ruler);
            if (_lineGestureSnapRuler == ruler) _lineGestureSnapRuler = null;
            if (_strokeGestureSnapRuler == ruler) _strokeGestureSnapRuler = null;
        }

        private void UpdateRulerInteractionMode(BoardTool tool)
        {
            foreach (RulerOverlayControl ruler in _rulerOverlays)
                ruler.SetInteractive(tool == BoardTool.Select && !_isPreviewMode);
            UpdateInstrumentInteractionMode(tool);
        }

        private bool TrySnapToRuler(Point point, double tolerance, out RulerOverlayControl ruler,
            out int edgeIndex, out Point snapped)
        {
            double bestDistance = double.PositiveInfinity;
            ruler = null;
            edgeIndex = -1;
            snapped = point;
            foreach (RulerOverlayControl candidate in _rulerOverlays.ToArray())
            {
                if (candidate.Visibility != Visibility.Visible || !BoardCanvas.Children.Contains(candidate)) continue;
                if (!candidate.TryProjectNearestEdge(point, tolerance, out int candidateEdge, out Point candidatePoint)) continue;
                double distance = (candidatePoint - point).Length;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                ruler = candidate;
                edgeIndex = candidateEdge;
                snapped = candidatePoint;
            }
            return ruler != null;
        }

        private Point SnapToGestureRuler(Point point, RulerOverlayControl ruler, int edgeIndex)
        {
            return ruler == null ? point : ruler.ProjectToEdge(edgeIndex, point);
        }
    }
}
