using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static int PicturePixel(BitmapSource image, int x, int y)
        {
            var color = new int[1];
            new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), color, 4, 0);
            return color[0];
        }

        private static BitmapSource PictureRender(FrameworkElement view, int width, int height, int extra = 0)
        {
            view.Measure(new Size(width, height));
            view.Arrange(new Rect(0, 0, width, height));
            var bitmap = new RenderTargetBitmap(width + extra, height + extra, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(view);
            return bitmap;
        }

        private static void PictureEditingPreservesOriginal()
        {
            const int red = unchecked((int)0xffff0000), blue = unchecked((int)0xff0000ff), green = unchecked((int)0xff00ff00), white = -1;
            var pixels = new int[200 * 100];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = i < 10000 ? (i % 200 < 100 ? red : blue) : (i % 200 < 100 ? green : white);
            pixels[80 * 200 + 130] = unchecked((int)0xfffafafa);
            var bitmap = BitmapSource.Create(200, 100, 96, 96, PixelFormats.Bgra32, null, pixels, 800);
            bitmap.Freeze();
            var doc = BoardDocument.CreateNew();
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "pictures")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            var clipboard = new DataObject(DataFormats.Bitmap, bitmap);
            Assert(window.PasteImage(clipboard), "Bitmap clipboard data not recognized.");
            var asset = doc.Assets.Single();
            var item = doc.Pages[0].Elements.Single();
            Assert(window.PictureCard.Visibility == Visibility.Visible && item.Width == 200 && item.Height == 100, "Image panel or initial size missing.");
            var buttons = Get<Dictionary<string, Button>>(window, "_pageButtons");
            var before = buttons[doc.Pages[0].Id];
            var editor = new PictureEditor(item, bitmap);
            PictureRender((FrameworkElement)editor.Content, 780, 540);
            editor.SelectArea(new Point(1, 1), new Point(.5, 0));
            Assert(item.Picture == null && editor.Draft.Width == .5, "Pending crop modified original image.");
            var preview = PictureRender((PictureView)editor.PreviewHost.Child, 200, 100);
            Assert(PicturePixel(preview, 90, 25) == blue && PicturePixel(preview, 10, 25) == 0, "Expected right half of original in preview.");
            window.ApplyPictureSettings(item, editor.Draft);
            Assert(!ReferenceEquals(buttons[doc.Pages[0].Id], before), "Crop did not invalidate thumbnail.");
            var canvas = PictureRender(PlaybackVisual(window, item), 200, 100);
            Assert(PicturePixel(canvas, 65, 20) == blue && PicturePixel(canvas, 130, 80) == white && PicturePixel(canvas, 15, 25) == 0,
                "Canvas crop was stretched or used the wrong side.");
            var home = (BitmapSource)CoursewareThumbnailRenderer.Render(doc, doc.Pages[0], 960, 540);
            Assert(PicturePixel(home, (int)item.Left + 65, (int)item.Top + 20) == blue, "Home thumbnail did not apply crop.");
            editor.CircleMode.IsChecked = true;
            editor.CircleMode.RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent));
            var circle = PictureRender(new PictureView(bitmap, editor.Draft), 200, 100);
            Assert(PicturePixel(circle, 52, 2) == 0 && PicturePixel(circle, 100, 20) == blue, "Circular crop leaked outside pixels.");
            editor.SelectArea(new Point(.1, .1), new Point(.5, .9));
            Assert(Math.Abs(editor.Draft.Width - .4) < .001, "Cannot adjust crop.");
            ClickInspector(editor.ResetCrop);
            Assert(editor.Draft.Width == 1 && !editor.Draft.Circle && editor.Draft.X == 0, "Reset did not remove crop.");
            editor.Pick(new Point(.85, .75));
            Assert(editor.Draft.TransparentColor == "#FFFFFF" && editor.ResetKey.IsEnabled, "Wrong sample color.");
            editor.Tolerance.Value = 8;
            preview = PictureRender((PictureView)editor.PreviewHost.Child, 200, 100);
            Assert(PicturePixel(preview, 130, 80) == 0 && PicturePixel(preview, 170, 80) == 0 && PicturePixel(preview, 80, 80) == green,
                "Color tolerance or alpha incorrect in preview.");
            ClickInspector(editor.ResetKey);
            Assert(editor.Draft.TransparentColor == null && PicturePixel(bitmap, 170, 80) == white, "Original pixels changed or key not cleared.");
            editor.Thickness.Value = 4;
            editor.Radius.Value = 20;
            editor.Shadow.IsChecked = true;
            editor.Reflection.IsChecked = true;
            editor.Reflection.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            var styled = PictureRender(new PictureView(bitmap, editor.Draft), 200, 100, 50);
            Assert((PicturePixel(styled, 50, 2) & 0xffffff) == 0x1466a4 && (uint)PicturePixel(styled, 0, 0) >> 24 < 128,
                "Image border or corner radius not applied.");
            Assert(PicturePixel(styled, 202, 45) != 0, "Shadow was clipped.");
            int near = PicturePixel(styled, 50, 115), far = PicturePixel(styled, 50, 137);
            Assert((near & 0xff00) != 0 && ((uint)near >> 24) > ((uint)far >> 24) && far != 0, $"Reflection did not fade under the image: {near:X8} / {far:X8}.");
            editor.Pick(new Point(.85, .75));
            window.ApplyPictureSettings(item, editor.Draft);
            editor.Close();
            history.Undo();
            Assert(item.Picture.Width == .5 && !item.Picture.Shadow, "Undo did not restore crop.");
            history.Redo();
            ClickInspector(window.FlipHorizontal);
            ClickInspector(window.FlipVertical);
            var flipped = PictureRender(PlaybackVisual(window, item), 200, 100);
            Assert(PicturePixel(flipped, 150, 75) == red && PicturePixel(flipped, 150, 25) == green && PicturePixel(flipped, 50, 75) == blue,
                "Image did not flip on both axes.");
            window.PictureAspect.IsChecked = true;
            window.PictureAspect.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            window.ElementHeightTextBox.Text = "140";
            Call(window, "CommitSelectedElementGeometry");
            Assert(item.Width == 280 && item.Height == 140 && item.Picture.LockAspect, "Aspect ratio lost on numeric resize.");
            Set(window, "_transformStartLeft", item.Left); Set(window, "_transformStartTop", item.Top);
            Set(window, "_transformStartWidth", item.Width); Set(window, "_transformStartHeight", item.Height);
            var handleType = typeof(MainWindow).GetField("_activeTransformHandle", PrivateInstance).FieldType;
            Set(window, "_activeTransformHandle", Enum.Parse(handleType, "NorthWest"));
            Call(window, "ResizeElement", item, -40d, -10d);
            Assert(item.Width == 320 && item.Height == 160 && item.Left == 60 && item.Top == 70, "Corner resize changed anchor or ratio.");
            Call(window, "RenderAll");
            var original = Path.Combine(_directory, "original.png");
            var edited = Path.Combine(_directory, "edited.png");
            window.SavePictureFile(original, true);
            window.SavePictureFile(edited, false);
            var saved = new BitmapImage();
            saved.BeginInit();
            saved.CacheOption = BitmapCacheOption.OnLoad;
            saved.UriSource = new Uri(edited);
            saved.EndInit();
            Assert(File.ReadAllBytes(original).SequenceEqual(asset.Data) && saved.PixelHeight > 130 && PicturePixel(saved, 160, 80) == red,
                "Original export changed bytes or rendered PNG omitted image effects.");
            Call(window, "CopySelectedElement");
            ClickInspector(window.PasteElementButton);
            var copy = doc.Pages[0].Elements.Last();
            Assert(copy.Id != item.Id && !ReferenceEquals(copy.Picture, item.Picture) && copy.Picture.FlipX && doc.Assets.Count == 1,
                "Copy must share only the image bytes.");
            window.ReplacePictureFile(edited);
            Assert(item.AssetId != copy.AssetId && copy.Left == item.Left + 20 && copy.Width == item.Width && copy.Height == item.Height &&
                copy.Picture.Reflection && doc.Assets.Count == 2, "Replace lost layout or changed shared source.");
            history.Undo();
            Assert(doc.Assets.Count == 1 && copy.AssetId == item.AssetId, "Undo replacement left an orphan asset.");
            history.Redo();
            var store = new BoardDocumentStore();
            var path = Path.Combine(_directory, "picture-settings.wboard");
            store.Save(path, doc);
            using (var reopened = store.Open(path))
            {
                var restored = reopened.Pages[0].Elements.Last().Picture;
                Assert(restored.FlipX && restored.FlipY && restored.LockAspect && restored.BorderWidth == 4 && restored.CornerRadius == 20 &&
                    restored.Reflection && restored.Shadow && restored.TransparentColor == "#FFFFFF" && restored.Tolerance == 8,
                    "Picture settings lost on save and reopen.");
            }
            Call(window, "DeleteSelectedElement");
            Assert(doc.Assets.Count == 1 && doc.Assets.Single() == asset, "Deleting replacement left unused data.");
            history.Undo();
            Assert(doc.Assets.Count == 2 && doc.Pages[0].Elements.Last() == copy, "Undo delete lost embedded replacement.");
            var png = new DataObject();
            png.SetData("PNG", new MemoryStream(asset.Data));
            Assert(window.PasteImage(png) && doc.Assets.Count == 3, "PNG clipboard stream not recognized.");
            history.Undo();
            Assert(doc.Assets.Count == 2, "Undo paste leaked PNG.");
            Call(window, "EnterTeachingMode");
            var live = Get<BoardDocument>(window, "_document");
            Assert(!window.PasteImage(png) && live.Pages[0].Elements[0].Picture.FlipY && live.Pages[0].Elements[0].Picture != item.Picture,
                "Classroom copy changed picture or accepted authoring paste.");
            Call(window, "ExitTeachingMode");
            doc.Validate();
        }
    }
}
