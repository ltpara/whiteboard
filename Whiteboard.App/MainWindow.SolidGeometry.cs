using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Recognition;
using SolidGeometry.Wpf;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;
using CoreKind = SolidGeometry.Core.Models.SolidGeometryKind;
using BoardSolidKind = Whiteboard.Core.Models.SolidGeometryKind;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private string _lastRecognizedSolidElementId;
        private IReadOnlyList<SketchStroke2D> _lastRecognizedRawStrokes;
        private List<BoardStroke> _lastRecognizedOriginalBoardStrokes;
        private UnifiedSketchRecognitionResult _lastUnifiedRecognitionResult;
        private OnnxSketchShapeClassifier _onnxSketchClassifier;
        private CancellationTokenSource _boxRecognizeCts;

        private OnnxSketchShapeClassifier GetOnnxSketchClassifier()
        {
            if (_onnxSketchClassifier == null)
                _onnxSketchClassifier = new OnnxSketchShapeClassifier();
            return _onnxSketchClassifier;
        }

        private void AddSolidGeometry_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            InsertSolidGeometryElement(BoardSolidKind.Cube, null, "插入立体几何");
        }

        private void OpenSolidGeometrySketchTool_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            OpenSolidGeometrySketchMode();
        }

        private void OpenSolidBoxRecognize_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            TeachingToolsPopup.IsOpen = false;
            OpenSolidBoxRecognizeMode();
        }

        private void TeachingSolidGeometry_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            OpenSolidGeometrySketchMode();
        }

        internal void OpenSolidBoxRecognizeMode()
        {
            if (_isPreviewMode || ActivePage == null) return;
            GetOnnxSketchClassifier().WarmUpInBackground();
            FinishCanvasInteraction();
            CloseSolidGeometrySketchMode();
            SelectOnly(null);
            UpdateElementSelectionVisuals();
            SolidCandidateBar.Hide();
            SolidBoxRecognizeOverlay.Reset();
            SolidBoxRecognizeOverlay.Visibility = Visibility.Visible;
        }

        internal void CloseSolidBoxRecognizeMode()
        {
            CancellationTokenSource cts = _boxRecognizeCts;
            _boxRecognizeCts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }
            SolidBoxRecognizeOverlay.Reset();
            SolidBoxRecognizeOverlay.Visibility = Visibility.Collapsed;
        }

        internal void OpenSolidGeometrySketchMode()
        {
            if (_isPreviewMode) return;
            FinishCanvasInteraction();
            CloseSolidBoxRecognizeMode();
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

        private async void SolidBoxRecognizeOverlay_BoxSelected(object sender, Rect overlayRect)
        {
            if (ActivePage == null) return;
            try
            {
                Rect canvasRect = MapControlRectToCanvas(SolidBoxRecognizeOverlay, overlayRect);
                await RecognizeBoxedStrokesOnCanvasAsync(canvasRect, useLocalAi: true, offloadToBackground: true);
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Box sketch recognition failed unexpectedly.", ex);
                SolidBoxRecognizeOverlay.SetBusy(false);
                SolidBoxRecognizeOverlay.SetStatus("图形识别出现异常，请重新框选重试", isWarning: true);
            }
        }

        private void SolidBoxRecognizeOverlay_ExitRequested(object sender, EventArgs e)
        {
            CloseSolidBoxRecognizeMode();
        }

        internal async Task<SolidRecognitionResult> RecognizeBoxedStrokesOnCanvasAsync(
            Rect canvasRect, bool useLocalAi = true, bool offloadToBackground = false)
        {
            BoardPage sourcePage = ActivePage;
            if (sourcePage == null) return new SolidRecognitionResult { IsRecognized = false };

            List<BoardStroke> matchedStrokes = FindBoardStrokesInRect(sourcePage.Strokes, canvasRect, margin: 6.0);
            if (matchedStrokes.Count == 0)
            {
                SolidBoxRecognizeOverlay.SetBusy(false);
                SolidBoxRecognizeOverlay.SetStatus("框选区域内未找到手绘笔迹，请先画好图形再框选", isWarning: true);
                return new SolidRecognitionResult { IsRecognized = false };
            }

            List<SketchStroke2D> sketchStrokes = matchedStrokes
                .Where(s => s?.Points != null && s.Points.Count >= 2)
                .Select(s => new SketchStroke2D(s.Points.Select(p => new Vec2(p.X, p.Y))))
                .ToList();

            if (sketchStrokes.Count == 0)
            {
                SolidBoxRecognizeOverlay.SetBusy(false);
                SolidBoxRecognizeOverlay.SetStatus("框选笔迹点数过少，请重新框选完整图形", isWarning: true);
                return new SolidRecognitionResult { IsRecognized = false };
            }

            CancellationTokenSource previousCts = _boxRecognizeCts;
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            _boxRecognizeCts = cts;
            if (previousCts != null)
            {
                try { previousCts.Cancel(); } catch { }
            }
            CancellationToken recognizeToken = cts.Token;

            SolidBoxRecognizeOverlay.SetBusy(true, $"正在识别框选的 {matchedStrokes.Count} 条笔迹...");

            UnifiedSketchRecognitionResult unified;
            bool isStillActive = false;
            bool timedOut = false;
            bool canceled = false;
            try
            {
                // Fast offline visual CNN inference via local ONNX Runtime (< 10ms, pre-warmed in background when opening box mode)
                OnnxSketchShapeClassifier classifier = GetOnnxSketchClassifier();
                if (offloadToBackground)
                {
                    unified = await Task.Run(() => classifier.Classify(sketchStrokes, recognizeToken), recognizeToken);
                }
                else
                {
                    unified = classifier.Classify(sketchStrokes, recognizeToken);
                }
            }
            catch (OperationCanceledException) when (recognizeToken.IsCancellationRequested)
            {
                timedOut = ReferenceEquals(_boxRecognizeCts, cts);
                canceled = !timedOut;
                unified = null;
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Box sketch ONNX classification failed.", ex);
                if (ReferenceEquals(_boxRecognizeCts, cts))
                {
                    SolidBoxRecognizeOverlay.SetBusy(false);
                    SolidBoxRecognizeOverlay.SetStatus("图形识别出现异常，请重新框选重试", isWarning: true);
                }
                return new SolidRecognitionResult { IsRecognized = false };
            }
            finally
            {
                isStillActive = ReferenceEquals(_boxRecognizeCts, cts);
                if (isStillActive)
                    _boxRecognizeCts = null;
                try { cts.Dispose(); } catch { }
            }

            if (timedOut || canceled)
            {
                if (timedOut && isStillActive)
                {
                    SolidBoxRecognizeOverlay.SetBusy(false);
                    SolidBoxRecognizeOverlay.SetStatus("识别超时，请重新框选重试", isWarning: true);
                }
                return new SolidRecognitionResult { IsRecognized = false };
            }

            if (!isStillActive)
                return new SolidRecognitionResult { IsRecognized = false };

            SolidBoxRecognizeOverlay.SetBusy(false);

            if (!ReferenceEquals(ActivePage, sourcePage))
            {
                CloseSolidBoxRecognizeMode();
                return new SolidRecognitionResult { IsRecognized = false };
            }

            if (!AreRecognitionSourcesCurrent(sourcePage, matchedStrokes, sketchStrokes))
            {
                SolidBoxRecognizeOverlay.SetStatus("\u8bc6\u522b\u671f\u95f4\u7b14\u8ff9\u5df2\u53d8\u66f4\uff0c\u8bf7\u91cd\u65b0\u6846\u9009\u3002", isWarning: true);
                return new SolidRecognitionResult { IsRecognized = false };
            }

            if (unified == null || !unified.IsRecognized || unified.Best == null)
            {
                SolidBoxRecognizeOverlay.SetStatus("未能识别为标准平面或立体图形，可补画几笔或扩大框选区域重试", isWarning: true);
                return new SolidRecognitionResult { IsRecognized = false };
            }

            BoardElement created = BuildElementFromUnifiedCandidate(unified.Best, unified, matchedStrokes, canvasRect);
            if (created == null)
            {
                SolidBoxRecognizeOverlay.SetStatus("未能生成对应图形，请重新框选重试", isWarning: true);
                return new SolidRecognitionResult { IsRecognized = false };
            }

            CloseSolidBoxRecognizeMode();
            SetActiveTool(BoardTool.Select);

            BoardPage page = sourcePage;
            List<BoardStroke> removedStrokes = matchedStrokes.ToList();
            if (!_history.Execute(new UndoableCommand($"AI 框选识别{unified.Best.DisplayName}",
                () =>
                {
                    foreach (BoardStroke s in removedStrokes) page.Strokes.Remove(s);
                    if (!page.Elements.Contains(created)) page.Elements.Add(created);
                },
                () =>
                {
                    page.Elements.Remove(created);
                    foreach (BoardStroke s in removedStrokes)
                    {
                        if (!page.Strokes.Contains(s)) page.Strokes.Add(s);
                    }
                })))
            {
                return new SolidRecognitionResult { IsRecognized = false };
            }

            SelectOnly(created.Id);
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();

            _lastRecognizedSolidElementId = created.Id;
            _lastRecognizedRawStrokes = null;
            _lastRecognizedOriginalBoardStrokes = removedStrokes;
            _lastUnifiedRecognitionResult = unified;

            var candidateItems = unified.Candidates
                .Select(c => (c.Key, c.DisplayName))
                .ToList();
            SolidCandidateBar.ShowUnified(unified.Best.DisplayName, unified.Best.Key, candidateItems);
            ResourceMessage($"已识别为：{unified.Best.DisplayName}");

            var compatResult = new SolidRecognitionResult
            {
                IsRecognized = unified.Best.Is3D,
                IsRejected2DPrimitive = !unified.Best.Is3D,
                BestKind = unified.Best.Is3D ? unified.Best.SolidKind : CoreKind.Cube,
                Confidence = unified.Best.Confidence,
                BoundingBox = unified.BoundingBox
            };
            foreach (UnifiedSketchCandidate c in unified.Candidates.Where(x => x.Is3D))
            {
                compatResult.Candidates.Add(new SolidRecognitionCandidate
                {
                    Kind = c.SolidKind,
                    Confidence = c.Confidence,
                    DisplayName = c.DisplayName
                });
            }
            return compatResult;
        }

        private static bool AreRecognitionSourcesCurrent(BoardPage page,
            IReadOnlyList<BoardStroke> sourceStrokes, IReadOnlyList<SketchStroke2D> capturedStrokes)
        {
            if (page?.Strokes == null || sourceStrokes == null || capturedStrokes == null)
                return false;
            foreach (BoardStroke stroke in sourceStrokes)
                if (stroke == null || !page.Strokes.Any(current => ReferenceEquals(current, stroke)))
                    return false;

            List<BoardStroke> currentDrawableStrokes = sourceStrokes
                .Where(stroke => stroke.Points != null && stroke.Points.Count >= 2)
                .ToList();
            if (currentDrawableStrokes.Count != capturedStrokes.Count) return false;
            for (int strokeIndex = 0; strokeIndex < currentDrawableStrokes.Count; strokeIndex++)
            {
                List<BoardStrokePoint> currentPoints = currentDrawableStrokes[strokeIndex].Points;
                List<Vec2> capturedPoints = capturedStrokes[strokeIndex]?.Points;
                if (capturedPoints == null || currentPoints.Count != capturedPoints.Count) return false;
                for (int pointIndex = 0; pointIndex < currentPoints.Count; pointIndex++)
                    if (currentPoints[pointIndex].X != capturedPoints[pointIndex].X ||
                        currentPoints[pointIndex].Y != capturedPoints[pointIndex].Y)
                        return false;
            }
            return true;
        }

        private BoardElement BuildElementFromUnifiedCandidate(
            UnifiedSketchCandidate candidate,
            UnifiedSketchRecognitionResult context,
            List<BoardStroke> sourceStrokes,
            Rect fallbackCanvasRect)
        {
            if (candidate == null) return null;
            if (candidate.Is3D)
            {
                Rect strokeBounds = context != null && context.BoundingBox.Width > 10 && context.BoundingBox.Height > 10
                    ? new Rect(context.BoundingBox.X, context.BoundingBox.Y, context.BoundingBox.Width, context.BoundingBox.Height)
                    : fallbackCanvasRect;
                double width = Math.Max(BoardSolidGeometry.MinimumWidth, Math.Min(_document.CanvasWidth - 24, Math.Max(strokeBounds.Width + 110, 380)));
                double height = Math.Max(BoardSolidGeometry.MinimumHeight, Math.Min(_document.CanvasHeight - 24, Math.Max(strokeBounds.Height + 110, 350)));
                double left = Math.Max(8, Math.Min(_document.CanvasWidth - width - 8, strokeBounds.Left + (strokeBounds.Width - width) * 0.5));
                double top = Math.Max(8, Math.Min(_document.CanvasHeight - height - 8, strokeBounds.Top + (strokeBounds.Height - height) * 0.5));

                BoardElement element = BoardElement.CreateSolidGeometry(left, top);
                element.Width = width;
                element.Height = height;
                element.SolidGeometry = BoardSolidGeometry.FromCoreState(SolidGeometryState.CreateDefault(candidate.SolidKind));
                return element;
            }

            var plane2D = new PlaneShape2DResult
            {
                IsRecognized = true,
                Kind = candidate.PlaneKind,
                Confidence = candidate.Confidence,
                DisplayName = candidate.DisplayName,
                BoundingBox = context != null && context.BoundingBox.Width > 1
                    ? context.BoundingBox
                    : new Rect2D(fallbackCanvasRect.X, fallbackCanvasRect.Y, fallbackCanvasRect.Width, fallbackCanvasRect.Height),
                LineStart = context != null ? context.LineStart : new Vec2(fallbackCanvasRect.Left, fallbackCanvasRect.Top),
                LineEnd = context != null ? context.LineEnd : new Vec2(fallbackCanvasRect.Right, fallbackCanvasRect.Bottom)
            };
            return CreateStandard2DElementFromRecognition(plane2D, sourceStrokes);
        }

        private void SolidCandidateBar_UnifiedCandidateSelected(object sender, string newKey)
        {
            BoardElement existing = FindElement(_lastRecognizedSolidElementId);
            if (existing == null || ActivePage == null) return;
            if (!OnnxSketchShapeClassifier.TryBuildCandidateFromKey(newKey, 1.0, out UnifiedSketchCandidate target)) return;

            // Fast in-place switch when both existing and target are 3D solids
            if (existing.Type == BoardElementType.SolidGeometry && existing.SolidGeometry != null && target.Is3D)
            {
                SolidCandidateBar_CandidateSelected(sender, target.SolidKind);
                return;
            }

            // Cross-type switch (2D <-> 3D or 2D <-> 2D) in a single undoable command!
            Rect fallbackRect = new Rect(existing.Left, existing.Top, existing.Width, existing.Height);
            BoardElement replacement = BuildElementFromUnifiedCandidate(
                target, _lastUnifiedRecognitionResult, _lastRecognizedOriginalBoardStrokes, fallbackRect);
            if (replacement == null) return;

            BoardPage page = ActivePage;
            int idx = page.Elements.IndexOf(existing);
            if (idx < 0) return;

            _history.Execute(new UndoableCommand($"切换识别图形为{target.DisplayName}",
                () =>
                {
                    page.Elements.Remove(existing);
                    page.Elements.Insert(Math.Min(idx, page.Elements.Count), replacement);
                },
                () =>
                {
                    page.Elements.Remove(replacement);
                    page.Elements.Insert(Math.Min(idx, page.Elements.Count), existing);
                }));

            _lastRecognizedSolidElementId = replacement.Id;
            SelectOnly(replacement.Id);
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
        }

        private BoardElement CreateStandard2DElementFromRecognition(PlaneShape2DResult plane2D, List<BoardStroke> sourceStrokes)
        {
            if (plane2D == null || !plane2D.IsRecognized) return null;
            double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
            double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
            string strokeColor = sourceStrokes?.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s?.Color))?.Color ?? "#FF2563EB";

            Rect2D b = plane2D.BoundingBox;
            double w = Math.Max(36, Math.Min(canvasW - 16, b.Width));
            double h = Math.Max(36, Math.Min(canvasH - 16, b.Height));
            double cx = b.X + b.Width * 0.5;
            double cy = b.Y + b.Height * 0.5;

            if (plane2D.Kind == PlaneShape2DKind.Line)
            {
                double minX = Math.Min(plane2D.LineStart.X, plane2D.LineEnd.X);
                double minY = Math.Min(plane2D.LineStart.Y, plane2D.LineEnd.Y);
                double lw = Math.Max(20, Math.Abs(plane2D.LineEnd.X - plane2D.LineStart.X));
                double lh = Math.Max(20, Math.Abs(plane2D.LineEnd.Y - plane2D.LineStart.Y));
                double lx = Math.Max(4, Math.Min(canvasW - lw - 4, minX));
                double ly = Math.Max(4, Math.Min(canvasH - lh - 4, minY));
                BoardElement line = BoardElement.CreateShape(BoardElementType.Line, lx, ly);
                line.Width = lw;
                line.Height = lh;
                line.LineStartX = Math.Max(0, Math.Min(1, (plane2D.LineStart.X - minX) / lw));
                line.LineStartY = Math.Max(0, Math.Min(1, (plane2D.LineStart.Y - minY) / lh));
                line.LineEndX = Math.Max(0, Math.Min(1, (plane2D.LineEnd.X - minX) / lw));
                line.LineEndY = Math.Max(0, Math.Min(1, (plane2D.LineEnd.Y - minY) / lh));
                line.FillColor = strokeColor;
                line.StrokeThickness = 3;
                return line;
            }

            bool forceSquare = plane2D.Kind == PlaneShape2DKind.Circle ||
                plane2D.Kind == PlaneShape2DKind.Square ||
                plane2D.Kind == PlaneShape2DKind.Pentagon ||
                plane2D.Kind == PlaneShape2DKind.Hexagon;
            if (forceSquare)
            {
                double side = Math.Max(48, Math.Min(Math.Min(canvasW - 16, canvasH - 16), (w + h) * 0.5));
                w = side;
                h = side;
            }

            double left = Math.Max(4, Math.Min(canvasW - w - 4, cx - w * 0.5));
            double top = Math.Max(4, Math.Min(canvasH - h - 4, cy - h * 0.5));

            BoardElement el;
            switch (plane2D.Kind)
            {
                case PlaneShape2DKind.Circle:
                case PlaneShape2DKind.Ellipse:
                    el = BoardElement.CreateShape(BoardElementType.Ellipse, left, top);
                    break;
                case PlaneShape2DKind.Square:
                case PlaneShape2DKind.Rectangle:
                    el = BoardElement.CreateShape(BoardElementType.Rectangle, left, top);
                    break;
                case PlaneShape2DKind.Triangle:
                    el = BoardElement.CreateVector(new VectorShape { Kind = VectorKind.Triangle }, left, top);
                    break;
                case PlaneShape2DKind.Diamond:
                    el = BoardElement.CreateVector(new VectorShape { Kind = VectorKind.Diamond }, left, top);
                    break;
                case PlaneShape2DKind.Parallelogram:
                    el = BoardElement.CreateVector(new VectorShape { Kind = VectorKind.Parallelogram }, left, top);
                    break;
                case PlaneShape2DKind.Trapezoid:
                    el = BoardElement.CreateVector(new VectorShape { Kind = VectorKind.Trapezoid }, left, top);
                    break;
                case PlaneShape2DKind.Pentagon:
                    el = BoardElement.CreateVector(new VectorShape { Kind = VectorKind.RegularPolygon, Sides = 5 }, left, top);
                    break;
                case PlaneShape2DKind.Hexagon:
                    el = BoardElement.CreateVector(new VectorShape { Kind = VectorKind.RegularPolygon, Sides = 6 }, left, top);
                    break;
                default:
                    return null;
            }

            el.Width = w;
            el.Height = h;
            el.FillColor = "#6693C5FD";
            el.StrokeThickness = 2.5;
            return el;
        }

        private static List<BoardStroke> FindBoardStrokesInRect(IEnumerable<BoardStroke> strokes, Rect rect, double margin)
        {
            var result = new List<BoardStroke>();
            if (strokes == null || rect.IsEmpty) return result;
            Rect expanded = new Rect(rect.X - margin, rect.Y - margin, rect.Width + margin * 2, rect.Height + margin * 2);
            foreach (BoardStroke stroke in strokes)
            {
                if (stroke?.Points == null || stroke.Points.Count == 0) continue;
                bool touches = false;
                for (int i = 0; i < stroke.Points.Count; i++)
                {
                    Point p = new Point(stroke.Points[i].X, stroke.Points[i].Y);
                    if (expanded.Contains(p))
                    {
                        touches = true;
                        break;
                    }
                    if (i > 0)
                    {
                        Point prev = new Point(stroke.Points[i - 1].X, stroke.Points[i - 1].Y);
                        Rect segBox = new Rect(prev, p);
                        if (expanded.IntersectsWith(segBox))
                        {
                            touches = true;
                            break;
                        }
                    }
                }
                if (touches) result.Add(stroke);
            }
            return result;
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
            _lastRecognizedOriginalBoardStrokes = null;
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
            InsertSolidGeometryElement((BoardSolidKind)(int)kind, null, "插入立体几何");
        }

        private void SolidSketchOverlay_ExitRequested(object sender, EventArgs e)
        {
            CloseSolidGeometrySketchMode();
        }

        private void SolidCandidateBar_CandidateSelected(object sender, CoreKind newKind)
        {
            BoardElement element = FindElement(_lastRecognizedSolidElementId);
            if (element?.Type != BoardElementType.SolidGeometry || element.SolidGeometry == null) return;
            var targetKind = (BoardSolidKind)(int)newKind;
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
            List<BoardStroke> originalBoardStrokes = _lastRecognizedOriginalBoardStrokes;
            _lastRecognizedSolidElementId = null;
            _lastRecognizedRawStrokes = null;
            _lastRecognizedOriginalBoardStrokes = null;
            if (element == null) return;

            BoardPage page = ActivePage;
            int index = page.Elements.IndexOf(element);
            if (index < 0) return;

            List<BoardStroke> inkStrokes = originalBoardStrokes != null && originalBoardStrokes.Count > 0
                ? originalBoardStrokes
                : (rawStrokes != null && rawStrokes.Count > 0 ? BuildBoardStrokesFromOverlay(rawStrokes) : null);
            if (inkStrokes == null || inkStrokes.Count == 0) return;

            _history.Execute(new UndoableCommand("还原为手绘笔迹",
                () =>
                {
                    page.Elements.Remove(element);
                    foreach (BoardStroke stroke in inkStrokes)
                    {
                        if (!page.Strokes.Contains(stroke)) page.Strokes.Add(stroke);
                    }
                },
                () =>
                {
                    foreach (BoardStroke stroke in inkStrokes) page.Strokes.Remove(stroke);
                    page.Elements.Insert(Math.Min(index, page.Elements.Count), element);
                }));
        }

        private void InsertSolidGeometryElement(BoardSolidKind kind, Rect? customBounds, string operationName)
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

        private Rect MapOverlayRectToCanvas(Rect overlayRect) =>
            MapControlRectToCanvas(SolidSketchOverlay, overlayRect);

        private Rect MapControlRectToCanvas(FrameworkElement overlay, Rect overlayRect)
        {
            try
            {
                if (overlay != null && overlay.IsLoaded && BoardCanvas.IsLoaded)
                {
                    Point topLeft = overlay.TranslatePoint(new Point(overlayRect.Left, overlayRect.Top), BoardCanvas);
                    Point bottomRight = overlay.TranslatePoint(new Point(overlayRect.Right, overlayRect.Bottom), BoardCanvas);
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

        private void SolidGeometry_BringToFrontRequested(object sender, EventArgs e)
        {
            if (_isPreviewMode) return;
            string elementId = (sender as SolidGeometryControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element == null) return;
            SelectOnly(element.Id);
            MoveLayerToFront_Click(this, new RoutedEventArgs());
        }

        private void SolidGeometry_CloneRequested(object sender, EventArgs e)
        {
            if (_isPreviewMode || ActivePage == null) return;
            string elementId = (sender as SolidGeometryControl)?.Tag as string;
            BoardElement source = FindElement(elementId);
            if (source == null) return;

            BoardElement clone = CloneElement(source, Guid.NewGuid().ToString("N"));
            double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
            double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
            clone.Left = Math.Max(0, Math.Min(canvasW - clone.Width, source.Left + 24));
            clone.Top = Math.Max(0, Math.Min(canvasH - clone.Height, source.Top + 24));
            AddElement(clone, "克隆立体几何");
        }

        private void SolidGeometry_DeleteRequested(object sender, EventArgs e)
        {
            if (_isPreviewMode) return;
            string elementId = (sender as SolidGeometryControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element == null) return;
            SelectOnly(element.Id);
            DeleteSelectedElement();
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
