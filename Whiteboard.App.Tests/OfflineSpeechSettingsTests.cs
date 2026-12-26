using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using ClassroomAi.Windows;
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

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void OfflineSpeechHostsUseInstalledModels(string standaloneHostPath)
        {
            string modelRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ltpara", "Whiteboard", "Models", "ClassroomAi");
            var store = new TutorVoiceSettingsStore(Path.Combine(_directory, "real-voice-settings.json"));
            object[] arguments = { modelRoot, store, false, false, false };
            MethodInfo createSpeech = typeof(MainWindow).GetMethod("CreateSpeechSynthesisService",
                BindingFlags.Static | BindingFlags.NonPublic);
            var speech = (ILocalSpeechSynthesisService)createSpeech.Invoke(null, arguments);
            Assert((bool)arguments[3] && (bool)arguments[4],
                "Whiteboard detects the installed English and Chinese neural models.");
            try
            {
                WaitForTask(((ISpeechSynthesisWarmup)speech).WarmUpAsync(System.Threading.CancellationToken.None));
                var synthesis = speech.SynthesizeAsync("Hello! Let's practice speaking today.",
                    System.Threading.CancellationToken.None);
                WaitForTask(synthesis);
                Assert(synthesis.Result.EngineName.Contains("Kokoro") && !synthesis.Result.UsedFallback,
                    "Whiteboard produces real neural speech without Windows fallback.");
                Console.WriteLine("OFFLINE_HOST_PASS Whiteboard.App engine=" + synthesis.Result.EngineName);
            }
            finally { WaitForTask(speech.DisposeAsync()); }

            Assembly hostAssembly = Assembly.LoadFrom(Path.GetFullPath(standaloneHostPath));
            Type factoryType = hostAssembly.GetType("TeachingBoard.Host.StandaloneTutorServiceFactory", throwOnError: true);
            // A custom directory with no TTS files exercises the shared-model fallback used by standalone hosts.
            object factory = Activator.CreateInstance(factoryType, new object[] { _directory });
            try
            {
                factoryType.GetField("_voiceSettings", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(factory, new TutorVoiceSettingsStore(Path.Combine(_directory, "standalone-real-voice-settings.json")));
                factoryType.GetMethod("EnsureSpeechSynthesis", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(factory, null);
                speech = (ILocalSpeechSynthesisService)factoryType.GetField("_sharedTts",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(factory);
                Assert((bool)factoryType.GetField("_hasNeuralSpeech", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(factory), "Standalone host finds the shared English neural model.");
                WaitForTask(((ISpeechSynthesisWarmup)speech).WarmUpAsync(System.Threading.CancellationToken.None));
                var synthesis = speech.SynthesizeAsync("Hello! Let's practice speaking today.",
                    System.Threading.CancellationToken.None);
                WaitForTask(synthesis);
                Assert(synthesis.Result.EngineName.Contains("Kokoro") && !synthesis.Result.UsedFallback,
                    "Standalone host produces real neural speech without Windows fallback.");
                Console.WriteLine("OFFLINE_HOST_PASS TeachingBoard.Host engine=" + synthesis.Result.EngineName);
            }
            finally { ((IDisposable)factory).Dispose(); }
        }

        private static void OfflineSpeechSettingsAndStatusAreVisible()
        {
            string path = Path.Combine(_directory, "offline-voice-settings.json");
            File.WriteAllText(path, "{\"SpeakerId\":21,\"ChineseSpeakerId\":47,\"Speed\":0.95}");
            var store = new TutorVoiceSettingsStore(path);
            Assert(Math.Abs(store.Load().SilenceScale - 0.6f) < 0.001f,
                "Existing voice settings receive the default pause scale.");
            store.Save(new TutorVoiceSettings(21, 0.95f, 47, 0.85f));
            store = new TutorVoiceSettingsStore(path);
            Assert(Math.Abs(store.Load().SilenceScale - 0.85f) < 0.001f,
                "Pause scale survives voice settings reload.");
            store.SetTemporarySpeedOverride(0.78f);
            Assert(Math.Abs(store.GetEffectiveSpeed() - 0.78f) < 0.001f,
                "Slow demonstrations retain their separate speed.");
            Assert(Math.Abs(store.Load().SilenceScale - 0.85f) < 0.001f,
                "Slow demonstrations preserve the configured pause scale.");
            store.SetTemporarySpeedOverride(null);
            var tutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture(), voiceSettings: store);
            try
            {
                Assert(tutor.DrawerVoiceEngineBanner.Visibility == Visibility.Visible,
                    "The actual speech engine status is visible in settings.");
                Assert(tutor.DrawerVoiceEngineText.Text.Contains("Windows"),
                    "Missing neural models are shown as Windows speech.");
                Assert(Math.Abs(tutor.VoiceSilenceSlider.Value - 0.85) < 0.001,
                    "The pause slider loads persisted settings.");
                tutor.VoiceSilenceSlider.Value = 0.75;
                Assert(Math.Abs(store.Load().SilenceScale - 0.75f) < 0.001f,
                    "Changing the pause slider persists its value.");
                Call(tutor, "ApplyRecommendedSpeedForDifficulty", 1.0f);
                Assert(Math.Abs(store.Load().SilenceScale - 0.75f) < 0.001f,
                    "Changing speed does not reset the pause scale.");
                var clip = new AudioClip(Array.Empty<byte>(), 24000, 1, 16, TimeSpan.Zero);
                Call(tutor, "UpdateSpeechEngineStatus", new SpeechSynthesisResult(clip, "Hello.", TimeSpan.Zero,
                    "Windows 系统语音", true, "Model failed integrity verification."));
                Assert(tutor.DrawerVoiceEngineText.Text.Contains("降级"),
                    "A degraded utterance is explicitly shown.");
                Assert(Convert.ToString(tutor.DrawerVoiceEngineText.ToolTip).Contains("integrity"),
                    "The degradation reason is available in the tooltip.");
                Call(tutor, "UpdateSpeechEngineStatus", new SpeechSynthesisResult(clip, "Hello.", TimeSpan.Zero, "Kokoro"));
                Assert(tutor.DrawerVoiceEngineText.Text.Contains("Kokoro") &&
                    !tutor.DrawerVoiceEngineText.Text.Contains("降级"),
                    "Successful neural speech clears the degraded engine display.");

                // Even without a pronunciation scorer model, student audio cards keep playback & slow-demo buttons.
                AudioClip studentAudio = WavAudioClipLoader.LoadFromBytes(BuildMinimalPcm16Wav(16000, 16000));
                object studentCard = Call(tutor, "AddMessageCard", ClassroomRole.Student,
                    "Hello, nice to meet you.", true, null, SpeechLanguage.English);
                studentCard.GetType().GetProperty("RecordedPracticeAudio").SetValue(studentCard, studentAudio);
                WaitForTask((Task)Call(tutor, "ScoreSpokenConversationCardAsync", studentCard,
                    Get<Guid>(tutor, "_sessionId"), CancellationToken.None));
                var pronPanel = AiCardProperty<StackPanel>(studentCard, "PronunciationPanel");
                var buttonLabels = FindLogicalButtons(pronPanel)
                    .Select(ExtractButtonLabel).ToList();
                Assert(buttonLabels.Any(text => text.Contains("听我的录音")) &&
                    buttonLabels.Any(text => text.Contains("听标准示范")),
                    "Student voice bubbles retain playback and standard-pronunciation buttons even without a scorer model.");
            }
            finally { tutor.Close(); }

            // Follow-along acoustic pass on an isolated short word like "thing" shows the verified
            // target word even when open-vocabulary ASR drifted to "Sing.".
            var thingSummary = new ClassroomAi.Core.Feedback.PronunciationScoreSummary(
                92, 91, 100, 95, "Coverage",
                new[]
                {
                    new ClassroomAi.Core.Feedback.WordPronunciationScore(
                        "thing", 91, TimeSpan.Zero, TimeSpan.FromMilliseconds(400),
                        ClassroomAi.Core.Feedback.PronunciationWordStatus.Good,
                        new[]
                        {
                            new ClassroomAi.Core.Feedback.PhonemePronunciationScore("θ", 90, string.Empty),
                            new ClassroomAi.Core.Feedback.PhonemePronunciationScore("ɪ", 95, string.Empty),
                            new ClassroomAi.Core.Feedback.PhonemePronunciationScore("ŋ", 92, string.Empty)
                        })
                });
            var practicePron = new CoveragePronunciation { Summary = thingSummary };
            var practiceTutor = CreateCoverageTutor(new CoverageRecognition(), new CoverageCapture(), practicePron);
            try
            {
                practiceTutor.EnterPracticeModeFromExternal("thing");
                var clip = CoverageCapture.Clip;
                Task<bool> practiceTask = (Task<bool>)Call(practiceTutor, "ProcessPracticeAsync", "Sing.", clip,
                    AudioQualityAnalyzer.Analyze(clip, null), "thing",
                    new SpeechRecognitionRequest(clip, SpeechLanguage.English, Get<Guid>(practiceTutor, "_sessionId"), Guid.NewGuid(), 1));
                WaitForTask(practiceTask);
                Assert(practiceTask.Result, "Passing acoustic score on single-word 'thing' completes practice.");
                var cards = Get<System.Collections.IEnumerable>(practiceTutor, "_cards").Cast<object>().ToList();
                Assert(cards.Count == 1 && AiCardProperty<TextBox>(cards[0], "SourceTextBox").Text == "thing",
                    "Passing acoustic score displays the verified practice target word instead of drifted ASR text.");
                var limitTimer = Get<System.Windows.Threading.DispatcherTimer>(practiceTutor, "_recordingLimitTimer");
                Assert(limitTimer.Interval >= TimeSpan.FromMinutes(10),
                    "Tutor recording limit is no longer capped at 45 seconds.");
            }
            finally { practiceTutor.Close(); }

            // Background-thread streamed reply must never drop trailing sentences before CompleteInput().
            var recordingTts = new RecordingSpeechSynthesisService();
            var burstConv = new BurstStreamingConversationService(new[]
            {
                "Hello! It is nice to meet you too.",
                " I am ready to help you learn today.",
                " What topic would you like to work on first?"
            });
            var streamTutor = new TutorWindow(new TutorWindowServices(
                new AiRegressionTranslation(), new CoverageRecognition(), burstConv,
                new ClassroomAi.Core.Feedback.RuleBasedGrammarFeedbackService(),
                recordingTts, new StubPhase3AudioPlaybackService(), null, null,
                new FileAudioQualityProfileStore(Path.Combine(_directory, "stream-tts-profiles.json")),
                _ => new CoverageCapture(), "Streaming", _directory, true));
            streamTutor.Show(); streamTutor.Hide();
            SetAiField(streamTutor, "_hasSenseVoiceModel", true);
            SetAiField(streamTutor, "_hasTutorModel", true);
            try
            {
                object card = Call(streamTutor, "AddMessageCard", ClassroomRole.Student,
                    "Hello Emma!", true, null, SpeechLanguage.English);
                WaitForTask((Task)Call(streamTutor, "ProcessIncomingAsync", card,
                    SpeechLanguage.English, Get<Guid>(streamTutor, "_sessionId")));
                string spokenAll = string.Join(" ", recordingTts.SynthesizedTexts);
                Assert(spokenAll.Contains("nice to meet you too") &&
                    spokenAll.Contains("ready to help you learn today") &&
                    spokenAll.Contains("work on first"),
                    "Streamed tutor speech dropped one or more sentences: " + spokenAll);
            }
            finally { streamTutor.Close(); WaitForTask(streamTutor.ShutdownCleanupTask); }

            // Plan A: offline free-speaking pronunciation scoring starts as soon as the first clip plays
            // (without waiting for the second TTS sentence to finish synthesizing), and the student bubble
            // already displays playback/demo controls while waiting.
            var gatedTts = new SecondSentenceGatedSpeechService();
            var gatedPron = new CoveragePronunciation { Summary = thingSummary };
            var planAConv = new BurstStreamingConversationService(new[]
            {
                "Hello! Nice to meet you too.",
                " What would you like to talk about today?"
            });
            var planATutor = new TutorWindow(new TutorWindowServices(
                new AiRegressionTranslation(), new CoverageRecognition(), planAConv,
                new ClassroomAi.Core.Feedback.RuleBasedGrammarFeedbackService(),
                gatedTts, new StubPhase3AudioPlaybackService(), null, gatedPron,
                new FileAudioQualityProfileStore(Path.Combine(_directory, "plan-a-profiles.json")),
                _ => new CoverageCapture(), "PlanA", _directory, true));
            planATutor.Show(); planATutor.Hide();
            SetAiField(planATutor, "_hasSenseVoiceModel", true);
            SetAiField(planATutor, "_hasTutorModel", true);
            try
            {
                AudioClip spokenClip = WavAudioClipLoader.LoadFromBytes(BuildMinimalPcm16Wav(16000, 16000));
                object studentCard = Call(planATutor, "AddMessageCard", ClassroomRole.Student,
                    "Hello Emma!", true, null, SpeechLanguage.English);
                studentCard.GetType().GetProperty("RecordedPracticeAudio").SetValue(studentCard, spokenClip);
                Task turnTask = (Task)Call(planATutor, "ProcessIncomingAsync", studentCard,
                    SpeechLanguage.English, Get<Guid>(planATutor, "_sessionId"));

                // Wait until the second TTS sentence is blocked in synthesis; by then the first clip has
                // already started playing, so pronunciation scoring must already have run and completed!
                WaitForTask(gatedTts.SecondSentenceBlocked.Task);
                DateTime deadline = DateTime.UtcNow.AddSeconds(3);
                while (AiCardProperty<ClassroomAi.Core.Feedback.PronunciationScoreSummary>(studentCard, "PronunciationSummary") == null &&
                       DateTime.UtcNow < deadline)
                {
                    WaitForTask(Task.Delay(25));
                }
                Assert(AiCardProperty<ClassroomAi.Core.Feedback.PronunciationScoreSummary>(studentCard, "PronunciationSummary") != null,
                    "Plan A must start and complete pronunciation scoring once the first clip plays, before all TTS chunks finish.");
                gatedTts.ReleaseSecondSentence();
                WaitForTask(turnTask);
            }
            finally
            {
                gatedTts.ReleaseSecondSentence();
                planATutor.Close();
                WaitForTask(planATutor.ShutdownCleanupTask);
            }

            // Local tutor warm-up readiness: offline mode shows "外教正在准备" -> "外教已准备好"
            // without blocking user controls; online mode never starts local warm-up.
            var warmupGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            int offlineWarmupCalls = 0;
            var offlineWarmupTutor = new TutorWindow(new TutorWindowServices(
                new AiRegressionTranslation(), new CoverageRecognition(), new CoverageConversation(),
                new ClassroomAi.Core.Feedback.RuleBasedGrammarFeedbackService(),
                new StubPhase3SpeechSynthesisService(), new StubPhase3AudioPlaybackService(), null, null,
                new FileAudioQualityProfileStore(Path.Combine(_directory, "warmup-offline-profiles.json")),
                _ => new CoverageCapture(), "WarmupOffline", _directory, true,
                warmUpLocalTutorAsync: async ct =>
                {
                    Interlocked.Increment(ref offlineWarmupCalls);
                    using (ct.Register(() => warmupGate.TrySetCanceled()))
                        await warmupGate.Task.ConfigureAwait(false);
                }));
            offlineWarmupTutor.Show(); offlineWarmupTutor.Hide();
            try
            {
                SetAiField(offlineWarmupTutor, "_hasSenseVoiceModel", true);
                SetAiField(offlineWarmupTutor, "_hasTutorModel", true);
                offlineWarmupTutor.MicrophoneSelector.ItemsSource = new[] { new AudioInputDevice(0, "Test Mic", Guid.Empty) };
                offlineWarmupTutor.MicrophoneSelector.SelectedIndex = 0;
                Call(offlineWarmupTutor, "UpdateFeatureReadiness");
                Call(offlineWarmupTutor, "StartLocalTutorWarmupInBackground");
                DateTime startDeadline = DateTime.UtcNow.AddSeconds(2);
                while (Volatile.Read(ref offlineWarmupCalls) == 0 && DateTime.UtcNow < startDeadline)
                    WaitForTask(Task.Delay(15));
                Assert(Volatile.Read(ref offlineWarmupCalls) == 1 &&
                    offlineWarmupTutor.SessionStatusText.Text.Contains("外教正在准备") &&
                    offlineWarmupTutor.RecordButton.IsEnabled,
                    "Offline warm-up shows preparing status while keeping controls usable.");
                warmupGate.TrySetResult(true);
                DateTime warmupDeadline = DateTime.UtcNow.AddSeconds(3);
                while (!offlineWarmupTutor.SessionStatusText.Text.Contains("外教已准备好") &&
                       DateTime.UtcNow < warmupDeadline)
                {
                    WaitForTask(Task.Delay(25));
                }
                Assert(offlineWarmupTutor.SessionStatusText.Text.Contains("外教已准备好"),
                    "Offline warm-up transitions status to ready once local model is loaded: " +
                    offlineWarmupTutor.SessionStatusText.Text);
            }
            finally
            {
                warmupGate.TrySetResult(true);
                offlineWarmupTutor.Close();
                WaitForTask(offlineWarmupTutor.ShutdownCleanupTask);
            }

            int onlineWarmupCalls = 0;
            var onlineWarmupTutor = new TutorWindow(new TutorWindowServices(
                new AiRegressionTranslation(), new CoverageRecognition(), new CoverageConversation(),
                new ClassroomAi.Core.Feedback.RuleBasedGrammarFeedbackService(),
                new StubPhase3SpeechSynthesisService(), new StubPhase3AudioPlaybackService(), null, null,
                new FileAudioQualityProfileStore(Path.Combine(_directory, "warmup-online-profiles.json")),
                _ => new CoverageCapture(), "WarmupOnline", _directory, true,
                isOnlineApiEnabled: () => true,
                warmUpLocalTutorAsync: ct =>
                {
                    Interlocked.Increment(ref onlineWarmupCalls);
                    return Task.CompletedTask;
                }));
            onlineWarmupTutor.Show(); onlineWarmupTutor.Hide();
            try
            {
                SetAiField(onlineWarmupTutor, "_hasTutorModel", true);
                Call(onlineWarmupTutor, "StartLocalTutorWarmupInBackground");
                Assert(onlineWarmupCalls == 0,
                    "Online mode must not warm up the local tutor model.");
            }
            finally
            {
                onlineWarmupTutor.Close();
                WaitForTask(onlineWarmupTutor.ShutdownCleanupTask);
            }
        }

        private sealed class SecondSentenceGatedSpeechService : ILocalSpeechSynthesisService
        {
            private int _count;
            public readonly TaskCompletionSource<bool> SecondSentenceBlocked =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly TaskCompletionSource<bool> _releaseSecond =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            public void ReleaseSecondSentence() => _releaseSecond.TrySetResult(true);

            public async Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken)
            {
                int n = Interlocked.Increment(ref _count);
                if (n >= 2)
                {
                    SecondSentenceBlocked.TrySetResult(true);
                    using (cancellationToken.Register(() => _releaseSecond.TrySetCanceled()))
                        await _releaseSecond.Task.ConfigureAwait(false);
                }
                AudioClip clip = WavAudioClipLoader.LoadFromBytes(BuildMinimalPcm16Wav(16000, 1600));
                return new SpeechSynthesisResult(clip, text, TimeSpan.Zero, "GatedTts");
            }

            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class RecordingSpeechSynthesisService : ILocalSpeechSynthesisService
        {
            public readonly List<string> SynthesizedTexts = new List<string>();
            private readonly object _gate = new object();

            public Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                lock (_gate) SynthesizedTexts.Add(text ?? string.Empty);
                AudioClip clip = WavAudioClipLoader.LoadFromBytes(BuildMinimalPcm16Wav(16000, 1600));
                return Task.FromResult(new SpeechSynthesisResult(clip, text, TimeSpan.Zero, "TestTts"));
            }

            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private sealed class BurstStreamingConversationService : ILocalConversationService
        {
            private readonly string[] _chunks;

            public BurstStreamingConversationService(string[] chunks) => _chunks = chunks;

            public Task<TutorReply> ReplyAsync(TutorRequest request, CancellationToken cancellationToken) =>
                ReplyAsync(request, null, cancellationToken);

            public Task<TutorReply> ReplyAsync(TutorRequest request, IProgress<string> partialText, CancellationToken cancellationToken)
            {
                return Task.Run(() =>
                {
                    // Emit all sentences in a fast background burst and return immediately — this
                    // reliably triggered the old Progress<T> async Post race that dropped trailing sentences.
                    foreach (string chunk in _chunks)
                        partialText?.Report(chunk);
                    string full = string.Concat(_chunks).Trim();
                    return new TutorReply(request, full, TimeSpan.FromMilliseconds(5));
                }, cancellationToken);
            }

            public void Dispose() { }
            public Task DisposeAsync() => Task.CompletedTask;
        }

        private static string ExtractButtonLabel(Button button)
        {
            if (button == null) return string.Empty;
            if (button.Content is string text) return text;
            if (button.Content is DependencyObject root)
                return string.Concat(FindLogicalTextBlocks(root).Select(tb => tb.Text));
            return Convert.ToString(button.Content) ?? string.Empty;
        }

        private static IEnumerable<TextBlock> FindLogicalTextBlocks(DependencyObject root)
        {
            if (root == null) yield break;
            if (root is TextBlock tb) yield return tb;
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is DependencyObject dep)
                {
                    foreach (TextBlock nested in FindLogicalTextBlocks(dep))
                        yield return nested;
                }
            }
        }

        private static IEnumerable<Button> FindLogicalButtons(DependencyObject root)
        {
            if (root == null) yield break;
            if (root is Button button) yield return button;
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is DependencyObject dep)
                {
                    foreach (Button nested in FindLogicalButtons(dep))
                        yield return nested;
                }
            }
        }
    }
}
