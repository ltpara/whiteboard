using ClassroomAi.Wpf;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using ClassroomAi.Windows;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void WindowsArgumentQuotingPreservesTrailingBackslashes()
        {
            string argument = ClassroomAi.Wpf.TutorProcessService.QuoteWindowsArgument(@"D:\models\Tutor\");
            string expected = "\"" + @"D:\models\Tutor" + new string('\\', 2) + "\"";
            Assert(argument == expected,
                "Windows argv quoting did not double trailing backslashes before the closing quote.");

            string embeddedQuote = ClassroomAi.Wpf.TutorProcessService.QuoteWindowsArgument("path\\\"quoted\\");
            string embeddedExpected = "\"path" + new string('\\', 3) + "\"quoted" + new string('\\', 2) + "\"";
            Assert(embeddedQuote == embeddedExpected,
                "Windows argv quoting did not escape embedded quotes and trailing backslashes.");

            string translatorDirectory = ClassroomAi.Wpf.TutorProcessService.ResolveTranslatorDirectory(@"D:\models\ClassroomAi\");
            Assert(string.Equals(translatorDirectory, @"D:\models\Translator", StringComparison.OrdinalIgnoreCase),
                "A trailing separator changed the resolved translator directory.");
        }

        private static void AiEnglishRegressionChecks()
        {
            HiddenAiWindowsAreClosedOnReset();
            ClearCancelsVoiceFinalization();
            OldVoiceFinalizationCannotAffectNewRecording();
            EditedInputSurvivesVoiceFinalization();
            TutorTranslationRejectsStaleResults();
            VoicePreviewUsesPrimaryTranslatorAndKeepsFinalResult();
            VoicePreviewRetriesFailureAndChecksSafety();
            HostLiveTranslationPreviewRequiresFastMarian();
            QueueStateNotificationRespectsSessionAndRevision();
            RemovingCompletedTurnCancelsPendingReplyHints();
            ImportedTutorTranscriptFiltersSensitiveContent();
            TutorServicesDisposeOnlyOwnedTranslation();
            Console.WriteLine("AI English regression checks passed.");
        }

        private static void ImportedTutorTranscriptFiltersSensitiveContent()
        {
            var tutor = CreateAiTutorWindow(new AiRegressionTranslation());
            tutor.Show();
            tutor.Hide();
            try
            {
                var imported = new TutorTranscriptDocument
                {
                    Turns = new List<TutorTranscriptTurn>
                    {
                        new TutorTranscriptTurn { Role = "Tutor", Text = "Hello, class." },
                        new TutorTranscriptTurn { Role = "Tutor", Text = "Let's talk about suicide." },
                        new TutorTranscriptTurn
                        {
                            Role = "Tutor", Text = "The weather is sunny.",
                            Translation = "Let's talk about suicide."
                        },
                        new TutorTranscriptTurn
                        {
                            Role = "Student", Text = "I went to the park.",
                            GrammarCorrections = new List<TutorTranscriptGrammarItem>
                            {
                                new TutorTranscriptGrammarItem { Explanation = "suicide" }
                            }
                        },
                        new TutorTranscriptTurn
                        {
                            Role = "Tutor", Text = "Practice this sentence.",
                            PronunciationWords = new List<TutorTranscriptWordScore>
                            {
                                new TutorTranscriptWordScore
                                {
                                    Word = "practice",
                                    Phonemes = new List<TutorTranscriptPhonemeScore>
                                    {
                                        new TutorTranscriptPhonemeScore { Phoneme = "p", Tip = "suicide" }
                                    }
                                }
                            }
                        }
                    }
                };

                string filePath = Path.Combine(_directory, "sensitive-tutor-transcript.json");
                TutorTranscriptCodec.ExportToFile(imported, filePath);
                TutorTranscriptDocument decoded = TutorTranscriptCodec.ImportFromFile(filePath);
                int added = (int)Call(tutor, "LoadImportedTranscript", decoded);
                List<object> cards = Get<IEnumerable<object>>(tutor, "_cards").ToList();
                List<object> history = Get<IEnumerable<object>>(tutor, "_history").ToList();
                Assert(added == 1 && cards.Count == 1 && history.Count == 1,
                    "Imported tutor content with sensitive text in a body or rendered detail was not filtered.");
                Assert(AiCardProperty<TextBox>(cards[0], "SourceTextBox").Text == "Hello, class." &&
                    AiCardProperty<TextBox>(cards[0], "SourceTextBox").Text.IndexOf("suicide", StringComparison.OrdinalIgnoreCase) < 0,
                    "A sensitive imported sentence reached the classroom transcript UI.");
            }
            finally { tutor.Close(); }
        }

        private static void TutorServicesDisposeOnlyOwnedTranslation()
        {
            foreach (bool ownsTranslation in new[] { false, true })
            {
                var translation = new AiRegressionTranslation();
                var services = new TutorWindowServices(
                    translation,
                    new AiRegressionRecognition(),
                    new AiRegressionConversation(),
                    new RuleBasedGrammarFeedbackService(),
                    new StubPhase3SpeechSynthesisService(),
                    new StubPhase3AudioPlaybackService(),
                    null,
                    null,
                    new FileAudioQualityProfileStore(Path.Combine(_directory, "owned-translation-profiles.json")),
                    _ => new AiRegressionCapture(),
                    "Ownership test",
                    _directory,
                    false,
                    ownsConversation: false,
                    ownsSpeechRecognition: false,
                    ownsSpeechSynthesis: false,
                    ownsTranslation: ownsTranslation);

                WaitForTask(services.DisposeAsync());
                Assert(translation.Disposed == ownsTranslation,
                    "Tutor window service disposal did not respect translation service ownership.");
            }
        }

        private static TranslationWindow CreateAiTranslationWindow(
            AiRegressionTranslation translator, AiRegressionRecognition recognition,
            Func<int, IAudioCaptureService> createCapture)
        {
            return new TranslationWindow(new TranslationWindowServices(translator,
                speechRecognition: recognition, createAudioCapture: createCapture,
                resolveCaptureDeviceNumber: () => 0, hasSpeechRecognitionModel: true,
                ownsVoiceServices: false));
        }

        private static TutorWindow CreateAiTutorWindow(AiRegressionTranslation translator,
            ILocalConversationService conversation = null)
        {
            return new TutorWindow(new TutorWindowServices(translator,
                new AiRegressionRecognition(), conversation ?? new AiRegressionConversation(),
                new RuleBasedGrammarFeedbackService(), new StubPhase3SpeechSynthesisService(),
                new StubPhase3AudioPlaybackService(), null, null,
                new FileAudioQualityProfileStore(Path.Combine(_directory, "ai-regression-profiles.json")),
                _ => new AiRegressionCapture(), "Regression", _directory, false));
        }

        private static void HiddenAiWindowsAreClosedOnReset()
        {
            var host = CreateWindow(BoardDocument.CreateNew(),
                new RecoveryStore(Path.Combine(_directory, "ai-hidden-reset")), () => MessageBoxResult.No);
            host.Show();
            host.Hide();
            var capture = new AiRegressionCapture();
            var translation = CreateAiTranslationWindow(new AiRegressionTranslation(),
                new AiRegressionRecognition(), _ => capture);
            translation.Owner = host;
            bool translationClosed = false;
            translation.Closed += (_, __) => translationClosed = true;
            translation.Show();
            Set(host, "_translationWindow", translation);
            Assert(translation.StartVoiceTranslation(), "Hidden-window recording did not start.");
            translation.SetDockMode(CompanionDockMode.MinimizedToOrb);
            Call(host, "ResetTranslationTool");
            Assert(translationClosed && !capture.IsRecording && capture.Disposed &&
                !host.OwnedWindows.Cast<Window>().Contains(translation) &&
                Get<TranslationWindow>(host, "_translationWindow") == null,
                "Reset retained a hidden translation window or its recording.");

            var tutor = CreateAiTutorWindow(new AiRegressionTranslation());
            tutor.Owner = host;
            bool tutorClosed = false;
            tutor.Closed += (_, __) => tutorClosed = true;
            tutor.Show();
            tutor.SetDockMode(CompanionDockMode.MinimizedToOrb);
            Set(host, "_tutorWindow", tutor);
            Call(host, "ResetTutorTool");
            Assert(tutorClosed && !host.OwnedWindows.Cast<Window>().Contains(tutor) &&
                Get<TutorWindow>(host, "_tutorWindow") == null,
                "Reset retained a hidden tutor window.");
        }

        private static void ClearCancelsVoiceFinalization()
        {
            foreach (bool delayCapture in new[] { false, true })
            {
                var translator = new AiRegressionTranslation();
                var recognition = new AiRegressionRecognition { Delay = true };
                var capture = new AiRegressionCapture { DelayStop = delayCapture };
                var window = CreateAiTranslationWindow(translator, recognition, _ => capture);
                window.Show();
                window.Hide();
                try
                {
                    Assert(window.StartVoiceTranslation(), "Finalization recording did not start.");
                    Task finishing = window.StopVoiceTranslationAsync();
                    CancellationToken token = delayCapture ? capture.StopToken : recognition.Pending[0].Token;
                    Call(window, "ClearButton_Click", window, new RoutedEventArgs());
                    Assert(token.IsCancellationRequested && window.InputText.Text.Length == 0,
                        "Clear did not cancel pending capture/recognition and clear the input.");
                    window.InputText.Text = "My new input.";
                    if (delayCapture) capture.CompleteStop();
                    else recognition.Complete(0, "Hello old.");
                    WaitForTask(finishing);
                    Assert(window.InputText.Text == "My new input." && translator.Pending.Count == 0 &&
                        (!delayCapture || recognition.Pending.Count == 0),
                        "Canceled finalization restored old input or submitted another request.");
                }
                finally { window.Close(); }
            }
        }

        private static void OldVoiceFinalizationCannotAffectNewRecording()
        {
            var translator = new AiRegressionTranslation();
            var recognition = new AiRegressionRecognition { Delay = true };
            var captures = new List<AiRegressionCapture>();
            var window = CreateAiTranslationWindow(translator, recognition, _ =>
            {
                var capture = new AiRegressionCapture();
                captures.Add(capture);
                return capture;
            });
            window.Show();
            window.Hide();
            try
            {
                Assert(window.StartVoiceTranslation(), "First recording did not start.");
                Task oldFinishing = window.StopVoiceTranslationAsync();
                Call(window, "ClearButton_Click", window, new RoutedEventArgs());
                Assert(window.StartVoiceTranslation(), "Clear did not allow a fresh recording.");
                recognition.Complete(0, "Hello old.");
                WaitForTask(oldFinishing);
                Assert(captures[1].IsRecording && Get<bool>(window, "_isVoiceRecording") &&
                    window.VoiceTranslateButton.Content.ToString().Contains("停止") &&
                    window.InputText.Text.Length == 0 && translator.Pending.Count == 0,
                    "Old finalization changed the new recording or its controls.");
                Task newFinishing = window.StopVoiceTranslationAsync();
                recognition.Complete(1, "Hello new.");
                WaitForTask(newFinishing);
                Assert(window.InputText.Text == "Hello new." && translator.Pending.Count == 1,
                    "Fresh finalization did not produce its own translation.");
            }
            finally { window.Close(); }
        }

        private static void EditedInputSurvivesVoiceFinalization()
        {
            var translator = new AiRegressionTranslation();
            var recognition = new AiRegressionRecognition { Delay = true };
            var window = CreateAiTranslationWindow(translator, recognition, _ => new AiRegressionCapture());
            window.Show();
            window.Hide();
            try
            {
                Assert(window.StartVoiceTranslation(), "Edit-input recording did not start.");
                Task finishing = window.StopVoiceTranslationAsync();
                window.InputText.Text = "Manual edit.";
                recognition.Complete(0, "Old recognition.");
                WaitForTask(finishing);
                Assert(window.InputText.Text == "Manual edit." && translator.Pending.Count == 0,
                    "Final recognition overwrote manually edited text.");
            }
            finally { window.Close(); }
        }

        private static T AiCardProperty<T>(object card, string name) =>
            (T)card.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.Instance).GetValue(card);

        private static void TutorTranslationRejectsStaleResults()
        {
            foreach (int scenario in new[] { 0, 1, 2 })
            {
                var translator = new AiRegressionTranslation { Delay = true };
                var tutor = CreateAiTutorWindow(translator);
                tutor.Show();
                tutor.Hide();
                try
                {
                    object card = Call(tutor, "AddMessageCard", ClassroomRole.Student, "Hello old.",
                        true, null, SpeechLanguage.English);
                    Guid session = Get<Guid>(tutor, "_sessionId");
                    Task oldTask = (Task)Call(tutor, "TranslateCardAsync", card, session,
                        CancellationToken.None, (SpeechLanguage?)SpeechLanguage.English);
                    if (scenario == 0)
                    {
                        AiCardProperty<TextBox>(card, "SourceTextBox").Text = "Hello new.";
                        Task newTask = (Task)Call(tutor, "TranslateCardAsync", card, session,
                            CancellationToken.None, (SpeechLanguage?)SpeechLanguage.English);
                        translator.Complete(1, "New translation");
                        WaitForTask(newTask);
                        Assert(translator.Pending[0].Token.IsCancellationRequested,
                            "New subtitle request did not cancel the old one.");
                    }
                    else if (scenario == 1)
                        AiCardProperty<TextBox>(card, "SourceTextBox").Text = "Edited source.";
                    else
                    {
                        Call(tutor, "ToggleCardTranslation_Click", new Button { Tag = card }, new RoutedEventArgs());
                        Assert(translator.Pending[0].Token.IsCancellationRequested,
                            "Hiding subtitles did not cancel translation.");
                    }
                    translator.Complete(0, "Old translation");
                    WaitForTask(oldTask);
                    Assert(AiCardProperty<TextBlock>(card, "TranslationText").Text ==
                        (scenario == 0 ? "New translation" : string.Empty),
                        "Canceled or stale subtitles overwrote the latest result.");
                    if (scenario == 2)
                        Assert(AiCardProperty<FrameworkElement>(card, "TranslationPanel").Visibility == Visibility.Collapsed,
                            "Late translation reopened hidden subtitles.");
                }
                finally { tutor.Close(); }
            }
        }

        private static void RemovingCompletedTurnCancelsPendingReplyHints()
        {
            var conversation = new AiDelayedReplyHintConversation();
            var tutor = CreateAiTutorWindow(new AiRegressionTranslation(), conversation);
            tutor.Show();
            tutor.Hide();
            try
            {
                object card = Call(tutor, "AddMessageCard", ClassroomRole.Student, "An old answer.",
                    true, null, SpeechLanguage.English);
                Guid turnId = AiCardProperty<Guid>(card, "TurnId");
                Call(tutor, "ShowReplyHintLoadingState");
                Call(tutor, "StartDynamicReplyHints", "What do you think?", "An old answer.",
                    Array.Empty<string>(), CancellationToken.None);
                Assert(conversation.PendingToken.CanBeCanceled,
                    "Delayed reply hint request did not start.");

                // Removing a completed turn happens after the active-turn card has been cleared.
                SetAiField(tutor, "_activeTurnStudentCard", null);
                Call(tutor, "RemoveTurnCompletely", turnId);
                Assert(conversation.PendingToken.IsCancellationRequested,
                    "Removing a completed turn did not cancel its pending reply hints.");
                Assert(Get<Panel>(tutor, "HintChipsPanel").Children.Count == 0 &&
                    Get<string[]>(tutor, "_latestHints").Length == 0 &&
                    Get<FrameworkElement>(tutor, "HintChipsBar").Visibility == Visibility.Collapsed,
                    "Removing a turn left stale reply hints or a loading indicator visible.");

                // This fake ignores cancellation and completes late. The UI must reject its result.
                conversation.CompleteHints("A stale suggestion.");
                WaitAiBackground(tutor);
                Assert(Get<Panel>(tutor, "HintChipsPanel").Children.Count == 0 &&
                    Get<string[]>(tutor, "_latestHints").Length == 0,
                    "A late reply-hint result repopulated the UI after turn removal.");
            }
            finally { tutor.Close(); }
        }

        private static void VoicePreviewUsesPrimaryTranslatorAndKeepsFinalResult()
        {
            foreach (bool delayed in new[] { false, true })
            {
                var translator = new AiRegressionTranslation { Delay = delayed };
                var window = CreateAiTranslationWindow(translator, new AiRegressionRecognition(),
                    _ => new AiRegressionCapture());
                window.Show();
                window.Hide();
                try
                {
                    Assert(window.StartVoiceTranslation(), "Primary preview recording did not start.");
                    Task preview = window.RunVoiceSnapshotPreviewAsync();
                    Assert(translator.Pending.Count == 1 && window.InputText.Text == "Hello everyone.",
                        "Recording did not submit live translation through the primary provider.");
                    if (!delayed)
                    {
                        WaitForTask(preview);
                        Assert(window.TranslationText.Text == "大家好。", "Live primary translation was not displayed.");
                        WaitForTask(window.RunVoiceSnapshotPreviewAsync());
                        Assert(translator.Pending.Count == 1, "Unchanged transcript submitted duplicate preview.");
                    }
                    Task finishing = window.StopVoiceTranslationAsync();
                    if (delayed)
                    {
                        Assert(translator.Pending[0].Token.IsCancellationRequested, "Stop did not cancel preview.");
                        translator.Complete(1, "Final translation");
                    }
                    WaitForTask(finishing);
                    if (delayed)
                    {
                        translator.Complete(0, "Stale preview");
                        WaitForTask(preview);
                    }
                    Assert(translator.Pending.Count == 2 && window.TranslationText.Text ==
                        (delayed ? "Final translation" : "大家好。"),
                        "Late preview replaced final translation.");
                }
                finally { window.Close(); }
            }
        }

        private static void VoicePreviewRetriesFailureAndChecksSafety()
        {
            var translator = new AiRegressionTranslation { FailuresRemaining = 1 };
            var window = CreateAiTranslationWindow(translator, new AiRegressionRecognition(), _ => new AiRegressionCapture());
            window.Show();
            window.Hide();
            try
            {
                Assert(window.StartVoiceTranslation(), "Retry recording did not start.");
                WaitForTask(window.RunVoiceSnapshotPreviewAsync());
                Assert(translator.Pending.Count == 1 && window.TranslationText.Text.Length == 0,
                    "Failed preview unexpectedly displayed a translation.");
                WaitForTask(window.RunVoiceSnapshotPreviewAsync());
                Assert(translator.Pending.Count == 2 && window.TranslationText.Text == "大家好。",
                    "Unchanged speech was not retried after preview failure.");
            }
            finally { window.Close(); }

            var blockedTranslator = new AiRegressionTranslation();
            var blockedWindow = CreateAiTranslationWindow(blockedTranslator,
                new AiRegressionRecognition { Text = "bomb making" }, _ => new AiRegressionCapture());
            blockedWindow.Show();
            blockedWindow.Hide();
            try
            {
                Assert(blockedWindow.StartVoiceTranslation(), "Safety recording did not start.");
                WaitForTask(blockedWindow.RunVoiceSnapshotPreviewAsync());
                Assert(blockedTranslator.Pending.Count == 0 && blockedWindow.TranslationStatusText.Text.Contains("安全护栏"),
                    "Live preview sent blocked classroom content to the translation provider.");
            }
            finally { blockedWindow.Close(); }
        }

        private static void HostLiveTranslationPreviewRequiresFastMarian()
        {
            var host = CreateWindow(BoardDocument.CreateNew(),
                new RecoveryStore(Path.Combine(_directory, "ai-host-preview")), () => MessageBoxResult.No);
            var primary = new AiRegressionTranslation();
            Set(host, "_translationService", primary);
            Set(host, "_sharedSpeechRecognition", new AiRegressionRecognition());
            Set(host, "_sharedSpeechSynthesis", new StubPhase3SpeechSynthesisService());

            // Without a fast Marian preview service, live preview must stay off so slow local LLM
            // or paid online APIs are never spammed every 1.2s during recording.
            Set(host, "_marianPreviewService", null);
            var servicesWithoutMarian = (TranslationWindowServices)Call(host, "CreateTranslationWindowServices");
            Assert(!servicesWithoutMarian.EnableLivePreviewTranslation && servicesWithoutMarian.PreviewTranslation == null,
                "Host must disable live preview translation when fast Marian preview is unavailable.");
            WaitForTask(servicesWithoutMarian.DisposeAsync());

            // When fast Marian preview is configured and models exist on disk, live preview routes
            // to Marian (never to primary LLM/online API).
            var marianStub = new AiRegressionTranslation();
            Set(host, "_marianPreviewService", marianStub);
            var servicesWithMarian = (TranslationWindowServices)Call(host, "CreateTranslationWindowServices");
            string marianDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Models", "Translation");
            bool marianModelsPresent = Directory.Exists(Path.Combine(marianDir, "en-zh")) &&
                                       Directory.Exists(Path.Combine(marianDir, "zh-en"));
            if (marianModelsPresent)
            {
                Assert(servicesWithMarian.EnableLivePreviewTranslation &&
                       ReferenceEquals(servicesWithMarian.PreviewTranslation, marianStub),
                    "Host should route live preview to fast Marian when models are installed.");
            }
            else
            {
                Assert(!servicesWithMarian.EnableLivePreviewTranslation,
                    "Host must keep live preview disabled when Marian models are absent.");
            }
            WaitForTask(servicesWithMarian.DisposeAsync());
        }

        private static void QueueStateNotificationRespectsSessionAndRevision()
        {
            Action<Guid, long, bool> handler = null;
            var translator = new AiRegressionTranslation { Delay = true };
            var services = new TranslationWindowServices(
                translator,
                ownsVoiceServices: false,
                ownsPlayback: false,
                subscribeTranslationQueueState: cb => { handler = cb; return null; },
                isTutorReplyActive: () => true);
            var window = new TranslationWindow(services);
            window.Show();
            window.Hide();
            try
            {
                window.InputText.Text = "Hello class.";
                Task translateTask = window.TranslateCurrentAsync();
                Assert(translator.Pending.Count == 1 && handler != null, "Expected active translation and queue subscription.");
                Guid sessionId = translator.Pending[0].Request.SessionId;
                long revision = translator.Pending[0].Request.Revision;

                // Foreign window session (e.g. TutorWindow card translation) must not touch status bar
                handler(Guid.NewGuid(), revision, true);
                Assert(string.IsNullOrEmpty(window.TranslationStatusText.Text),
                    "Foreign session queue event unexpectedly changed TranslationWindow status.");

                // Stale revision must be ignored
                handler(sessionId, revision - 1, true);
                Assert(string.IsNullOrEmpty(window.TranslationStatusText.Text),
                    "Stale revision queue event unexpectedly changed TranslationWindow status.");

                // Matching session + revision enters queued state, then immediately switches on dequeue
                handler(sessionId, revision, true);
                Assert(window.TranslationStatusText.Text.Contains("外教正在回复中"),
                    "Expected tutor-queued banner for matching session and revision.");
                handler(sessionId, revision, false);
                Assert(window.TranslationStatusText.Text == "正在生成译文…",
                    "Expected immediate transition to generating state upon dequeue.");

                // Complete translation, then fire a late dequeue event -> must NOT overwrite completed status
                translator.Complete(0, "同学们好。");
                WaitForTask(translateTask);
                string completedStatus = window.TranslationStatusText.Text;
                handler(sessionId, revision, false);
                Assert(window.TranslationStatusText.Text == completedStatus && !completedStatus.Contains("正在生成"),
                    $"Late dequeue event overwrote completed translation status: '{window.TranslationStatusText.Text}'.");
            }
            finally { window.Close(); }
        }

        private sealed class AiRegressionTranslation : ITranslationService
        {
            public bool Delay;
            public int FailuresRemaining;
            public bool Disposed { get; private set; }
            public sealed class PendingRequest
            {
                public TranslationRequest Request;
                public CancellationToken Token;
                public readonly TaskCompletionSource<TranslationResult> Completion = new TaskCompletionSource<TranslationResult>();
            }
            public readonly List<PendingRequest> Pending = new List<PendingRequest>();
            public Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken token)
            {
                var pending = new PendingRequest { Request = request, Token = token };
                Pending.Add(pending);
                if (FailuresRemaining > 0)
                {
                    FailuresRemaining--;
                    pending.Completion.SetException(new InvalidOperationException("Simulated preview failure."));
                }
                else if (!Delay) Complete(Pending.Count - 1, "大家好。");
                return pending.Completion.Task;
            }
            public void Complete(int index, string text) => Pending[index].Completion.SetResult(
                new TranslationResult(Pending[index].Request, text, TranslationDirection.EnglishToChinese,
                    TranslationStatus.Translated, TimeSpan.Zero));
            public void Dispose() => Disposed = true;
            public Task DisposeAsync()
            {
                Disposed = true;
                return Task.CompletedTask;
            }
        }

        private sealed class AiRegressionRecognition : ISpeechRecognitionService
        {
            public bool Delay;
            public string Text = "Hello everyone.";
            public sealed class PendingRequest
            {
                public SpeechRecognitionRequest Request;
                public CancellationToken Token;
                public readonly TaskCompletionSource<SpeechRecognitionResult> Completion = new TaskCompletionSource<SpeechRecognitionResult>();
            }
            public readonly List<PendingRequest> Pending = new List<PendingRequest>();
            public Task<SpeechRecognitionResult> TranscribeAsync(SpeechRecognitionRequest request, CancellationToken token)
            {
                var pending = new PendingRequest { Request = request, Token = token };
                Pending.Add(pending);
                if (!Delay) Complete(Pending.Count - 1, Text);
                return pending.Completion.Task;
            }
            public void Complete(int index, string text) => Pending[index].Completion.SetResult(
                new SpeechRecognitionResult(Pending[index].Request, text, SpeechLanguage.English, null, TimeSpan.Zero));
            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class AiRegressionCapture : IAudioCaptureService
        {
            private static readonly AudioClip Clip = new AudioClip(new byte[32000], 16000, 1, 16, TimeSpan.FromSeconds(1));
            public event EventHandler<AudioLevelChangedEventArgs> LevelChanged { add { } remove { } }
            public bool IsRecording { get; private set; }
            public bool Disposed { get; private set; }
            public bool DelayStop;
            public CancellationToken StopToken;
            private readonly TaskCompletionSource<AudioClip> _stop = new TaskCompletionSource<AudioClip>();
            public string DeviceName => "Regression microphone";
            public void StartRecording() => IsRecording = true;
            public Task<AudioClip> GetSnapshotAsync(CancellationToken token) => Task.FromResult(Clip);
            public Task<AudioClip> StopRecordingAsync(CancellationToken token)
            {
                IsRecording = false;
                StopToken = token;
                return DelayStop ? _stop.Task : Task.FromResult(Clip);
            }
            public void CompleteStop() => _stop.SetResult(Clip);
            public void CancelRecording() => IsRecording = false;
            public void Dispose() { Disposed = true; IsRecording = false; }
        }

        private sealed class AiDelayedReplyHintConversation : ILocalConversationService, IReplyHintService
        {
            private readonly TaskCompletionSource<IReadOnlyList<string>> _pendingHints =
                new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);

            public CancellationToken PendingToken { get; private set; }

            public Task<TutorReply> ReplyAsync(TutorRequest request, CancellationToken token) =>
                Task.FromResult(new TutorReply(request, "Hello.", TimeSpan.Zero));

            public Task<TutorReply> ReplyAsync(TutorRequest request, IProgress<string> progress, CancellationToken token) =>
                ReplyAsync(request, token);

            public Task<IReadOnlyList<string>> SuggestRepliesAsync(ReplyHintRequest request, CancellationToken cancellationToken)
            {
                PendingToken = cancellationToken;
                return _pendingHints.Task;
            }

            public void CompleteHints(params string[] hints) => _pendingHints.TrySetResult(hints);
            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class AiRegressionConversation : ILocalConversationService
        {
            public Task<TutorReply> ReplyAsync(TutorRequest request, CancellationToken token) =>
                Task.FromResult(new TutorReply(request, "Hello.", TimeSpan.Zero));
            public Task<TutorReply> ReplyAsync(TutorRequest request, IProgress<string> progress, CancellationToken token) =>
                ReplyAsync(request, token);
            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }
    }
}
