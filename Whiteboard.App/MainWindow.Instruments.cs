using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private readonly List<ProtractorOverlayControl> _protractors = new List<ProtractorOverlayControl>();
        private readonly List<CompassOverlayControl> _compasses = new List<CompassOverlayControl>();

        private void AddProtractor_Click(object sender, RoutedEventArgs e) => AddProtractorOverlay();
        private void AddCompass_Click(object sender, RoutedEventArgs e) => AddCompassOverlay();

        private void AddProtractorOverlay()
        {
            if (_isPreviewMode || _document == null) return;
            SubjectToolsPopup.IsOpen = false;
            PrepareMathOverlay();
            var protractor = new ProtractorOverlayControl(BoardCanvas);
            Canvas.SetLeft(protractor, Math.Max(0, (_document.CanvasWidth - protractor.Width) / 2));
            Canvas.SetTop(protractor, Math.Max(0, (_document.CanvasHeight - protractor.Height) / 2));
            protractor.CloseRequested += Protractor_CloseRequested;
            _protractors.Add(protractor);
            BoardCanvas.Children.Add(protractor);
            Panel.SetZIndex(protractor, int.MaxValue);
            protractor.SetInteractive(_activeTool == BoardTool.Select);
        }

        private void AddCompassOverlay()
        {
            if (_isPreviewMode || _document == null) return;
            SubjectToolsPopup.IsOpen = false;
            PrepareMathOverlay();
            var compass = new CompassOverlayControl(BoardCanvas);
            Canvas.SetLeft(compass, Math.Max(0, _document.CanvasWidth - compass.Width - 24));
            Canvas.SetTop(compass, Math.Max(0, _document.CanvasHeight - compass.Height - 24));
            compass.CloseRequested += Compass_CloseRequested;
            compass.CircleRequested += Compass_CircleRequested;
            compass.ArcRequested += Compass_ArcRequested;
            _compasses.Add(compass);
            BoardCanvas.Children.Add(compass);
            Panel.SetZIndex(compass, int.MaxValue);
            compass.SetInteractive(_activeTool == BoardTool.Select);
        }

        private void PrepareMathOverlay()
        {
            if (_activeTool != BoardTool.Select) SetActiveTool(BoardTool.Select);
            SelectOnly(null);
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
        }

        private void UpdateInstrumentInteractionMode(BoardTool tool)
        {
            bool enabled = tool == BoardTool.Select && !_isPreviewMode;
            foreach (ProtractorOverlayControl protractor in _protractors) protractor.SetInteractive(enabled);
            foreach (CompassOverlayControl compass in _compasses) compass.SetInteractive(enabled);
        }

        private void RenderMathInstrumentOverlays()
        {
            bool enabled = _activeTool == BoardTool.Select && !_isPreviewMode;
            foreach (ProtractorOverlayControl protractor in _protractors.ToArray())
            {
                protractor.SetInteractive(enabled);
                protractor.Visibility = _isPreviewMode ? Visibility.Collapsed : Visibility.Visible;
                BoardCanvas.Children.Add(protractor);
                Panel.SetZIndex(protractor, int.MaxValue);
            }
            foreach (CompassOverlayControl compass in _compasses.ToArray())
            {
                compass.SetInteractive(enabled);
                compass.Visibility = _isPreviewMode ? Visibility.Collapsed : Visibility.Visible;
                BoardCanvas.Children.Add(compass);
                Panel.SetZIndex(compass, int.MaxValue);
            }
        }

        private void Protractor_CloseRequested(object sender, EventArgs e)
        {
            if (!(sender is ProtractorOverlayControl item)) return;
            _protractors.Remove(item);
            BoardCanvas.Children.Remove(item);
        }

        private void Compass_CloseRequested(object sender, EventArgs e)
        {
            if (!(sender is CompassOverlayControl item)) return;
            _compasses.Remove(item);
            BoardCanvas.Children.Remove(item);
        }

        private void Compass_CircleRequested(object sender, CompassCircleEventArgs e)
        {
            if (e == null || _isPreviewMode || _document == null) return;
            double diameter = e.Radius * 2;
            var circle = BoardElement.CreateShape(BoardElementType.Ellipse,
                e.Center.X - e.Radius, e.Center.Y - e.Radius);
            circle.Width = diameter;
            circle.Height = diameter;
            circle.FillColor = "#00FFFFFF";
            circle.Appearance = new ShapeAppearance { Outline = _activePenColor, Thickness = _activeLineThickness };
            AddMathInstrumentElement(circle, "圆规画圆");
        }

        private void Compass_ArcRequested(object sender, CompassArcEventArgs e)
        {
            if (e == null || _isPreviewMode || _document == null) return;
            double sweep = e.SweepDegrees;
            if (Math.Abs(sweep) < 2 || Math.Abs(sweep) > 358) return;
            int segments = Math.Max(3, Math.Min(180, (int)Math.Ceiling(Math.Abs(sweep) / 3)));
            var absolutePoints = new List<Point>(segments + 1);
            for (int index = 0; index <= segments; index++)
            {
                double angle = (e.StartDegrees + sweep * index / segments) * Math.PI / 180;
                absolutePoints.Add(new Point(e.Center.X + e.Radius * Math.Cos(angle),
                    e.Center.Y + e.Radius * Math.Sin(angle)));
            }
            double left = absolutePoints.Min(point => point.X);
            double right = absolutePoints.Max(point => point.X);
            double top = absolutePoints.Min(point => point.Y);
            double bottom = absolutePoints.Max(point => point.Y);
            double width = Math.Max(1, right - left);
            double height = Math.Max(1, bottom - top);
            var path = new VectorShape { Kind = VectorKind.FreeCurve, Points = absolutePoints.Select(point => new MotionPoint
            {
                X = Math.Max(0, Math.Min(1, (point.X - left) / width)),
                Y = Math.Max(0, Math.Min(1, (point.Y - top) / height))
            }).ToList() };
            BoardElement arc = BoardElement.CreateVector(path, left, top);
            arc.Width = width;
            arc.Height = height;
            arc.FillColor = _activePenColor;
            arc.StrokeThickness = _activeLineThickness;
            AddMathInstrumentElement(arc, "圆规画弧");
        }

        private void AddMathInstrumentElement(BoardElement element, string commandName)
        {
            BoardPage page = ActivePage;
            _history.Execute(new UndoableCommand(commandName,
                () => page.Elements.Add(element),
                () => page.Elements.RemoveAll(item => item.Id == element.Id)));
            SelectOnly(element.Id);
        }
    }
}
