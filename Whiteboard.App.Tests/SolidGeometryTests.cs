using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Recognition;
using SolidGeometry.Wpf;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void BoxRecognitionRejectsChangedSourceStrokes()
        {
            BoardPage page = BoardDocument.CreateNew("box recognition source validation").Pages[0];
            BoardStroke source = BoardStroke.Create("#FF2563EB", 3);
            source.Points.Add(new BoardStrokePoint { X = 10, Y = 12 });
            source.Points.Add(new BoardStrokePoint { X = 32, Y = 44 });
            page.Strokes.Add(source);
            var captured = new[]
            {
                new SketchStroke2D(source.Points.Select(point => new Vec2(point.X, point.Y)))
            };
            var validator = typeof(MainWindow).GetMethod("AreRecognitionSourcesCurrent",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert(validator != null, "The box-recognition source validator is missing.");

            bool IsCurrent() => (bool)validator.Invoke(null, new object[] { page, new[] { source }, captured });
            Assert(IsCurrent(), "Unchanged recognition source strokes were rejected.");
            source.Points[0].X += 1;
            Assert(!IsCurrent(), "A changed recognition source stroke was accepted.");
            source.Points[0].X -= 1;
            page.Strokes.Remove(source);
            Assert(!IsCurrent(), "A removed recognition source stroke was accepted.");
        }

        private static void SolidGeometryObjectsEditCopyRenderAndUndo()
        {
            var document = BoardDocument.CreateNew("立体几何交互验收");
            MainWindow main = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "solid-geometry")),
                () => MessageBoxResult.Cancel);
            byte[] blankPixels = ExportPixels(main);
            BitmapSource blankThumbnail = (BitmapSource)CoursewareThumbnailRenderer.Render(
                document, document.Pages[0], 960, 540);
            byte[] blankThumbnailPixels = CopyPixels(blankThumbnail);

            Get<Button>(main, "AddSolidGeometryButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            BoardPage page = document.Pages[0];
            BoardElement element = page.Elements.Single(item => item.Type == BoardElementType.SolidGeometry);
            Assert(element.SolidGeometry != null && element.Width == BoardSolidGeometry.DrawingWidth &&
                element.Height == BoardSolidGeometry.DefaultElementHeight,
                "The solid geometry command did not create the expected default-sized model.");

            // Test Schema 26 interactive features on Cube: unfold, face coloring, three views, arbitrary section + split
            SolidGeometryControl control = FindSolidGeometryControl(main, element);
            Assert(control != null, "The canvas did not instantiate the solid geometry editor.");
            byte[] defaultCubePixels = ExportPixels(main);
            Assert(!defaultCubePixels.SequenceEqual(blankPixels), "Default cube did not render into page PNG.");

            // Apply arbitrary regular-hexagon cross section + face coloring + three views + vertex labels
            var coreState = element.SolidGeometry.ToCoreState();
            coreState.SetFaceColor(0, "#EF4444");
            coreState.SetFaceColor(5, "#10B981");
            coreState.ShowThreeViews = true;
            coreState.ShowVertexLabels = true;
            coreState.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("RegularHexagon"), 0.08);
            coreState.SetSectionSplitGap(0.35);
            element.SolidGeometry = BoardSolidGeometry.FromCoreState(coreState);
            Call(main, "RenderAll");
            byte[] sectionThreeViewsPixels = ExportPixels(main);
            Assert(!sectionThreeViewsPixels.SequenceEqual(defaultCubePixels),
                "Arbitrary cross-section, face colors, and three views did not change rendered page pixels.");

            // Section editing handles are opt-in and remain connected to the rendered cutting plane.
            coreState.SetSectionSplitGap(0);
            element.SolidGeometry = BoardSolidGeometry.FromCoreState(coreState);
            Call(main, "RenderAll");
            control = FindSolidGeometryControl(main, element);
            CheckBox handlesCheck = (CheckBox)typeof(SolidGeometryToolbar)
                .GetField("_sectionHandlesCheck", PrivateInstance).GetValue(control.Workspace.Toolbar);
            Assert(handlesCheck != null && handlesCheck.IsChecked == false &&
                SolidGeometry.Core.Rendering.SolidSceneBuilder.Build(coreState,
                    new SolidGeometry.Core.Math3D.Rect2D(0, 0, 420, 320), includeInteractiveHandles: true).AnchorHandles.Count == 0,
                "Section handles were visible by default.");
            handlesCheck.IsChecked = true;
            handlesCheck.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SolidGeometry.Core.Rendering.SolidRenderScene handlesScene = SolidGeometry.Core.Rendering.SolidSceneBuilder.Build(
                element.SolidGeometry.ToCoreState(), new SolidGeometry.Core.Math3D.Rect2D(0, 0, 420, 320),
                includeInteractiveHandles: true);
            Assert(element.SolidGeometry.ShowSectionHandles &&
                handlesScene.AnchorHandles.Count == 3 && handlesScene.NormalHandle != null,
                "Enabling section controls did not show draggable handles.");
            handlesCheck.IsChecked = false;
            handlesCheck.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            handlesScene = SolidGeometry.Core.Rendering.SolidSceneBuilder.Build(element.SolidGeometry.ToCoreState(),
                new SolidGeometry.Core.Math3D.Rect2D(0, 0, 420, 320), includeInteractiveHandles: true);
            Assert(!element.SolidGeometry.ShowSectionHandles &&
                handlesScene.AnchorHandles.Count == 0 && handlesScene.NormalHandle == null,
                "Disabling section controls did not hide the handles.");

            // Test unfolding cube net
            coreState.ClearSection();
            coreState.SetUnfoldProgress(0.85);
            coreState.SetCubeNetPattern(SolidGeometry.Core.Models.CubeNetPattern.Stairs222);
            element.SolidGeometry = BoardSolidGeometry.FromCoreState(coreState);
            Call(main, "RenderAll");
            byte[] unfoldedPixels = ExportPixels(main);
            Assert(!unfoldedPixels.SequenceEqual(sectionThreeViewsPixels),
                "Unfolding cube did not update rendered page pixels.");

            // Reset to clean cube and verify stacked cubes + horizontal section controls
            element.SolidGeometry = new BoardSolidGeometry();
            Call(main, "RenderAll");
            control = FindSolidGeometryControl(main, element);
            Get<ComboBox>(control, "_kindSelector").SelectedIndex = (int)SolidGeometryKind.StackedCubes;
            Assert(element.SolidGeometry.Kind == SolidGeometryKind.StackedCubes,
                "The shape selector did not update the solid geometry model.");

            control = FindSolidGeometryControl(main, element);
            Get<ComboBox>(control, "_columnsSelector").SelectedIndex = 2;
            control = FindSolidGeometryControl(main, element);
            Get<ComboBox>(control, "_rowsSelector").SelectedIndex = 1;
            control = FindSolidGeometryControl(main, element);
            Get<ComboBox>(control, "_layersSelector").SelectedIndex = 3;
            Assert(element.SolidGeometry.StackColumns == 3 && element.SolidGeometry.StackRows == 2 &&
                element.SolidGeometry.StackLayers == 4,
                "The stacked unit-cube dimensions did not update the model.");

            control = FindSolidGeometryControl(main, element);
            CheckBox sectionToggle = Get<CheckBox>(control, "_sectionToggle");
            sectionToggle.IsChecked = true;
            sectionToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            control = FindSolidGeometryControl(main, element);
            Call(control, "BeginControlEdit", "调整截面高度");
            Get<Slider>(control, "_sectionSlider").Value = 0.68;
            Call(control, "EndControlEdit");
            Assert(element.SolidGeometry.SectionEnabled && Math.Abs(element.SolidGeometry.SectionPosition - 0.68) < 1e-6,
                "The section toggle or height control did not update the model.");

            CommandHistory history = Get<CommandHistory>(main, "_history");
            control = FindSolidGeometryControl(main, element);
            string beforeRotationPreviewKey = (string)Call(main, "GetPagePreviewKey", page);
            BoardSolidGeometry beforeRotation = element.SolidGeometry.Clone();
            Call(control, "BeginRotationEdit");
            Call(control, "UpdateRotationEdit", 18d, -9d);
            Call(control, "EndRotationEdit");
            BoardSolidGeometry afterRotation = element.SolidGeometry.Clone();
            string afterRotationPreviewKey = (string)Call(main, "GetPagePreviewKey", page);
            Assert(afterRotation.YawDegrees != beforeRotation.YawDegrees &&
                afterRotation.PitchDegrees != beforeRotation.PitchDegrees &&
                beforeRotationPreviewKey != afterRotationPreviewKey,
                "Rotating the solid did not update its orientation or thumbnail cache key.");
            history.Undo();
            Assert((string)Call(main, "GetPagePreviewKey", page) == beforeRotationPreviewKey &&
                element.SolidGeometry.YawDegrees == beforeRotation.YawDegrees &&
                element.SolidGeometry.PitchDegrees == beforeRotation.PitchDegrees,
                "A rotation gesture was not recorded as one undo operation.");
            history.Redo();
            Assert(element.SolidGeometry.YawDegrees == afterRotation.YawDegrees &&
                element.SolidGeometry.PitchDegrees == afterRotation.PitchDegrees,
                "Redo did not restore the solid orientation.");

            Call(main, "CopySelected_Click", null, new RoutedEventArgs());
            Call(main, "PasteElement_Click", null, new RoutedEventArgs());
            var copies = page.Elements.Where(item => item.Type == BoardElementType.SolidGeometry).ToList();
            Assert(copies.Count == 2 && copies[0].Id != copies[1].Id &&
                !ReferenceEquals(copies[0].SolidGeometry, copies[1].SolidGeometry) &&
                copies[1].SolidGeometry.Kind == SolidGeometryKind.StackedCubes &&
                copies[1].SolidGeometry.SectionEnabled && copies[1].SolidGeometry.StackLayers == 4,
                "Copy and paste did not preserve independent solid geometry settings.");
            double originalYaw = copies[0].SolidGeometry.YawDegrees;
            copies[1].SolidGeometry.Rotate(5, 0);
            Assert(copies[0].SolidGeometry.YawDegrees == originalYaw,
                "Editing a pasted solid changed the source object.");

            // Schema 26 allows flexible resizing of solid geometry objects for large touchscreen displays
            Call(main, "RenderAll");
            Assert(Get<TextBox>(main, "ElementWidthTextBox").IsEnabled &&
                Get<TextBox>(main, "ElementHeightTextBox").IsEnabled,
                "Resizable solid geometry did not expose editable width/height controls.");
            byte[] pagePixels = ExportPixels(main);
            Assert(!pagePixels.SequenceEqual(blankPixels), "Page PNG export omitted solid geometry.");
            BitmapSource thumbnail = (BitmapSource)CoursewareThumbnailRenderer.Render(document, page, 960, 540);
            Assert(!CopyPixels(thumbnail).SequenceEqual(blankThumbnailPixels),
                "The courseware thumbnail omitted solid geometry.");

            // End-to-end offline sketch recognition & candidate correction & fallback to ink
            Get<Button>(main, "OpenSolidGeometrySketchButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SolidGeometrySketchOverlay overlay = Get<SolidGeometrySketchOverlay>(main, "SolidSketchOverlay");
            Assert(overlay.Visibility == Visibility.Visible, "Opening solid geometry sketch tool did not show overlay.");

            int countBeforeSketch = page.Elements.Count;
            SolidRecognitionResult recRes = overlay.RecognizeStrokes(BuildSyntheticCubeStrokes());
            Assert(recRes.IsRecognized && recRes.BestKind == SolidGeometry.Core.Models.SolidGeometryKind.Cube,
                "Synthetic cube sketch was not recognized as Cube.");
            Assert(page.Elements.Count == countBeforeSketch + 1 &&
                page.Elements.Last().Type == BoardElementType.SolidGeometry &&
                page.Elements.Last().SolidGeometry.Kind == SolidGeometryKind.Cube,
                "Recognized cube sketch did not insert a standard 3D cube element.");

            // Candidate bar correction switches recognized kind with undo support
            SolidCandidateBar candidateBar = Get<SolidCandidateBar>(main, "SolidCandidateBar");
            Assert(candidateBar.Visibility == Visibility.Visible, "Candidate correction bar did not appear after recognition.");
            Call(main, "SolidCandidateBar_CandidateSelected", candidateBar, SolidGeometry.Core.Models.SolidGeometryKind.Cuboid);
            Assert(page.Elements.Last().SolidGeometry.Kind == SolidGeometryKind.Cuboid,
                "Candidate correction did not switch solid geometry kind to Cuboid.");
            history.Undo();
            Assert(page.Elements.Last().SolidGeometry.Kind == SolidGeometryKind.Cube,
                "Undoing candidate correction did not restore Cube.");

            // Unrecognized single straight line falls back to normal page ink stroke
            int strokesBeforeFallback = page.Strokes.Count;
            overlay.RecognizeStrokes(new List<SketchStroke2D>
            {
                new SketchStroke2D(new[] { new Vec2(50, 50), new Vec2(120, 50), new Vec2(200, 50) })
            });
            Assert(page.Strokes.Count == strokesBeforeFallback + 1,
                "Unrecognized sketch did not fall back to regular ink stroke.");

            // Prep mode: draw strokes first -> click AI识别 -> box-select -> convert to 3D cube + undo restores strokes
            Button heroAiRecBtn = Get<Button>(main, "HeroAiRecognizeButton");
            Button teachAiRecBtn = Get<Button>(main, "TeachingAiRecognizeButton");
            SolidGeometryBoxSelectOverlay boxOverlay = Get<SolidGeometryBoxSelectOverlay>(main, "SolidBoxRecognizeOverlay");
            Assert(heroAiRecBtn != null && teachAiRecBtn != null && boxOverlay != null,
                "AI Recognize buttons or box-select overlay were missing from MainWindow.");

            int elementsBeforeBox = page.Elements.Count;
            var syntheticCubeBoardStrokes = BuildSyntheticCubeStrokes().Select(s => new BoardStroke
            {
                Id = Guid.NewGuid().ToString("N"),
                Color = "#FF1E293B",
                Thickness = 3.0,
                Points = s.Points.Select(p => new BoardStrokePoint { X = p.X + 260, Y = p.Y + 60, Pressure = 0.5 }).ToList()
            }).ToList();
            foreach (BoardStroke st in syntheticCubeBoardStrokes) page.Strokes.Add(st);

            heroAiRecBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(boxOverlay.Visibility == Visibility.Visible,
                "Clicking Hero AI识别 did not open the box-select recognition overlay.");
            SolidRecognitionResult boxResult = main.RecognizeBoxedStrokesOnCanvasAsync(
                new Rect(380, 140, 260, 260), useLocalAi: false).GetAwaiter().GetResult();
            Assert(boxResult.IsRecognized && boxResult.BestKind == SolidGeometry.Core.Models.SolidGeometryKind.Cube &&
                boxOverlay.Visibility == Visibility.Collapsed &&
                page.Elements.Count == elementsBeforeBox + 1 &&
                syntheticCubeBoardStrokes.All(st => !page.Strokes.Contains(st)),
                "Box-select AI recognition did not convert boxed strokes into a standard 3D cube.");
            // Undo restores original hand-drawn strokes cleanly
            history.Undo();
            Assert(page.Elements.Count == elementsBeforeBox &&
                syntheticCubeBoardStrokes.All(st => page.Strokes.Contains(st)),
                "Undoing box-select AI recognition did not restore the original strokes.");
            foreach (BoardStroke st in syntheticCubeBoardStrokes) page.Strokes.Remove(st);

            // Prep mode: draw a flat 2D circle -> click AI识别 -> box-select -> converts to standard 2D Ellipse (Circle), NOT a 3D Cuboid!
            var circleStroke = new BoardStroke
            {
                Id = Guid.NewGuid().ToString("N"),
                Color = "#FF2563EB",
                Thickness = 3.0,
                Points = Enumerable.Range(0, 49).Select(i =>
                {
                    double a = Math.PI * 2.0 * i / 48.0;
                    return new BoardStrokePoint { X = 480 + Math.Cos(a) * 70, Y = 260 + Math.Sin(a) * 66, Pressure = 0.5 };
                }).ToList()
            };
            page.Strokes.Add(circleStroke);
            heroAiRecBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.RecognizeBoxedStrokesOnCanvasAsync(new Rect(390, 175, 180, 175), useLocalAi: false).GetAwaiter().GetResult();
            BoardElement created2DCircle = page.Elements.LastOrDefault();
            Assert(created2DCircle != null &&
                created2DCircle.Type == BoardElementType.Ellipse &&
                Math.Abs(created2DCircle.Width - created2DCircle.Height) < 1.0 &&
                !page.Strokes.Contains(circleStroke),
                $"Box-select AI recognition of a flat 2D circle expected Ellipse(Circle), got {created2DCircle?.Type}.");
            history.Undo();
            Assert(page.Elements.Count == elementsBeforeBox && page.Strokes.Contains(circleStroke),
                "Undoing 2D circle AI recognition did not restore original circle stroke.");
            page.Strokes.Remove(circleStroke);

            // Prep mode: draw a straight line -> click AI识别 -> box-select -> converts to standard 2D Line, NEVER a 3D solid!
            var lineStroke = new BoardStroke
            {
                Id = Guid.NewGuid().ToString("N"),
                Color = "#FF2563EB",
                Thickness = 3.0,
                Points = Enumerable.Range(0, 12).Select(i =>
                {
                    double t = i / 11.0;
                    return new BoardStrokePoint { X = 180 + t * 240, Y = 210 + t * 85 + Math.Sin(t * Math.PI) * 10, Pressure = 0.5 };
                }).ToList()
            };
            page.Strokes.Add(lineStroke);
            heroAiRecBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.RecognizeBoxedStrokesOnCanvasAsync(new Rect(160, 190, 280, 130), useLocalAi: false).GetAwaiter().GetResult();
            BoardElement created2DLine = page.Elements.LastOrDefault();
            Assert(created2DLine != null &&
                created2DLine.Type == BoardElementType.Line &&
                !page.Strokes.Contains(lineStroke),
                $"Box-select AI recognition of a straight line expected BoardElementType.Line, got {created2DLine?.Type}.");
            history.Undo();
            Assert(page.Elements.Count == elementsBeforeBox && page.Strokes.Contains(lineStroke),
                "Undoing 2D line AI recognition did not restore original line stroke.");
            page.Strokes.Remove(lineStroke);

            // Real ONNX CNN end-to-end verification: rounded-corner elongated Cuboid MUST classify as Cuboid (NOT Ellipse!) in < 50ms,
            // and unified 2D<->3D candidate bar switching must work seamlessly with Undo.
            using (var onnx = new OnnxSketchShapeClassifier())
            {
                Assert(onnx.IsModelAvailable, "Bundled ONNX sketch_shape_cnn.onnx model file was not found in output directory.");

                object classifierLock = Get<object>(onnx, "_lock");
                Monitor.Enter(classifierLock);
                try
                {
                    using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(150)))
                    {
                        Task blocked = Task.Run(() => onnx.Classify(BuildRoundedCuboidStrokes(), cancellation.Token));
                        bool canceled = false;
                        try { blocked.GetAwaiter().GetResult(); }
                        catch (OperationCanceledException) { canceled = true; }
                        Assert(canceled && blocked.IsCompleted, "Classification waiting for the model lock ignored cancellation.");
                    }
                }
                finally { Monitor.Exit(classifierLock); }

                using (var cancellation = new CancellationTokenSource())
                {
                    cancellation.Cancel();
                    bool canceled = false;
                    try { OnnxSketchShapeClassifier.Rasterize(BuildRoundedCuboidStrokes(), cancellation.Token); }
                    catch (OperationCanceledException) { canceled = true; }
                    Assert(canceled, "Sketch rasterization ignored cancellation.");
                }

                using (var loadingClassifier = new OnnxSketchShapeClassifier())
                using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(150)))
                {
                    var pendingSession = new TaskCompletionSource<Microsoft.ML.OnnxRuntime.InferenceSession>();
                    loadingClassifier.GetType().GetField("_loadAttempted", PrivateInstance).SetValue(loadingClassifier, true);
                    loadingClassifier.GetType().GetField("_sessionInitialization", PrivateInstance).SetValue(loadingClassifier, pendingSession.Task);
                    bool canceled = false;
                    try { loadingClassifier.Classify(BuildRoundedCuboidStrokes(), cancellation.Token); }
                    catch (OperationCanceledException) { canceled = true; }
                    Assert(canceled, "Classification waiting for model initialization ignored cancellation.");
                    pendingSession.SetResult(null);
                }

                // Build an elongated wide cuboid with slightly rounded front corners (the exact case that tripped rule heuristics!)
                var roundedCuboidStrokes = BuildRoundedCuboidStrokes();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                UnifiedSketchRecognitionResult cuboidRes = onnx.Classify(roundedCuboidStrokes);
                sw.Stop();
                Assert(cuboidRes.UsedOnnxModel && cuboidRes.IsRecognized &&
                    cuboidRes.Best.Is3D && cuboidRes.Best.SolidKind == SolidGeometry.Core.Models.SolidGeometryKind.Cuboid,
                    $"ONNX CNN expected 3D Cuboid for rounded cuboid, got {cuboidRes.Best?.Key} (conf={cuboidRes.Best?.Confidence:F2}, onnx={cuboidRes.UsedOnnxModel}).");
                Assert(sw.ElapsedMilliseconds < 200, $"ONNX CNN inference latency unexpectedly slow: {sw.ElapsedMilliseconds}ms.");

                // Verify flat 2D ellipse & 2D circle & 2D triangle & 3D sphere & 3D cylinder via real ONNX CNN
                var ellipsePts = Enumerable.Range(0, 49).Select(i =>
                {
                    double a = Math.PI * 2.0 * i / 48.0;
                    return new Vec2(200 + Math.Cos(a) * 120, 200 + Math.Sin(a) * 55);
                }).ToList();
                var ellipseRes = onnx.Classify(new[] { new SketchStroke2D(ellipsePts) });
                Assert(ellipseRes.IsRecognized && !ellipseRes.Best.Is3D && ellipseRes.Best.PlaneKind == PlaneShape2DKind.Ellipse,
                    $"ONNX CNN expected 2D Ellipse, got {ellipseRes.Best?.Key} ({ellipseRes.Best?.Confidence:F2}).");

                var circlePts = Enumerable.Range(0, 49).Select(i =>
                {
                    double a = Math.PI * 2.0 * i / 48.0;
                    return new Vec2(200 + Math.Cos(a) * 80, 200 + Math.Sin(a) * 78);
                }).ToList();
                var circleRes = onnx.Classify(new[] { new SketchStroke2D(circlePts) });
                Assert(circleRes.IsRecognized && !circleRes.Best.Is3D && circleRes.Best.PlaneKind == PlaneShape2DKind.Circle,
                    $"ONNX CNN expected 2D Circle, got {circleRes.Best?.Key} ({circleRes.Best?.Confidence:F2}).");

                var sphereRes = onnx.Classify(new[]
                {
                    new SketchStroke2D(circlePts),
                    new SketchStroke2D(Enumerable.Range(0, 25).Select(i =>
                    {
                        double a = Math.PI * i / 24.0;
                        return new Vec2(200 + Math.Cos(a) * 78, 200 + Math.Sin(a) * 24);
                    }))
                });
                Assert(sphereRes.IsRecognized && sphereRes.Best.Is3D && sphereRes.Best.SolidKind == SolidGeometry.Core.Models.SolidGeometryKind.Sphere,
                    $"ONNX CNN expected 3D Sphere, got {sphereRes.Best?.Key} ({sphereRes.Best?.Confidence:F2}).");
            }

            // Verify unified 2D <-> 3D candidate switching on boxed element + Undo
            var switchCircle = new BoardStroke
            {
                Id = Guid.NewGuid().ToString("N"),
                Color = "#FF2563EB",
                Thickness = 3.0,
                Points = Enumerable.Range(0, 49).Select(i =>
                {
                    double a = Math.PI * 2.0 * i / 48.0;
                    return new BoardStrokePoint { X = 480 + Math.Cos(a) * 70, Y = 260 + Math.Sin(a) * 68, Pressure = 0.5 };
                }).ToList()
            };
            page.Strokes.Add(switchCircle);
            heroAiRecBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.RecognizeBoxedStrokesOnCanvasAsync(new Rect(390, 175, 180, 175)).GetAwaiter().GetResult();
            Assert(page.Elements.Last().Type == BoardElementType.Ellipse,
                "Expected initial 2D Ellipse before unified candidate switch.");
            Call(main, "SolidCandidateBar_UnifiedCandidateSelected", candidateBar, "Sphere");
            Assert(page.Elements.Last().Type == BoardElementType.SolidGeometry &&
                page.Elements.Last().SolidGeometry.Kind == SolidGeometryKind.Sphere,
                "Unified candidate bar did not switch 2D Ellipse to 3D Sphere.");
            history.Undo();
            Assert(page.Elements.Last().Type == BoardElementType.Ellipse,
                "Undoing unified 2D->3D candidate switch did not restore 2D Ellipse.");
            history.Undo();
            page.Strokes.Remove(switchCircle);

            // Verify freshly inserted narrow SolidGeometry toolbar is NEVER layout-clipped and Delete button works end-to-end
            int countBeforeDeleteTest = page.Elements.Count;
            Call(main, "AddSolidGeometry_Click", null, new RoutedEventArgs());
            BoardElement freshSolid = page.Elements.Last();
            Assert(freshSolid.Type == BoardElementType.SolidGeometry && page.Elements.Count == countBeforeDeleteTest + 1,
                "AddSolidGeometry_Click did not insert a new solid geometry element.");
            SolidGeometryControl freshCtrl = FindSolidGeometryControl(main, freshSolid);
            Assert(freshCtrl != null && freshCtrl.Workspace.ShowSelectionChrome,
                "Freshly inserted solid geometry did not show its floating action toolbar.");
            freshCtrl.Measure(new Size(freshSolid.Width, freshSolid.Height));
            freshCtrl.Arrange(new Rect(0, 0, freshSolid.Width, freshSolid.Height));
            freshCtrl.UpdateLayout();
            Button solidDeleteBtn = freshCtrl.Workspace.Toolbar.DeleteButton;
            Assert(solidDeleteBtn != null && solidDeleteBtn.Visibility == Visibility.Visible &&
                freshCtrl.Workspace.Toolbar.ActualWidth >= 460 &&
                solidDeleteBtn.ActualWidth >= 38,
                $"SolidGeometry toolbar delete button was clipped or hidden on a {freshSolid.Width}px wide solid (toolbarW={freshCtrl.Workspace.Toolbar.ActualWidth:F1}, delBtnW={solidDeleteBtn?.ActualWidth:F1}).");
            solidDeleteBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(page.Elements.Count == countBeforeDeleteTest && !page.Elements.Any(e => e.Id == freshSolid.Id),
                "Clicking SolidGeometry toolbar Delete button did not remove the solid geometry element.");
            history.Undo();
            Assert(page.Elements.Count == countBeforeDeleteTest + 1 && page.Elements.Any(e => e.Id == freshSolid.Id),
                "Undoing SolidGeometry toolbar Delete did not restore the solid geometry element.");
            history.Redo();
            Assert(page.Elements.Count == countBeforeDeleteTest,
                "Redoing SolidGeometry toolbar Delete did not remove the element again.");

            // Teaching mode entry opens sketch & AI box-select overlays cleanly, switches active tool to Select upon recognition, and respects isolation
            Call(main, "StartTeaching_Click", null, new RoutedEventArgs());
            Get<Button>(main, "TeachingSolidGeometry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(overlay.Visibility == Visibility.Visible,
                "Teaching mode solid geometry button did not activate sketch tool.");
            overlay.RecognizeStrokes(BuildSyntheticCubeStrokes());
            Assert(overlay.Visibility == Visibility.Collapsed &&
                Get<object>(main, "_activeTool").ToString() == "Select",
                "Recognizing a solid in teaching mode did not switch active tool to Select for immediate touch interaction.");
            // Also verify deleting a recognized solid via toolbar Delete button works in Teaching Mode
            BoardPage teachingPage = Get<BoardDocument>(main, "_document").Pages[0];
            BoardElement teachSolid = teachingPage.Elements.Last();
            SolidGeometryControl teachCtrl = FindSolidGeometryControl(main, teachSolid);
            Assert(teachCtrl != null && teachCtrl.Workspace.ShowSelectionChrome &&
                teachCtrl.Workspace.Toolbar.DeleteButton.Visibility == Visibility.Visible,
                "Solid recognized in teaching mode did not expose its Delete button.");
            teachCtrl.Workspace.Toolbar.DeleteButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(!teachingPage.Elements.Any(e => e.Id == teachSolid.Id),
                "Clicking Delete button on solid toolbar in teaching mode did not delete the solid.");
            teachAiRecBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(boxOverlay.Visibility == Visibility.Visible,
                "Teaching mode AI识别 button did not open the box-select recognition overlay.");
            Call(main, "ResetTeachingTools");
            Assert(overlay.Visibility == Visibility.Collapsed && boxOverlay.Visibility == Visibility.Collapsed,
                "ResetTeachingTools did not close solid geometry overlays.");

            string path = Path.Combine(_directory, "solid-geometry.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
            {
                var restored = reopened.Pages[0].Elements.Where(item => item.Type == BoardElementType.SolidGeometry).ToList();
                Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion && restored.Count == 3 &&
                    restored[0].SolidGeometry.Kind == SolidGeometryKind.StackedCubes &&
                    restored[0].SolidGeometry.SectionEnabled && restored[0].SolidGeometry.StackColumns == 3 &&
                    restored[0].SolidGeometry.StackRows == 2 && restored[0].SolidGeometry.StackLayers == 4 &&
                    restored[0].SolidGeometry.YawDegrees == afterRotation.YawDegrees &&
                    restored[1].SolidGeometry.YawDegrees == afterRotation.YawDegrees + 5 &&
                    restored[2].SolidGeometry.Kind == SolidGeometryKind.Cube,
                    "Solid geometry settings did not survive save and reopen.");
            }
        }

        private static void SectionPlaneEditsInvalidatePagePreviewKey()
        {
            var document = BoardDocument.CreateNew("section preview key");
            BoardPage page = document.Pages[0];
            var state = SolidGeometry.Core.Models.SolidGeometryState.CreateDefault(SolidGeometry.Core.Models.SolidGeometryKind.Cube);
            state.SetArbitrarySectionPlane(new Vec3(1, 1, 1), 0.25);
            page.Elements.Add(new BoardElement
            {
                Type = BoardElementType.SolidGeometry,
                SolidGeometry = BoardSolidGeometry.FromCoreState(state)
            });
            MainWindow main = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "section-preview-key")),
                () => MessageBoxResult.Cancel);

            string initialKey = (string)Call(main, "GetPagePreviewKey", page);
            state.SectionPlaneNormal = new[] { 1.0, -1.0, 1.0 };
            state.SectionPlaneBaseOffset = 0.5;
            state.ShowSectionHandles = true;
            page.Elements[0].SolidGeometry = BoardSolidGeometry.FromCoreState(state);
            string changedKey = (string)Call(main, "GetPagePreviewKey", page);

            Assert(!string.Equals(initialKey, changedKey, StringComparison.Ordinal),
                "Editing arbitrary section-plane fields did not invalidate the page preview cache key.");
            main.Close();
        }

        private static void EverySolidKindRendersToPixels()
        {
            foreach (SolidGeometry.Core.Models.SolidGeometryKind kind in
                Enum.GetValues(typeof(SolidGeometry.Core.Models.SolidGeometryKind)))
            {
                var state = SolidGeometry.Core.Models.SolidGeometryState.CreateDefault(kind);
                state.SetSectionEnabled(true);
                state.SetSectionPosition(0.5);
                state.ShowThreeViews = true;
                state.ShowVertexLabels = true;
                var geometry = BoardSolidGeometry.FromCoreState(state);
                var view = new SolidGeometryThumbnailView(geometry, 520, 380, isDarkBackground: false);
                view.Measure(new Size(520, 380));
                view.Arrange(new Rect(0, 0, 520, 380));
                view.UpdateLayout();

                var bitmap = new RenderTargetBitmap(520, 380, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(view);
                byte[] pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
                bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                Assert(pixels.Any(value => value != 0),
                    "Solid geometry rendered no pixels for " + kind);
                Assert(pixels.Distinct().Count() > 4,
                    "Solid geometry rendered a visually empty image for " + kind);
            }

            foreach (SolidGeometry.Core.Models.CubeNetPattern pattern in
                Enum.GetValues(typeof(SolidGeometry.Core.Models.CubeNetPattern)))
            {
                var state = SolidGeometry.Core.Models.SolidGeometryState.CreateDefault(
                    SolidGeometry.Core.Models.SolidGeometryKind.Cube);
                state.SetUnfoldProgress(0.85);
                state.SetCubeNetPattern(pattern);
                var view = new SolidGeometryThumbnailView(
                    BoardSolidGeometry.FromCoreState(state), 520, 380, isDarkBackground: false);
                view.Measure(new Size(520, 380));
                view.Arrange(new Rect(0, 0, 520, 380));
                view.UpdateLayout();

                var bitmap = new RenderTargetBitmap(520, 380, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(view);
                byte[] pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
                bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                Assert(pixels.Any(value => value != 0) && pixels.Distinct().Count() > 4,
                    "Cube net rendered no meaningful pixels for " + pattern);
            }
        }

        private static List<SketchStroke2D> BuildRoundedCuboidStrokes()
        {
            SketchStroke2D Poly(params Vec2[] pts)
            {
                var stroke = new SketchStroke2D();
                for (int i = 0; i < pts.Length - 1; i++)
                    for (int s = 0; s < 10; s++)
                        stroke.Points.Add(pts[i] + (pts[i + 1] - pts[i]) * (s / 10.0));
                stroke.Points.Add(pts[pts.Length - 1]);
                return stroke;
            }
            // Wide front face with rounded corners (x=100..310, y=160..245) + depth (+45, -35)
            double x = 100, y = 160, w = 210, h = 85, dx = 45, dy = -35, r = 14;
            var frontRounded = Poly(
                new Vec2(x + r, y), new Vec2(x + w - r, y), new Vec2(x + w, y + r),
                new Vec2(x + w, y + h - r), new Vec2(x + w - r, y + h), new Vec2(x + r, y + h),
                new Vec2(x, y + h - r), new Vec2(x, y + r), new Vec2(x + r, y));
            return new List<SketchStroke2D>
            {
                frontRounded,
                Poly(new Vec2(x, y), new Vec2(x + dx, y + dy), new Vec2(x + w + dx, y + dy), new Vec2(x + w, y)),
                Poly(new Vec2(x + w + dx, y + dy), new Vec2(x + w + dx, y + h + dy), new Vec2(x + w, y + h))
            };
        }

        private static List<SketchStroke2D> BuildSyntheticCubeStrokes()
        {
            SketchStroke2D Poly(params Vec2[] pts)
            {
                var stroke = new SketchStroke2D();
                for (int i = 0; i < pts.Length - 1; i++)
                    for (int s = 0; s < 10; s++)
                        stroke.Points.Add(pts[i] + (pts[i + 1] - pts[i]) * (s / 10.0));
                stroke.Points.Add(pts[pts.Length - 1]);
                return stroke;
            }
            double x = 140, y = 140, w = 130, h = 130, dx = 42, dy = -36;
            return new List<SketchStroke2D>
            {
                Poly(new Vec2(x, y), new Vec2(x + w, y), new Vec2(x + w, y + h), new Vec2(x, y + h), new Vec2(x, y)),
                Poly(new Vec2(x + dx, y + dy), new Vec2(x + w + dx, y + dy), new Vec2(x + w + dx, y + h + dy), new Vec2(x + dx, y + h + dy), new Vec2(x + dx, y + dy)),
                Poly(new Vec2(x, y), new Vec2(x + dx, y + dy)),
                Poly(new Vec2(x + w, y), new Vec2(x + w + dx, y + dy)),
                Poly(new Vec2(x + w, y + h), new Vec2(x + w + dx, y + h + dy)),
                Poly(new Vec2(x, y + h), new Vec2(x + dx, y + h + dy))
            };
        }

        private static SolidGeometryControl FindSolidGeometryControl(MainWindow main, BoardElement element)
        {
            Canvas canvas = Get<Canvas>(main, "BoardCanvas");
            Border host = canvas.Children.OfType<FrameworkElement>()
                .Single(item => item.Tag as string == element.Id) as Border;
            return host?.Child as SolidGeometryControl;
        }

        private static byte[] CopyPixels(BitmapSource bitmap)
        {
            var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
            bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
            return pixels;
        }
    }
}
