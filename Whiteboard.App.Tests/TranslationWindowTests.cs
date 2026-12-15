using System;
using System.IO;
using System.Windows;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Translation;
using ClassroomAi.Onnx;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static async Task TranslationModelSmokeAsync(string modelDirectory)
        {
            var service = new MarianTranslationService(new MarianTranslationOptions(modelDirectory));
            try
            {
                await TranslateAndPrint(service, TranslationDirection.EnglishToChinese,
                    "Please turn to page twelve.");
                await TranslateAndPrint(service, TranslationDirection.ChineseToEnglish,
                    "我最喜欢的科目是英语。");
                await TranslateAndPrint(service, TranslationDirection.EnglishToChinese,
                    "There are thirteen students in the classroom, not thirty.");
                await TranslateAndPrint(service, TranslationDirection.ChineseToEnglish,
                    "请两人一组，轮流提问。");
            }
            finally
            {
                await service.DisposeAsync();
            }
        }

        private static async Task TranslateAndPrint(
            ITranslationService service,
            TranslationDirection direction,
            string text)
        {
            TranslationResult result = await service.TranslateAsync(
                new TranslationRequest(text, direction), CancellationToken.None);
            Assert(!string.IsNullOrWhiteSpace(result.TranslatedText) &&
                (result.Status == TranslationStatus.Translated || result.Status == TranslationStatus.PhraseMatched),
                "The ONNX translation smoke test returned no translation for " + text);
            Console.WriteLine($"{direction}: {text} -> {result.TranslatedText} ({result.Elapsed.TotalMilliseconds:F0} ms)");
        }

        private static void TranslationToolIsNonModalAndTeachingScoped()
        {
            var document = BoardDocument.CreateNew();
            var window = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "translation-tool")),
                () => MessageBoxResult.Cancel);
            window.Show();
            window.Hide();
            Call(window, "EnterTeachingMode");

            ClickInspector(window.TeachingTranslation);
            TranslationWindow firstWindow = Get<TranslationWindow>(window, "_translationWindow");
            ITranslationService service = Get<ITranslationService>(window, "_translationService");
            Assert(firstWindow != null && firstWindow.IsVisible && ReferenceEquals(firstWindow.Owner, window),
                "The translation tool did not open as an owned window.");
            Assert(window.IsEnabled, "Opening translation disabled the teaching window.");
            Assert(service != null, "The teaching session did not create its translation service.");

            firstWindow.Close();
            Assert(Get<TranslationWindow>(window, "_translationWindow") == null &&
                ReferenceEquals(service, Get<ITranslationService>(window, "_translationService")),
                "Closing the tool window released the teaching-session service.");

            ClickInspector(window.TeachingTranslation);
            TranslationWindow secondWindow = Get<TranslationWindow>(window, "_translationWindow");
            Assert(secondWindow != null && secondWindow.IsVisible &&
                ReferenceEquals(service, Get<ITranslationService>(window, "_translationService")),
                "Reopening the tool did not reuse the teaching-session service.");

            Call(window, "ExitTeachingMode");
            Assert(!secondWindow.IsVisible && Get<TranslationWindow>(window, "_translationWindow") == null &&
                Get<ITranslationService>(window, "_translationService") == null,
                "The translation window or service survived teaching-session reset.");
        }
    }
}
