using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private Func<string, bool> _confirmResource;
        private Action<string> _launchResource;
        private int _resourceRequest;

        private void InitializeExternalResources()
        {
            _confirmResource = target => MessageBox.Show(this, "即将通过系统默认应用打开以下内容，请确认来源可信。\n\n" + target,
                "打开课件资源", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
            _launchResource = target => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
        }

        private void CancelResourceRequest()
        {
            _resourceRequest++;
            ResourceNotice.Visibility = Visibility.Collapsed;
        }

        private void ResourceMessage(string message)
        {
            ResourceNoticeText.Text = message;
            ResourceNotice.Visibility = Visibility.Visible;
        }

        private void CloseResourceNotice_Click(object sender, RoutedEventArgs e) => CancelResourceRequest();

        private void ChooseAttachment_Click(object sender, RoutedEventArgs e)
        {
            if (_isTeachingMode) return;
            var replace = sender == EditResource ? SingleTarget : null;
            var dialog = new OpenFileDialog
            {
                Title = replace == null ? "插入课件附件" : "替换课件附件",
                Filter = "教学资料|*.pdf;*.txt;*.docx;*.xlsx;*.pptx", CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true) return;
            try { InsertMedia(dialog.FileName, replace, BoardElementType.Attachment); }
            catch (Exception error) { ResourceMessage("无法插入附件。" + error.Message); }
        }

        internal static string WebAddress(string text)
        {
            string value = text?.Trim();
            if (string.IsNullOrEmpty(value) || value.Length > 2048 || value.Any(char.IsControl) || value.Contains("\\") ||
                !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
                string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidDataException("请输入以 https:// 或 http:// 开头的完整网页地址，不包含账号或密码。");
            return uri.AbsoluteUri;
        }

        private void EditWebLink_Click(object sender, RoutedEventArgs e)
        {
            if (_isTeachingMode) return;
            var item = sender == EditResource ? SingleTarget : null;
            var dialog = new CoursewareNameDialog(item?.Content ?? "https://", item == null ? "插入网页链接" : "编辑网页链接",
                "网页地址（HTTP 或 HTTPS）") { Owner = this };
            dialog.NameTextBox.MaxLength = 2048;
            if (dialog.ShowDialog() == true) SetWebLink(item, dialog.CoursewareName);
        }

        private void SetWebLink(BoardElement item, string address)
        {
            if (_isTeachingMode || item != null && (item.Type != BoardElementType.WebLink || item.IsLocked)) return;
            CancelResourceRequest();
            string url;
            try { url = WebAddress(address); }
            catch (InvalidDataException error) { ResourceMessage(error.Message); return; }
            EndCanvasTextEdit();
            SetActiveTool(BoardTool.Select);
            if (item == null)
            {
                AddElement(new BoardElement
                {
                    Id = Guid.NewGuid().ToString("N"), Type = BoardElementType.WebLink, Content = url,
                    Width = 320, Height = 58, Left = Math.Max(0, (_document.CanvasWidth - 320) / 2),
                    Top = Math.Max(0, (_document.CanvasHeight - 58) / 2)
                }, "插入网页链接");
                ShowInspector(PropertiesTab);
            }
            else if (item.Content != url)
            {
                string before = item.Content;
                _history.Execute(new UndoableCommand("编辑网页链接", () => item.Content = url, () => item.Content = before));
            }
        }

        private void RefreshExternalResource()
        {
            var item = SingleTarget;
            bool show = !_isTeachingMode && item?.IsExternalResource == true;
            ExternalResourceCard.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            bool attachment = item.Type == BoardElementType.Attachment;
            ExternalResourceName.Text = item.Content;
            EditResource.Content = attachment ? "替换附件" : "编辑网址";
            EditResource.IsEnabled = !item.IsLocked;
            SaveAttachment.Visibility = attachment ? Visibility.Visible : Visibility.Collapsed;
        }

        private void EditResource_Click(object sender, RoutedEventArgs e)
        {
            if (SingleTarget?.Type == BoardElementType.Attachment) ChooseAttachment_Click(sender, e);
            else if (SingleTarget?.Type == BoardElementType.WebLink) EditWebLink_Click(sender, e);
        }

        private void OpenResource_Click(object sender, RoutedEventArgs e) => OpenExternalResource(SingleTarget);

        private BoardMedia FindAttachment(BoardElement item)
        {
            var file = _document.Media.Find(item.AssetId);
            if (file == null || !BoardMedia.IsAttachmentName(file.FileName))
                throw new InvalidDataException("找不到可用的课件附件，请在备课时重新插入。");
            return file;
        }

        private async void OpenExternalResource(BoardElement item)
        {
            if (item?.IsExternalResource != true) return;
            CancelResourceRequest();
            int request = _resourceRequest;
            try
            {
                string target;
                if (item.Type == BoardElementType.WebLink)
                {
                    target = WebAddress(item.Content);
                    if (!_confirmResource(target)) return;
                }
                else
                {
                    var file = FindAttachment(item);
                    if (!_confirmResource("课件附件 · " + file.FileName)) return;
                    ResourceMessage("正在准备附件，关闭提示可取消打开。");
                    var cache = _mediaCache ?? (_mediaCache = new MediaPlaybackCache());
                    target = await Task.Run(() => cache.Prepare(file));
                }
                if (request != _resourceRequest || !ActivePage.Elements.Contains(item)) return;
                ResourceNotice.Visibility = Visibility.Collapsed;
                _launchResource(target);
            }
            catch (Exception error)
            {
                if (request == _resourceRequest) ResourceMessage("无法打开资源，请检查文件、地址或默认应用。" + error.Message);
            }
        }

        private async void SaveAttachment_Click(object sender, RoutedEventArgs e)
        {
            var item = SingleTarget;
            if (_isTeachingMode || item?.Type != BoardElementType.Attachment) return;
            try
            {
                var file = FindAttachment(item);
                var extension = Path.GetExtension(file.FileName);
                var dialog = new SaveFileDialog { FileName = file.FileName, DefaultExt = extension, OverwritePrompt = true,
                    Filter = "课件附件|*" + extension, AddExtension = true, Title = "另存课件附件" };
                if (dialog.ShowDialog(this) != true) return;
                string path = dialog.FileName;
                await Task.Run(() => ExportAttachment(file, path));
            }
            catch (Exception error) { ResourceMessage("无法另存附件。" + error.Message); }
        }

        internal static void ExportAttachment(BoardMedia file, string path)
        {
            if (!BoardMedia.IsAttachmentName(file.FileName) ||
                !string.Equals(Path.GetExtension(file.FileName), Path.GetExtension(path), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请保留附件的原始扩展名。");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) file.CopyTo(output);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
