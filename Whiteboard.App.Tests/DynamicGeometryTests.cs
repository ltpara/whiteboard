using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void DynamicGeometryIsInteractiveUndoableAndPersistent()
        {
            var document = BoardDocument.CreateNew("动态几何交互验收");
            MainWindow main = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "dynamic-geometry")),
                () => MessageBoxResult.Cancel);
            byte[] blankPixels = ExportPixels(main);
            var blankThumbnail = (BitmapSource)CoursewareThumbnailRenderer.Render(document, document.Pages[0], 960, 540);
            var blankThumbnailPixels = new byte[blankThumbnail.PixelWidth * blankThumbnail.PixelHeight * 4];
            blankThumbnail.CopyPixels(blankThumbnailPixels, blankThumbnail.PixelWidth * 4, 0);
            Get<Button>(main, "AddDynamicGeometryButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            BoardPage page = document.Pages[0];
            BoardElement element = page.Elements.Single(item => item.Type == BoardElementType.DynamicGeometry);
            Assert(element.DynamicGeometry != null, "The dynamic geometry command did not create its model.");

            Canvas canvas = Get<Canvas>(main, "BoardCanvas");
            var host = canvas.Children.OfType<FrameworkElement>().Single(item => item.Tag as string == element.Id) as Border;
            Assert(host?.Child?.GetType().Name == "DynamicGeometryControl",
                "The canvas did not instantiate the dynamic geometry editor.");
            object control = host.Child;
            ComboBox constraint = LogicalDescendants((DependencyObject)control).OfType<ComboBox>().Single();
            constraint.SelectedIndex = (int)DynamicGeometryConstraint.RightAngleAtA;
            Assert(Math.Abs(element.DynamicGeometry.Measure().AngleA - 90) < .001,
                "The constraint selector did not update the live triangle.");

            CommandHistory history = Get<CommandHistory>(main, "_history");
            BoardDynamicGeometry beforeDrag = element.DynamicGeometry.Clone();
            Call(control, "BeginPointEdit", "B");
            Call(control, "UpdatePointEdit", 300d, 200d);
            Assert(Math.Abs(element.DynamicGeometry.Measure().AngleA - 90) < .001 &&
                element.DynamicGeometry.B.X != beforeDrag.B.X,
                "Dragging a control point did not update the model and preserve its constraint.");
            Call(control, "EndPointEdit");
            BoardDynamicGeometry afterDrag = element.DynamicGeometry.Clone();
            history.Undo();
            Assert(Math.Abs(element.DynamicGeometry.B.X - beforeDrag.B.X) < .001 &&
                Math.Abs(element.DynamicGeometry.C.X - beforeDrag.C.X) < .001,
                "One control-point gesture was not recorded as a single undo operation.");
            history.Redo();
            Assert(Math.Abs(element.DynamicGeometry.B.X - afterDrag.B.X) < .001 &&
                Math.Abs(element.DynamicGeometry.Measure().AngleA - 90) < .001,
                "Redo did not restore the constrained geometry.");

            Call(main, "CopySelected_Click", null, new RoutedEventArgs());
            Call(main, "PasteElement_Click", null, new RoutedEventArgs());
            var copies = page.Elements.Where(item => item.Type == BoardElementType.DynamicGeometry).ToList();
            Assert(copies.Count == 2 && copies[0].Id != copies[1].Id &&
                copies[1].DynamicGeometry.Constraint == DynamicGeometryConstraint.RightAngleAtA &&
                !ReferenceEquals(copies[0].DynamicGeometry, copies[1].DynamicGeometry),
                "Copy/paste did not preserve an independent dynamic geometry model.");
            double originalA = copies[0].DynamicGeometry.A.X;
            copies[1].DynamicGeometry.MovePoint("A", copies[1].DynamicGeometry.A.X + 7, copies[1].DynamicGeometry.A.Y);
            Assert(copies[0].DynamicGeometry.A.X == originalA,
                "Editing a pasted geometry changed its source object.");
            Call(main, "RenderAll");
            Assert(!Get<TextBox>(main, "ElementWidthTextBox").IsEnabled &&
                !Get<TextBox>(main, "ElementHeightTextBox").IsEnabled,
                "Fixed-size dynamic geometry incorrectly exposed editable dimensions.");

            Call(main, "RenderAll");
            byte[] pagePixels = ExportPixels(main);
            Assert(!pagePixels.SequenceEqual(blankPixels), "Page PNG export omitted dynamic geometry.");
            BitmapSource thumbnail = (BitmapSource)CoursewareThumbnailRenderer.Render(document, page, 960, 540);
            var pixels = new byte[thumbnail.PixelWidth * thumbnail.PixelHeight * 4];
            thumbnail.CopyPixels(pixels, thumbnail.PixelWidth * 4, 0);
            Assert(!pixels.SequenceEqual(blankThumbnailPixels), "Courseware thumbnail omitted dynamic geometry.");

            string path = Path.Combine(_directory, "dynamic-geometry.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
                Assert(reopened.Pages[0].Elements.Count(item => item.Type == BoardElementType.DynamicGeometry) == 2 &&
                    reopened.Pages[0].Elements.All(item => item.Type != BoardElementType.DynamicGeometry ||
                        Math.Abs(item.DynamicGeometry.Measure().AngleA - 90) < .001),
                    "Dynamic geometry objects did not survive save/reopen with their constraints.");
        }


    }
}
