using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void ObjectMasksSurviveUndoAndReset()
        {
            var doc = BoardDocument.CreateNew();
            doc.Pages.Add(BoardPage.Create("第二页"));
            var shape = BoardElement.CreateShape(BoardElementType.Rectangle, 80, 100);
            shape.Width = 160; shape.Height = 100; shape.FillColor = "#FFFF0000";
            doc.Pages[0].Elements.Add(shape);
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "object-mask")), () => MessageBoxResult.Cancel);
            var pixels = Enumerable.Repeat(unchecked((int)0xff0000ff), 10000).ToArray();
            var asset = BitmapSource.Create(100, 100, 96, 96, PixelFormats.Bgra32, null, pixels, 400);
            window.PasteImage(new DataObject(DataFormats.Bitmap, asset));
            var image = doc.Pages[0].Elements.Last();
            image.Left = 300; image.Top = 100; image.Rotation = 90;
            foreach (var item in new[] { image, shape })
            {
                ChooseBoardElement(window, item);
                Assert(window.ObjectMaskCheckBox.Visibility == Visibility.Visible, "Mask setting missing.");
                window.ObjectMaskCheckBox.IsChecked = true;
                window.ObjectMaskCheckBox.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Assert(item.ObjectMask && ((ObjectMaskView)PlaybackVisual(window, item)).Content.Clip.IsEmpty(), "Unmasked authoring object.");
            }
            var prep = Get<CommandHistory>(window, "_history");
            prep.Undo();
            Assert(!shape.ObjectMask && image.ObjectMask, "Undo changed another object mask.");
            prep.Redo();
            string path = Path.Combine(_directory, "masked-object.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, doc);
            using (var saved = store.Open(path))
            {
                var home = (BitmapSource)CoursewareThumbnailRenderer.Render(saved, saved.Pages[0], 960, 540);
                Assert(saved.Pages[0].Elements.All(e => e.IsMasked) && PicturePixel(home, 160, 150) == -1 && PicturePixel(home, 350, 150) == -1,
                    "Saved masks disclosed a shape or a picture in home preview.");
            }
            Call(window, "EnterTeachingMode");
            var history = Get<CommandHistory>(window, "_history");
            var live = Get<BoardDocument>(window, "_document");
            ObjectMaskView Mask(BoardElement item) => (ObjectMaskView)PlaybackVisual(window, item);
            Assert(((BoardPage)Call(window, "NavigationPreview", live.Pages[0])).Elements.Count == 0, "Page picker revealed covered objects.");
            ClickInspector(window.TeachingEraserButton);
            Call(window, "StartInputGesture", new Point(130, 125), false);
            Call(window, "ProcessInputPoint", new Point(340, 125));
            Call(window, "FinishInputGesture");
            Assert(Mask(shape).Content.Clip.FillContains(new Point(80, 25)) && !Mask(shape).Content.Clip.FillContains(new Point(80, 80)) &&
                Mask(image).Content.Clip.FillContains(new Point(25, 75)) && !Mask(image).Content.Clip.FillContains(new Point(75, 25)),
                "Eraser did not use local coordinates on rotated picture or shape.");
            var view = PictureRender(Mask(shape), 160, 100);
            Assert(PicturePixel(view, 80, 25) == unchecked((int)0xffff0000) && PicturePixel(view, 80, 80) == 0, "Shape mask leaked pixels.");
            history.Undo();
            Assert(Mask(shape).Content.Clip.IsEmpty() && Mask(image).Content.Clip.IsEmpty(), "One swipe was not undone on both objects.");
            history.Redo();
            Call(window, "NavigateTeachingPage", 1);
            Call(window, "NavigateTeachingPage", -1);
            Assert(!Mask(image).Content.Clip.IsEmpty(), "Page navigation lost classroom reveal.");
            ClickInspector(window.TeachingPartialEraser);
            Call(window, "StartInputGesture", new Point(160, 180), false);
            Call(window, "FinishInputGesture");
            Assert(Mask(shape).Content.Clip.FillContains(new Point(80, 80)), "Local eraser missed shape.");
            history.Undo();
            Assert(!Mask(shape).Content.Clip.FillContains(new Point(80, 80)) && !Mask(shape).Content.Clip.IsEmpty(), "Local eraser undo cleared previous reveal.");
            Call(window, "ExitTeachingMode");
            Call(window, "EnterTeachingMode");
            Assert(Mask(shape).Content.Clip.IsEmpty() && Mask(image).Content.Clip.IsEmpty(), "Next class inherited revealed answers.");
            Call(window, "ExitTeachingMode");
        }

        private static void ClassroomClonesKeepSourceIndependent()
        {
            var doc = BoardDocument.CreateNew();
            var first = doc.Pages[0];
            var source = BoardElement.CreateShape(BoardElementType.Ellipse, 100, 120);
            source.Width = 100; source.Height = 80;
            first.Elements.Add(source);
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "clone")), () => MessageBoxResult.Cancel);
            ClickInspector(window.InteractionsTab);
            ChooseBoardElement(window, source);
            window.InteractionActionCombo.SelectedIndex = (int)InteractionAction.CloneSelf + 1;
            ClickInspector(window.ApplyInteraction);
            Assert(source.Interaction?.Action == InteractionAction.CloneSelf && window.InteractionTargetRow.Visibility == Visibility.Collapsed &&
                window.RepairInteractionButton.Visibility == Visibility.Collapsed, "Clone action requires a target or claims a broken reference.");
            source.IsLocked = true;
            Call(window, "CopySelectedElement");
            Call(window, "PasteClipboardElement");
            Assert(first.Elements.Last().Interaction.Action == InteractionAction.CloneSelf, "Copy lost clone action.");
            Get<CommandHistory>(window, "_history").Undo();
            Call(window, "Preview_Click", null, new RoutedEventArgs());
            Call(window, "TriggerPlaybackLink", source.Id);
            Assert(Get<BoardDocument>(window, "_document").Pages[0].Elements.Count == 1, "Read-only preview created an object.");
            Call(window, "ExitTeachingMode");
            Call(window, "EnterTeachingMode");
            var page = Get<BoardDocument>(window, "_document").Pages[0];
            var history = Get<CommandHistory>(window, "_history");
            Call(window, "TriggerPlaybackLink", source.Id);
            var copy = page.Elements.Last();
            Assert(page.Elements.Count == 2 && !copy.IsLocked && copy.GroupId == null && copy.Interaction == null && copy.Id != source.Id &&
                copy.Left > source.Left + source.Width, "Teaching clone remained locked, linked or over original.");
            Call(window, "TriggerPlaybackLink", copy.Id);
            Assert(page.Elements.Count == 2, "Copy cloned itself.");
            double start = copy.Left;
            MoveClassroomElement(window, copy.Id, 32, 17);
            Assert(copy.Left == start + 32 && page.Elements[0].Left == 100, "Copy drag moved the original.");
            ChooseBoardElement(window, copy);
            ClickInspector(Get<Canvas>(window, "_selectionAdorner").Children.OfType<Button>().Single(b => b.Name == "RemoveClone"));
            Assert(page.Elements.Single().Id == source.Id, "Delete copy also removed original.");
            history.Undo();
            Assert(page.Elements.Last() == copy && copy.Left == start + 32, "Undo did not restore the moved copy.");
            history.Undo();
            Assert(copy.Left == start, "Copy position undo failed.");
            history.Undo();
            Assert(page.Elements.Count == 1 && !history.CanUndo, "Undo clone crossed the teaching boundary.");
            history.Redo();
            Call(window, "TriggerPlaybackLink", source.Id);
            Assert(page.Elements.Count == 3 && page.Elements.Last().Id != copy.Id, "Repeated clone reused identity.");
            string saved = Path.Combine(_directory, "教具副本.wboard");
            Set(window, "_chooseSavePath", new Func<SaveFileDialog, bool, bool>((dialog, legacy) => { dialog.FileName = saved; return true; }));
            SetTeachingExit(window, TeachingExitChoice.SaveCopy);
            Call(window, "ExitTeachingMode");
            using (var record = new BoardDocumentStore().Open(saved))
                Assert(record.Pages[0].Elements.Count == 3 && record.Pages[0].Elements.First().Interaction.Action == InteractionAction.CloneSelf &&
                    record.Pages[0].Elements.Skip(1).All(e => e.Interaction == null), "Separate classroom copy lost independent objects.");
            Assert(first.Elements.Single() == source && source.IsLocked && source.Left == 100, "Copy changed original lesson.");
        }
    }
}
