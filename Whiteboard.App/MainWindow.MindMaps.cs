using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private string _mindId, _nodeId;
        private MindMapView _movingMap;
        private Point _nodeStart;
        private readonly Dictionary<string, HashSet<string>> _mapVisibility = new Dictionary<string, HashSet<string>>();
        private BoardElement SelectedMap => !_isTeachingMode && SingleTarget?.MindMap != null ? SingleTarget : null;
        private MindMapView TreeViewFor(BoardElement item) => BoardCanvas.Children.OfType<MindMapView>().FirstOrDefault(v => (string)v.Tag == item.Id);

        private void MindMenu_Click(object sender, RoutedEventArgs e) => MindMenu.IsOpen = !MindMenu.IsOpen;

        private void AddTree_Click(object sender, RoutedEventArgs e)
        {
            MindMenu.IsOpen = false;
            if (_isTeachingMode) return;
            SetActiveTool(BoardTool.Select);
            AddElement(new BoardElement
            {
                Type = BoardElementType.MindMap, MindMap = BoardMindMap.Create(), Id = Guid.NewGuid().ToString("N"),
                Width = _document.CanvasWidth * .74, Height = _document.CanvasHeight * .74,
                Left = _document.CanvasWidth * .13, Top = _document.CanvasHeight * .13, Opacity = 1
            }, "插入树形导图");
            ShowInspector(PropertiesTab);
            BoardCanvas.Focus();
        }

        private void UpdateMindPanel()
        {
            var item = SelectedMap;
            MindCard.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
            foreach (var view in BoardCanvas.Children.OfType<MindMapView>())
            {
                if (view.SelectedId == null) continue;
                view.SelectedId = null;
                view.InvalidateVisual();
            }
            if (item == null) return;
            var map = item.MindMap;
            var surface = TreeViewFor(item);
            if (_mindId != item.Id || !map.InitiallyVisible().Contains(_nodeId)) _nodeId = map.Root.Id;
            _mindId = item.Id;
            var node = map.Find(_nodeId);
            if (surface != null && !item.IsLocked)
            {
                surface.SelectedId = node.Id;
                surface.InvalidateVisual();
            }
            MindLabel.Text = node.Text;
            MindLabel.ToolTip = node.Text;
            MindCommands.IsEnabled = TreeLayout.IsEnabled = TreeTheme.IsEnabled = !item.IsLocked;
            RemoveNode.IsEnabled = AddSibling.IsEnabled = node.ParentId != null;
            ToggleBranch.IsEnabled = map.Children(node.Id).Any();
            ToggleBranch.Content = node.Collapsed ? "展开分支" : "折叠分支";
            ClearNodeImage.IsEnabled = node.PictureId != null;
            TreeLayout.SelectedIndex = (int)map.Layout;
            TreeTheme.SelectedIndex = map.Theme;
        }

        internal void SelectNode(BoardElement item, string id)
        {
            if (_isTeachingMode || item.IsLocked || item.MindMap == null || !item.MindMap.InitiallyVisible().Contains(id)) return;
            _mindId = item.Id;
            _nodeId = id;
            SelectOnly(item.Id);
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
            BoardCanvas.Focus();
        }

        private bool HandleMindDown(MindMapView view, BoardElement item, MouseButtonEventArgs e)
        {
            if (_activeTool != BoardTool.Select || Keyboard.Modifiers != ModifierKeys.None) return false;
            var point = e.GetPosition(view);
            string id = view.HitNode(point);
            if (id == null) return false;
            if (_isTeachingMode)
            {
                if (item.Interaction != null || !CanUsePlaybackLink || !item.MindMap.Children(id).Any()) return false;
                RevealBranch(item, id);
                return true;
            }
            if (item.IsLocked || !string.IsNullOrEmpty(item.GroupId) && e.ClickCount != 2 ||
                _selectedElementIds.Count > 1 && _selectedElementIds.Contains(item.Id) && e.ClickCount == 1) return false;
            SelectNode(item, id);
            if (e.ClickCount == 2) RenameMindNode();
            else if (id != item.MindMap.Root.Id && view.CaptureMouse()) BeginNodeDrag(view, point);
            return true;
        }

        internal void BeginNodeDrag(MindMapView view, Point point)
        {
            if (SelectedMap == null || SelectedMap.IsLocked || _nodeId == SelectedMap.MindMap.Root.Id ||
                SelectedMap.Id != (string)view.Tag || view.HitNode(point) != _nodeId) return;
            _movingMap = view;
            _nodeStart = point;
        }

        internal void MoveNodeDrag(Point point)
        {
            var view = _movingMap;
            if (view == null) return;
            var id = (point - _nodeStart).Length < SystemParameters.MinimumHorizontalDragDistance ? null : view.HitNode(point);
            view.DropTarget = id == _nodeId ? null : id;
            if (view.DropTarget != null) view.DropPosition = view.DropAt(id, point);
            view.InvalidateVisual();
        }

        internal void EndNodeDrag(bool apply)
        {
            var view = _movingMap;
            if (view == null) return;
            _movingMap = null;
            string target = view.DropTarget;
            view.DropTarget = null;
            view.InvalidateVisual();
            if (view.IsMouseCaptured) view.ReleaseMouseCapture();
            if (apply && target != null && SelectedMap?.Id == (string)view.Tag)
                ChangeTree("移动分支", (tree, node) => { tree.Move(node.Id, target, view.DropPosition); return node.Id; });
        }

        private void ChangeTree(string action, Func<BoardMindMap, MindNode, string> change, BoardAsset picture = null)
        {
            var item = SelectedMap;
            if (item == null || item.IsLocked) return;
            var previous = item.MindMap;
            string oldId = _nodeId, selected;
            var next = previous.Clone();
            try
            {
                selected = change(next, next.Find(oldId));
                next.Validate();
            }
            catch (InvalidOperationException error) { ResourceMessage(error.Message); return; }
            var assets = ReferencedPictures(new[] { item }).ToList();
            if (picture != null) assets.Add(picture);
            void Set(BoardMindMap map, string id)
            {
                item.MindMap = map;
                if (SelectedMap == item) _nodeId = id;
                var wanted = new HashSet<string>(item.ImageAssetIds);
                foreach (var asset in assets)
                {
                    if (wanted.Contains(asset.Id)) RestorePicture(asset);
                    else RemoveAssetIfUnused(asset.Id);
                }
            }
            _history.Execute(new UndoableCommand(action, () => Set(next, selected), () => Set(previous, oldId)));
            BoardCanvas.Focus();
        }

        private void RenameMindNode()
        {
            var node = SelectedMap?.MindMap.Find(_nodeId);
            if (node == null || SelectedMap.IsLocked) return;
            var dialog = new CoursewareNameDialog(node.Text, "修改导图主题", "主题文字") { Owner = this };
            dialog.NameTextBox.MaxLength = BoardMindMap.MaximumText;
            if (dialog.ShowDialog() == true) SetNodeText(dialog.CoursewareName.Trim());
        }

        internal void SetNodeText(string text) => ChangeTree("修改导图主题", (map, node) => { node.Text = text; return node.Id; });

        internal bool HandleMindKey(Key key)
        {
            var item = SelectedMap;
            if (item == null || item.IsLocked || _activeTool != BoardTool.Select) return false;
            if (key == Key.F2) RenameMindNode();
            else if (key == Key.Tab || key == Key.Enter)
                ChangeTree("新增导图主题", (tree, node) => tree.Add(node.Id, key == Key.Tab || node.ParentId == null).Id);
            else if (key == Key.Delete && _nodeId != item.MindMap.Root.Id)
                ChangeTree("删除导图分支", (tree, node) => tree.RemoveBranch(node.Id));
            else return false;
            return true;
        }

        private void MindCommand_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedMap == null || SelectedMap.IsLocked) return;
            if (sender == RenameNode) RenameMindNode();
            else if (sender == RemoveNode) HandleMindKey(Key.Delete);
            else if (sender == AddSibling) HandleMindKey(Key.Enter);
            else if (sender == AddChildNode) HandleMindKey(Key.Tab);
            else if (sender == ToggleBranch) ChangeTree("折叠或展开分支", (tree, node) => { node.Collapsed = !node.Collapsed; return node.Id; });
            else if (sender == ExpandTree) ChangeTree("展开整张导图", (tree, node) =>
            {
                foreach (var current in tree.Nodes) current.Collapsed = false;
                return node.Id;
            });
            else if (sender == ClearNodeImage) SetNodePicture(null);
            else if (sender == SetNodeImage)
            {
                var dialog = new OpenFileDialog { Title = "选择节点图片", Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.gif", CheckFileExists = true };
                if (dialog.ShowDialog(this) != true) return;
                try { SetNodePicture(dialog.FileName); }
                catch (Exception error) { ResourceMessage("无法读取节点图片。" + error.Message); }
            }
        }

        internal void SetNodePicture(string path)
        {
            if (SelectedMap == null || SelectedMap.IsLocked) return;
            BoardAsset picture = null;
            if (path != null)
            {
                var file = new FileInfo(path);
                if (file.Length < 1 || file.Length > BoardAsset.MaximumContentLength) throw new InvalidDataException("图片不得超过 20 MB。");
                picture = new BoardAsset { Id = Guid.NewGuid().ToString("N"), FileName = file.Name,
                    ContentType = GetImageContentType(file.Extension), Data = File.ReadAllBytes(path) };
                DecodeImage(picture.Data);
            }
            ChangeTree("更改节点配图", (tree, node) => { node.PictureId = picture?.Id; return node.Id; }, picture);
        }

        private void MindStyle_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || SelectedMap == null || !(sender is ComboBox box) || box.SelectedIndex < 0) return;
            int index = box.SelectedIndex;
            ChangeTree("修改导图样式", (tree, node) =>
            {
                if (sender == TreeLayout) tree.Layout = (MindLayout)index;
                else tree.Theme = index;
                return node.Id;
            });
        }

        private void ExportTree_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedMap == null) return;
            var dialog = new SaveFileDialog { Title = "导出完整导图", Filter = "PNG 图片|*.png", DefaultExt = ".png",
                FileName = MakeSafeFileName(SelectedMap.MindMap.Root.Text) + ".png" };
            if (dialog.ShowDialog(this) != true) return;
            try { ExportMapPng(dialog.FileName); }
            catch (Exception error) { ResourceMessage("导出导图失败。" + error.Message); }
        }

        internal void ExportMapPng(string path)
        {
            var item = SelectedMap;
            if (item == null) return;
            var view = new MindMapView(item, GetImageSource, 1, new HashSet<string>(item.MindMap.Nodes.Select(n => n.Id)));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(view.Export()));
            using (var file = File.Create(path)) encoder.Save(file);
        }

        // Class progress is transient, including when saving a separate classroom copy.
        private HashSet<string> MapVisibility(BoardElement item)
        {
            if (!_isTeachingMode) return null;
            if (!_mapVisibility.TryGetValue(item.Id, out var visible)) _mapVisibility[item.Id] = visible = item.MindMap.InitiallyVisible();
            return visible;
        }

        private BoardElement ActiveTeachingMap()
        {
            if (!CanUseTeachingTools || _playback == null) return null;
            bool Visible(BoardElement item) => item?.MindMap != null && !_playback.Pose(item.Id).Hidden && TreeViewFor(item)?.Opacity > 0;
            return Visible(SingleTarget) ? SingleTarget : ActivePage.Elements.FirstOrDefault(Visible);
        }

        internal void RevealBranch(BoardElement item, string id)
        {
            if (!CanUsePlaybackLink || item.MindMap == null || _playback.Pose(item.Id).Hidden) return;
            var tree = item.MindMap;
            var visible = MapVisibility(item);
            if (!visible.Contains(id)) return;
            var children = tree.Children(id).Select(n => n.Id).ToArray();
            if (children.All(visible.Contains)) visible.ExceptWith(tree.BreadthFirst(tree.Find(id)).Skip(1).Select(n => n.Id));
            else visible.UnionWith(children);
            TreeViewFor(item)?.ArrangeTree(visible);
        }

        private void RevealMap_Click(object sender, RoutedEventArgs e)
        {
            TeachingToolsPopup.IsOpen = false;
            var item = ActiveTeachingMap();
            if (item == null) return;
            var tree = item.MindMap;
            var visible = MapVisibility(item);
            if (sender == MapReset)
            {
                visible.Clear();
                visible.Add(tree.Root.Id);
            }
            else
            {
                var level = new List<MindNode> { tree.Root };
                do { level = level.SelectMany(n => tree.Children(n.Id)).ToList(); }
                while (level.Count > 0 && level.All(n => visible.Contains(n.Id)));
                if (level.Count == 0) { ResourceMessage("这张导图已全部展开。"); return; }
                if (sender == MapNext) visible.Add(level.First(n => !visible.Contains(n.Id)).Id);
                else visible.UnionWith(level.Select(n => n.Id));
            }
            TreeViewFor(item)?.ArrangeTree(visible);
        }
    }
}
