using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void AttachmentsAndWebLinks()
        {
            var doc = BoardDocument.CreateNew();
            doc.Pages.Add(BoardPage.Create("下一页"));
            var page = doc.Pages[0];
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "resources")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            string source = Path.Combine(_directory, "课前阅读.txt");
            File.WriteAllText(source, "阅读材料");
            Call(window, "InsertMedia", source, null, BoardElementType.Attachment);
            File.Delete(source);
            var attachment = page.Elements.Single();
            Assert(attachment.Type == BoardElementType.Attachment && window.ExternalResourceCard.Visibility == Visibility.Visible &&
                window.AudioCard.Visibility == Visibility.Collapsed, "Attachment has wrong properties.");
            Call(window, "CopySelectedElement");
            Call(window, "DeleteSelectedElement");
            Assert(doc.Media.Items.Count == 0, "Deleted attachment was retained.");
            Call(window, "PasteClipboardElement");
            Assert(doc.Media.Items.Count == 1 && page.Elements.Single().AssetId == attachment.AssetId, "Paste lost attachment.");
            history.Undo();
            history.Undo();
            const string url = "https://example.org/lesson?q=quiz#task";
            Call(window, "SetWebLink", null, url);
            var web = page.Elements.Last();
            Call(window, "SetWebLink", web, "https://example.org/other");
            history.Undo();
            Assert(web.Content == url, "Web address edit did not undo.");
            foreach (var invalid in new[] { "file:///C:/lesson.txt", "invalid", "https://user@example.org/", "  " })
            {
                Call(window, "SetWebLink", web, invalid);
                Assert(web.Content == url && window.ResourceNotice.Visibility == Visibility.Visible, "Invalid web address was accepted.");
            }
            string package = Path.Combine(_directory, "resources.wboard");
            var store = new BoardDocumentStore();
            store.Save(package, doc);
            var reopened = store.Open(package);
            var reader = CreateWindow(reopened, new RecoveryStore(Path.Combine(_directory, "resource-reader")), () => MessageBoxResult.Cancel);
            string saved = Path.Combine(_directory, "课后资料.txt");
            File.WriteAllText(saved, "原文件");
            MainWindow.ExportAttachment(reopened.Media.Items.Single(), saved);
            Assert(File.ReadAllText(saved) == "阅读材料", "Saving embedded attachment did not preserve data.");
            string confirmed = null, opened = null;
            Set(reader, "_confirmResource", new Func<string, bool>(text => { confirmed = text; return false; }));
            Set(reader, "_launchResource", new Action<string>(target => opened = target));
            Call(reader, "EnterTeachingMode");
            Assert(confirmed == null && opened == null, "Course opened an external resource automatically.");
            Call(reader, "TriggerPlaybackLink", web.Id);
            Assert(confirmed == url && opened == null, "Cancel did not prevent launching a web page.");
            Set(reader, "_confirmResource", new Func<string, bool>(text => { confirmed = text; return true; }));
            Call(reader, "TriggerPlaybackLink", web.Id);
            Assert(opened == url, "Web link did not route to the browser.");
            opened = null;
            Call(reader, "TriggerPlaybackLink", attachment.Id);
            WaitForMedia(() => opened != null, reader, "Embedded attachment was not prepared.");
            Assert(confirmed.Contains("课前阅读.txt") && File.ReadAllText(opened) == "阅读材料" && opened != source, "Wrong file offered to associated app.");
            opened = null;
            Call(reader, "TriggerPlaybackLink", attachment.Id);
            Call(reader, "NavigateTeachingPage", 1);
            WaitForTask(Task.Delay(120));
            Assert(opened == null && reader.ResourceNotice.Visibility == Visibility.Collapsed, "Late attachment opened after leaving page.");
            Call(reader, "NavigateTeachingPage", -1);
            Set(reader, "_launchResource", new Action<string>(target => { throw new InvalidOperationException("没有默认应用"); }));
            Call(reader, "TriggerPlaybackLink", web.Id);
            Assert(reader.ResourceNotice.Visibility == Visibility.Visible && reader.ResourceNoticeText.Text.Contains("没有默认应用"),
                "Missing browser did not show a notice.");
            var live = Get<BoardDocument>(reader, "_document");
            live.Media.Remove(attachment.AssetId);
            Call(reader, "TriggerPlaybackLink", attachment.Id);
            Assert(reader.ResourceNoticeText.Text.Contains("找不到"), "Missing attachment was not reported.");
            Call(reader, "NavigateTeachingPage", 1);
            Assert(Get<string>(reader, "_activePageId") == live.Pages.Last().Id && reader.ResourceNotice.Visibility == Visibility.Collapsed,
                "Unavailable resources blocked navigation.");
            Call(reader, "ExitTeachingMode");
        }
    }
}
