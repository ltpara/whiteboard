using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void TreeEditingAndPresentation()
        {
            var doc = BoardDocument.CreateNew();
            var page = doc.Pages[0];
            doc.Pages.Add(BoardPage.Create("再回到导图"));
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "tree")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            ClickInspector(window.AddTree);
            var item = page.Elements.Single();
            var root = item.MindMap.Root.Id;
            string[] initial = item.MindMap.Children(root).Select(n => n.Id).ToArray();
            MindMapView Surface() => (MindMapView)PlaybackVisual(window, item);
            Point Center(string id)
            {
                var r = Surface().NodeBounds(id);
                return new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            }
            void Drag(string id, string target, bool before = false, bool cancel = false)
            {
                var surface = Surface();
                window.SelectNode(item, id);
                window.BeginNodeDrag(surface, Center(id));
                var point = Center(target);
                if (before) point.Y = surface.NodeBounds(target).Top + 1;
                window.MoveNodeDrag(point);
                Assert(surface.DropTarget == target && surface.DropPosition == (before ? MindDrop.Before : MindDrop.Child), "Incorrect drop preview.");
                window.EndNodeDrag(!cancel);
            }
            Assert(initial.Length == 3 && Surface().SelectedId == root && window.MindCard.Visibility == Visibility.Visible, "Tree inspector or root missing.");
            var rail = Get<Dictionary<string, Button>>(window, "_pageButtons");
            var card = rail[page.Id];
            window.SelectNode(item, initial[0]);
            Assert(window.HandleMindKey(Key.Enter), "Sibling shortcut missing.");
            string sibling = Surface().SelectedId;
            window.SetNodeText("阶段二");
            Assert(window.HandleMindKey(Key.Tab), "Child shortcut missing.");
            string child = Surface().SelectedId;
            window.SetNodeText(new string('课', 80));
            Assert(item.MindMap.Children(root).ElementAt(1).Id == sibling && item.MindMap.Find(child).ParentId == sibling &&
                item.MindMap.Find(child).Text.Length == 80 && rail[page.Id] != card, "Sibling order, child or thumbnail invalid.");
            var stable = item.MindMap;
            window.SetNodeText("  ");
            Assert(item.MindMap == stable, "Blank node replaced valid text.");
            Drag(sibling, child);
            Assert(item.MindMap == stable && window.ResourceNotice.Visibility == Visibility.Visible, "Cycle accepted.");
            Drag(child, initial[1], cancel: true);
            Assert(item.MindMap == stable, "Canceled drag modified the tree.");
            Drag(child, initial[1]);
            Assert(item.MindMap.Find(child).ParentId == initial[1] && Math.Abs(Center(child).Y - Center(initial[1]).Y) < 1,
                "Reparenting did not update layout.");
            history.Undo();
            Assert(item.MindMap.Find(child).ParentId == sibling, "Undo lost the original parent.");
            history.Redo();
            Drag(initial[1], initial[0], true);
            Assert(item.MindMap.Children(root).First().Id == initial[1] && Center(initial[1]).Y < Center(initial[0]).Y,
                "Dropping before sibling did not reorder the branch.");
            window.TreeLayout.SelectedIndex = 1;
            Assert(Center(root).Y < Center(initial[0]).Y && Center(initial[1]).X < Center(initial[0]).X, "Vertical layout failed.");
            window.TreeLayout.SelectedIndex = 2;
            window.TreeTheme.SelectedIndex = 1;
            Assert(Center(root).X > Center(initial[0]).X && item.MindMap.Theme == 1, "Left layout or theme failed.");
            var picture = Path.Combine(_directory, "map.gif");
            File.WriteAllBytes(picture, GifSample());
            window.SelectNode(item, child);
            window.SetNodePicture(picture);
            var asset = doc.Assets.Single();
            Assert(item.MindMap.Find(child).PictureId == asset.Id, "Node picture not embedded.");
            ClickInspector(window.ClearNodeImage);
            Assert(doc.Assets.Count == 0, "Unused node picture left in lesson.");
            history.Undo();
            window.SelectNode(item, initial[1]);
            ClickInspector(window.RemoveNode);
            Assert(item.MindMap.Find(child) == null && doc.Assets.Count == 0, "Deleting branch did not free its image.");
            history.Undo();
            Assert(doc.Assets.Single().Id == asset.Id && item.MindMap.Find(child).PictureId == asset.Id, "Undo lost node image.");
            var store = new BoardDocumentStore();
            var file = Path.Combine(_directory, "map.wboard");
            store.Save(file, doc);
            var preview = store.ReadPreview(file);
            var image = (BitmapSource)CoursewareThumbnailRenderer.Render(preview, 960, 540);
            int Count(BitmapSource bitmap, int rgb)
            {
                var pixels = new int[bitmap.PixelWidth * bitmap.PixelHeight];
                new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0).CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                return pixels.Count(color => (color & 0xffffff) == rgb);
            }
            Assert(preview.Assets.Single().Id == asset.Id && Count(image, 0xff0000) > 10 && Count(image, 0x08715f) > 100,
                "The home preview lost node picture or theme.");
            Call(window, "CopySelectedElement");
            Call(window, "PasteClipboardElement");
            var clone = page.Elements.Last();
            Assert(clone != item && clone.MindMap.Find(child) != item.MindMap.Find(child) && doc.Assets.Count == 1, "Tree copy is shallow or duplicated its image.");
            window.SelectNode(clone, child);
            ClickInspector(window.ClearNodeImage);
            Assert(doc.Assets.Count == 1 && item.MindMap.Find(child).PictureId == asset.Id, "Changing a copy discarded a shared image.");
            history.Undo();
            history.Undo();
            window.SelectNode(item, root);
            ClickInspector(window.ToggleBranch);
            Assert(Surface().VisibleIds.Count() == 1, "Collapsing root failed.");
            store.Save(file, doc);
            using (var opened = store.Open(file))
            {
                var saved = opened.Pages[0].Elements[0].MindMap;
                Assert(saved.Root.Collapsed && saved.Layout == MindLayout.Left && saved.Find(child).PictureId == asset.Id &&
                    saved.Children(root).First().Id == initial[1], "Tree order or state lost during save.");
            }
            string export = Path.Combine(_directory, "tree-only.png");
            window.ExportMapPng(export);
            using (var stream = File.OpenRead(export))
            {
                var standalone = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Assert(Count(standalone, 0xff0000) > 100 && Count(standalone, 0x1e90ff) == 0 && Surface().VisibleIds.Count() == 1,
                    "Standalone export omitted collapsed content, included selection or modified the lesson.");
            }
            Call(window, "EnterTeachingMode");
            var live = Get<BoardDocument>(window, "_document").Pages[0].Elements.Single();
            Assert(Surface().VisibleIds.Count() == 1 && !window.HandleMindKey(Key.Tab), "Presentation did not respect initial collapse or editing lock.");
            ClickInspector(window.MapNext);
            Assert(Surface().VisibleIds.Count() == 2, "Single reveal should show one node.");
            ClickInspector(window.MapLevel);
            Assert(Surface().VisibleIds.Count() == 5 && !Surface().VisibleIds.Contains(child), "Mixed step and level reveal skipped a level.");
            ClickInspector(window.MapReset);
            ClickInspector(window.MapLevel);
            Assert(Surface().VisibleIds.Count() == 5 && !Surface().VisibleIds.Contains(child), "Level reveal leaked a grandchild.");
            window.RevealBranch(live, initial[1]);
            Assert(Surface().VisibleIds.Count() == 6 && live.MindMap.Root.Collapsed, "Classroom reveal changed saved collapse state.");
            Call(window, "NavigateTeachingPage", 1);
            Call(window, "NavigateTeachingPage", -1);
            Assert(Surface().VisibleIds.Count() == 6, "Page navigation lost class reveal progress.");
            Call(window, "ExitTeachingMode");
            Call(window, "EnterTeachingMode");
            Assert(Surface().VisibleIds.Count() == 1 && item.MindMap.Root.Collapsed, "A new class inherited the previous reveal progress.");
            Call(window, "ExitTeachingMode");
            doc.Validate();
            void Reject(Action action)
            {
                try { action(); }
                catch (InvalidOperationException) { return; }
                throw new InvalidOperationException("Malformed mind map accepted.");
            }
            var invalid = item.MindMap.Clone();
            invalid.Find(initial[1]).ParentId = child;
            Reject(invalid.Validate);
            invalid.Find(initial[1]).ParentId = "missing";
            Reject(invalid.Validate);
            invalid.Find(initial[1]).Id = root;
            Reject(invalid.Validate);
            var deep = BoardMindMap.Create();
            string leaf = deep.Root.Id;
            for (int i = 1; i < BoardMindMap.MaximumLevels; i++) leaf = deep.Add(leaf, true).Id;
            Reject(() => deep.Add(leaf, true));
            deep.Validate();
        }
    }
}
