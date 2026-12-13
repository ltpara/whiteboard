using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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
        private static void TableEditingAndSpreadsheetPaste()
        {
            var doc = BoardDocument.CreateNew();
            var page = doc.Pages[0];
            var item = BoardElement.CreateTable(100, 100);
            item.Content = "名称|分数|备注\r\n小明|90|\r\n小丽||待确认";
            string old = item.Content;
            page.Elements.Add(item);
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "table")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            TableSurface Surface() => (TableSurface)PlaybackVisual(window, item);
            var grid = Surface();
            Assert(grid.Data.At(1, 0).Text == "小明" && grid.Data.At(2, 1).Text == "" && item.Table == null,
                "Legacy table was lost or changed by rendering.");
            window.SelectTableCell(item, grid.HitCell(new Point(170, 110)), true);
            var editor = Get<TextBox>(window, "_cellEditor");
            Assert(editor.Text == "90" && Canvas.GetLeft(editor) == 160 && window.TableCard.Visibility == Visibility.Visible,
                "Wrong inline cell or inspector.");
            editor.Text = "cancel me";
            var recovery = Get<RecoveryStore>(window, "_recoveryStore");
            Task SaveDraft() => (Task)Call(window, "SaveRecoveryAsync");
            var pending = SaveDraft();
            editor.Text = "still typing";
            WaitForTask(pending);
            using (var draft = recovery.Open())
                Assert(draft.Pages[0].Elements[0].Table.At(1, 1).Text == "cancel me" && item.Table == null &&
                    editor == Get<TextBox>(window, "_cellEditor") && editor.Text == "still typing" && !history.CanUndo,
                    "Saving an in-progress cell draft closed the editor or changed the live document.");
            pending = SaveDraft();
            window.EndCellEdit(false);
            WaitForTask(pending);
            Assert(!recovery.Exists && !Get<bool>(window, "_isRecoveredDocument") && !Get<bool>(window, "_isDirty"),
                "Cancel resurrected a draft on an unchanged document.");
            Assert(item.Table == null && !history.CanUndo, "Canceled cell edit promoted legacy table.");
            window.SelectTableCell(item, 4, true);
            Get<TextBox>(window, "_cellEditor").Text = "95|A\r\n通过";
            window.EndCellEdit(true);
            Assert(item.Table.Rows == 3 && item.Table.Columns == 3 && item.Table.At(1, 1).Text.Contains("95|A") &&
                item.Table.At(1, 1).Text.Contains("\n通过") && grid.Children.Count == 0, "Editing a cell split its content.");
            history.Undo();
            Assert(item.Content == old && item.Table == null, "Undo did not restore original delimited text.");
            history.Redo();
            WaitForTask(SaveDraft());
            window.SelectTableCell(item, 4, true);
            Get<TextBox>(window, "_cellEditor").Text = "未确认";
            WaitForTask(SaveDraft());
            window.EndCellEdit(false);
            var restore = Get<Task>(window, "_recoveryWriteTask");
            if (restore != null) WaitForTask(restore);
            using (var draft = recovery.Open())
                Assert(draft.Pages[0].Elements[0].Table.At(1, 1).Text.Contains("95|A"), "Cancel lost the existing draft.");
            var tooLarge = item.Table.Clone();
            tooLarge.At(0, 0).Text = new string('A', 100000);
            var copy = BoardElement.CreateTable(0, 0);
            copy.Table = tooLarge;
            var full = BoardPage.Create("容量");
            full.Elements.Add(copy);
            Assert(DocumentCapacity.GetPageError(full) != null, "An oversized table passed document validation.");
            grid = Surface();
            Assert(window.BeginDivider(grid, new Point(160, 40)), "Column divider not detected.");
            window.MoveDivider(new Point(200, 40));
            window.EndDivider(true);
            Assert(Math.Abs(Surface().CellBounds(0).Width - 200) < .01 && Math.Abs(Surface().CellBounds(1).Width - 120) < .01,
                "Column drag lost width or failed to adjust neighboring cells.");
            history.Undo();
            Assert(Surface().CellBounds(0).Width == 160, "Divider undo failed.");
            history.Redo();
            Assert(window.BeginDivider(Surface(), new Point(45, 90)), "Row divider not detected.");
            window.MoveDivider(new Point(45, 120));
            window.EndDivider(true);
            Assert(Math.Abs(Surface().CellBounds(0).Height - 120) < .01, "Row resize failed.");
            window.SelectTableCell(item, 0, false);
            ClickInspector(window.InsertRow);
            ClickInspector(window.InsertColumn);
            Assert(item.Table.Rows == 4 && item.Table.Columns == 4 && item.Table.At(2, 2).Text.Contains("通过"), "Inserted cells displaced old values.");
            window.SelectTableCell(item, 5, false);
            ClickInspector(window.RemoveColumn);
            ClickInspector(window.RemoveRow);
            Assert(item.Table.Rows == 3 && item.Table.Columns == 3 && item.Table.At(1, 1).Text.Contains("通过"), "Delete removed incorrect row or column.");
            window.SelectTableCell(item, 0, false);
            window.SetCellColor(true, "#99DD55");
            window.SetCellColor(false, "#0000FF");
            window.CellAlignment.SelectedIndex = 1;
            window.TableTheme.SelectedIndex = 2;
            window.MergeRows.SelectedItem = 2;
            window.MergeColumns.SelectedItem = 2;
            ClickInspector(window.MergeCell);
            Assert(Surface().HitCell(new Point(230, 125)) == 0 && Surface().CellBounds(4).Height == 180 &&
                Surface().CellBounds(4).Width == 320 && window.SplitCell.IsEnabled, "Merged layout or hit test failed.");
            var merged = item.Table;
            ClickInspector(window.RemoveRow);
            Assert(item.Table == merged && window.ResourceNotice.Visibility == Visibility.Visible, "Delete silently removed a merged region.");
            Assert(window.PasteTable("不可\t覆盖", false) && item.Table == merged, "Paste partially overwrote merged cells.");
            var file = Path.Combine(_directory, "table.wboard");
            var store = new BoardDocumentStore();
            store.Save(file, doc);
            using (var opened = store.Open(file))
            {
                var table = opened.Pages[0].Elements[0].Table;
                var first = table.At(0, 0);
                Assert(first.Rows == 2 && first.Columns == 2 && first.Fill == "#99DD55" && first.Border == "#0000FF" &&
                    first.Alignment == 1 && table.Theme == 2 && table.Heights.SequenceEqual(merged.Heights) && table.Widths.SequenceEqual(merged.Widths),
                    "Table style or layout lost on save and reopen.");
                var bitmap = (BitmapSource)CoursewareThumbnailRenderer.Render(opened, opened.Pages[0], 960, 540);
                Assert((PicturePixel(bitmap, 160, 120) & 0xffffff) == 0x99dd55 && (PicturePixel(bitmap, 419, 180) & 0xffffff) == 0x0000ff,
                    "Home preview did not use cell fill and outline.");
                table.Split(1, 1);
                Assert(table.At(1, 1).Text.Contains("通过") && table.Owners()[4] == 4, "Split lost covered content after reopening.");
            }
            ClickInspector(window.SplitCell);
            Assert(item.Table.At(1, 1).Text.Contains("通过") && item.Table.At(0, 0).Rows == 1, "Split did not restore hidden cells.");
            window.SelectTableCell(item, 5, false);
            string tsv = "甲\t\t\"标题|甲\"\r\n\t\"第1行\r\n第2行\"\t\r\n";
            var data = new DataObject(DataFormats.UnicodeText, tsv);
            Assert(window.PasteExternalData(data), "The spreadsheet clipboard format was not recognized.");
            Assert(item.Table.Rows == 3 && item.Table.Columns == 5 && item.Table.At(1, 2).Text == "甲" && item.Table.At(1, 3).Text == "" &&
                item.Table.At(1, 4).Text == "标题|甲" && item.Table.At(2, 2).Text == "" && item.Table.At(2, 3).Text == "第1行\n第2行" &&
                item.Table.At(2, 4).Text == "", "TSV lost a blank cell, embedded separator or line break.");
            history.Undo();
            Assert(item.Table.Columns == 3 && item.Table.At(2, 2).Text == "待确认", "Undo failed to restore paste range.");
            history.Redo();
            Call(window, "CopySelectedElement");
            Call(window, "PasteClipboardElement");
            Assert(page.Elements.Last().Table.At(0, 0) != item.Table.At(0, 0), "Pasted table shares editable cells.");
            history.Undo();
            ChooseBoardElement(window, null);
            Assert(window.PasteExternalData(data) && page.Elements.Last().Table.Rows == 2 && page.Elements.Last().Table.Columns == 3,
                "Pasting on blank canvas did not create a new table.");
            history.Undo();
            window.SelectTableCell(item, 0, true);
            Get<TextBox>(window, "_cellEditor").Text = "课堂";
            Call(window, "EnterTeachingMode");
            Assert(item.Table.At(0, 0).Text == "课堂" && !window.PasteTable(tsv, true) && Surface().SelectedIndex == -1,
                "Teaching did not commit editor, leaked highlight or allowed paste.");
            Call(window, "ExitTeachingMode");
            doc.Validate();
        }
    }
}
