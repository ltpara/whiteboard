using System;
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
        private static void PoemLayoutMaskAndDictationWorkTogether()
        {
            BoardDocument document = BoardDocument.CreateNew("古诗词排版与听写");
            BoardPage page = document.Pages[0];
            MainWindow main = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "poem-practice")),
                () => MessageBoxResult.Cancel);
            CommandHistory history = Get<CommandHistory>(main, "_history");

            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var editor = Application.Current.Windows.OfType<PoemPracticeEditorWindow>().LastOrDefault();
                Assert(editor != null, "The poem editor did not open from the subject tools menu.");
                editor.TitleTextBox.Text = "静夜思";
                editor.AuthorTextBox.Text = "李白";
                editor.LinesTextBox.Text = "床前明月光。\r\n疑是地上霜。\r\n举头望明月。\r\n低头思故乡。";
                editor.DictationWordsTextBox.Text = "明月光 / 地上霜\r\n故乡";
                editor.MaskVersesCheckBox.IsChecked = true;
                Call(editor, "CreatePoem_Click", editor.CreatePoemButton, new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(main, "AddPoemPractice_Click", main.FindName("AddPoemPracticeButton"), new RoutedEventArgs());

            BoardElement[] poem = page.Elements.ToArray();
            Assert(poem.Length == 6 && poem.Count(element => element.Type == BoardElementType.Text) == 6 &&
                page.PoemPractice.Title == "静夜思" && page.PoemPractice.DictationWords.Count == 3,
                "The poem editor did not add editable poem text or retain dictation words.");
            Assert(poem.Where(element => element.Content.Contains("。") || element.Content.Contains("故乡"))
                .All(element => element.TextEffects?.Masked == true) &&
                poem.Where(element => element.Content.Contains("〔")).All(element => element.TextEffects?.Masked != true),
                "The memorization option did not mask only the poem verses.");
            Assert(poem.All(element => element.GroupId == page.PoemPractice.GroupId) &&
                poem.Where(element => element.Content.Contains("。") || element.Content.Contains("故乡"))
                    .All(element => element.FontSize >= 18 && element.FontSize <= 28),
                "Poem objects were not grouped or their verse text does not fit the layout range.");

            byte[] poemPixels = ExportPixels(main);
            Assert(poemPixels.Any(value => value != 0), "The poem layout did not render on the board canvas.");

            Call(main, "EnterTeachingMode");
            Assert(((Button)main.FindName("TeachingDictationButton")).Visibility == Visibility.Visible,
                "Entering teaching mode did not reveal the configured dictation tool.");
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var window = Application.Current.Windows.OfType<WordDictationWindow>().LastOrDefault();
                Assert(window != null, "The word dictation window did not open.");
                window.AnswerTextBox.Text = "明月";
                Call(window, "CheckAnswer_Click", window.CheckAnswerButton, new RoutedEventArgs());
                Assert(window.FeedbackText.Text.Contains("明月光") && !window.CheckAnswerButton.IsEnabled,
                    "Incorrect dictation did not show the correct word and disable duplicate scoring.");
                Call(window, "NextWord_Click", window.NextWordButton, new RoutedEventArgs());
                Assert(window.ProgressText.Text == "2 / 3", "Dictation did not advance to its next word.");
                window.AnswerTextBox.Text = "地上霜";
                Call(window, "CheckAnswer_Click", window.CheckAnswerButton, new RoutedEventArgs());
                Assert(window.FeedbackText.Text == "正确", "Correct dictation was marked incorrect.");
                Call(window, "NextWord_Click", window.NextWordButton, new RoutedEventArgs());
                window.AnswerTextBox.Text = "故乡";
                Call(window, "CheckAnswer_Click", window.CheckAnswerButton, new RoutedEventArgs());
                Call(window, "NextWord_Click", window.NextWordButton, new RoutedEventArgs());
                Assert(window.FeedbackText.Text.Contains("2 / 3"),
                    "The dictation session did not preserve the final score.");
                window.Close();
            }));
            Call(main, "RunPoemDictation_Click", null, new RoutedEventArgs());
            Call(main, "ExitTeachingMode");

            Assert(history.CanUndo, "Creating the poem and dictation did not create an undoable edit.");
            history.Undo();
            Assert(page.Elements.Count == 0 && page.PoemPractice == null,
                "Undo did not remove the poem layout and its saved dictation configuration.");
            history.Redo();
            Assert(page.Elements.Count == poem.Length && page.PoemPractice.DictationWords.Count == 3,
                "Redo did not restore the poem layout and dictation configuration.");

            string path = Path.Combine(_directory, "poem-practice.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
                Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                    reopened.Pages[0].PoemPractice.Lines.SequenceEqual(page.PoemPractice.Lines) &&
                    reopened.Pages[0].PoemPractice.DictationWords.SequenceEqual(page.PoemPractice.DictationWords),
                    "Poem and dictation data did not survive saving and reopening.");
        }
    }
}
