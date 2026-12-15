using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void FormulaEditorSupportsStructuredInputAndValidation()
        {
            var editor = new FormulaEditorWindow();
            Assert(editor.FormulaSourceTextBox.Text == "x_{i}^{2}" && editor.SaveFormulaButton.IsEnabled,
                "Formula editor did not initialize a valid combined-script example.");
            Assert(editor.FormulaPreviewHost.Children.OfType<FormulaView>().Any(view =>
                view.NaturalSize.Width > 0 && view.NaturalSize.Height > 0), "Live formula preview was not laid out.");

            // Find the named toolbar controls by their Tag, then exercise insertion and placeholder selection.
            var fractionButton = LogicalDescendants(editor).OfType<Button>().First(button =>
                Equals(button.Tag, "fraction"));
            fractionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(editor.FormulaSourceTextBox.SelectedText == "a" &&
                editor.FormulaSourceTextBox.Text.Contains(@"\frac{a}{b}"),
                "Fraction template did not insert/select the numerator placeholder.");
            editor.FormulaSourceTextBox.Text = @"\frac{x_{i}^{2}}{\sqrt{y+1}}";
            Assert(editor.SaveFormulaButton.IsEnabled && string.IsNullOrEmpty(editor.FormulaErrorText.Text),
                "Nested fraction, radical and combined scripts were not accepted.");
            editor.FormulaSourceTextBox.Text = @"\frac{x}{";
            Assert(!editor.SaveFormulaButton.IsEnabled && !string.IsNullOrWhiteSpace(editor.FormulaErrorText.Text),
                "Malformed formula did not show an inline validation error.");

            editor.FormulaSourceTextBox.Text = @"\sqrt{a^2+b^2}";
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
                new Action(() => editor.SaveFormulaButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))));
            Assert(editor.ShowDialog() == true && editor.ResultMarkup == @"\sqrt{a^2+b^2}",
                "Valid formula source was not saved from the editor.");
        }

        private static void FormulaObjectsEditCopyRenderAndUndo()
        {
            var document = BoardDocument.CreateNew("公式课件");
            var page = document.Pages[0];
            var main = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "formula")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(main, "_history");
            string originalMarkup = @"\frac{a}{b}";
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                FormulaEditorWindow dialog = Application.Current.Windows.OfType<FormulaEditorWindow>().LastOrDefault();
                Assert(dialog != null, "Insert formula did not open its dedicated editor.");
                dialog.FormulaSourceTextBox.Text = originalMarkup;
                dialog.SaveFormulaButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(main, "AddFormula_Click", null, new RoutedEventArgs());
            var formula = page.Elements.Single(item => item.Type == BoardElementType.Formula);
            Assert(formula.Content == originalMarkup, "Formula insertion did not persist the editor result.");
            FrameworkElement visual = Get<Canvas>(main, "BoardCanvas").Children.OfType<FrameworkElement>()
                .Single(item => item.Tag as string == formula.Id);
            Assert(visual is Border && ((Border)visual).Child is FormulaView,
                "Formula object was not rendered through the shared vector formula view.");

            Call(main, "UpdateSelectionPanel");
            var editButton = (Button)main.FindName("EditCanvasTextButton");
            Assert(editButton.Visibility == Visibility.Visible && (string)editButton.Content == "编辑公式",
                "Selected formula did not expose its dedicated edit action.");
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var dialog = Application.Current.Windows.OfType<FormulaEditorWindow>().LastOrDefault();
                Assert(dialog != null, "Editing formula did not open its dedicated editor.");
                dialog.FormulaSourceTextBox.Text = @"\frac{x_{1}^{2}}{\sqrt{y}}";
                dialog.SaveFormulaButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(main, "EditCanvasText_Click", editButton, new RoutedEventArgs());
            string editedMarkup = @"\frac{x_{1}^{2}}{\sqrt{y}}";
            Assert(formula.Content == editedMarkup && formula.Width > 0 && formula.Height > 0,
                "Editing did not update formula structure and fit its drawing bounds.");
            history.Undo();
            Assert(formula.Content == originalMarkup, "Formula edit was not undoable.");
            history.Redo();
            Assert(formula.Content == editedMarkup, "Formula edit was not redoable.");

            Call(main, "CopySelected_Click", null, new RoutedEventArgs());
            Call(main, "PasteElement_Click", null, new RoutedEventArgs());
            var formulas = page.Elements.Where(item => item.Type == BoardElementType.Formula).ToList();
            Assert(formulas.Count == 2 && formulas[0].Id != formulas[1].Id &&
                formulas[0].Content == formulas[1].Content && formulas[0].Id == formula.Id,
                "Copy and paste did not create an independent formula object.");
            Call(main, "RenderAll");
            byte[] pagePixels = ExportPixels(main);
            int pageInkPixels = 0;
            for (int i = 0; i < pagePixels.Length; i += 4)
                if (pagePixels[i + 3] > 0 && (pagePixels[i] < 100 || pagePixels[i + 1] < 100 || pagePixels[i + 2] < 100)) pageInkPixels++;
            Assert(pageInkPixels > 30, "PNG page rendering omitted formula strokes or glyphs.");
            Assert(CoursewareThumbnailRenderer.Render(document, page, 960, 540) is BitmapSource,
                "Courseware thumbnail renderer did not produce a bitmap with formula content.");
            var bitmap = (BitmapSource)CoursewareThumbnailRenderer.Render(document, page, 960, 540);
            var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
            bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
            int darkPixels = 0;
            for (int i = 0; i < pixels.Length; i += 4)
                if (pixels[i + 3] > 0 && (pixels[i] < 100 || pixels[i + 1] < 100 || pixels[i + 2] < 100)) darkPixels++;
            Assert(darkPixels > 30, "Formula rendering output contained no visible glyphs or fraction/radical strokes.");

            string path = Path.Combine(_directory, "formula-save.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
                Assert(reopened.Pages[0].Elements.Where(item => item.Type == BoardElementType.Formula)
                    .Select(item => item.Content).SequenceEqual(new[] { editedMarkup, editedMarkup }),
                    "Inserted and copied formulas did not survive document save/reopen.");
        }

        private static void FormulaMatrixRendersAndPersists()
        {
            const string markup = @"\matrix{a&b\\c&d}";
            var document = BoardDocument.CreateNew("公式矩阵");
            BoardElement formula = BoardElement.CreateFormula(markup, 70, 80, 32);
            document.Pages[0].Elements.Add(formula);
            document.Validate();

            var preview = new FormulaView(markup, 32, "#FF202733");
            int width = (int)Math.Ceiling(preview.NaturalSize.Width);
            int height = (int)Math.Ceiling(preview.NaturalSize.Height);
            var rendered = PictureRender(preview, width, height);
            var pixels = new byte[rendered.PixelWidth * rendered.PixelHeight * 4];
            rendered.CopyPixels(pixels, rendered.PixelWidth * 4, 0);
            int visiblePixels = 0;
            for (int index = 0; index < pixels.Length; index += 4)
                if (pixels[index + 3] > 0) visiblePixels++;
            Assert(width > 60 && height > 30 && visiblePixels > 50,
                "The formula matrix did not render cells and surrounding brackets. " +
                "Size=" + width + "x" + height + "; pixels=" + visiblePixels);

            string path = Path.Combine(_directory, "formula-matrix.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
            {
                BoardElement restored = reopened.Pages[0].Elements.Single();
                Assert(restored.Content == markup &&
                    ((BoardFormulaSequence)BoardFormula.Parse(restored.Content)).Items[0] is BoardFormulaMatrix,
                    "The editable formula matrix did not survive save and reopen.");
                BitmapSource thumbnail = (BitmapSource)CoursewareThumbnailRenderer.Render(reopened, reopened.Pages[0], 960, 540);
                var thumbnailPixels = new byte[thumbnail.PixelWidth * thumbnail.PixelHeight * 4];
                thumbnail.CopyPixels(thumbnailPixels, thumbnail.PixelWidth * 4, 0);
                Assert(thumbnailPixels.Where((value, index) => index % 4 == 3 && value > 0).Count() > 20,
                    "The courseware thumbnail omitted the formula matrix.");
            }
        }

        private static System.Collections.Generic.IEnumerable<DependencyObject> LogicalDescendants(DependencyObject root)
        {
            if (root == null) yield break;
            foreach (object item in LogicalTreeHelper.GetChildren(root))
            {
                DependencyObject child = item as DependencyObject;
                if (child == null) continue;
                yield return child;
                foreach (DependencyObject descendant in LogicalDescendants(child)) yield return descendant;
            }
        }
    }
}
