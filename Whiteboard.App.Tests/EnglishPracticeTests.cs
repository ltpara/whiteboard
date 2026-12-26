using ClassroomAi.Wpf;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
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
        private static void EnglishDictionaryCardsAndDictationRoundTrip()
        {
            List<BoardEnglishWord> appleResults = EnglishDictionaryStore.Search("apple");
            Assert(EnglishDictionaryStore.EntryCount >= 40000 && appleResults.Count == 1 &&
                appleResults[0].Word.Equals("apple", StringComparison.OrdinalIgnoreCase) &&
                appleResults[0].Phonetic.Length > 0 && appleResults[0].Translation.Contains("苹果"),
                "The offline English dictionary did not return an IPA-bearing English-Chinese entry.");
            Assert(EnglishDictionaryStore.Search("teacher", 1).Single().Translation.Length > 0 &&
                EnglishDictionaryStore.Search("tea", 10).All(word =>
                    word.Word.StartsWith("tea", StringComparison.OrdinalIgnoreCase)) &&
                EnglishDictionaryStore.Search("notawordxyz").Count == 0 &&
                EnglishDictionaryStore.Search("two words").Count == 0,
                "The offline dictionary did not handle exact, prefix, missing, and invalid word searches.");

            using (Stream resource = typeof(EnglishDictionaryStore).Assembly
                .GetManifestResourceStream("Whiteboard.App.Data.EnglishDictionarySources.zip"))
            using (var archive = new ZipArchive(resource, ZipArchiveMode.Read))
            {
                ZipArchiveEntry license = archive.GetEntry("LICENSE.txt");
                Assert(archive.GetEntry("dictionary.json") != null && license != null &&
                    archive.GetEntry("SOURCE.txt") != null,
                    "The offline English dictionary package omitted its data or license attribution.");
                using (var reader = new StreamReader(license.Open()))
                    Assert(reader.ReadToEnd().Contains("MIT License"),
                        "The offline English dictionary package omitted the MIT license text.");
            }

            var maximumPractice = new BoardEnglishPractice
            {
                Words = Enumerable.Range(0, BoardEnglishPractice.MaximumWords).Select(index =>
                    new BoardEnglishWord
                    {
                        Word = "word" + (char)('a' + index), Phonetic = "wɜːrd", Translation = "单词"
                    }).ToList()
            };
            List<BoardElement> portraitCards = EnglishWordPracticeBuilder.CreateElements(maximumPractice, 540, 960);
            Assert(portraitCards.Count == BoardEnglishPractice.MaximumWords &&
                portraitCards.All(element => element.Left >= 0 && element.Top >= 0 &&
                    element.Left + element.Width <= 540.001 && element.Top + element.Height <= 960.001),
                "The 24-word card layout did not fit a portrait page.");

            BoardDocument document = BoardDocument.CreateNew("英语词卡与听写");
            BoardPage page = document.Pages[0];
            MainWindow main = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "english-practice")),
                () => MessageBoxResult.Cancel);
            CommandHistory history = Get<CommandHistory>(main, "_history");
            byte[] blankPagePixels = ExportPixels(main);
            byte[] blankThumbnailPixels = CopyPixels((BitmapSource)CoursewareThumbnailRenderer.Render(
                document, page, 960, 540));

            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var editor = Application.Current.Windows.OfType<EnglishWordPracticeEditorWindow>().LastOrDefault();
                Assert(editor != null, "The English dictionary editor did not open from the subject tools menu.");
                WaitForTask(editor.SearchAsync("apple"));
                Assert(editor.ResultsListBox.SelectedItem is BoardEnglishWord selected && selected.Word == "apple",
                    "Searching the offline dictionary did not select the exact English word.");
                editor.AddWordButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitForTask(editor.SearchAsync("teacher"));
                editor.AddWordButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(editor.WordCountText.Text == "词卡 2 / 24",
                    "Adding dictionary results did not build the selected word-card list.");
                editor.CreatePracticeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(main, "AddEnglishPractice_Click", main.FindName("AddEnglishPracticeButton"), new RoutedEventArgs());

            Assert(page.EnglishPractice != null && page.EnglishPractice.Words.Count == 2 &&
                page.EnglishPractice.Words.Select(word => word.Word).SequenceEqual(new[] { "apple", "teacher" }) &&
                page.Elements.Count == 2 && page.Elements.All(element => element.Type == BoardElementType.Text) &&
                page.Elements.Select(element => element.GroupId).Distinct().Count() == 1 &&
                page.Elements.Any(element => element.Content.Contains("/" + page.EnglishPractice.Words[0].Phonetic + "/")),
                "The dictionary editor did not create editable grouped word cards and dictation data.");

            byte[] cardPixels = ExportPixels(main);
            byte[] thumbnailPixels = CopyPixels((BitmapSource)CoursewareThumbnailRenderer.Render(document, page, 960, 540));
            Assert(!cardPixels.SequenceEqual(blankPagePixels) && !thumbnailPixels.SequenceEqual(blankThumbnailPixels),
                "The English word cards did not render on the canvas and page thumbnail.");
            Assert(history.CanUndo, "Creating English word cards did not create an undoable edit.");
            history.Undo();
            Assert(page.Elements.Count == 0 && page.EnglishPractice == null,
                "Undo did not remove the English word cards and dictation settings together.");
            history.Redo();
            Assert(page.Elements.Count == 2 && page.EnglishPractice.Words.Count == 2,
                "Redo did not restore the English word cards and dictation settings.");

            string path = Path.Combine(_directory, "english-practice.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
                Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion && reopened.Pages[0].EnglishPractice.Words.Count == 2 &&
                    reopened.Pages[0].EnglishPractice.Words[0].Word == "apple" &&
                    reopened.Pages[0].EnglishPractice.Words[0].Phonetic == page.EnglishPractice.Words[0].Phonetic,
                    "English word cards, IPA, or dictation did not survive a schema 25 save and reopen.");

            MethodInfo clonePageMethod = typeof(MainWindow).GetMethod("ClonePage",
                BindingFlags.Static | BindingFlags.NonPublic);
            var copiedPage = (BoardPage)clonePageMethod.Invoke(null, new object[] { page, "词卡副本", false });
            copiedPage.EnglishPractice.Words[0].Translation = "副本释义";
            Assert(copiedPage.EnglishPractice != page.EnglishPractice &&
                copiedPage.EnglishPractice.Words[0] != page.EnglishPractice.Words[0] &&
                copiedPage.EnglishPractice.Words[0].Translation == "副本释义" &&
                page.EnglishPractice.Words[0].Translation != "副本释义",
                "Duplicating a page shared English word practice data with the source page.");

            Call(main, "EnterTeachingMode");
            Assert(((Button)main.FindName("TeachingEnglishPracticeButton")).Visibility == Visibility.Visible,
                "The teaching toolbar did not reveal the configured English word practice.");
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var window = Application.Current.Windows.OfType<EnglishWordPracticeWindow>().LastOrDefault();
                Assert(window != null && window.CardWordText.Text == "apple" &&
                    window.CardPhoneticText.Text == "/" + page.EnglishPractice.Words[0].Phonetic + "/" &&
                    window.CardMeaningPanel.Visibility == Visibility.Collapsed,
                    "The English flashcard did not initially hide its translation or display the IPA.");
                window.RevealCardButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(window.CardMeaningPanel.Visibility == Visibility.Visible &&
                    window.CardTranslationText.Text == page.EnglishPractice.Words[0].Translation,
                    "The English flashcard did not reveal its translation.");
                window.NextCardButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(window.CardWordText.Text == "teacher", "The English flashcards did not advance.");
                window.DictationModeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.AnswerTextBox.Text = "APPLE";
                window.CheckAnswerButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(window.FeedbackText.Text == "正确" && window.ScoreText.Text.Contains("1 / 2"),
                    "English dictation did not accept case-insensitive spelling or update the score.");
                window.NextWordButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.AnswerTextBox.Text = "teacher";
                window.CheckAnswerButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.NextWordButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(window.FeedbackText.Text.Contains("2 / 2"),
                    "English dictation did not complete and retain its final score.");
                window.Close();
            }));
            Call(main, "RunEnglishPractice_Click", null, new RoutedEventArgs());
            Call(main, "ExitTeachingMode");

            // Accent consistency: default English voice is British (Emma 21), matching the British IPA
            // dictionary; legacy saved phonetics are normalized on word cards; engine tags are explicit.
            Assert(TutorVoiceSettingsStore.KokoroPresets[0].SpeakerId == 21 &&
                ClassroomAi.Sherpa.KokoroEnglishPhonemizer.IsBritishSpeaker(TutorVoiceSettingsStore.KokoroPresets[0].SpeakerId) &&
                new TutorVoiceSettingsStore(Path.Combine(_directory, "voice-default.json")).Load().SpeakerId == 21,
                "The default English voice must be the British Emma speaker matching the British IPA dictionary.");
            var legacyPractice = new BoardEnglishPractice
            {
                Words = new List<BoardEnglishWord>
                {
                    new BoardEnglishWord { Word = "apple", Phonetic = "'æpl", Translation = "n. 苹果" }
                }
            };
            List<BoardElement> legacyCards = EnglishWordPracticeBuilder.CreateElements(legacyPractice, 960, 540);
            Assert(legacyCards.Count == 1 && legacyCards[0].Content.Contains("/ˈæpl/") &&
                legacyCards[0].RichText != null && legacyCards[0].RichText.Paragraphs[1].Runs[0].Text == "/ˈæpl/",
                "Legacy ASCII phonetics must be normalized to IPA on generated word cards.");
            Assert(TutorK12Helpers.FormatOnlineEngineTag("本地 Gemma4") == string.Empty &&
                TutorK12Helpers.FormatEngineDisplayTag("本地 Gemma4") == string.Empty &&
                TutorK12Helpers.FormatEngineDisplayTag("本地 HY-MT") == string.Empty &&
                TutorK12Helpers.FormatEngineDisplayTag("离线 Marian") == string.Empty &&
                TutorK12Helpers.FormatEngineDisplayTag("在线 API (deepseek-chat)") == "online" &&
                TutorK12Helpers.FormatEngineDisplayTag("本地声学评测 (Wav2Vec2-GOP)") == string.Empty,
                "Only online services display 'online'; all offline/local engines must display nothing.");

            // Editor window & Chinese dictation window work through offline neural TTS without Windows voice packs.
            var neuralEditor = new EnglishWordPracticeEditorWindow(null,
                new StubPhase3SpeechSynthesisService(), new StubPhase3AudioPlaybackService(), hasNeuralSpeechModel: true);
            neuralEditor.Show();
            neuralEditor.Hide();
            Assert(neuralEditor.SpeakButton.IsEnabled && neuralEditor.DictionaryStatusText.Text.Contains("神经语音"),
                "Word practice editor must enable pronunciation via offline neural TTS even without a Windows English voice.");
            neuralEditor.Close();

            var dictationPractice = new BoardPoemPractice
            {
                Title = "静夜思",
                Author = "李白",
                Lines = new List<string> { "床前明月光" },
                DictationWords = new List<string> { "明月" }
            };
            var neuralDictation = new WordDictationWindow(dictationPractice,
                new StubPhase3SpeechSynthesisService(), new StubPhase3AudioPlaybackService(), hasNeuralChineseSpeech: true);
            neuralDictation.Show();
            neuralDictation.Hide();
            Assert(neuralDictation.ReadWordButton.IsEnabled && neuralDictation.VoiceStatusText.Text.Contains("神经语音"),
                "Word dictation window must enable reading via offline neural Chinese TTS without a Windows Chinese voice.");
            neuralDictation.Close();

            var customEntry = new EnglishWordEntryEditorWindow();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                customEntry.WordTextBox.Text = "classroom";
                customEntry.PhoneticTextBox.Text = "ˈklæs.ruːm";
                customEntry.TranslationTextBox.Text = "教室";
                customEntry.AddWordButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            customEntry.ShowDialog();
            Assert(customEntry.DialogResult == true && customEntry.Result.Word == "classroom" &&
                customEntry.Result.Phonetic == "ˈklæs.ruːm" && customEntry.Result.Translation == "教室",
                "A custom word entry could not validate and retain its IPA and translation.");
        }
    }
}
