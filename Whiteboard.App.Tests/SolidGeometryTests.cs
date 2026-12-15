using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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

            // Teaching mode entry opens sketch overlay cleanly, switches active tool to Select upon recognition, and respects isolation
            Call(main, "StartTeaching_Click", null, new RoutedEventArgs());
            Get<Button>(main, "TeachingSolidGeometry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(overlay.Visibility == Visibility.Visible,
                "Teaching mode solid geometry button did not activate sketch tool.");
            overlay.RecognizeStrokes(BuildSyntheticCubeStrokes());
            Assert(overlay.Visibility == Visibility.Collapsed &&
                Get<object>(main, "_activeTool").ToString() == "Select",
                "Recognizing a solid in teaching mode did not switch active tool to Select for immediate touch interaction.");
            Call(main, "ResetTeachingTools");
            Assert(overlay.Visibility == Visibility.Collapsed,
                "ResetTeachingTools did not close solid geometry sketch overlay.");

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
