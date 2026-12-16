using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;
using SolidGeometry.Core.Recognition;
using SolidGeometry.Wpf;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;
using CoreKind = SolidGeometry.Core.Models.SolidGeometryKind;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private string _lastRecognizedSolidElementId;
        private IReadOnlyList<SketchStroke2D> _lastRecognizedRawStrokes;

        private void AddSolidGeometry_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            InsertSolidGeometryElement(SolidGeometryKind.Cube, null, "插入立体几何");
        }

        private void OpenSolidGeometrySketchTool_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            OpenSolidGeometrySketchMode();
        }

        private void TeachingSolidGeometry_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            OpenSolidGeometrySketchMode();
        }

        internal void OpenSolidGeometrySketchMode()
        {
            if (_isPreviewMode) return;
            FinishCanvasInteraction();
            SelectOnly(null);
            UpdateElementSelectionVisuals();
            SolidCandidateBar.Hide();
            SolidSketchOverlay.ClearStrokes();
            SolidSketchOverlay.Visibility = Visibility.Visible;
        }

        internal void CloseSolidGeometrySketchMode()
        {
            SolidSketchOverlay.ClearStrokes();
            SolidSketchOverlay.Visibility = Visibility.Collapsed;
            SolidCandidateBar.Hide();
        }

        private void SolidSketchOverlay_SketchRecognized(object sender, SolidSketchRecognizedEventArgs e)
        {
            if (e?.RecognizedState == null) return;
            Rect canvasRect = MapOverlayRectToCanvas(e.SuggestedBounds);
            double width = Math.Max(BoardSolidGeometry.MinimumWidth, Math.Min(_document.CanvasWidth - 24, Math.Max(canvasRect.Width + 96, 360)));
            double height = Math.Max(BoardSolidGeometry.MinimumHeight, Math.Min(_document.CanvasHeight - 24, Math.Max(canvasRect.Height + 110, 340)));
            double left = Math.Max(8, Math.Min(_document.CanvasWidth - width - 8, canvasRect.Left + (canvasRect.Width - width) * 0.5));
            double top = Math.Max(8, Math.Min(_document.CanvasHeight - height - 8, canvasRect.Top + (canvasRect.Height - height) * 0.5));

            BoardElement element = BoardElement.CreateSolidGeometry(left, top);
            element.Width = width;
            element.Height = height;
            element.SolidGeometry = BoardSolidGeometry.FromCoreState(e.RecognizedState);

            SolidSketchOverlay.Visibility = Visibility.Collapsed;
            SetActiveTool(BoardTool.Select);
            AddElement(element, "手绘识别立体几何");
            if (!ActivePage.Elements.Contains(element)) return;

            _lastRecognizedSolidElementId = element.Id;
            _lastRecognizedRawStrokes = e.OriginalStrokes;
            SolidCandidateBar.Show(e.RecognizedState.Kind, e.Candidates);
        }

        private void SolidSketchOverlay_SketchFallbackRequested(object sender, SolidSketchFallbackEventArgs e)
        {
            if (e?.OriginalStrokes == null || e.OriginalStrokes.Count == 0) return;
            CommitRawSketchStrokesAsInk(e.OriginalStrokes, "保留手绘笔迹");
        }

        private void SolidSketchOverlay_InsertPresetRequested(object sender, CoreKind kind)
        {
            SolidSketchOverlay.ClearStrokes();
            SolidSketchOverlay.Visibility = Visibility.Collapsed;
            InsertSolidGeometryElement((SolidGeometryKind)(int)kind, null, "插入立体几何");
        }

        private void SolidSketchOverlay_ExitRequested(object sender, EventArgs e)
        {
            CloseSolidGeometrySketchMode();
        }

        private void SolidCandidateBar_CandidateSelected(object sender, CoreKind newKind)
        {
            BoardElement element = FindElement(_lastRecognizedSolidElementId);
            if (element?.Type != BoardElementType.SolidGeometry || element.SolidGeometry == null) return;
            var targetKind = (SolidGeometryKind)(int)newKind;
            if (element.SolidGeometry.Kind == targetKind) return;

            BoardSolidGeometry previous = element.SolidGeometry.Clone();
            BoardSolidGeometry next = element.SolidGeometry.Clone();
            next.SetKind(targetKind);
            BoardPage page = ActivePage;
            string elementId = element.Id;
            _history.Execute(new UndoableCommand("切换识别立体形状",
                () => SetSolidGeometryState(page, elementId, next),
                () => SetSolidGeometryState(page, elementId, previous)));
        }

        private void SolidCandidateBar_RevertToInkRequested(object sender, EventArgs e)
        {
            BoardElement element = FindElement(_lastRecognizedSolidElementId);
            IReadOnlyList<SketchStroke2D> rawStrokes = _lastRecognizedRawStrokes;
            _lastRecognizedSolidElementId = null;
            _lastRecognizedRawStrokes = null;
            if (element == null || rawStrokes == null || rawStrokes.Count == 0) return;

            BoardPage page = ActivePage;
            int index = page.Elements.IndexOf(element);
            if (index < 0) return;

            List<BoardStroke> inkStrokes = BuildBoardStrokesFromOverlay(rawStrokes);
            _history.Execute(new UndoableCommand("还原为手绘笔迹",
                () =>
                {
                    page.Elements.Remove(element);
                    foreach (BoardStroke stroke in inkStrokes) page.Strokes.Add(stroke);
                },
                () =>
                {
                    foreach (BoardStroke stroke in inkStrokes) page.Strokes.Remove(stroke);
                    page.Elements.Insert(Math.Min(index, page.Elements.Count), element);
                }));
        }

        private void InsertSolidGeometryElement(SolidGeometryKind kind, Rect? customBounds, string operationName)
        {
            double width = customBounds?.Width ?? BoardSolidGeometry.DrawingWidth;
            double height = customBounds?.Height ?? BoardSolidGeometry.DefaultElementHeight;
            double left = customBounds?.Left ?? Math.Max(0, (_document.CanvasWidth - width) / 2);
            double top = customBounds?.Top ?? Math.Max(0, (_document.CanvasHeight - height) / 2);

            BoardElement element = BoardElement.CreateSolidGeometry(left, top);
            element.Width = Math.Max(BoardSolidGeometry.MinimumWidth, width);
            element.Height = Math.Max(BoardSolidGeometry.MinimumHeight, height);
            element.SolidGeometry.SetKind(kind);
            SetActiveTool(BoardTool.Select);
            AddElement(element, operationName);
        }

        private Rect MapOverlayRectToCanvas(Rect overlayRect)
        {
            try
            {
                if (SolidSketchOverlay.IsLoaded && BoardCanvas.IsLoaded)
                {
                    Point topLeft = SolidSketchOverlay.TranslatePoint(new Point(overlayRect.Left, overlayRect.Top), BoardCanvas);
                    Point bottomRight = SolidSketchOverlay.TranslatePoint(new Point(overlayRect.Right, overlayRect.Bottom), BoardCanvas);
                    double x = Math.Min(topLeft.X, bottomRight.X);
                    double y = Math.Min(topLeft.Y, bottomRight.Y);
                    double w = Math.Abs(bottomRight.X - topLeft.X);
                    double h = Math.Abs(bottomRight.Y - topLeft.Y);
                    if (w > 10 && h > 10) return new Rect(x, y, w, h);
                }
            }
            catch
            {
                // Fallback when running in headless test windows without layout trees
            }
            return overlayRect;
        }

        private List<BoardStroke> BuildBoardStrokesFromOverlay(IReadOnlyList<SketchStroke2D> rawStrokes)
        {
            var result = new List<BoardStroke>();
            bool canTranslate = SolidSketchOverlay.IsLoaded && BoardCanvas.IsLoaded;
            foreach (SketchStroke2D raw in rawStrokes)
            {
                if (raw?.Points == null || raw.Points.Count < 2) continue;
                var stroke = new BoardStroke
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Color = "#FF2563EB",
                    Thickness = 3.0,
                    Points = raw.Points.Select(pt =>
                    {
                        Point p = canTranslate
                            ? SolidSketchOverlay.TranslatePoint(new Point(pt.X, pt.Y), BoardCanvas)
                            : new Point(pt.X, pt.Y);
                        return new BoardStrokePoint
                        {
                            X = Math.Max(0, Math.Min(_document.CanvasWidth, p.X)),
                            Y = Math.Max(0, Math.Min(_document.CanvasHeight, p.Y)),
                            Pressure = 0.5
                        };
                    }).ToList()
                };
                result.Add(stroke);
            }
            return result;
        }

        private void CommitRawSketchStrokesAsInk(IReadOnlyList<SketchStroke2D> rawStrokes, string operationName)
        {
            List<BoardStroke> inkStrokes = BuildBoardStrokesFromOverlay(rawStrokes);
            if (inkStrokes.Count == 0) return;
            BoardPage page = ActivePage;
            _history.Execute(new UndoableCommand(operationName,
                () => { foreach (BoardStroke s in inkStrokes) page.Strokes.Add(s); },
                () => { foreach (BoardStroke s in inkStrokes) page.Strokes.Remove(s); }));
        }

        private void SolidGeometry_RotationStarted(object sender, SolidGeometryChangedEventArgs e)
        {
            string elementId = (sender as SolidGeometryControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element?.Type != BoardElementType.SolidGeometry) return;
            if (!_selectedElementIds.Contains(element.Id)) SelectOnly(element.Id);
            else _selectedElementId = element.Id;
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
        }

        private void SolidGeometry_PreviewChanged(object sender, SolidGeometryChangedEventArgs e)
        {
            string elementId = (sender as SolidGeometryControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element?.Type != BoardElementType.SolidGeometry || e?.Current == null) return;
            element.SolidGeometry = e.Current.Clone();
            _pagePreviewKeys.Remove(ActivePage.Id);
            if (!_isTeachingMode)
            {
                _isDirty = true;
                _editRevision++;
                UpdateHeader();
            }
        }

        private void SolidGeometry_Committed(object sender, SolidGeometryChangedEventArgs e)
        {
            string elementId = (sender as SolidGeometryControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element?.Type != BoardElementType.SolidGeometry || e?.Previous == null || e.Current == null) return;
            BoardPage page = ActivePage;
            _history.Execute(new UndoableCommand(e.Operation ?? "编辑立体几何",
                () => SetSolidGeometryState(page, elementId, e.Current),
                () => SetSolidGeometryState(page, elementId, e.Previous)));
        }

        private static void SetSolidGeometryState(BoardPage page, string elementId, BoardSolidGeometry state)
        {
            BoardElement element = page.Elements.Find(item => item.Id == elementId);
            if (element?.Type == BoardElementType.SolidGeometry)
                element.SolidGeometry = state.Clone();
        }

        private void SolidGeometry_SnapshotRequested(object sender, SolidGeometrySnapshotEventArgs e)
        {
            if (e?.Snapshot == null || _isPreviewMode) return;
            string elementId = (sender as SolidGeometryControl)?.Tag as string;
            BoardElement sourceElement = FindElement(elementId);
            InsertSolidGeometrySnapshotToBoard(sourceElement, e.Snapshot, e.SuggestedTitle);
        }

        internal BoardElement InsertSolidGeometrySnapshotToBoard(
            BoardElement sourceElement, BitmapSource snapshot, string suggestedTitle)
        {
            if (ActivePage == null || snapshot == null) return null;
            try
            {
                string cleanName = string.IsNullOrWhiteSpace(suggestedTitle) ? "立体几何定格" : suggestedTitle.Trim();
                BoardAsset asset = PngAsset(snapshot, cleanName + ".png");

                double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
                double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
                double maxW = canvasW * 0.46;
                double maxH = canvasH * 0.62;
                double scale = Math.Min(1.0, Math.Min(maxW / Math.Max(1, snapshot.PixelWidth), maxH / Math.Max(1, snapshot.PixelHeight)));
                double w = Math.Max(180, Math.Round(snapshot.PixelWidth * scale));
                double h = Math.Max(140, Math.Round(snapshot.PixelHeight * scale));

                double left;
                double top;
                if (sourceElement != null)
                {
                    left = sourceElement.Left + sourceElement.Width + 18;
                    if (left + w > canvasW - 12)
                        left = Math.Max(12, sourceElement.Left - w - 18);
                    if (left < 12 || left + w > canvasW - 12)
                        left = Math.Max(12, (canvasW - w) * 0.5 + 24);
                    top = Math.Max(12, Math.Min(canvasH - h - 12, sourceElement.Top + 14));
                }
                else
                {
                    left = Math.Max(12, (canvasW - w) * 0.5);
                    top = Math.Max(12, (canvasH - h) * 0.5);
                }

                BoardElement imageElement = BoardElement.CreateImage(asset.Id, left, top, w, h);
                AddImageElement(asset, imageElement, DecodeImage(asset.Data));
                return ActivePage.Elements.FirstOrDefault(item => item.Id == imageElement.Id);
            }
            catch (Exception error)
            {
                ApplicationLog.Error("Failed to insert solid geometry snapshot to whiteboard.", error);
                ResourceMessage("无法定格立体几何贴图到白板：" + error.Message);
                return null;
            }
        }
    }
}
