using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void WritingPracticeCreatesGroupsRendersAndPersists()
        {
            List<BoardElement> tianZi = WritingPracticeBuilder.Create(20, 30, "春",
                WritingGridType.TianZi, 3);
            Assert(tianZi.Count(element => element.Type == BoardElementType.Line) == 33 &&
                tianZi.Count(element => element.Type == BoardElementType.Text) == 12 &&
                tianZi.All(element => element.Type != BoardElementType.Line ||
                    element.LineDashStyle != BoardLineDashStyle.Dotted) &&
                tianZi.Where(element => element.Type == BoardElementType.Text).All(element => element.Content == "春"),
                "The TianZi practice did not repeat the tracing character in each grid cell.");

            List<BoardElement> english = WritingPracticeBuilder.Create(40, 50, "AaBbCc",
                WritingGridType.EnglishFourLine, 3);
            BoardElement[] englishLines = english.Where(element => element.Type == BoardElementType.Line).ToArray();
            BoardElement[] englishSamples = english.Where(element => element.Type == BoardElementType.Text).ToArray();
            Assert(englishLines.Length == 15 && englishSamples.Length == 12 &&
                englishSamples.Select(element => element.Content).SequenceEqual(
                    "AaBbCcAaBbCc".Select(character => character.ToString())) &&
                englishSamples.All(element => element.FontFamily == "Arial" && element.FontSize == 36) &&
                englishLines.Count(element => element.LineDashStyle == BoardLineDashStyle.Dashed && element.Height == 1) == 3,
                "The English practice did not render four-line guides with repeated letter samples. lines=" +
                englishLines.Length + ", samples=" + englishSamples.Length + ", dashed=" +
                englishLines.Count(element => element.LineDashStyle == BoardLineDashStyle.Dashed && element.Height == 1) +
                ", font=" + string.Join(",", englishSamples.Select(element => element.FontFamily + "/" + element.FontSize)) +
                ", chars=" + string.Join("", englishSamples.Select(element => element.Content)));

            var document = BoardDocument.CreateNew("田字格与米字格描红");
            BoardPage page = document.Pages[0];
            MainWindow main = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "writing-practice")),
                () => MessageBoxResult.Cancel);
            CommandHistory history = Get<CommandHistory>(main, "_history");
            byte[] blankPagePixels = ExportPixels(main);
            byte[] blankThumbnailPixels = CopyPixels((BitmapSource)CoursewareThumbnailRenderer.Render(
                document, page, 960, 540));

            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                WritingPracticeEditorWindow editor = Application.Current.Windows
                    .OfType<WritingPracticeEditorWindow>().LastOrDefault();
                Assert(editor != null, "The writing practice editor did not open.");
                editor.GridTypeCombo.SelectedIndex = (int)WritingGridType.MiZi;
                editor.RowsCombo.SelectedIndex = 2;
                editor.CharactersTextBox.Text = "天地";
                editor.CreatePracticeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(main, "AddMiZiWritingPractice_Click", main.FindName("AddMiZiWritingPracticeButton"), new RoutedEventArgs());

            BoardElement[] elements = page.Elements.ToArray();
            BoardElement[] lines = elements.Where(element => element.Type == BoardElementType.Line).ToArray();
            BoardElement[] samples = elements.Where(element => element.Type == BoardElementType.Text).ToArray();
            Assert(elements.Length == 69 && lines.Length == 57 && samples.Length == 12 &&
                samples.Select(element => element.Content).SequenceEqual(
                    Enumerable.Range(0, 12).Select(index => index % 2 == 0 ? "天" : "地")),
                "The MiZi practice did not create four-column grid guides and repeated tracing characters.");
            Assert(elements.Select(element => element.GroupId).Distinct().Count() == 1 &&
                lines.Any(element => element.LineDashStyle == BoardLineDashStyle.Dotted) &&
                samples.All(element => element.RichText.Paragraphs[0].Alignment == BoardTextAlignment.Center),
                "The writing practice was not grouped or its diagonal guides and character alignment were missing.");

            FrameworkElement[] visuals = Get<Canvas>(main, "BoardCanvas").Children
                .OfType<FrameworkElement>().Where(item => item.Tag is string id && elements.Any(element => element.Id == id))
                .ToArray();
            Assert(visuals.Length == elements.Length,
                "The generated practice objects were not rendered as editable canvas elements.");
            byte[] pagePixels = ExportPixels(main);
            byte[] thumbnailPixels = CopyPixels((BitmapSource)CoursewareThumbnailRenderer.Render(
                document, page, 960, 540));
            Assert(!pagePixels.SequenceEqual(blankPagePixels) && !thumbnailPixels.SequenceEqual(blankThumbnailPixels),
                "The writing practice did not appear in page export or thumbnails.");

            history.Undo();
            Assert(page.Elements.Count == 0, "Undo did not remove the generated writing practice.");
            history.Redo();
            Assert(page.Elements.Count == elements.Length, "Redo did not restore the writing practice.");

            Call(main, "SelectMany", elements, elements[0].Id);
            Call(main, "CopySelected_Click", null, new RoutedEventArgs());
            Call(main, "PasteElement_Click", null, new RoutedEventArgs());
            BoardElement[] copied = page.Elements.Skip(elements.Length).ToArray();
            Assert(copied.Length == elements.Length && copied.Select(element => element.GroupId).Distinct().Count() == 1 &&
                copied[0].GroupId != elements[0].GroupId && copied[0].Id != elements[0].Id,
                "Copying the practice group did not create independent grouped objects.");

            string path = Path.Combine(_directory, "writing-practice.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
            {
                BoardElement[] restored = reopened.Pages[0].Elements.ToArray();
                Assert(restored.Length == elements.Length * 2 && restored.Count(element => element.Type == BoardElementType.Text) == 24 &&
                    restored.Count(element => element.LineDashStyle == BoardLineDashStyle.Dotted) == 48,
                    "The practice grids and editable tracing text did not survive saving and reopening.");
            }

            BoardDocument englishDocument = BoardDocument.CreateNew("英语四线三格");
            MainWindow englishMain = CreateWindow(englishDocument,
                new RecoveryStore(Path.Combine(_directory, "english-writing-practice")),
                () => MessageBoxResult.Cancel);
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                WritingPracticeEditorWindow editor = Application.Current.Windows
                    .OfType<WritingPracticeEditorWindow>().LastOrDefault();
                Assert(editor != null, "The English writing editor did not open.");
                editor.RowsCombo.SelectedIndex = 1;
                editor.CharactersTextBox.Text = "AbCD";
                editor.CreatePracticeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(englishMain, "AddEnglishWritingPractice_Click",
                englishMain.FindName("AddEnglishWritingPracticeButton"), new RoutedEventArgs());
            BoardElement[] englishPage = englishDocument.Pages[0].Elements.ToArray();
            Assert(englishPage.Count(element => element.Type == BoardElementType.Line) == 12 &&
                englishPage.Count(element => element.Type == BoardElementType.Text) == 8 &&
                englishPage.Where(element => element.Type == BoardElementType.Text)
                    .Select(element => element.Content).SequenceEqual("AbCDAbCD".Select(character => character.ToString())),
                "The subject tools entry did not create the English four-line practice with requested letters and rows.");
        }
    }
}
