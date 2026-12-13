using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private BoardAsset[] ReferencedPictures(IEnumerable<BoardElement> elements, string background = null) => elements
            .SelectMany(e => e.ImageAssetIds).Concat(new[] { background }).Where(id => id != null).Distinct()
            .Select(FindAsset).Where(asset => asset != null).ToArray();

        private void RestorePicture(BoardAsset picture)
        {
            if (picture != null && FindAsset(picture.Id) == null) _document.Assets.Add(picture);
        }

        private BoardElement SelectedPicture => !_isTeachingMode && SingleTarget?.Type == BoardElementType.Image ? SingleTarget : null;

        private void UpdatePicturePanel()
        {
            var item = SelectedPicture;
            PictureCard.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
            if (item == null) return;
            PictureActions.IsEnabled = !item.IsLocked;
            PictureAspect.IsChecked = item.Picture?.LockAspect == true;
            PictureName.Text = FindAsset(item.AssetId)?.FileName;
        }

        private void PictureAction_Click(object sender, RoutedEventArgs e)
        {
            var item = SelectedPicture;
            if (item == null || item.IsLocked) return;
            var settings = item.Picture?.Clone() ?? new PictureSettings();
            if (sender == PictureAspect) settings.LockAspect = PictureAspect.IsChecked == true;
            else if (sender == FlipHorizontal) settings.FlipX = !settings.FlipX;
            else if (sender == FlipVertical) settings.FlipY = !settings.FlipY;
            else
            {
                var editor = new PictureEditor(item, GetImageSource(item.AssetId)) { Owner = this };
                WindowSizing.FitOnFirstShow(editor);
                if (editor.ShowDialog() != true) return;
                settings = editor.Draft;
            }
            ApplyPictureSettings(item, settings);
        }

        internal void ApplyPictureSettings(BoardElement item, PictureSettings settings)
        {
            if (item == null || item != SelectedPicture || item.IsLocked) return;
            settings.Validate();
            var before = item.Picture;
            var after = settings.Clone();
            _history.Execute(new UndoableCommand("编辑图片", () => item.Picture = after, () => item.Picture = before));
        }

        private void ReplacePicture_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Title = "替换图片", Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.gif", CheckFileExists = true };
            if (dialog.ShowDialog(this) != true) return;
            try { ReplacePictureFile(dialog.FileName); }
            catch (Exception error) { ResourceMessage("无法替换图片。" + error.Message); }
        }

        private static BoardAsset ReadPicture(string path)
        {
            var file = new FileInfo(path);
            if (file.Length < 1 || file.Length > BoardAsset.MaximumContentLength) throw new InvalidDataException("图片文件必须小于 20 MB。");
            return new BoardAsset { Id = Guid.NewGuid().ToString("N"), FileName = file.Name,
                ContentType = GetImageContentType(file.Extension), Data = File.ReadAllBytes(path) };
        }

        internal void ReplacePictureFile(string path)
        {
            var item = SelectedPicture;
            if (item == null || item.IsLocked) return;
            var previous = FindAsset(item.AssetId);
            var next = ReadPicture(path);
            DecodeImage(next.Data);
            void Set(BoardAsset asset)
            {
                string oldId = item.AssetId;
                RestorePicture(asset);
                item.AssetId = asset.Id;
                RemoveAssetIfUnused(oldId);
            }
            _history.Execute(new UndoableCommand("替换图片", () => Set(next), () => Set(previous)));
        }

        [DllImport("user32.dll")]
        private static extern uint GetClipboardSequenceNumber();
        private uint _copySequence;
        private bool HasLocalCopy => _clipboardElements.Count > 0 || _clipboardStrokes.Count > 0;

        private void PasteSelectionOrPicture()
        {
            if (_isTeachingMode || _document == null) return;
            if (HasLocalCopy && _copySequence == GetClipboardSequenceNumber()) { PasteClipboardElement(); return; }
            try
            {
                if (PasteExternalData(Clipboard.GetDataObject())) return;
                if (HasLocalCopy) PasteClipboardElement();
                else ResourceMessage("剪贴板中没有可粘贴的图片、表格或白板对象。");
            }
            catch (Exception error) { ResourceMessage("无法粘贴。" + error.Message); }
        }

        internal bool PasteExternalData(IDataObject data)
        {
            if (data == null || _isTeachingMode) return false;
            if (data.GetDataPresent(DataFormats.UnicodeText) && data.GetData(DataFormats.UnicodeText) is string text &&
                PasteTable(text, SelectedTable != null && (text.Contains("\n") || text.Contains("\t")))) return true;
            return PasteImage(data);
        }

        internal bool PasteImage(IDataObject data)
        {
            if (data == null || _isTeachingMode) return false;
            // Prefer PNG over the legacy DIB fallback, which can lose transparency.
            BitmapSource source = null;
            if (data.GetDataPresent("PNG", false))
            {
                var raw = data.GetData("PNG", false);
                byte[] png = raw as byte[];
                if (raw is MemoryStream stream && stream.Length <= BoardAsset.MaximumContentLength) png = stream.ToArray();
                if (png != null && png.Length > 0 && png.Length <= BoardAsset.MaximumContentLength) source = DecodeImage(png);
            }
            if (source == null && data.GetDataPresent(DataFormats.Bitmap)) source = data.GetData(DataFormats.Bitmap) as BitmapSource;
            if (source == null) return false;
            var asset = PngAsset(source, "粘贴图片.png");
            InsertPicture(asset);
            return true;
        }

        private static BoardAsset PngAsset(BitmapSource image, string name)
        {
            if ((long)image.PixelWidth * image.PixelHeight > 25000000) throw new InvalidDataException("图片超过 2500 万像素，请缩小后再试。");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                if (stream.Length > BoardAsset.MaximumContentLength) throw new InvalidDataException("图片超过 20 MB，请缩小后再试。");
                return new BoardAsset { Id = Guid.NewGuid().ToString("N"), ContentType = "image/png", FileName = name, Data = stream.ToArray() };
            }
        }

        private void SavePicture_Click(object sender, RoutedEventArgs e)
        {
            var item = SelectedPicture;
            if (item == null) return;
            var asset = FindAsset(item.AssetId);
            bool original = sender == SaveOriginalPicture;
            string ext = original ? OriginalExtension(asset) : ".png";
            var dialog = new SaveFileDialog { FileName = Path.GetFileNameWithoutExtension(asset.FileName) + (original ? "" : "-编辑") + ext,
                DefaultExt = ext, OverwritePrompt = true, Filter = "图片 (*" + ext + ")|*" + ext };
            if (dialog.ShowDialog(this) != true) return;
            try { SavePictureFile(dialog.FileName, original); }
            catch (Exception error) { ResourceMessage("无法另存图片。" + error.Message); }
        }

        private static string OriginalExtension(BoardAsset asset)
        {
            switch (asset.ContentType)
            {
                case "image/png": return ".png";
                case "image/jpeg": return ".jpg";
                case "image/gif": return ".gif";
                case "image/bmp": return ".bmp";
                default: throw new InvalidDataException("原图格式不受支持。");
            }
        }

        internal void SavePictureFile(string path, bool original)
        {
            var item = SelectedPicture;
            if (item == null) return;
            var asset = FindAsset(item.AssetId);
            string ext = original ? OriginalExtension(asset) : ".png";
            if (!string.Equals(Path.GetExtension(path), ext, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请使用 " + ext + " 扩展名。");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    if (original) output.Write(asset.Data, 0, asset.Data.Length);
                    else
                    {
                        var source = PictureView.KeyColor(GetImageSource(item.AssetId), item.Picture);
                        var area = PictureView.Crop(source, item.Picture);
                        var size = PictureView.Fit(area.Size, new Rect(0, 0, Math.Max(1, item.Width), Math.Max(1, item.Height))).Size;
                        var drawing = new DrawingVisual();
                        using (var dc = drawing.RenderOpen())
                        {
                            dc.PushOpacity(item.Opacity);
                            dc.PushTransform(new RotateTransform(item.Rotation, size.Width / 2, size.Height / 2));
                            PictureView.Draw(dc, source, item.Picture, new Rect(size));
                            dc.Pop(); dc.Pop();
                        }
                        var bounds = drawing.ContentBounds;
                        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0) throw new InvalidDataException("图片大小无效。");
                        double factor = Math.Min(area.Width / size.Width, Math.Min(8000 / Math.Max(bounds.Width, bounds.Height),
                            Math.Sqrt(24900000 / (bounds.Width * bounds.Height))));
                        var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(bounds.Width * factor)),
                            Math.Max(1, (int)Math.Ceiling(bounds.Height * factor)), 96, 96, PixelFormats.Pbgra32);
                        drawing.Transform = new MatrixTransform(factor, 0, 0, factor, -bounds.X * factor, -bounds.Y * factor);
                        bitmap.Render(drawing);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        encoder.Save(output);
                    }
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
