using ClassroomAi.Wpf;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void WordFlashcardsKeepFlipActionsInTeachingMode()
        {
            foreach (bool initiallyShowingBack in new[] { false, true })
            {
                var document = BoardDocument.CreateNew();
                BoardElement card = WordFlashcardHelper.CreateFlashcardElement(new WordFlashcardData
                {
                    Word = "thing",
                    Phonetic = "θɪŋ",
                    Translation = "n. 事物，东西",
                    ExampleSentence = "Reading helps you learn new things.",
                    ShowingBack = initiallyShowingBack
                }, document.CanvasWidth, document.CanvasHeight, 0);
                document.Pages[0].Elements.Add(card);
                string originalPayload = card.FlashcardPayload;
                string originalContent = card.Content;
                var window = CreateWindow(document,
                    new RecoveryStore(Path.Combine(_directory, "flashcard-teaching-" + initiallyShowingBack)),
                    () => MessageBoxResult.Cancel);
                window.Show(); window.Hide();
                Call(window, "SelectOnly", card.Id);
                Call(window, "UpdateSelectionPanel");
                AssertFlashcardQuickActions(window, initiallyShowingBack);
                SetTeachingExit(window, TeachingExitChoice.Discard);
                Call(window, "EnterTeachingMode");

                BoardDocument live = Get<BoardDocument>(window, "_document");
                BoardElement liveCard = live.Pages[0].Elements.Single(element => element.Id == card.Id);
                Assert(!ReferenceEquals(liveCard, card) && liveCard.FlashcardPayload == originalPayload &&
                    WordFlashcardHelper.IsFlashcard(liveCard),
                    "Entering teaching mode preserves flashcard data in the working copy.");
                Call(window, "SelectOnly", liveCard.Id);
                Call(window, "UpdateSelectionPanel");
                AssertFlashcardQuickActions(window, initiallyShowingBack);
                var flip = (Button)window.FindName("CanvasQuickFlipCardButton");
                flip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(WordFlashcardHelper.TryParse(liveCard.FlashcardPayload, out WordFlashcardData flipped) &&
                    flipped.ShowingBack != initiallyShowingBack,
                    "The teaching-mode flip button switches the flashcard face.");
                AssertFlashcardQuickActions(window, !initiallyShowingBack);
                Assert(WordFlashcardHelper.GetSpokenText(liveCard) == "thing",
                    "Flipped flashcards retain the English word for reading and practice.");
                var history = Get<CommandHistory>(window, "_history");
                history.Undo();
                Assert(liveCard.FlashcardPayload == originalPayload && liveCard.Content == originalContent,
                    "Teaching-mode undo restores the original flashcard face.");
                AssertFlashcardQuickActions(window, initiallyShowingBack);
                history.Redo();
                AssertFlashcardQuickActions(window, !initiallyShowingBack);
                Assert(card.FlashcardPayload == originalPayload && card.Content == originalContent,
                    "Teaching-mode flips leave the prepared flashcard unchanged.");
                Assert((bool)Call(window, "ExitTeachingMode"), "The flashcard teaching session exits cleanly.");
                Assert(ReferenceEquals(document, Get<BoardDocument>(window, "_document")) &&
                    card.FlashcardPayload == originalPayload && card.Content == originalContent,
                    "Exiting teaching mode restores the prepared flashcard.");
                Call(window, "SelectOnly", card.Id);
                Call(window, "UpdateSelectionPanel");
                AssertFlashcardQuickActions(window, initiallyShowingBack);

                var copy = (BoardElement)typeof(MainWindow)
                    .GetMethod("CloneElement", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { card, Guid.NewGuid().ToString("N") });
                Assert(copy.Id != card.Id && copy.FlashcardPayload == originalPayload &&
                    WordFlashcardHelper.IsFlashcard(copy),
                    "Duplicated flashcards retain their interactive data.");
            }
        }

        private static void AssertFlashcardQuickActions(MainWindow window, bool showingBack)
        {
            var bar = (Border)window.FindName("CanvasTextQuickBar");
            var flip = (Button)window.FindName("CanvasQuickFlipCardButton");
            Assert(bar.Visibility == Visibility.Visible && flip.Visibility == Visibility.Visible &&
                (flip.Content as string) == (showingBack ? "🔄 翻回单词" : "🔄 翻面看释义"),
                "Selected flashcards expose the correct flip action in either mode.");
            Assert(bar.HorizontalAlignment == HorizontalAlignment.Center &&
                bar.VerticalAlignment == VerticalAlignment.Top &&
                bar.Margin == new Thickness(0, 14, 0, 0),
                "Flashcard quick action bar stays anchored at a fixed top-center position instead of jumping with the card.");
            Assert(((Button)window.FindName("CanvasQuickSpeakButton")).Visibility == Visibility.Visible &&
                ((Button)window.FindName("CanvasQuickPracticeButton")).Visibility == Visibility.Visible,
                "Flashcard reading and practice remain available.");
        }
    }
}
