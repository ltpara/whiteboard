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
                "The solid geometry command did not create a fixed-size model.");

            SolidGeometryControl control = FindSolidGeometryControl(main, element);
            Assert(control != null, "The canvas did not instantiate the solid geometry editor.");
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
            Assert(element.SolidGeometry.SectionEnabled && element.SolidGeometry.SectionPosition == 0.68,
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

            Call(main, "RenderAll");
            Assert(!Get<TextBox>(main, "ElementWidthTextBox").IsEnabled &&
                !Get<TextBox>(main, "ElementHeightTextBox").IsEnabled,
                "Fixed-size solid geometry exposed editable dimensions.");
            byte[] pagePixels = ExportPixels(main);
            Assert(!pagePixels.SequenceEqual(blankPixels), "Page PNG export omitted solid geometry.");
            BitmapSource thumbnail = (BitmapSource)CoursewareThumbnailRenderer.Render(document, page, 960, 540);
            Assert(!CopyPixels(thumbnail).SequenceEqual(blankThumbnailPixels),
                "The courseware thumbnail omitted solid geometry.");

            string path = Path.Combine(_directory, "solid-geometry.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
            {
                var restored = reopened.Pages[0].Elements.Where(item => item.Type == BoardElementType.SolidGeometry).ToList();
                Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion && restored.Count == 2 &&
                    restored.All(item => item.SolidGeometry.Kind == SolidGeometryKind.StackedCubes &&
                        item.SolidGeometry.SectionEnabled && item.SolidGeometry.StackColumns == 3 &&
                        item.SolidGeometry.StackRows == 2 && item.SolidGeometry.StackLayers == 4) &&
                    restored[0].SolidGeometry.YawDegrees == afterRotation.YawDegrees &&
                    restored[1].SolidGeometry.YawDegrees == afterRotation.YawDegrees + 5,
                    "Solid geometry settings did not survive save and reopen.");
            }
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
