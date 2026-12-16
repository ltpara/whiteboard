using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using ClassroomAi.Onnx;
using Whiteboard.Core.Commands;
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

        private static void TranslationWindowVoiceSwapAndInsertWorkTogether()
        {
            var document = BoardDocument.CreateNew();
            var hostWindow = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "translation-voice-insert")),
                () => MessageBoxResult.Cancel);
            hostWindow.Show();
            hostWindow.Hide();

            var primaryTranslator = new StubPhase3TranslationService("在线 API");
            var previewTranslator = new StubPhase3TranslationService("离线 Marian 预览");
            var fakeSpeechRec = new StubPhase3SpeechRecognitionService("请翻到第十二页");
            var fakeTts = new StubPhase3SpeechSynthesisService();
            var fakePlayback = new StubPhase3AudioPlaybackService();
            var fakeCapture = new StubPhase3AudioCaptureService();

            var services = new TranslationWindowServices(
                translation: primaryTranslator,
                previewTranslation: previewTranslator,
                speechRecognition: fakeSpeechRec,
                speechSynthesis: fakeTts,
                audioPlayback: fakePlayback,
                createAudioCapture: _ => fakeCapture,
                resolveCaptureDeviceNumber: () => 0,
                hasSpeechRecognitionModel: true,
                hasSpeechSynthesis: true,
                insertToWhiteboard: hostWindow.InsertBilingualCardToWhiteboard,
                ownsVoiceServices: false);

            var transWindow = new TranslationWindow(services);
            transWindow.Show();
            transWindow.Hide();
            try
            {
                // 1. Live voice start + 1.2s preview uses fast previewTranslator (not primary)
                Assert(transWindow.StartVoiceTranslation(), "Live voice translation failed to start.");
                Assert(transWindow.VoiceStatusPill.Visibility == Visibility.Visible, "Voice status pill should be visible while recording.");

                transWindow.RunVoiceSnapshotPreviewAsync().GetAwaiter().GetResult();
                Assert(transWindow.InputText.Text == "请翻到第十二页",
                    "Voice preview did not populate source InputText.");
                Assert(previewTranslator.CallCount == 1 && primaryTranslator.CallCount == 0,
                    "Voice preview should route to fast preview translator without calling primary.");
                Assert(transWindow.TranslationText.Text == "Please turn to page twelve.",
                    "Voice preview did not populate TranslationText.");

                // 2. Finalize on Stop with Auto-Speak enabled -> calls primary + auto-speaks result
                transWindow.AutoSpeakCheckBox.IsChecked = true;
                transWindow.StopVoiceTranslationAsync().GetAwaiter().GetResult();
                Assert(primaryTranslator.CallCount == 1, "Stopping voice did not call primary translation service.");
                Assert(fakeTts.SpokenTexts.Count == 1 && fakeTts.SpokenTexts[0] == "Please turn to page twelve.",
                    "Auto-speak did not synthesize the finalized translation.");
                Assert(fakePlayback.PlayCount == 1, "Auto-speak did not play synthesized audio.");

                // 3. One-click insert to whiteboard + Undo
                int beforeCount = document.Pages[0].Elements.Count;
                Assert(transWindow.InsertCurrentToWhiteboard(), "InsertCurrentToWhiteboard returned false.");
                Assert(document.Pages[0].Elements.Count == beforeCount + 1, "Bilingual card was not added to ActivePage.");
                BoardElement inserted = document.Pages[0].Elements.Last();
                Assert(inserted.Type == BoardElementType.Text &&
                    inserted.Content.Contains("请翻到第十二页") &&
                    inserted.Content.Contains("Please turn to page twelve.") &&
                    inserted.RichText != null && inserted.RichText.Paragraphs.Count == 2,
                    "Inserted bilingual whiteboard card content or rich text is incomplete.");

                CommandHistory history = Get<CommandHistory>(hostWindow, "_history");
                history.Undo();
                Assert(document.Pages[0].Elements.Count == beforeCount,
                    "Undo did not remove the inserted bilingual card.");

                // 4. One-click direction swap (Auto->ZhToEn applied => flips to EnToZh and reverses text)
                transWindow.SwapDirectionAndReverseText();
                Assert(transWindow.SelectedDirection == TranslationDirection.EnglishToChinese,
                    "Swap did not flip direction to EnglishToChinese.");
                Assert(transWindow.InputText.Text == "Please turn to page twelve.",
                    "Swap did not move previous translation into source InputText.");
            }
            finally
            {
                transWindow.Close();
            }
        }

        private static void SelectedCanvasTextOneClickTranslationAndAppendUndo()
        {
            var document = BoardDocument.CreateNew();
            BoardElement textElement = BoardElement.CreateText(60, 60);
            textElement.Content = "Hello class, open your books.";
            textElement.Width = 360;
            textElement.Height = 64;
            document.Pages[0].Elements.Add(textElement);

            var window = CreateWindow(document,
                new RecoveryStore(Path.Combine(_directory, "canvas-quick-translate")),
                () => MessageBoxResult.Cancel);
            window.Show();
            window.Hide();

            var stubTranslator = new StubPhase3TranslationService("在线 API");
            Set(window, "_translationService", stubTranslator);

            Call(window, "SelectOnly", textElement.Id);
            Call(window, "UpdateSelectionPanel");
            var translateBtn = (Button)window.FindName("TranslateSelectedTextButton");
            Assert(translateBtn.Visibility == Visibility.Visible && translateBtn.IsEnabled,
                "TranslateSelectedTextButton should be visible and enabled for a selected text element.");

            window.TranslateCanvasElementAsync(textElement).GetAwaiter().GetResult();
            var quickCard = (Border)window.FindName("QuickTranslateCard");
            var badge = (TextBlock)window.FindName("QuickTranslateDirectionBadge");
            var resultBlock = (TextBlock)window.FindName("QuickTranslateResultText");
            Assert(quickCard.Visibility == Visibility.Visible, "QuickTranslateCard did not appear.");
            Assert(badge.Text == "英 → 中", "QuickTranslateDirectionBadge expected '英 → 中', got: " + badge.Text);
            Assert(resultBlock.Text == "同学们好，请打开课本。", "Unexpected quick translation result: " + resultBlock.Text);

            double originalHeight = textElement.Height;
            Assert(window.AppendQuickTranslationToElement(), "AppendQuickTranslationToElement returned false.");
            Assert(textElement.Content == "Hello class, open your books.\n同学们好，请打开课本。",
                "Appended text content mismatch: " + textElement.Content);
            Assert(textElement.RichText != null && textElement.RichText.Paragraphs.Count == 2,
                "Appended rich text should contain original + translated paragraphs.");
            Assert(textElement.Height > originalHeight, "Text box height should expand to fit appended translation.");

            CommandHistory history = Get<CommandHistory>(window, "_history");
            history.Undo();
            Assert(textElement.Content == "Hello class, open your books." &&
                Math.Abs(textElement.Height - originalHeight) < 0.01,
                "Undo did not restore original text content and height.");
        }

        private sealed class StubPhase3TranslationService : ITranslationService
        {
            private readonly string _provider;
            public int CallCount { get; private set; }
            public StubPhase3TranslationService(string provider) => _provider = provider;

            public Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
            {
                CallCount++;
                string src = (request.Text ?? string.Empty).Trim();
                bool hasChinese = src.Any(c => c >= 0x4E00 && c <= 0x9FFF);
                TranslationDirection applied = request.Direction == TranslationDirection.Auto
                    ? (hasChinese ? TranslationDirection.ChineseToEnglish : TranslationDirection.EnglishToChinese)
                    : request.Direction;

                string output;
                if (src.Contains("第十二页")) output = "Please turn to page twelve.";
                else if (src.Contains("open your books")) output = "同学们好，请打开课本。";
                else if (applied == TranslationDirection.EnglishToChinese) output = "请翻到第十二页。";
                else output = "Translated English";

                return Task.FromResult(new TranslationResult(
                    request, output, applied, TranslationStatus.Translated,
                    TimeSpan.FromMilliseconds(15), _provider));
            }

            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class StubPhase3SpeechRecognitionService : ISpeechRecognitionService
        {
            private readonly string _text;
            public StubPhase3SpeechRecognitionService(string text) => _text = text;
            public Task<SpeechRecognitionResult> TranscribeAsync(SpeechRecognitionRequest request, CancellationToken cancellationToken)
            {
                return Task.FromResult(new SpeechRecognitionResult(
                    request, _text, SpeechLanguage.Chinese, Array.Empty<SpeechSegment>(), TimeSpan.FromMilliseconds(20)));
            }
            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class StubPhase3SpeechSynthesisService : ILocalSpeechSynthesisService
        {
            public System.Collections.Generic.List<string> SpokenTexts { get; } = new System.Collections.Generic.List<string>();
            public Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken)
            {
                SpokenTexts.Add(text);
                var clip = new AudioClip(new byte[3200], 16000, 1, 16, TimeSpan.FromMilliseconds(100));
                return Task.FromResult(new SpeechSynthesisResult(clip, text, TimeSpan.FromMilliseconds(5)));
            }
            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class StubPhase3AudioPlaybackService : IAudioPlaybackService
        {
            public bool IsPlaying { get; private set; }
            public TimeSpan PlaybackPosition => TimeSpan.Zero;
            public TimeSpan PlaybackDuration => TimeSpan.FromMilliseconds(100);
            public int PlayCount { get; private set; }
            public Task PlayAsync(AudioClip clip, CancellationToken cancellationToken)
            {
                PlayCount++;
                return Task.CompletedTask;
            }
            public void Stop() => IsPlaying = false;
            public void Dispose() { }
        }

        private sealed class StubPhase3AudioCaptureService : IAudioCaptureService
        {
            public event EventHandler<AudioLevelChangedEventArgs> LevelChanged { add { } remove { } }
            public bool IsRecording { get; private set; }
            public string DeviceName => "Stub Mic";
            public void StartRecording() => IsRecording = true;
            public Task<AudioClip> GetSnapshotAsync(CancellationToken cancellationToken) =>
                Task.FromResult(new AudioClip(new byte[32000], 16000, 1, 16, TimeSpan.FromSeconds(1)));
            public Task<AudioClip> StopRecordingAsync(CancellationToken cancellationToken)
            {
                IsRecording = false;
                return Task.FromResult(new AudioClip(new byte[48000], 16000, 1, 16, TimeSpan.FromSeconds(1.5)));
            }
            public void CancelRecording() => IsRecording = false;
            public void Dispose() { }
        }
    }
}
