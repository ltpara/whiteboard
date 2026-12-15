using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void RotationAndSnapGuides()
        {
            var doc = BoardDocument.CreateNew();
            var page = doc.Pages[0];
            var item = BoardElement.CreateShape(BoardElementType.Rectangle, 100, 100);
            item.Width = 100; item.Height = 80;
            var target = BoardElement.CreateShape(BoardElementType.Ellipse, 300, 200);
            page.Elements.AddRange(new[] { item, target });
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "guides")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            ChooseBoardElement(window, item);
            window.RotationPivot.SelectedIndex = (int)RotationAnchor.TopLeft;
            window.ElementRotationTextBox.Text = "90";
            Call(window, "CommitSelectedElementRotation");
            Assert(item.PivotX == 0 && item.PivotY == 0 && PlaybackVisual(window, item).RenderTransformOrigin == new Point(0, 0) &&
                Get<Canvas>(window, "_selectionAdorner").RenderTransformOrigin == new Point(0, 0), "Pivot did not reach selection and canvas.");
            Call(window, "SelectMarqueeContents", new Rect(30, 110, 10, 10));
            Assert(Get<string>(window, "_selectedElementId") == item.Id, "Marquee ignored the rotation anchor.");
            string path = Path.Combine(_directory, "rotated.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, doc);
            using (var reopened = store.Open(path))
            {
                var preview = (BitmapSource)CoursewareThumbnailRenderer.Render(reopened, reopened.Pages[0], 960, 540);
                Assert(reopened.Pages[0].Elements.First().Pivot == RotationAnchor.TopLeft && PicturePixel(preview, 40, 120) != -1 &&
                    PicturePixel(preview, 150, 130) == -1, "Pivot not applied in saved preview.");
            }
            Call(window, "EnterTeachingMode");
            Assert(PlaybackVisual(window, item).RenderTransformOrigin == new Point(0, 0), "Playback lost pivot.");
            Call(window, "ExitTeachingMode");
            history.Undo(); history.Undo();
            Assert(item.Pivot == RotationAnchor.Center && item.Rotation == 0, "Rotation and pivot did not undo separately.");
            var visual = PlaybackVisual(window, item);
            Set(window, "_draggingElement", visual);
            Set(window, "_dragStartPointer", new Point(100, 100));
            Set(window, "_fitScale", 1d);
            Get<Dictionary<string, Point>>(window, "_dragStartPositions")[item.Id] = new Point(100, 100);
            Get<Dictionary<string, FrameworkElement>>(window, "_draggingVisuals")[item.Id] = visual;
            window.MoveSelectionTo(new Point(198, 203), false);
            Assert(Canvas.GetLeft(visual) == 200 && Canvas.GetTop(visual) == 200 && Get<object>(window, "_verticalGuide") != null &&
                Get<object>(window, "_horizontalGuide") != null, "Object edges did not snap.");
            window.MoveSelectionTo(new Point(198, 203), true);
            Assert(Canvas.GetLeft(visual) == 198 && Canvas.GetTop(visual) == 203 && Get<object>(window, "_verticalGuide") == null,
                "Bypass did not clear snap and guides.");
            window.MoveSelectionTo(new Point(428, 233), false);
            Call(window, "FinishElementDrag");
            Assert(item.Left == 430 && item.Top == 230 && Get<object>(window, "_horizontalGuide") == null &&
                Get<object>(window, "_verticalGuide") == null, "Did not snap to page center or clear guides.");
            history.Undo();
            Assert(item.Left == 100 && item.Top == 100, "Snap drag was not a single undo step.");
        }

        private static void ShapeTextAndAppearance()
        {
            var doc = BoardDocument.CreateNew();
            var page = doc.Pages[0];
            var box = BoardElement.CreateShape(BoardElementType.Rectangle, 30, 30);
            box.FillColor = "#FF0000";
            var ellipse = BoardElement.CreateShape(BoardElementType.Ellipse, 310, 60);
            var balloon = BoardElement.CreateVector(new VectorShape { Kind = VectorKind.Balloon }, 540, 60);
            page.Elements.AddRange(new[] { box, ellipse, balloon });
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "shape-style")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            foreach (var item in page.Elements)
            {
                ChooseBoardElement(window, item);
                Assert(window.SelectedTextBox.IsEnabled && window.ShapeAppearanceRow.Visibility == Visibility.Visible, "No shape label/style input.");
                window.SelectedTextBox.Text = "课堂提问";
                Call(window, "CommitSelectedTextEdit");
                history.Undo();
                Assert(string.IsNullOrEmpty(item.Content), "Shape label could not be undone.");
                history.Redo();
                Assert(item.Content == "课堂提问", "Shape label redo failed.");
                window.ShapeStroke.SelectedItem = 6d;
                window.ShapeGradient.SelectedIndex = 2;
                Assert(item.Appearance.Thickness == 6 && item.Appearance.Horizontal && item.Appearance.GradientEnd != null,
                    "Shape inspector did not apply border and gradient.");
                window.ApplyShapeStyle(new ShapeAppearance { Outline = "#00FF00", Thickness = 6, GradientEnd = "#0000FF", Horizontal = true });
                var rendered = PictureRender(PlaybackVisual(window, item), 180, 120);
                Assert((PicturePixel(rendered, 90, 1) & 0xffffff) == 0x00ff00, "Independent border color is missing.");
                var pixels = new int[180 * 120];
                rendered.CopyPixels(pixels, 180 * 4, 0);
                Assert(pixels.Count(sample => sample == unchecked((int)0xff202733)) > 4, "Shape label did not render.");
                if (item == box)
                {
                    int left = PicturePixel(rendered, 20, 20), right = PicturePixel(rendered, 160, 20);
                    Assert(((left >> 16) & 255) > 200 && (right & 255) > 200 && item.FillColor == "#FF0000", "Incorrect gradient endpoints.");
                }
            }
            Call(window, "CopySelectedElement");
            Call(window, "PasteClipboardElement");
            Assert(page.Elements.Last().Appearance != balloon.Appearance, "Shape copy aliases original style.");
            string file = Path.Combine(_directory, "labeled-shapes.wboard");
            var store = new BoardDocumentStore();
            store.Save(file, doc);
            using (var opened = store.Open(file))
                Assert(opened.Pages[0].Elements.All(e => e.Content == "课堂提问" && e.Appearance.Outline == "#00FF00" &&
                    e.Appearance.Thickness == 6 && e.Appearance.Horizontal && e.Appearance.GradientEnd == "#0000FF"), "Shape labels or styles lost.");
        }

        private static void ShapeGradientsRenderAndRoundTrip()
        {
            var document = BoardDocument.CreateNew("渐变形状");
            BoardElement shape = BoardElement.CreateShape(BoardElementType.Rectangle, 30, 30);
            shape.Width = 180;
            shape.Height = 120;
            shape.FillColor = "#FFFF0000";
            shape.Appearance = new ShapeAppearance
            {
                Outline = "#FF202733",
                Thickness = 1,
                GradientKind = ShapeGradientKind.Linear,
                GradientAngle = 0,
                GradientStops = new List<ShapeGradientStop>
                {
                    new ShapeGradientStop { Offset = 0, Color = "#FFFF0000" },
                    new ShapeGradientStop { Offset = .5, Color = "#FF00FF00" },
                    new ShapeGradientStop { Offset = 1, Color = "#FF0000FF" }
                }
            };
            document.Pages[0].Elements.Add(shape);
            var window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "shape-gradients")),
                () => MessageBoxResult.Cancel);

            var linear = PictureRender(PlaybackVisual(window, shape), 180, 120);
            Color linearStart = PixelColor(PicturePixel(linear, 5, 60));
            Color linearMiddle = PixelColor(PicturePixel(linear, 90, 60));
            Color linearEnd = PixelColor(PicturePixel(linear, 174, 60));
            Assert(linearStart.R > linearStart.G && linearMiddle.G > linearMiddle.R && linearMiddle.G > linearMiddle.B &&
                linearEnd.B > linearEnd.R,
                "A multi-stop linear gradient did not render its endpoints and middle color.");

            var radialAppearance = shape.Appearance.Clone();
            radialAppearance.GradientKind = ShapeGradientKind.Radial;
            ChooseBoardElement(window, shape);
            window.ApplyShapeStyle(radialAppearance);
            var radial = PictureRender(PlaybackVisual(window, shape), 180, 120);
            Color radialCenter = PixelColor(PicturePixel(radial, 90, 60));
            Color radialMiddle = PixelColor(PicturePixel(radial, 45, 60));
            Color radialEdge = PixelColor(PicturePixel(radial, 5, 60));
            Assert(radialCenter.R > radialCenter.B && radialMiddle.G > radialMiddle.R &&
                radialEdge.B > radialEdge.R,
                "A multi-stop radial gradient did not render from its center through the outer stop. " +
                $"center={radialCenter}, middle={radialMiddle}, edge={radialEdge}");

            var copy = shape.Appearance.Clone();
            copy.GradientStops[1].Color = "#FFFFFFFF";
            Assert(shape.Appearance.GradientStops[1].Color == "#FF00FF00",
                "Cloning a shape appearance shared mutable gradient stops.");

            string file = Path.Combine(_directory, "shape-gradients.wboard");
            var store = new BoardDocumentStore();
            store.Save(file, document);
            using (BoardDocument reopened = store.Open(file))
            {
                ShapeAppearance appearance = reopened.Pages[0].Elements[0].Appearance;
                Assert(appearance.GradientKind == ShapeGradientKind.Radial && appearance.GradientStops.Count == 3 &&
                    appearance.GradientStops[1].Color == "#FF00FF00" && appearance.GradientAngle == 0,
                    "Multi-stop radial gradient data did not survive save and reopen.");
            }
        }

        private static void VectorGalleryAndCustomPaths()
        {
            var doc = BoardDocument.CreateNew();
            var page = doc.Pages[0];
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "vectors")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            window.PolygonSides.SelectedItem = 9;
            var entries = window.VectorGroups.Children.OfType<UniformGrid>().SelectMany(grid => grid.Children.OfType<Button>()).ToList();
            Assert(entries.Select(b => (VectorKind)b.Tag).Distinct().Count() == Enum.GetNames(typeof(VectorKind)).Length,
                "Some shape presets have no gallery button.");
            foreach (var entry in entries)
            {
                var kind = (VectorKind)entry.Tag;
                if (new VectorShape { Kind = kind }.IsPath)
                {
                    var editor = new PathEditor(kind, "绘图");
                    PictureRender((FrameworkElement)editor.Content, 600, 400);
                    editor.Append(new Point(20, 10));
                    editor.Append(new Point(80, 40));
                    if (kind == VectorKind.Polygon)
                    {
                        editor.Append(new Point(140, 70));
                        Assert(!editor.Apply.IsEnabled, "Collinear polygon allowed.");
                        ClickInspector(editor.Undo);
                    }
                    editor.Append(new Point(110, 150));
                    editor.Append(new Point(10, 170));
                    Assert(editor.Apply.IsEnabled && editor.Result.Points.Count == 4 && editor.Bounds.Size == new Size(100, 160),
                        "Custom path did not use its actual drawing bounds.");
                    window.InsertVector(editor.Result, editor.Bounds.Size);
                    editor.Close();
                }
                else ClickInspector(entry);
                var item = page.Elements.Last();
                Assert(item.Vector.Kind == kind && window.ElementFillColorRow.Visibility == Visibility.Visible &&
                    window.ElementOpacityRow.Visibility == Visibility.Visible && window.ObjectMaskCheckBox.Visibility == Visibility.Visible,
                    "Shape was not selectable or style controls missing: " + kind);
                var visual = PlaybackVisual(window, item);
                var preview = PictureRender(visual, (int)item.Width, (int)item.Height);
                int[] pixels = new int[preview.PixelWidth * preview.PixelHeight];
                preview.CopyPixels(pixels, preview.PixelWidth * 4, 0);
                Assert(pixels.Count(p => p != 0) >= 60, "Shape has no visible pixels: " + kind);
                var geometry = VectorView.Build(item.Vector, new Rect(0, 0, item.Width, item.Height));
                Assert(!geometry.IsEmpty() && (item.Vector.IsOpen || geometry.GetArea() > 50), "Missing shape area: " + kind);
                if (kind == VectorKind.RegularPolygon)
                    Assert(item.Vector.Sides == 9 && item.Width == item.Height, "Regular polygon side count or ratio lost.");
                if (kind == VectorKind.Triangle)
                    Assert(PicturePixel(preview, 5, 5) == 0 && PicturePixel(preview, 90, 60) != 0, "Triangle rendered as a box.");
                if (kind == VectorKind.Angle || kind == VectorKind.RightAngle)
                {
                    var witness = kind == VectorKind.Angle ? new Point(57.6, 118) : new Point(43.2, 150);
                    Assert(geometry.StrokeContains(new Pen(Brushes.Black, 4), witness) &&
                        (PicturePixel(preview, (int)witness.X, (int)witness.Y) & 0xff000000) != 0, "Missing angle mark: " + kind);
                }
            }
            Assert(page.Elements.Count == entries.Count, "Insertion did not add exactly one shape per step.");
            var polygon = page.Elements.Single(e => e.Vector.Kind == VectorKind.Polygon);
            ChooseBoardElement(window, polygon);
            Call(window, "CopySelectedElement");
            Call(window, "PasteClipboardElement");
            var copy = page.Elements.Last();
            Assert(polygon.Vector.Points[0] != copy.Vector.Points[0], "Copied polygon shares mutable points.");
            history.Undo();
            Assert(page.Elements.Count == entries.Count, "Cannot undo path copy.");
            history.Redo();
            var file = Path.Combine(_directory, "shapes.wboard");
            var store = new BoardDocumentStore();
            store.Save(file, doc);
            using (var restored = store.Open(file))
            {
                var elements = restored.Pages[0].Elements;
                Assert(elements.Select(e => e.Vector.Kind).SequenceEqual(page.Elements.Select(e => e.Vector.Kind)) &&
                    elements.Last().Vector.Points.Count == 4 && elements.Last().Vector.Points.Last().Y == 1 &&
                    elements.Single(e => e.Vector.Kind == VectorKind.RegularPolygon).Vector.Sides == 9,
                    "Saved diagram geometry was lost.");
                var thumbnail = (BitmapSource)CoursewareThumbnailRenderer.Render(restored, restored.Pages[0], 960, 540);
                Assert(PicturePixel(thumbnail, 500, 300) != -1, "Vector shapes not visible in home preview.");
            }
            var bad = new VectorShape { Kind = VectorKind.Polygon, Points = new List<MotionPoint>
                { new MotionPoint(), new MotionPoint { X = 1 }, new MotionPoint { Y = double.NaN } } };
            bool rejected = false;
            try { bad.Validate(); }
            catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "Invalid custom coordinate accepted.");
        }

        private static Color PixelColor(int pixel) => Color.FromArgb((byte)(pixel >> 24), (byte)(pixel >> 16),
            (byte)(pixel >> 8), (byte)pixel);
    }
}
