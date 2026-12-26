using ClassroomAi.Wpf;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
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
        private static void RunAiEnglishVerificationSuite()
        {
            var failures = new List<string>();
            foreach (Action check in new Action[] { AiEnglishRegressionChecks, AiEnglishCoverageChecks,
                TranslationToolIsNonModalAndTeachingScoped, TranslationWindowVoiceSwapAndInsertWorkTogether,
                SelectedCanvasTextOneClickTranslationAndAppendUndo, TutorTranscriptDocxTxtJsonRoundTripAndLessonImport,
                TutorSummaryInsertUndoAndPreparationModeAccess, EnglishDictionaryCardsAndDictationRoundTrip,
                WordFlashcardsKeepFlipActionsInTeachingMode,
                PronunciationSettingsStoreEncryptsAndRoundTrips })
            {
                try { check(); Console.WriteLine("AI_SUITE_PASS " + check.Method.Name); }
                catch (Exception error) { failures.Add(check.Method.Name + " " + error); }
            }
            foreach (string failure in failures) Console.WriteLine("AI_SUITE_FAIL " + failure);
            Assert(failures.Count == 0, "AI verification failed " + failures.Count + " groups.");
            Console.WriteLine("AI English complete automated suite passed.");
        }

        private static void AiEnglishCoverageChecks()
        {
            var failures = new List<string>();
            foreach (Action check in new Action[] { GrammarHintsRespectErrorsAndCorrectSentences,
                ManualTranslationsRejectStaleResults, VoiceFailuresAndAutomaticLimitRestoreControls,
                TutorRecordingReviewAndCaptureLoss, HiddenTutorRecordingStopsOnReset,
                TutorOldRecognitionCannotChangeNewSession, TutorOldCaptureStopCannotChangeNewSession, PracticeScoringRewardsMatchResult,
                PracticeScoringRejectsOldSession, PkKeepsBestAttemptsAndResets,
                TutorTopicUpdatesAndHighSchoolHints,
                DictionaryInflectedLookupAndSpellingFilters, TutorWordSpotlightUsesSentenceContext,
                TutorRecordingKeepsStudentIdentity, TutorPracticeResultsRespectTargetChanges,
                TutorPkTargetsRemainConsistent, TutorImportedTranscriptKeepsStudentNames,
                TutorImportDuringRecognitionIsRejected, TutorImportIsTransactionalAndResetsArchiveState,
                TutorImportClearsPendingVoiceReview,
                ConversationPronunciationScoreRejectsEditedTurn, PkRestartRejectsPreviousRoundAssessment,
                OfflineSpeechSettingsAndStatusAreVisible,
                TutorReadinessDistinguishesRecognitionSpeechAndConversation,
                WavImportIsRejectedDuringMicrophoneRecording,
                TranslationWindowShutdownCleanupAwaitsPendingOperations,
                FunctionGraphParameterTextCommitsRoundedSnapAndEndsGesture,
                OfflineWavBatchContinuesAfterInvalidFile, OfflineWavBatchRejectsOldSession, ContinuousDialogueSubmitsAfterSpeechAndCancelsListen,
                WavLoaderRejectsMalformedChunks, WavLoaderAcceptsAdditionalChunks })
            {
                try { check(); Console.WriteLine("AI_COVERAGE_PASS " + check.Method.Name); }
                catch (Exception error) { failures.Add(check.Method.Name + " " + error); }
            }
            foreach (string failure in failures) Console.WriteLine("AI_COVERAGE_FAIL " + failure);
            Assert(failures.Count == 0, "Extended AI coverage failed " + failures.Count + " checks.");
        }

        private static void SetAiField(object target, string field, object value) =>
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        private static void WaitAiBackground(TutorWindow tutor)
        {
            for (int i = 0; i < 3; i++)
                WaitForTask(Task.WhenAll(Get<IEnumerable<Task>>(tutor, "_backgroundTasks").Where(t => !t.IsCompleted).ToArray()));
        }

        private static TutorWindow CreateCoverageTutor(CoverageRecognition recognition, CoverageCapture capture,
            IPronunciationAssessmentService pronunciation = null, CoverageConversation conversation = null,
            ITutorDictionaryProvider dictionary = null, TutorVoiceSettingsStore voiceSettings = null)
        {
            var tutor = new TutorWindow(new TutorWindowServices(new AiRegressionTranslation(), recognition,
                conversation ?? new CoverageConversation(), new RuleBasedGrammarFeedbackService(),
                new StubPhase3SpeechSynthesisService(), new StubPhase3AudioPlaybackService(), null, pronunciation,
                new FileAudioQualityProfileStore(Path.Combine(_directory, "coverage-profiles.json")), _ => capture,
                "Coverage", _directory, false, dictionaryProvider: dictionary, voiceSettings: voiceSettings));
            tutor.Show(); tutor.Hide();
            SetAiField(tutor, "_hasSenseVoiceModel", true);
            SetAiField(tutor, "_hasTutorModel", true);
            tutor.MicrophoneSelector.ItemsSource = new[] { new AudioInputDevice(0, "Coverage microphone") };
            tutor.MicrophoneSelector.SelectedIndex = 0;
            tutor.LangEnglishRadio.IsChecked = true;
            SetAiField(tutor, "_audioCapture", capture);
            SetAiField(tutor, "_activeDeviceNumber", 0);
            Call(tutor, "UpdateFeatureReadiness");
            return tutor;
        }

        private static void GrammarHintsRespectErrorsAndCorrectSentences()
        {
            var window = new TranslationWindow(new TranslationWindowServices(new AiRegressionTranslation(), ownsVoiceServices: false));
            window.Show(); window.Hide();
            try
            {
                foreach (var sample in new[] { ("He are happy.", "He is happy."), ("I has a dog.", "I have a dog."),
                    ("They goes to school.", "They go to school."), ("She don't likes apples.", "She doesn't like apples."),
                    ("I am not agree with you.", "I do not agree with you."), ("I have went home.", "I have gone home."),
                    ("I have two watch.", "I have two watches."), ("He is a honest boy.", "He is an honest boy.") })
                {
                    window.UpdateSourceGrammarHintCard(sample.Item1, TranslationDirection.EnglishToChinese);
                    Assert(window.SourceGrammarHintCard.Visibility == Visibility.Visible &&
                        Get<string>(window, "_suggestedCorrectedSource") == sample.Item2,
                        "Wrong grammar hint for " + sample.Item1 + " -> " + Get<string>(window, "_suggestedCorrectedSource"));
                }
                foreach (string sentence in new[] { "Can you tell me where the library is?", "I have two book reviews.",
                    "There are a hundred children in our school.", "There are a dozen eggs in the box.",
                    "I need dance lessons.", "I need study time.",
                    "There is a lot of progress.", "I saw you very happy at the party.", "I see that she went yesterday.",
                    "I don't like apples.", "My speaking English helps her learn.", "I like to play piano music." })
                {
                    window.UpdateSourceGrammarHintCard(sentence, TranslationDirection.EnglishToChinese);
                    Assert(window.SourceGrammarHintCard.Visibility == Visibility.Collapsed, "False grammar hint for " + sentence);
                }
            }
            finally { window.Close(); }
        }

        private static void ManualTranslationsRejectStaleResults()
        {
            var translator = new AiRegressionTranslation { Delay = true };
            var window = new TranslationWindow(new TranslationWindowServices(translator, ownsVoiceServices: false));
            window.Show(); window.Hide();
            try
            {
                window.InputText.Text = "Old sentence.";
                Task old = window.TranslateCurrentAsync();
                window.InputText.Text = "New sentence.";
                Task current = window.TranslateCurrentAsync();
                translator.Complete(1, "新结果"); WaitForTask(current);
                translator.Complete(0, "旧结果"); WaitForTask(old);
                Assert(window.TranslationText.Text == "新结果" && window.InputText.Text == "New sentence.", "Old manual translation replaced current result.");
            }
            finally { window.Close(); }
        }

        private static void VoiceFailuresAndAutomaticLimitRestoreControls()
        {
            foreach (int scenario in new[] { 0, 1, 2, 3 })
            {
                var capture = new CoverageCapture { StartFailure = scenario == 1 };
                var recognition = new CoverageRecognition { Failure = scenario == 2 ? new IOException("ASR unavailable") : null };
                var window = new TranslationWindow(new TranslationWindowServices(new AiRegressionTranslation(),
                    speechRecognition: recognition, createAudioCapture: _ => capture,
                    resolveCaptureDeviceNumber: () => scenario == 0 ? (int?)null : 0,
                    hasSpeechRecognitionModel: true, ownsVoiceServices: false));
                window.Show(); window.Hide();
                try
                {
                    bool started = window.StartVoiceTranslation();
                    if (scenario < 2)
                    {
                        Assert(!started && !capture.IsRecording, "Voice input started without an available microphone.");
                        if (scenario == 1) Assert(capture.Disposed, "Failed microphone start was not disposed.");
                    }
                    else
                    {
                        Assert(started, "Voice failure test did not record.");
                        if (scenario == 3) Call(window, "VoiceLimitTimer_Tick", window, EventArgs.Empty);
                        else WaitForTask(window.StopVoiceTranslationAsync());
                        Assert(capture.Disposed && !capture.IsRecording && !Get<bool>(window, "_isFinishingVoice") &&
                            window.VoiceTranslateButton.IsEnabled && window.TranslateButton.IsEnabled,
                            "Voice finalization did not restore controls.");
                        if (scenario == 3) Assert(window.TranslationText.Text.Length > 0, "Automatic limit did not finalize translation.");
                    }
                }
                finally { window.Close(); }
            }
        }

        private static void TutorRecordingReviewAndCaptureLoss()
        {
            var capture = new CoverageCapture(); var recognition = new CoverageRecognition(); var conversation = new CoverageConversation();
            var tutor = CreateCoverageTutor(recognition, capture, conversation: conversation);
            try
            {
                tutor.ConfirmBeforeSendCheckBox.IsChecked = true;
                WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                Assert(capture.IsRecording && !tutor.MicrophoneSelector.IsEnabled, "Tutor recording did not start.");
                WaitForTask((Task)Call(tutor, "CancelRecordingAfterCaptureLossAsync"));
                Assert(!capture.IsRecording && tutor.MicrophoneSelector.IsEnabled && recognition.Calls == 0,
                    "Capture loss submitted audio or retained disabled controls.");
                WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                WaitForTask((Task)Call(tutor, "FinishRecordingAsync"));
                Assert(tutor.RecognitionReviewStrip.Visibility == Visibility.Visible && recognition.Calls == 1 && conversation.Calls == 0,
                    "Tutor did not stop at recognition confirmation.");
                tutor.RecognitionReviewTextBox.Text = "I have two books.";
                Call(tutor, "CommitPendingVoiceReview"); WaitAiBackground(tutor);
                Assert(tutor.RecognitionReviewStrip.Visibility == Visibility.Collapsed && conversation.Calls == 1 &&
                    conversation.LastText == "I have two books.", "Edited recognition was not sent exactly once.");
            }
            finally { tutor.Close(); }
        }

        private static void HiddenTutorRecordingStopsOnReset()
        {
            var host = CreateWindow(BoardDocument.CreateNew(), new RecoveryStore(Path.Combine(_directory, "coverage-hidden-tutor")), () => MessageBoxResult.No);
            var capture = new CoverageCapture(); var tutor = CreateCoverageTutor(new CoverageRecognition(), capture);
            try
            {
                host.Show(); host.Hide();
                tutor.Owner = host;
                Set(host, "_tutorWindow", tutor);
                WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                Assert(capture.IsRecording, "Hidden tutor regression did not start capture.");
                tutor.SetDockMode(CompanionDockMode.MinimizedToOrb);
                Call(host, "ResetTutorTool");
                Assert(!capture.IsRecording && capture.Disposed && Get<TutorWindow>(host, "_tutorWindow") == null,
                    "Hidden tutor recording survived reset.");
            }
            finally { tutor.Close(); host.Close(); }
        }

        private static void TutorOldRecognitionCannotChangeNewSession()
        {
            var recognition = new CoverageRecognition { Delay = true }; var capture = new CoverageCapture();
            var tutor = CreateCoverageTutor(recognition, capture);
            try
            {
                WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                Task old = (Task)Call(tutor, "FinishRecordingAsync");
                WaitForTask((Task)Call(tutor, "RestartSessionAsync", (Task)null));
                WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                recognition.Complete("Old transcript."); WaitForTask(old);
                Assert(capture.IsRecording && !tutor.MicrophoneSelector.IsEnabled && !tutor.CalibrateButton.IsEnabled &&
                    tutor.RecognitionReviewStrip.Visibility == Visibility.Collapsed &&
                    Get<object>(tutor, "_recordButtonState").ToString() == "Recording",
                    "Old recognition changed the new recording after restart.");
            }
            finally { tutor.Close(); }
        }

        private static PronunciationScoreSummary CoverageScore(bool weak = false) => new PronunciationScoreSummary(95, 95, 100, 95, "Coverage scorer",
            Enumerable.Range(0, 4).Select(index => new WordPronunciationScore("word" + index, weak && index == 0 ? 55 : 95,
                TimeSpan.Zero, TimeSpan.FromSeconds(1), weak && index == 0 ? PronunciationWordStatus.NeedsPractice : PronunciationWordStatus.Good)));

        private static void TutorOldCaptureStopCannotChangeNewSession()
        {
            var recognition = new CoverageRecognition(); var capture = new CoverageCapture { DelayNextStop = true };
            var tutor = CreateCoverageTutor(recognition, capture);
            try
            {
                WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                Task old = (Task)Call(tutor, "FinishRecordingAsync");
                WaitForTask((Task)Call(tutor, "RestartSessionAsync", (Task)null));
                WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                capture.CompleteStop(); WaitForTask(old);
                Assert(capture.IsRecording && recognition.Calls == 0 && !tutor.MicrophoneSelector.IsEnabled &&
                    Get<object>(tutor, "_recordButtonState").ToString() == "Recording" && capture.DelayedStopToken.IsCancellationRequested,
                    "Old capture stop submitted a transcript or changed the new recording.");
            }
            finally { tutor.Close(); }
        }

        private static void PracticeScoringRewardsMatchResult()
        {
            foreach (int scenario in new[] { 0, 1, 2, 3, 4 })
            {
                var pronunciation = new CoveragePronunciation { Summary = CoverageScore(scenario == 1), Rejected = scenario == 2 };
                if (scenario == 3) pronunciation.Summary = new PronunciationScoreSummary(74, 74, 100, 95, "Coverage", CoverageScore().Words);
                if (scenario == 4) pronunciation.Summary = new PronunciationScoreSummary(95, 95, 99.9, 95, "Coverage", CoverageScore().Words);
                var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture(), pronunciation);
                try
                {
                    tutor.EnterPracticeModeFromExternal("I have three books.");
                    var clip = CoverageCapture.Clip;
                    Task<bool> scoring = (Task<bool>)Call(tutor, "ProcessPracticeAsync", "I have three books.", clip,
                        AudioQualityAnalyzer.Analyze(clip, null), "I have three books.",
                        new SpeechRecognitionRequest(clip, SpeechLanguage.English, Get<Guid>(tutor, "_sessionId"), Guid.NewGuid(), 1));
                    WaitForTask(scoring);
                    Assert(scoring.Result == (scenario == 0) && Get<int>(tutor, "_energyStars") == (scenario == 0 ? 3 : 0),
                        "Practice UI awarded incorrect stars or passed a weak/rejected read.");
                    if (scenario == 4) Assert(tutor.SessionStatusText.Text.Contains("完整度") &&
                        !tutor.SessionStatusText.Text.Contains("未达到 75"), "Incomplete reading was incorrectly described as a low overall score.");
                }
                finally { tutor.Close(); }
            }
        }

        private static void PracticeScoringRejectsOldSession()
        {
            var pronunciation = new CoveragePronunciation { Delay = true, Summary = CoverageScore() };
            var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture(), pronunciation);
            try
            {
                var clip = CoverageCapture.Clip;
                Task<bool> scoring = (Task<bool>)Call(tutor, "ProcessPracticeAsync", "I have three books.", clip,
                    AudioQualityAnalyzer.Analyze(clip, null), "I have three books.", new SpeechRecognitionRequest(clip, SpeechLanguage.English));
                WaitForTask((Task)Call(tutor, "RestartSessionAsync", (Task)null));
                pronunciation.Complete(); WaitForTask(scoring);
                Assert(!scoring.Result && Get<int>(tutor, "_energyStars") == 0 && Get<IEnumerable>(tutor, "_cards").Cast<object>().Count() == 0,
                    "Late pronunciation score changed a restarted session.");
            }
            finally { tutor.Close(); }
        }

        private static void ConversationScoringCancelsAfterTurnEnds()
        {
            var pronunciation = new LifecyclePronunciation();
            var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture(), pronunciation);
            try
            {
                var session = Get<Guid>(tutor, "_sessionId");
                var card = Call(tutor, "AddMessageCard", ClassroomRole.Student, "I have three books.", true, null, SpeechLanguage.English);
                card.GetType().GetProperty("RecordedPracticeAudio").SetValue(card, CoverageCapture.Clip);
                WaitForTask((Task)Call(tutor, "ProcessIncomingAsync", card, SpeechLanguage.English, session));
                Assert(pronunciation.Started && !pronunciation.PendingTask.IsCompleted && Get<CancellationTokenSource>(tutor, "_turnCancellation") == null,
                    "Expected pronunciation scoring to remain pending after the turn ended.");

                Task reset = (Task)Call(tutor, "RestartSessionAsync", (Task)null);
                Assert(pronunciation.PendingTask.IsCanceled, "Session reset did not cancel pronunciation scoring after the turn ended.");
                WaitForTask(reset);
                Assert(Get<Guid>(tutor, "_sessionId") != session && !Get<IEnumerable>(tutor, "_cards").Cast<object>().Any(),
                    "The tutor could not start a fresh session after cancellation.");
            }
            finally
            {
                pronunciation.Cancel();
                tutor.Close();
            }
        }

        private static void HostDisposesTutorServicesWhenInitializationIsAbandoned(string hostPath)
        {
            // Load the host only for this suite. Its WPF controls share names with app controls.
            Assembly hostAssembly = Assembly.LoadFrom(Path.GetFullPath(hostPath));
            Type hostType = hostAssembly.GetType("TeachingBoard.Host.MiniBoardWindow", throwOnError: true);
            Type argsType = hostAssembly.GetType("TeachingBoard.Host.HostLaunchArgs", throwOnError: true);
            Type factoryType = hostAssembly.GetType("TeachingBoard.Host.StandaloneTutorServiceFactory", throwOnError: true);
            Type functionCardType = hostAssembly.GetType("TeachingBoard.Host.MiniBoardFunctionCard", throwOnError: true);
            VerifyHostFunctionTinyParameter(functionCardType);
            var dictionary = (ITutorDictionaryProvider)Activator.CreateInstance(
                hostAssembly.GetType("TeachingBoard.Host.StandaloneDictionaryProvider", throwOnError: true), true);
            var spelling = new List<GrammarCorrection>();
            dictionary.AppendOfflineSpellingCorrections("Tomorow I will eat an aple with my freind.", spelling);
            Assert(spelling.Count == 3 && spelling[0].SuggestedFragment == "Tomorrow" &&
                spelling[1].SuggestedFragment == "apple" && spelling[2].SuggestedFragment == "friend",
                "The standalone host dictionary did not correct common spelling errors.");
            var ambiguous = new List<GrammarCorrection>();
            dictionary.AppendOfflineSpellingCorrections("I like scool. The wether is nice.", ambiguous);
            Assert(ambiguous.All(c => c.SuggestedFragment != "scoop" && c.SuggestedFragment != "wither"),
                "The standalone host dictionary guessed an unrelated word for an ambiguous typo.");
            var validSpelling = new List<GrammarCorrection>();
            dictionary.AppendOfflineSpellingCorrections("I learnt about colourful programmes in London.", validSpelling);
            Assert(validSpelling.Count == 0, "Standalone spelling rejected standard British English or a proper noun.");

            // H10 & M19: StandaloneDictionaryProvider inflected lookup consistency + spelling tokenizer/suffix/verb filters
            Type standaloneDictType = dictionary.GetType();
            foreach (var pair in new[]
            {
                ("liked", "like"), ("cared", "care"), ("hoped", "hope"),
                ("cars", "car"), ("books", "book"), ("studies", "study"),
                ("hoping", "hope"), ("planning", "plan"), ("clapping", "clap"),
                ("rubbed", "rub"), ("boxes", "box"), ("cares", "care"),
                ("wolves", "wolf"), ("making", "making"), ("running", "running")
            })
            {
                TutorDictionaryEntry standaloneHit = dictionary.LookupWord(pair.Item1);
                BoardEnglishWord appHit = EnglishDictionaryStore.LookupWordExactOrInflection(pair.Item1);
                Assert(standaloneHit != null && string.Equals(standaloneHit.Word, pair.Item2, StringComparison.OrdinalIgnoreCase),
                    $"StandaloneDictionaryProvider.LookupWord('{pair.Item1}') expected '{pair.Item2}', got '{standaloneHit?.Word ?? "<null>"}'.");
                Assert(appHit != null && string.Equals(standaloneHit.Word, appHit.Word, StringComparison.OrdinalIgnoreCase),
                    $"StandaloneDictionaryProvider and EnglishDictionaryStore disagreed on '{pair.Item1}': '{standaloneHit?.Word}' vs '{appHit?.Word}'.");
            }
            Assert(dictionary.LookupWord("xyznonexistentword") == null,
                "StandaloneDictionaryProvider returned a fuzzy match for a nonexistent word.");
            VerifyContextualDictionary(dictionary);
            VerifyTutorWordSpotlightContext(dictionary);

            var quotedSpelling = new List<GrammarCorrection>();
            dictionary.AppendOfflineSpellingCorrections("He wrote 'freind' and 'gonna' on the board.", quotedSpelling);
            Assert(quotedSpelling.Count == 2 &&
                   quotedSpelling[0].OriginalFragment == "freind" && quotedSpelling[0].SuggestedFragment == "friend" &&
                   quotedSpelling[1].OriginalFragment == "gonna" && quotedSpelling[1].SuggestedFragment == "going to",
                "Standalone spelling did not trim single quotes around 'freind' / 'gonna'.");

            MethodInfo standaloneIsKnown = standaloneDictType.GetMethod("IsKnownWordOrInflection", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo standaloneIsVerb = standaloneDictType.GetMethod("IsDictionaryVerb", BindingFlags.Static | BindingFlags.NonPublic);
            Assert(!(bool)standaloneIsKnown.Invoke(null, new object[] { "apple'xyz" }),
                "Standalone IsKnownWordOrInflection accepted invalid apostrophe suffix 'apple'xyz'.");
            Assert((bool)standaloneIsKnown.Invoke(null, new object[] { "apple's" }) &&
                   (bool)standaloneIsKnown.Invoke(null, new object[] { "don't" }) &&
                   (bool)standaloneIsKnown.Invoke(null, new object[] { "students'" }),
                "Standalone IsKnownWordOrInflection rejected valid contractions or possessives.");
            Assert(!(bool)standaloneIsVerb.Invoke(null, new object[] { "adv. quickly" }) &&
                   (bool)standaloneIsVerb.Invoke(null, new object[] { "v. run" }) &&
                   (bool)standaloneIsVerb.Invoke(null, new object[] { "vt. make" }) &&
                   (bool)standaloneIsVerb.Invoke(null, new object[] { "vi. sleep" }),
                "Standalone IsDictionaryVerb mishandled 'adv.' or valid verb part-of-speech tags.");

            MethodInfo resolveTutorDirectory = factoryType.GetMethod("ResolveTutorModelDirectory", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo applyCommand = hostType.GetMethod("ApplyLaunchCommand");

            FunctionGraph.Core.Models.FunctionCurveState themeCurve =
                FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.BuildLinearCurve(2, 1);
            object functionCard = Activator.CreateInstance(functionCardType, new object[] { themeCurve, null, false });
            functionCardType.GetMethod("ApplyTheme").Invoke(functionCard, new object[] { true });
            IDictionary valueBoxes = Get<IDictionary>(functionCard, "_valueBoxes");
            IDictionary parameterLabels = Get<IDictionary>(functionCard, "_parameterLabels");
            var valueForeground = ((TextBox)valueBoxes["k"]).Foreground as SolidColorBrush;
            var labelForeground = ((TextBlock)parameterLabels["k"]).Foreground as SolidColorBrush;
            Assert(valueForeground?.Color == Color.FromRgb(186, 230, 253) &&
                   labelForeground?.Color == Colors.White,
                "Function parameter controls did not switch to readable dark-board colors.");

            // L3: MiniBoardFunctionCard commits rounded snap value (1.23 when underlying value is 1.234)
            var snapCurve = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.BuildLinearCurve(1.234, 0);
            object snapCard = Activator.CreateInstance(functionCardType, new object[] { snapCurve, null, false });
            TextBox snapBox = (TextBox)Get<IDictionary>(snapCard, "_valueBoxes")["k"];
            snapBox.Text = "1.24";
            snapBox.Text = "1.23";
            snapBox.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, snapBox));
            var committedCurve = (FunctionGraph.Core.Models.FunctionCurveState)functionCardType.GetProperty("Curve").GetValue(snapCard);
            Assert(Math.Abs(committedCurve.GetParam("k") - 1.23) < 1e-9,
                "MiniBoardFunctionCard ignored rounded snap value '1.23' when underlying value was 1.234.");

            // H6: Early ApplyLaunchCommand clears _pendingLaunchArgs so Window_Loaded cannot clobber it
            object earlyHost = Activator.CreateInstance(hostType, CreateCommand("solid"));
            try
            {
                applyCommand.Invoke(earlyHost, new[] { CreateCommand("function") });
                Assert(Get<object>(earlyHost, "_pendingLaunchArgs") == null,
                    "ApplyLaunchCommand did not clear _pendingLaunchArgs.");
                Call(earlyHost, "Window_Loaded", earlyHost, new RoutedEventArgs());
                Assert(Get<object>(earlyHost, "_currentMode").ToString() == "FunctionGraph",
                    "Window_Loaded clobbered an earlier IPC command with stale _pendingLaunchArgs.");
            }
            finally
            {
                ((Window)earlyHost).Close();
            }
            object CreateCommand(string mode, string modelsDirectory = null)
            {
                object command = Activator.CreateInstance(argsType);
                argsType.GetProperty("Mode").SetValue(command, mode);
                argsType.GetProperty("ModelsDirectory").SetValue(command, modelsDirectory ?? string.Empty);
                return command;
            }

            string modelsRoot = Path.Combine(_directory, "host-model-root");
            string tutorDirectory = Path.Combine(modelsRoot, "Tutor");
            Directory.CreateDirectory(tutorDirectory);
            string resolvedTutorDirectory = (string)resolveTutorDirectory.Invoke(null, new object[] { modelsRoot });
            Assert(string.Equals(Path.GetFullPath(tutorDirectory), resolvedTutorDirectory, StringComparison.OrdinalIgnoreCase),
                "The standalone tutor factory did not resolve the Tutor model subdirectory.");

            object oversizedCommand = CreateCommand("solid");
            argsType.GetProperty("Topic").SetValue(oversizedCommand, new string('x', 20 * 1024));
            Type ipcType = hostAssembly.GetType("TeachingBoard.Host.SingleInstanceIpc", throwOnError: true);
            MethodInfo trySend = ipcType.GetMethod("TrySendToRunningInstance", BindingFlags.Static | BindingFlags.Public);
            bool oversizedSent = (bool)trySend.Invoke(null, new[] { oversizedCommand, (object)1 });
            Assert(!oversizedSent, "The IPC client accepted an oversized command payload.");

            string ipcPipeName = (string)ipcType.GetProperty("PipeName", BindingFlags.Static | BindingFlags.Public).GetValue(null);
            Type launcherType = typeof(ThirdPartyWhiteboard.Integration.TeachingBoardLauncher);
            string launcherPipeName = (string)launcherType.GetField("HostPipeName", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Assert(string.Equals(ipcPipeName, launcherPipeName, StringComparison.Ordinal),
                "SingleInstanceIpc and TeachingBoardLauncher did not agree on the per-user pipe name.");

            string ipcMutexName = (string)ipcType.GetField("ScopedMutexName", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);

            MethodInfo createPipeSecurity = ipcType.GetMethod("CreatePipeSecurity", BindingFlags.Static | BindingFlags.NonPublic);
            var pipeSecurity = (System.IO.Pipes.PipeSecurity)createPipeSecurity.Invoke(null, null);
            System.Security.Principal.SecurityIdentifier currentUser;
            int currentSessionId;
            using (var currentProcess = System.Diagnostics.Process.GetCurrentProcess())
                currentSessionId = currentProcess.SessionId;
            using (var currentIdentity = System.Security.Principal.WindowsIdentity.GetCurrent())
                currentUser = currentIdentity.User;
            Assert(ipcPipeName.IndexOf(currentUser.Value, StringComparison.Ordinal) >= 0,
                "IPC pipe name is not scoped to the current Windows user SID.");
            Assert(ipcMutexName.Contains(".s" + currentSessionId + "." + currentUser.Value),
                "IPC mutex name is not scoped to the current Windows session and user SID.");
            Assert(pipeSecurity.AreAccessRulesProtected, "The IPC pipe ACL still inherits broad access rules.");
            foreach (System.Security.AccessControl.AuthorizationRule rule in
                pipeSecurity.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)))
            {
                Assert(rule.IdentityReference == currentUser &&
                    ((System.Security.AccessControl.AccessRule)rule).AccessControlType == System.Security.AccessControl.AccessControlType.Allow,
                    "The IPC pipe ACL contains access for a principal other than the current user.");
            }

            string firstModelsRoot = Path.Combine(_directory, "first-model-root");
            string secondModelsRoot = Path.Combine(_directory, "second-model-root");
            Directory.CreateDirectory(firstModelsRoot);
            Directory.CreateDirectory(secondModelsRoot);
            object initialCommand = CreateCommand("solid");
            argsType.GetProperty("ModelsDirectory").SetValue(initialCommand, firstModelsRoot);
            var rootHost = (Window)Activator.CreateInstance(hostType, initialCommand);
            try
            {
                rootHost.Show();
                applyCommand.Invoke(rootHost, new[] { CreateCommand("solid", secondModelsRoot) });
                Assert(string.Equals(Path.GetFullPath(firstModelsRoot), Get<string>(rootHost, "_customModelsDir"), StringComparison.OrdinalIgnoreCase),
                    "A later IPC command replaced the host's locked model root.");
            }
            finally { rootHost.Close(); }

            foreach (bool closeHost in new[] { false, true })
            {
                var host = (Window)Activator.CreateInstance(hostType, CreateCommand("solid"));
                var pronunciation = new LifecyclePronunciation();
                var services = new TutorWindowServices(new AiRegressionTranslation(), new CoverageRecognition(),
                    new CoverageConversation(), new RuleBasedGrammarFeedbackService(),
                    new StubPhase3SpeechSynthesisService(), new StubPhase3AudioPlaybackService(), null, pronunciation,
                    new FileAudioQualityProfileStore(Path.Combine(_directory, "coverage-profiles.json")),
                    _ => new CoverageCapture(), "Coverage", _directory, false);
                var pending = new TaskCompletionSource<TutorWindowServices>(TaskCreationOptions.RunContinuationsAsynchronously);
                try
                {
                    host.Show();
                    SetAiField(host, "_tutorInitializationTask", pending.Task);
                    applyCommand.Invoke(host, new[] { CreateCommand("tutor") });
                    Task finish = (Task)Call(host, "FinishTutorInitializationAsync", pending.Task, true);
                    if (closeHost)
                        host.Close();
                    else
                        applyCommand.Invoke(host, new[] { CreateCommand("solid") });

                    pending.SetResult(services);
                    WaitForTask(Task.WhenAll(finish, pronunciation.Disposed));
                    Assert(Get<TutorWindow>(host, "_tutorWindow") == null,
                        "Abandoned initialization unexpectedly opened the tutor window.");
                }
                finally
                {
                    pending.TrySetResult(services);
                    if (host.IsVisible) host.Close();
                    WaitForTask(services.DisposeAsync());
                }
            }

            MethodInfo disposeLateInitialization = hostType.GetMethod(
                "DisposeServicesWhenInitializationCompletesAsync", BindingFlags.Static | BindingFlags.NonPublic);
            Assert(disposeLateInitialization != null,
                "The host did not expose its late initialization cleanup continuation.");
            var latePronunciation = new LifecyclePronunciation();
            var lateServices = new TutorWindowServices(new AiRegressionTranslation(), new CoverageRecognition(),
                new CoverageConversation(), new RuleBasedGrammarFeedbackService(),
                new StubPhase3SpeechSynthesisService(), new StubPhase3AudioPlaybackService(), null, latePronunciation,
                new FileAudioQualityProfileStore(Path.Combine(_directory, "late-init-profiles.json")),
                _ => new CoverageCapture(), "Coverage", _directory, false);
            var lateInitialization = new TaskCompletionSource<TutorWindowServices>(TaskCreationOptions.RunContinuationsAsynchronously);
            Task lateCleanup = (Task)disposeLateInitialization.Invoke(null, new object[] { lateInitialization.Task });
            Assert(!lateCleanup.IsCompleted, "Late initialization cleanup completed before the service result existed.");
            lateInitialization.SetResult(lateServices);
            WaitForTask(Task.WhenAll(lateCleanup, latePronunciation.Disposed));
            VerifyHostInitializedServicesShutdownBudget(hostType, factoryType);

            // Verify LinkBackgroundTurnToSession handles disposed turnCts tokens safely on .NET Framework 4.8,
            // and CheckOptionalModels recognizes a flat .gguf model directory.
            string flatTutorModelDir = Path.Combine(_directory, "flat-tutor-model");
            Directory.CreateDirectory(flatTutorModelDir);
            string flatModelPath = Path.Combine(flatTutorModelDir, "gemma-test.gguf");
            File.WriteAllText(flatModelPath, "stub");
            Assert(!TutorProcessService.HasTutorModelFile(flatTutorModelDir), "A tiny model placeholder was accepted as a tutor model.");
            using (var modelFile = File.OpenWrite(flatModelPath))
                modelFile.SetLength(101L * 1024 * 1024);
            var flatModelServices = new TutorWindowServices(new AiRegressionTranslation(), new CoverageRecognition(),
                new CoverageConversation(), new RuleBasedGrammarFeedbackService(),
                new StubPhase3SpeechSynthesisService(), new StubPhase3AudioPlaybackService(), null, null,
                new FileAudioQualityProfileStore(Path.Combine(_directory, "flat-model-profiles.json")),
                _ => new CoverageCapture(), "Coverage", flatTutorModelDir, false);
            var flatTutorWindow = new TutorWindow(flatModelServices);
            try
            {
                Assert(Get<bool>(flatTutorWindow, "_hasTutorModel"),
                    "TutorWindow did not detect a .gguf model directly inside ModelDirectory.");

                CancellationToken disposedUncanceledToken;
                using (var turnCts = new CancellationTokenSource())
                    disposedUncanceledToken = turnCts.Token;
                using (var linked = (CancellationTokenSource)Call(flatTutorWindow, "LinkBackgroundTurnToSession", disposedUncanceledToken))
                    Assert(!linked.IsCancellationRequested, "Disposed uncanceled turn token should remain active when linked to session.");

                CancellationToken disposedCanceledToken;
                using (var turnCts = new CancellationTokenSource())
                {
                    turnCts.Cancel();
                    disposedCanceledToken = turnCts.Token;
                }
                using (var linked = (CancellationTokenSource)Call(flatTutorWindow, "LinkBackgroundTurnToSession", disposedCanceledToken))
                    Assert(linked.IsCancellationRequested, "Disposed canceled turn token must remain canceled when linked to session.");
            }
            finally
            {
                flatTutorWindow.Close();
                WaitForTask(flatTutorWindow.ShutdownCleanupTask);
                WaitForTask(flatModelServices.DisposeAsync());
            }

            // Verify LocalAcousticPronunciationService.DisposeAsync does not deadlock on the WPF UI STA thread.
            using (var localPron = new ClassroomAi.Onnx.LocalAcousticPronunciationService(
                new ClassroomAi.Onnx.LocalPronunciationOptions(
                    Path.Combine(_directory, "empty-pron"), Path.Combine(_directory, "empty-tts"))))
            {
                localPron.DisposeAsync().GetAwaiter().GetResult();
            }

            // Verify OnnxSketchShapeClassifier tolerates leading/trailing null or empty strokes.
            using (var sketchClassifier = new Whiteboard.App.OnnxSketchShapeClassifier(
                Path.Combine(_directory, "nonexistent-sketch.onnx")))
            {
                var mixedStrokes = new SolidGeometry.Core.Recognition.SketchStroke2D[]
                {
                    null,
                    new SolidGeometry.Core.Recognition.SketchStroke2D(Array.Empty<SolidGeometry.Core.Math3D.Vec2>()),
                    new SolidGeometry.Core.Recognition.SketchStroke2D(new[]
                    {
                        new SolidGeometry.Core.Math3D.Vec2(0, 0),
                        new SolidGeometry.Core.Math3D.Vec2(120, 0),
                        new SolidGeometry.Core.Math3D.Vec2(120, 120),
                        new SolidGeometry.Core.Math3D.Vec2(0, 120),
                        new SolidGeometry.Core.Math3D.Vec2(0, 0)
                    }),
                    new SolidGeometry.Core.Recognition.SketchStroke2D(Array.Empty<SolidGeometry.Core.Math3D.Vec2>()),
                    null
                };
                var mixedRes = sketchClassifier.Classify(mixedStrokes);
                Assert(mixedRes != null, "OnnxSketchShapeClassifier returned null for mixed valid/empty strokes.");
            }

            // Verify MiniBoardFunctionCard keeps dark theme styling after UpdateCurve.
            Type fnCardType = hostAssembly.GetType("TeachingBoard.Host.MiniBoardFunctionCard", throwOnError: true);
            var paramCurve = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2x + 1");
            var fnCard = Activator.CreateInstance(fnCardType, new object[] { paramCurve, null, true });
            var updatedCurve = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^2 + 3");
            fnCardType.GetMethod("UpdateCurve").Invoke(fnCard, new object[] { updatedCurve, null });
            var emptyText = Get<TextBlock>(fnCard, "_emptyParametersText");
            if (emptyText == null)
            {
                var labels = Get<Dictionary<string, TextBlock>>(fnCard, "_parameterLabels");
                Assert(labels.Count > 0 && labels.Values.All(l => Equals(l.Foreground, Brushes.White)),
                    "MiniBoardFunctionCard lost dark-mode parameter label color after UpdateCurve.");
            }
            var constantCurve = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = sin(x)");
            constantCurve.Parameters.Clear();
            fnCardType.GetMethod("UpdateCurve").Invoke(fnCard, new object[] { constantCurve, null });
            var emptyHint = Get<TextBlock>(fnCard, "_emptyParametersText");
            Assert(emptyHint != null && emptyHint.Foreground is SolidColorBrush hintBrush &&
                   hintBrush.Color == Color.FromRgb(203, 213, 225),
                "MiniBoardFunctionCard lost dark-mode empty-parameter text color after UpdateCurve.");
        }

        private static void TutorTopicUpdatesAndHighSchoolHints()
        {
            var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture());
            try
            {
                tutor.ScenarioSelector.SelectedIndex = 2;
                tutor.UpdateClassroomTopic("Climate change lesson");
                Assert(tutor.ScenarioSelector.SelectedIndex == 0 &&
                    (string)tutor.GetType().GetProperty("CurrentTopic", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tutor)
                        == "Climate change lesson", "A new lesson topic did not replace the selected scenario.");
                tutor.UpdateClassroomTopic(string.Empty);
                Assert((string)tutor.GetType().GetProperty("CurrentTopic", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tutor)
                    == "everyday English conversation", "Clearing a lesson topic retained the previous lesson.");
                string[] hints = TutorK12Helpers.GenerateReplyHints("What is your name?", Array.Empty<string>(), TutorDifficultyLevel.HighSchool);
                Assert(hints.Any(h => h.Contains("senior high")) && hints.All(h => !h.Contains("grade five")),
                    "High school reply hints used primary school content.");
                string[] choiceHints = TutorK12Helpers.GenerateReplyHints("Do you prefer tea or coffee?", Array.Empty<string>(), TutorDifficultyLevel.HighSchool);
                Assert(choiceHints.Any(h => h.Contains("tea")) && choiceHints.Any(h => h.Contains("coffee")),
                    "High school reply hints lost the choices in the tutor question.");
            }
            finally { tutor.Close(); }
        }

        private static void DictionaryInflectedLookupAndSpellingFilters()
        {
            // H10: Exact + morphological lemmatization lookup (never fuzzy prefix/substring Search())
            Type providerType = typeof(MainWindow).GetNestedType("WhiteboardTutorDictionaryProvider", BindingFlags.NonPublic);
            var tutorDictProvider = (ITutorDictionaryProvider)Activator.CreateInstance(providerType, nonPublic: true);

            foreach (var pair in new[]
            {
                ("liked", "like"), ("cared", "care"), ("hoped", "hope"),
                ("cars", "car"), ("books", "book"), ("studies", "study"),
                ("hoping", "hope"), ("planning", "plan"), ("clapping", "clap"),
                ("rubbed", "rub"), ("boxes", "box"), ("cares", "care"),
                ("wolves", "wolf"), ("making", "making"), ("running", "running")
            })
            {
                BoardEnglishWord storeHit = EnglishDictionaryStore.LookupWordExactOrInflection(pair.Item1);
                Assert(storeHit != null && string.Equals(storeHit.Word, pair.Item2, StringComparison.OrdinalIgnoreCase),
                    $"EnglishDictionaryStore.LookupWordExactOrInflection('{pair.Item1}') expected '{pair.Item2}', got '{storeHit?.Word ?? "<null>"}'.");

                TutorDictionaryEntry providerHit = tutorDictProvider.LookupWord(pair.Item1);
                Assert(providerHit != null && string.Equals(providerHit.Word, pair.Item2, StringComparison.OrdinalIgnoreCase),
                    $"WhiteboardTutorDictionaryProvider.LookupWord('{pair.Item1}') expected '{pair.Item2}', got '{providerHit?.Word ?? "<null>"}'.");
            }

            Assert(EnglishDictionaryStore.LookupWordExactOrInflection("xyznonexistentword") == null &&
                   tutorDictProvider.LookupWord("xyznonexistentword") == null,
                "Dictionary lookup fell back to fuzzy matching for a nonexistent word.");
            VerifyContextualDictionary(tutorDictProvider);

            // M19: Trim single quotes around tokens before spelling/slang checks
            var quotedIssues = new List<GrammarCorrection>();
            EnglishDictionaryStore.AppendOfflineSpellingCorrections("My 'freind' is 'gonna' help.", quotedIssues);
            Assert(quotedIssues.Count == 2 &&
                   quotedIssues[0].OriginalFragment == "freind" && quotedIssues[0].SuggestedFragment == "friend" &&
                   quotedIssues[1].OriginalFragment == "gonna" && quotedIssues[1].SuggestedFragment == "going to",
                "Offline spelling checker did not handle single-quoted 'freind' or 'gonna'.");

            // M19: Validate apostrophe suffixes strictly in IsKnownWordOrInflection
            Assert(!EnglishDictionaryStore.IsKnownWordOrInflection("apple'xyz"),
                "IsKnownWordOrInflection accepted garbage apostrophe suffix 'apple'xyz'.");
            Assert(EnglishDictionaryStore.IsKnownWordOrInflection("apple's") &&
                   EnglishDictionaryStore.IsKnownWordOrInflection("don't") &&
                   EnglishDictionaryStore.IsKnownWordOrInflection("they're") &&
                   EnglishDictionaryStore.IsKnownWordOrInflection("students'"),
                "IsKnownWordOrInflection rejected standard contractions or possessives.");

            // M19: Adverb tag 'adv.' must not match verb filter
            Assert(!EnglishDictionaryStore.IsDictionaryVerb("adv. quickly") &&
                   !EnglishDictionaryStore.IsDictionaryVerb("n. car; adv. rapidly") &&
                   EnglishDictionaryStore.IsDictionaryVerb("v. run") &&
                   EnglishDictionaryStore.IsDictionaryVerb("vt. make") &&
                   EnglishDictionaryStore.IsDictionaryVerb("vi. sleep") &&
                   EnglishDictionaryStore.IsDictionaryVerb("n. love\nv. to love"),
                "IsDictionaryVerb misclassified 'adv.' or valid verb part-of-speech definitions.");
        }

        private static void VerifyContextualDictionary(ITutorDictionaryProvider dictionary)
        {
            var contextual = dictionary as IContextualTutorDictionaryProvider;
            Assert(contextual != null, "Tutor dictionary does not support sentence context.");
            foreach (var sample in new[]
            {
                ("He lives here.", "live"), ("She lives in Beijing.", "live"),
                ("My sister lives in Beijing.", "live"), ("The boy lives alone.", "live"),
                ("Many lives were saved.", "life"), ("Their lives matter.", "life"),
                ("He saved her lives.", "life"), ("The cat's lives are precious.", "life"),
                ("These lives have changed.", "life"), ("He LIVES here.", "live")
            })
            {
                TutorDictionaryEntry entry = contextual.LookupWord("lives", sample.Item1);
                Assert(entry?.Word == sample.Item2,
                    "Wrong lives meaning for '" + sample.Item1 + "': " + entry?.Word);
            }
            foreach (string text in new[] { null, "", "Lives.", "He. Lives.", "The future lives depend on us.", "He lives here; their lives matter." })
            {
                TutorDictionaryEntry ambiguous = contextual.LookupWord("lives", text);
                Assert(ambiguous?.Word == "lives" && ambiguous.Translation.Contains("live（动词）") &&
                    ambiguous.Translation.Contains("life（复数）") && ambiguous.Phonetic.Contains("lɪvz") &&
                    ambiguous.Phonetic.Contains("laɪvz"), "Insufficient context discarded a lives reading.");
            }
            TutorDictionaryEntry noContext = dictionary.LookupWord("lives");
            Assert(noContext?.Word == "lives" && noContext.Definition.Contains("live: ") &&
                noContext.Definition.Contains("life: "), "Legacy dictionary lookup discarded a lives reading.");

            const string repeated = "He lives here; their lives matter.";
            Assert(contextual.LookupWord("lives", repeated, repeated.IndexOf("lives", StringComparison.Ordinal)).Word == "live" &&
                contextual.LookupWord("lives", repeated, repeated.LastIndexOf("lives", StringComparison.Ordinal)).Word == "life",
                "Dictionary did not distinguish repeated lives tokens.");
            Assert(contextual.LookupWord("lives", repeated, 0).Word == "lives",
                "Dictionary used a mismatched word position as context.");

            foreach (var pair in new[] { ("wolves", "wolf"), ("knives", "knife"), ("wives", "wife"), ("leaves", "leaf") })
                Assert(contextual.LookupWord(pair.Item1, "He lives here.")?.Word == pair.Item2,
                    "Lives disambiguation changed another inflection: " + pair.Item1);
        }

        private static void TutorWordSpotlightUsesSentenceContext()
        {
            Type providerType = typeof(MainWindow).GetNestedType("WhiteboardTutorDictionaryProvider", BindingFlags.NonPublic);
            VerifyTutorWordSpotlightContext((ITutorDictionaryProvider)Activator.CreateInstance(providerType, true));
        }

        private static void VerifyTutorWordSpotlightContext(ITutorDictionaryProvider dictionary)
        {
            var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture(), dictionary: dictionary);
            try
            {
                // The spotlight opens during a turn; suppress playback to inspect the click synchronously.
                SetAiField(tutor, "_processingTurn", true);
                const string sentence = "He lives here; their lives matter.";
                object card = Call(tutor, "AddMessageCard", ClassroomRole.Tutor, sentence, false, null, SpeechLanguage.English);
                var block = (TextBlock)card.GetType().GetProperty("InteractiveEnglishBlock").GetValue(card);
                Hyperlink[] links = block.Inlines.OfType<Hyperlink>()
                    .Where(link => new TextRange(link.ContentStart, link.ContentEnd).Text == "lives").ToArray();
                Assert(links.Length == 2, "Tutor message did not create both clickable lives words.");
                for (int i = 0; i < links.Length; i++)
                {
                    links[i].RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent, links[i]));
                    WordFlashcardData data = Get<WordFlashcardData>(tutor, "_spotlightWordData");
                    string expected = i == 0 ? "live" : "life";
                    Assert(data.Word == expected && data.ExampleSentence == sentence && tutor.SpotlightWordText.Text == expected,
                        "Tutor message click did not forward the original word position and sentence.");
                }

                SetAiField(tutor, "_practiceReference", sentence);
                Call(tutor, "RenderPracticeWordTiles", TutorK12Helpers.BuildInitialWordTiles(sentence));
                Button[] tiles = tutor.PracticeWordTilesPanel.Children.OfType<Button>()
                    .Where(button => (string)button.Content == "lives").ToArray();
                Assert(tiles.Length == 2, "Practice did not create both lives word tiles.");
                for (int i = 0; i < tiles.Length; i++)
                {
                    tiles[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent, tiles[i]));
                    WordFlashcardData data = Get<WordFlashcardData>(tutor, "_spotlightWordData");
                    Assert(data.Word == (i == 0 ? "live" : "life") && data.ExampleSentence == sentence,
                        "Practice word click did not forward its word position and sentence.");
                }
            }
            finally
            {
                tutor.Close();
                WaitForTask(tutor.ShutdownCleanupTask);
            }
        }

        private static void VerifyHostInitializedServicesShutdownBudget(Type hostType, Type factoryType)
        {
            MethodInfo shutdown = hostType.GetMethod("DisposeTutorResourcesOnShutdownAsync", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (bool synchronous in new[] { false, true })
            {
                var pronunciation = new BlockingShutdownPronunciation(synchronous);
                var services = new TutorWindowServices(new AiRegressionTranslation(), new CoverageRecognition(),
                    new CoverageConversation(), new RuleBasedGrammarFeedbackService(),
                    new StubPhase3SpeechSynthesisService(), new StubPhase3AudioPlaybackService(), null, pronunciation,
                    new FileAudioQualityProfileStore(Path.Combine(_directory, "shutdown-budget-profiles.json")),
                    _ => new CoverageCapture(), "Coverage", _directory, false);
                var factorySpeech = new ShutdownFactorySpeech();
                object factory = FormatterServices.GetUninitializedObject(factoryType);
                factoryType.GetField("_sharedTts", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(factory, factorySpeech);
                Task cleanup = Task.Run(() => (Task)shutdown.Invoke(null,
                    new object[] { Task.FromResult(services), Task.CompletedTask, Array.Empty<Task>(), factory }));
                try
                {
                    WaitForTask(Task.WhenAny(cleanup, Task.Delay(TimeSpan.FromMilliseconds(5500))));
                    Assert(cleanup.IsCompleted, "Initialized tutor services bypassed the host shutdown budget (synchronous=" + synchronous + ").");
                    WaitForTask(cleanup);
                    Assert(pronunciation.Started.IsCompleted && !pronunciation.Released.IsCompleted && factorySpeech.DisposeCalls == 1,
                        "Host shutdown did not proceed to factory disposal while initialized service cleanup was blocked.");
                }
                finally
                {
                    pronunciation.Release();
                    WaitForTask(cleanup);
                    WaitForTask(services.DisposeAsync());
                }
                Assert(pronunciation.DisposeCalls == 1, "Host disposed initialized services more than once.");
            }
        }

        private static void TranslationWindowShutdownCleanupAwaitsPendingOperations()
        {
            var translator = new AiRegressionTranslation { Delay = true };
            var window = new TranslationWindow(new TranslationWindowServices(translator, ownsVoiceServices: false));
            window.Show();
            window.Hide();

            window.InputText.Text = "Good morning.";
            Task inFlight = window.TranslateCurrentAsync();
            Assert(translator.Pending.Count == 1, "Expected pending translation request.");

            window.Close();
            Task cleanup = window.ShutdownCleanupTask;
            Assert(cleanup != null && !cleanup.IsCompleted,
                "TranslationWindow.ShutdownCleanupTask completed before pending translation finished.");
            Assert(translator.Pending[0].Token.IsCancellationRequested,
                "Closing TranslationWindow did not cancel the active translation request.");

            translator.Complete(0, "早上好。");
            WaitForTask(Task.WhenAll(inFlight, cleanup));
            Assert(cleanup.IsCompleted, "TranslationWindow.ShutdownCleanupTask did not complete after pending operation settled.");
        }

        private static void FunctionGraphParameterTextCommitsRoundedSnapAndEndsGesture()
        {
            var graph = new BoardFunctionGraph
            {
                Expression = "a*x + b",
                CoefficientA = 1.004,
                CoefficientB = 2.0
            };
            var control = new FunctionGraphControl(graph, 520, 320, slidersEnabled: true);
            var committed = new List<FunctionGraphParameterChangedEventArgs>();
            control.ParametersCommitted += (s, args) => committed.Add(args);

            // L3: Typing "1.0" when underlying coefficient is 1.004 (which displays as "1.0") must still commit 1.0
            TextBox boxA = FindDescendant<TextBox>(control, tb => (tb.Tag as string) == "value:a");
            Assert(boxA != null, "Could not find parameter 'a' TextBox on FunctionGraphControl.");
            boxA.Text = "1.1";
            boxA.Text = "1.0";
            boxA.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, boxA));
            Assert(Math.Abs(control.CurrentGraph.CoefficientA - 1.0) < 1e-9,
                "FunctionGraphControl ignored rounded snap input '1.0' when coefficient was 1.004.");

            // M18e: Starting a second parameter gesture while the first is still open must commit the first cleanly
            int beforeCount = committed.Count;
            control.BeginParameterAdjustment("a");
            Call(control, "WriteCoefficient", "a", 3.0);
            control.BeginParameterAdjustment("b");
            Assert(committed.Count == beforeCount + 1 && committed.Last().Name == "a" &&
                   Math.Abs(committed.Last().Current.CoefficientA - 3.0) < 1e-9,
                "Switching parameters without closing the prior gesture dropped the first Undo/Redo commit.");
            Call(control, "WriteCoefficient", "b", 4.0);
            control.EndParameterAdjustment();
            Assert(committed.Count == beforeCount + 2 && committed.Last().Name == "b" &&
                   Math.Abs(committed.Last().Current.CoefficientB - 4.0) < 1e-9,
                "Second parameter gesture did not commit cleanly.");
        }

        private static T FindDescendant<T>(DependencyObject root, Func<T, bool> predicate) where T : DependencyObject
        {
            if (root == null) return null;
            if (root is T match && predicate(match)) return match;
            if (root is FrameworkElement fe)
            {
                foreach (object child in LogicalTreeHelper.GetChildren(fe))
                {
                    if (child is DependencyObject dep)
                    {
                        T found = FindDescendant(dep, predicate);
                        if (found != null) return found;
                    }
                }
            }
            return null;
        }

        private static void PkKeepsBestAttemptsAndResets()
        {
            var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture());
            try
            {
                tutor.EnterPracticeModeFromExternal("I have three books."); tutor.StartPkMode();
                tutor.RecordPkAttempt("Alice", CoverageScore());
                tutor.RecordPkAttempt("alice", new PronunciationScoreSummary(80, 80, 100, 80, "Coverage", CoverageScore().Words));
                tutor.RecordPkAttempt("Bob", CoverageScore());
                object[] scores = Get<IEnumerable>(tutor, "_pkScores").Cast<object>().ToArray();
                Assert(scores.Length == 2 && scores.All(s => AiCardProperty<double>(s, "OverallScore") == 95), "PK lost a best attempt or duplicated a student.");
                Call(tutor, "ExitPracticeMode");
                Assert(!Get<bool>(tutor, "_isPkModeActive") && Get<IEnumerable>(tutor, "_pkScores").Cast<object>().Count() == 0,
                    "Exiting practice retained PK state.");
            }
            finally { tutor.Close(); }
        }

        private static void TutorImportDuringRecognitionIsRejected()
        {
            var recognition = new CoverageRecognition { Delay = true };
            var tutor = CreateCoverageTutor(recognition, new CoverageCapture());
            Task finish = null;
            try
            {
                WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                finish = (Task)Call(tutor, "FinishRecordingAsync");
                Assert(!finish.IsCompleted && (bool)Call(tutor, "IsCaptureOrRecognitionBusy"),
                    "Speech recognition was not marked as an active import blocker.");
                Guid sessionId = Get<Guid>(tutor, "_sessionId");
                Call(tutor, "ImportTranscript_Click", tutor, new RoutedEventArgs());
                Assert(Get<Guid>(tutor, "_sessionId") == sessionId && (bool)Call(tutor, "IsCaptureOrRecognitionBusy"),
                    "Transcript import changed the session while ASR was in flight.");

                recognition.Complete("I have three books.");
                WaitForTask(finish);
                WaitAiBackground(tutor);
            }
            finally
            {
                if (finish != null && !finish.IsCompleted)
                {
                    recognition.Complete("I have three books.");
                    WaitForTask(finish);
                }
                tutor.Close();
                WaitForTask(tutor.ShutdownCleanupTask);
            }
        }

        private static void ConversationPronunciationScoreRejectsEditedTurn()
        {
            var pronunciation = new CoveragePronunciation { Delay = true, Summary = CoverageScore() };
            var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture(), pronunciation);
            try
            {
                AudioClip audio = WavAudioClipLoader.LoadFromBytes(BuildMinimalPcm16Wav(16000, 16000));
                object card = Call(tutor, "AddMessageCard", ClassroomRole.Student,
                    "I have three books.", true, null, SpeechLanguage.English);
                card.GetType().GetProperty("RecordedPracticeAudio").SetValue(card, audio);
                card.GetType().GetProperty("RecordedAudioQuality").SetValue(card, AudioQualityAnalyzer.Analyze(audio, null));
                Guid oldTurnId = AiCardProperty<Guid>(card, "TurnId");
                Task scoring = (Task)Call(tutor, "ScoreSpokenConversationCardAsync", card,
                    Get<Guid>(tutor, "_sessionId"), CancellationToken.None);
                Assert(!scoring.IsCompleted, "The conversation-card score did not enter its delayed assessment.");

                AiCardProperty<TextBox>(card, "SourceTextBox").Text = "I like apples.";
                card.GetType().GetProperty("TurnId").SetValue(card, Guid.NewGuid());
                pronunciation.Complete();
                WaitForTask(scoring);

                Assert(AiCardProperty<Guid>(card, "TurnId") != oldTurnId &&
                    AiCardProperty<PronunciationScoreSummary>(card, "PronunciationSummary") == null &&
                    AiCardProperty<string>(card, "PracticeReferenceText") == null,
                    "A delayed score was applied after its student sentence changed.");
            }
            finally { tutor.Close(); WaitForTask(tutor.ShutdownCleanupTask); }
        }

        private static void TutorImportClearsPendingVoiceReview()
        {
            var recognition = new CoverageRecognition { Delay = true };
            var tutor = CreateCoverageTutor(recognition, new CoverageCapture());
            Task finish = null;
            try
            {
                tutor.ConfirmBeforeSendCheckBox.IsChecked = true;
                WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                finish = (Task)Call(tutor, "FinishRecordingAsync");
                Assert(!finish.IsCompleted, "Recognition did not enter its delayed state.");
                recognition.Complete("I have three books.");
                WaitForTask(finish);
                Assert(tutor.RecognitionReviewStrip.Visibility == Visibility.Visible &&
                       Get<object>(tutor, "_pendingVoiceReview") != null,
                    "The completed recognition did not open voice review.");

                var imported = new TutorTranscriptDocument();
                imported.Turns.Add(new TutorTranscriptTurn
                {
                    Role = "Tutor", SpeakerLabel = "外教 Emma", Text = "The weather is sunny."
                });
                Assert(tutor.LoadImportedTranscript(imported) == 1 &&
                       tutor.RecognitionReviewStrip.Visibility == Visibility.Collapsed &&
                       Get<object>(tutor, "_pendingVoiceReview") == null &&
                       string.IsNullOrEmpty(tutor.RecognitionReviewTextBox.Text),
                    "Import left a stale voice-review prompt from the replaced session.");

                Call(tutor, "CommitPendingVoiceReview");
                Assert(tutor.BuildTranscriptDocument().StudentTurnCount == 0,
                    "A voice review from the replaced session entered the imported transcript.");
            }
            finally
            {
                if (finish != null && !finish.IsCompleted)
                {
                    recognition.Complete("I have three books.");
                    WaitForTask(finish);
                }
                tutor.Close();
                WaitForTask(tutor.ShutdownCleanupTask);
            }
        }

        private static void PkRestartRejectsPreviousRoundAssessment()
        {
            foreach (bool restartDuringRecognition in new[] { false, true })
            {
                var recognition = new CoverageRecognition { Delay = restartDuringRecognition };
                var pronunciation = new CoveragePronunciation { Delay = !restartDuringRecognition, Summary = CoverageScore() };
                var tutor = CreateCoverageTutor(recognition, new CoverageCapture(), pronunciation);
                Task finish = null;
                bool released = false;
                try
                {
                    const string sentence = "I have three books.";
                    tutor.EnterPracticeModeFromExternal(sentence);
                    tutor.ActiveStudentTextBox.Text = "Alice";
                    tutor.StartPkMode();
                    WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                    finish = (Task)Call(tutor, "FinishRecordingAsync");
                    Assert(!finish.IsCompleted, "The recorded PK attempt did not pause at the controlled service.");

                    Call(tutor, "ExitPkMode");
                    tutor.StartPkMode();
                    Guid newRoundId = Get<Guid>(tutor, "_pkRoundId");
                    if (restartDuringRecognition) recognition.Complete(sentence);
                    else pronunciation.Complete();
                    released = true;
                    WaitForTask(finish);

                    Assert(Get<bool>(tutor, "_isPkModeActive") && Get<Guid>(tutor, "_pkRoundId") == newRoundId &&
                           Get<string>(tutor, "_practiceReference") == sentence &&
                           tutor.PracticeBanner.Visibility == Visibility.Visible,
                        "Finishing the old recording closed or replaced the reopened PK round.");
                    Assert(!Get<IEnumerable>(tutor, "_pkScores").Cast<object>().Any() &&
                           Get<int>(tutor, "_energyStars") == 0 &&
                           tutor.BuildTranscriptDocument().Turns.All(turn => !turn.PronunciationOverallScore.HasValue),
                        "An assessment from the previous PK round applied scores or rewards to the reopened round.");
                    Assert(Get<object>(tutor, "_recordButtonState").ToString() == "Idle" &&
                           tutor.SendTextButton.IsEnabled && tutor.MicrophoneSelector.IsEnabled,
                        "The stale recording did not restore the capture controls.");
                }
                finally
                {
                    if (finish != null && !finish.IsCompleted && !released)
                    {
                        if (restartDuringRecognition) recognition.Complete("I have three books.");
                        else pronunciation.Complete();
                        WaitForTask(finish);
                    }
                    tutor.Close();
                    WaitForTask(tutor.ShutdownCleanupTask);
                }
            }
        }

        private static void WavImportIsRejectedDuringMicrophoneRecording()
        {
            var recognition = new CoverageRecognition { Delay = true };
            var capture = new CoverageCapture();
            var tutor = CreateCoverageTutor(recognition, capture);
            Task finish = null;
            try
            {
                WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                Assert((bool)Call(tutor, "IsCaptureOrRecognitionBusy"), "Active microphone capture was not marked busy.");
                string wavPath = Path.Combine(_directory, "capture-import-guard.wav");
                File.WriteAllBytes(wavPath, BuildMinimalPcm16Wav(16000, 16000));
                Task<int> batch = tutor.AssessOfflineWavFilesAsync(new[] { wavPath }, "I have three books.");
                Assert(batch.IsCompleted && batch.Result == 0 && capture.IsRecording,
                    "WAV grading interfered with an active microphone recording.");

                finish = (Task)Call(tutor, "FinishRecordingAsync");
                Assert(!finish.IsCompleted && (bool)Call(tutor, "IsCaptureOrRecognitionBusy"),
                    "The recording pipeline was not marked busy while ASR was pending.");
                recognition.Complete("I have three books.");
                WaitForTask(finish);
                WaitAiBackground(tutor);
            }
            finally
            {
                if (finish != null && !finish.IsCompleted)
                {
                    recognition.Complete("I have three books.");
                    WaitForTask(finish);
                }
                tutor.Close();
                WaitForTask(tutor.ShutdownCleanupTask);
            }
        }

        private static void OfflineWavBatchContinuesAfterInvalidFile()
        {
            var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture(), new CoveragePronunciation { Summary = CoverageScore() });
            try
            {
                string first = Path.Combine(_directory, "Alice.wav"), bad = Path.Combine(_directory, "broken.wav"), last = Path.Combine(_directory, "Bob.wav");
                File.WriteAllBytes(first, BuildMinimalPcm16Wav(16000, 16000)); File.WriteAllText(bad, "broken"); File.WriteAllBytes(last, BuildMinimalPcm16Wav(16000, 16000));
                Task<int> batch = tutor.AssessOfflineWavFilesAsync(new[] { first, bad, last }, "I have three books."); WaitForTask(batch);
                Assert(batch.Result == 2 && tutor.ConversationPanel.Children.Count == 2, "Invalid WAV prevented later valid submissions from grading.");
            }
            finally { tutor.Close(); }
        }

        private static void ContinuousDialogueSubmitsAfterSpeechAndCancelsListen()
        {
            var recognition = new CoverageRecognition(); var capture = new CoverageCapture(); var tutor = CreateCoverageTutor(recognition, capture);
            try
            {
                SetAiField(tutor, "_continuousDialogueMode", true);
                tutor.ConfirmBeforeSendCheckBox.IsChecked = true;
                WaitForTask((Task)Call(tutor, "StartRecordingAsync"));
                SetAiField(tutor, "_recordingStartedUtc", DateTime.UtcNow.AddSeconds(-5));
                Call(tutor, "OnContinuousDialogueLevelChanged", 0.0, 0.0);
                Assert(capture.IsRecording, "Initial silence submitted an empty conversation turn.");
                Call(tutor, "OnContinuousDialogueLevelChanged", 0.1, 0.2);
                SetAiField(tutor, "_continuousLastVoiceUtc", DateTime.UtcNow.AddSeconds(-3));
                Call(tutor, "OnContinuousDialogueLevelChanged", 0.0, 0.0);
                WaitAiBackground(tutor);
                Assert(!capture.IsRecording && recognition.Calls == 1 && tutor.RecognitionReviewStrip.Visibility == Visibility.Visible,
                    "Continuous speech pause did not submit exactly one turn. recording=" + capture.IsRecording + " calls=" + recognition.Calls);
                Call(tutor, "ScheduleContinuousAutoListenIfEnabled", Get<Guid>(tutor, "_sessionId"));
                Assert(Get<object>(tutor, "_continuousAutoListenCts") != null, "Continuous listening was not scheduled.");
                Call(tutor, "CancelContinuousAutoListen"); WaitAiBackground(tutor);
                Assert(!capture.IsRecording && Get<object>(tutor, "_continuousAutoListenCts") == null, "Canceled auto-listening started another recording.");
            }
            finally { tutor.Close(); }
        }

        private static void OfflineWavBatchRejectsOldSession()
        {
            var pronunciation = new CoveragePronunciation { Delay = true, Summary = CoverageScore() };
            var recognition = new CoverageRecognition();
            var tutor = CreateCoverageTutor(recognition, new CoverageCapture(), pronunciation);
            try
            {
                string first = Path.Combine(_directory, "batch-old-first.wav"), second = Path.Combine(_directory, "batch-old-second.wav");
                File.WriteAllBytes(first, BuildMinimalPcm16Wav(16000, 16000)); File.WriteAllBytes(second, BuildMinimalPcm16Wav(16000, 16000));
                Task<int> batch = tutor.AssessOfflineWavFilesAsync(new[] { first, second }, "I have three books.");
                WaitForTask((Task)Call(tutor, "RestartSessionAsync", (Task)null));
                pronunciation.Complete(); WaitForTask(batch);
                Assert(batch.Result == 0 && recognition.Calls == 1 && Get<IEnumerable>(tutor, "_cards").Cast<object>().Count() == 0 &&
                    tutor.SessionStatusText.Text.Contains("新对话"), "Old WAV batch modified the restarted session or graded another file.");
            }
            finally { tutor.Close(); }
        }

        private static void WavLoaderRejectsMalformedChunks()
        {
            foreach (int scenario in new[] { 0, 1, 2, 3, 4, 5 })
            {
                byte[] bytes = BuildMinimalPcm16Wav(16000, 16000);
                if (scenario == 0) Array.Copy(BitConverter.GetBytes(64000), 0, bytes, 40, 4);
                if (scenario == 1) Array.Copy(BitConverter.GetBytes(4), 0, bytes, 16, 4);
                if (scenario == 2) Array.Copy(BitConverter.GetBytes(-1), 0, bytes, 40, 4);
                if (scenario == 3) Array.Copy(BitConverter.GetBytes(bytes.Length + 100), 0, bytes, 4, 4);
                if (scenario == 4) Array.Copy(BitConverter.GetBytes(28), 0, bytes, 4, 4);
                if (scenario == 5) Array.Copy(BitConverter.GetBytes(0), 0, bytes, 40, 4);
                bool rejected = false;
                try { WavAudioClipLoader.LoadFromBytes(bytes); } catch (InvalidDataException) { rejected = true; }
                Assert(rejected, "Malformed WAV chunk accepted in scenario " + scenario);
            }
        }

        private static void WavLoaderAcceptsAdditionalChunks()
        {
            byte[] original = BuildMinimalPcm16Wav(16000, 16000);
            var bytes = original.ToList();
            bytes.InsertRange(36, new byte[] { (byte)'J', (byte)'U', (byte)'N', (byte)'K', 3, 0, 0, 0, 1, 2, 3, 0 });
            byte[] withJunk = bytes.ToArray();
            Array.Copy(BitConverter.GetBytes(withJunk.Length - 8), 0, withJunk, 4, 4);
            AudioClip clip = WavAudioClipLoader.LoadFromBytes(withJunk);
            Assert(clip.SampleRate == 16000 && clip.Duration == TimeSpan.FromSeconds(1), "Odd-size optional WAV chunk changed valid PCM loading.");
            bytes = original.ToList(); bytes.InsertRange(36, new byte[] { 0, 0 });
            byte[] extendedFmt = bytes.ToArray();
            Array.Copy(BitConverter.GetBytes(18), 0, extendedFmt, 16, 4);
            Array.Copy(BitConverter.GetBytes(extendedFmt.Length - 8), 0, extendedFmt, 4, 4);
            clip = WavAudioClipLoader.LoadFromBytes(extendedFmt);
            Assert(clip.Duration == TimeSpan.FromSeconds(1), "Extended PCM format chunk was rejected.");
            // Odd-length trailing metadata chunk where chunkStart + chunkSize == riffEnd (no extra pad byte counted in riffSize)
            bytes = original.ToList();
            bytes.AddRange(new byte[] { (byte)'I', (byte)'N', (byte)'F', (byte)'O', 3, 0, 0, 0, (byte)'a', (byte)'b', (byte)'c' });
            byte[] oddTrailing = bytes.ToArray();
            Array.Copy(BitConverter.GetBytes(oddTrailing.Length - 8), 0, oddTrailing, 4, 4);
            clip = WavAudioClipLoader.LoadFromBytes(oddTrailing);
            Assert(clip.Duration == TimeSpan.FromSeconds(1), "Odd-length final WAV chunk without trailing pad byte was rejected.");
        }

        private sealed class CoverageCapture : IAudioCaptureService
        {
            public static readonly AudioClip Clip = new AudioClip(BuildMinimalPcm16Wav(16000, 16000), 16000, 1, 16, TimeSpan.FromSeconds(1));
            public event EventHandler<AudioLevelChangedEventArgs> LevelChanged { add { } remove { } }
            public bool IsRecording { get; private set; }
            public bool Disposed;
            public bool StartFailure;
            public bool DelayNextStop;
            public CancellationToken DelayedStopToken;
            private readonly TaskCompletionSource<AudioClip> _pendingStop = new TaskCompletionSource<AudioClip>();
            public string DeviceName => "Coverage microphone";
            public void StartRecording() { if (StartFailure) throw new IOException("Device unavailable"); IsRecording = true; }
            public Task<AudioClip> GetSnapshotAsync(CancellationToken token) => Task.FromResult(Clip);
            public Task<AudioClip> StopRecordingAsync(CancellationToken token)
            {
                IsRecording = false;
                if (DelayNextStop) { DelayNextStop = false; DelayedStopToken = token; return _pendingStop.Task; }
                return Task.FromResult(Clip);
            }
            public void CompleteStop() => _pendingStop.SetResult(Clip);
            public void CancelRecording() => IsRecording = false;
            public void Dispose() { Disposed = true; IsRecording = false; }
        }

        private sealed class CoverageRecognition : ISpeechRecognitionService
        {
            public string Text = "I have three books.";
            public int Calls;
            public Exception Failure;
            public bool Delay;
            private SpeechRecognitionRequest _request;
            private readonly TaskCompletionSource<SpeechRecognitionResult> _pending = new TaskCompletionSource<SpeechRecognitionResult>();
            public Task<SpeechRecognitionResult> TranscribeAsync(SpeechRecognitionRequest request, CancellationToken token)
            {
                Calls++; _request = request;
                if (Failure != null) return Task.FromException<SpeechRecognitionResult>(Failure);
                return Delay ? _pending.Task : Task.FromResult(Result(request, Text));
            }
            public void Complete(string text) => _pending.SetResult(Result(_request, text));
            private static SpeechRecognitionResult Result(SpeechRecognitionRequest request, string text) => new SpeechRecognitionResult(request, text, SpeechLanguage.English, null, TimeSpan.Zero);
            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class LifecyclePronunciation : IPronunciationAssessmentService
        {
            private readonly TaskCompletionSource<PronunciationAssessmentResult> _pending =
                new TaskCompletionSource<PronunciationAssessmentResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly TaskCompletionSource<bool> _disposed =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            public bool Started { get; private set; }
            public Task PendingTask => _pending.Task;
            public Task Disposed => _disposed.Task;
            public async Task<PronunciationAssessmentResult> AssessAsync(PronunciationAssessmentRequest request, CancellationToken token)
            {
                Started = true;
                using (token.Register(Cancel)) return await _pending.Task;
            }
            public void Cancel() => _pending.TrySetCanceled();
            public void Dispose() => _disposed.TrySetResult(true);
            public Task DisposeAsync() { Dispose(); return Task.CompletedTask; }
        }

        private sealed class BlockingShutdownPronunciation : IPronunciationAssessmentService
        {
            private readonly bool _synchronous;
            private readonly TaskCompletionSource<bool> _started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly TaskCompletionSource<bool> _released = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            public Task Started => _started.Task;
            public Task Released => _released.Task;
            public int DisposeCalls;
            public BlockingShutdownPronunciation(bool synchronous) => _synchronous = synchronous;
            public Task<PronunciationAssessmentResult> AssessAsync(PronunciationAssessmentRequest request, CancellationToken token) =>
                throw new NotSupportedException();
            public void Release() => _released.TrySetResult(true);
            public void Dispose() => Release();
            public Task DisposeAsync()
            {
                Interlocked.Increment(ref DisposeCalls);
                _started.TrySetResult(true);
                if (_synchronous) _released.Task.GetAwaiter().GetResult();
                return _released.Task;
            }
        }

        private sealed class ShutdownFactorySpeech : ILocalSpeechSynthesisService
        {
            public int DisposeCalls;
            public Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken token) => throw new NotSupportedException();
            public void Dispose() => Interlocked.Increment(ref DisposeCalls);
            public Task DisposeAsync() { Dispose(); return Task.CompletedTask; }
        }

        private sealed class CoveragePronunciation : IPronunciationAssessmentService
        {
            public PronunciationScoreSummary Summary;
            public bool Rejected, Delay;
            private PronunciationAssessmentRequest _request;
            private readonly TaskCompletionSource<PronunciationAssessmentResult> _pending = new TaskCompletionSource<PronunciationAssessmentResult>();
            public Task<PronunciationAssessmentResult> AssessAsync(PronunciationAssessmentRequest request, CancellationToken token)
            { _request = request; return Delay ? _pending.Task : Task.FromResult(Result()); }
            private PronunciationAssessmentResult Result() => new PronunciationAssessmentResult(_request,
                Rejected ? PronunciationAssessmentStatus.AudioRejected : PronunciationAssessmentStatus.Completed,
                Rejected ? "Rejected audio" : "Complete", Array.Empty<PronunciationFeedback>(), TimeSpan.Zero, Rejected ? null : Summary);
            public void Complete() => _pending.SetResult(Result());
            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class CoverageConversation : ILocalConversationService
        {
            public int Calls;
            public string LastText;
            public Task<TutorReply> ReplyAsync(TutorRequest request, CancellationToken token) => ReplyAsync(request, null, token);
            public Task<TutorReply> ReplyAsync(TutorRequest request, IProgress<string> progress, CancellationToken token)
            { Calls++; LastText = request.StudentText; return Task.FromResult(new TutorReply(request, "Hello. How are you?", TimeSpan.Zero)); }
            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }
    }
}
