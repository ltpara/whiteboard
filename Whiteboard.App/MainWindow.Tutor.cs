using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using ClassroomAi.Onnx;
using ClassroomAi.Sherpa;
using ClassroomAi.SystemSpeech;
using ClassroomAi.Windows;
using ClassroomAi.Wpf;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private TutorWindow _tutorWindow;
        private Task _tutorWindowCleanupTask;
        private ISpeechRecognitionService _sharedSpeechRecognition;
        private ILocalSpeechSynthesisService _sharedSpeechSynthesis;
        private TutorVoiceSettingsStore _sharedVoiceSettings;
        private bool _sharedHasEnglishSpeechVoice;
        private bool _sharedHasNeuralSpeechModel;
        private bool _sharedHasDedicatedChineseSpeechModel;
        private bool _sharedHasAnyAsrModel;

        private void TeachingTutor_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            OpenTutorWindowCore(dockRight: true);
        }

        private void OpenTutorTool_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            if (_isPreviewMode) return;
            OpenTutorWindowCore(dockRight: false);
        }

        private void OpenTutorWindowCore(bool dockRight = false)
        {
            FinishCanvasInteraction();

            if (_tutorWindow != null)
            {
                if (!_tutorWindow.IsVisible) _tutorWindow.Show();
                if (_tutorWindow.WindowState == WindowState.Minimized)
                    _tutorWindow.WindowState = WindowState.Normal;
                if (dockRight)
                    _tutorWindow.SetDockMode(CompanionDockMode.DockedRight);
                _tutorWindow.Activate();
                RefreshAiCompanionOrbState();
                return;
            }

            TutorWindowServices services = null;
            TutorWindow window = null;
            try
            {
                services = CreateTutorWindowServices();
                window = new TutorWindow(services);
                services = null; // Ownership transferred to TutorWindow.
                window.Closed += (closedSender, closedArgs) =>
                {
                    _tutorWindowCleanupTask = ChainCleanupTask(_tutorWindowCleanupTask, window.ShutdownCleanupTask);
                    if (ReferenceEquals(_tutorWindow, window))
                        _tutorWindow = null;
                    RefreshAiCompanionOrbState();
                    _sharedLocalTutor?.NotifyUiConsumersChanged();
                };
                window.Owner = this;
                _tutorWindow = window;
                if (dockRight)
                    window.SetDockMode(CompanionDockMode.DockedRight);
                window.Show();
                RefreshAiCompanionOrbState();
            }
            catch (Exception exception)
            {
                if (window != null)
                {
                    if (ReferenceEquals(_tutorWindow, window))
                        _tutorWindow = null;
                    try { window.Close(); }
                    catch (Exception closeEx) { ApplicationLog.Error("Unable to close the failed AI English tutor window.", closeEx); }
                    _tutorWindowCleanupTask = ChainCleanupTask(_tutorWindowCleanupTask, window.ShutdownCleanupTask);
                }
                else if (services != null)
                {
                    _tutorWindowCleanupTask = ChainCleanupTask(_tutorWindowCleanupTask, DisposeFailedTutorServicesAsync(services));
                }
                ApplicationLog.Error("Unable to open the AI English tutor window.", exception);
                ResourceMessage("AI 英语外教暂时无法启动。请检查本地模型组件和系统语音依赖。");
            }
        }

        private static Task ChainCleanupTask(Task existing, Task next)
        {
            if (next == null || next.IsCompleted) return existing;
            if (existing == null || existing.IsCompleted) return next;
            return Task.WhenAll(existing, next);
        }

        private static async System.Threading.Tasks.Task DisposeFailedTutorServicesAsync(TutorWindowServices services)
        {
            try { await services.DisposeAsync().ConfigureAwait(false); }
            catch (Exception disposeEx) { ApplicationLog.Error("Unable to dispose tutor services after startup failure.", disposeEx); }
        }

        private TutorWindowServices CreateTutorWindowServices()
        {
            ClassroomAiLog.OnInfo = ApplicationLog.Info;
            ClassroomAiLog.OnError = ApplicationLog.Error;
            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string modelRoot = GetClassroomAiModelRoot();
            string speechRoot = Path.Combine(modelRoot, "ASR");
            string senseVoiceDirectory = Path.Combine(speechRoot, "sensevoice");
            string alignmentDirectory = Path.Combine(modelRoot, "Alignment");
            string aiClassroomDir = Path.Combine(localData, "ltpara", "Whiteboard", "AIClassroom");
            string profilePath = Path.Combine(aiClassroomDir, "audio-profiles.json");
            TutorVoiceSettingsStore voiceSettings = GetSharedVoiceSettingsStore();

            TutorProcessService localTutor = GetSharedTutorService();
            TranslationApiSettingsStore apiSettings = GetTranslationApiSettingsStore();

            OpenAiCompatibleConversationService onlineConversation = null;
            ILocalConversationService conversationService = null;
            OpenAiCompatibleGrammarFeedbackService onlineGrammar = null;
            IGrammarFeedbackService grammarService = null;
            WindowsAudioPlaybackService audioPlayback = null;
            SherpaForcedAlignmentService forcedAlignment = null;
            AzurePronunciationAssessmentService azurePronunciation = null;
            LocalAcousticPronunciationService localPronunciation = null;
            IPronunciationAssessmentService pronunciationAssessment = null;

            try
            {
                onlineConversation = new OpenAiCompatibleConversationService(() => apiSettings.Load());
                conversationService = new FallbackConversationService(
                    onlineConversation,
                    localTutor,
                    canUsePrimary: () => onlineConversation.IsAvailable,
                    onPrimaryFailure: error => ApplicationLog.Error("Online tutor API failed. Using the local tutor.", error),
                    ownsPrimary: true,
                    ownsFallback: false);

                onlineGrammar = new OpenAiCompatibleGrammarFeedbackService(() => apiSettings.Load());
                grammarService = new FallbackGrammarFeedbackService(
                    onlineGrammar,
                    localTutor,
                    canUsePrimary: () => onlineGrammar.IsAvailable,
                    onPrimaryFailure: error => ApplicationLog.Error("Online grammar API failed. Using the local tutor and grammar rules.", error),
                    ownsPrimary: true,
                    ownsFallback: false);

                ISpeechRecognitionService recognizer = GetSharedSpeechRecognitionService(out _);
                ILocalSpeechSynthesisService speechSynthesis = GetSharedSpeechSynthesisService(
                    out bool hasEnglishSpeechVoice, out bool hasNeuralSpeechModel,
                    out bool hasDedicatedChineseSpeechModel);
                audioPlayback = new WindowsAudioPlaybackService();
                forcedAlignment = new SherpaForcedAlignmentService(
                    new ForcedAlignmentOptions(alignmentDirectory, expectedSampleRate: 16000));

                string pronunciationDir = Path.Combine(modelRoot, "Pronunciation");
                string ttsEnDir = Path.Combine(modelRoot, "TTS", "en");
                var pronunciationSettings = new PronunciationApiSettingsStore(
                    Path.Combine(aiClassroomDir, "pronunciation-api.json"));
                azurePronunciation = new AzurePronunciationAssessmentService(() => pronunciationSettings.Load());
                localPronunciation = new LocalAcousticPronunciationService(
                    new LocalPronunciationOptions(pronunciationDir, ttsEnDir),
                    fallbackIpaLookup: EnglishDictionaryStore.TryGetNormalizedIpa,
                    preferBritishProvider: () => KokoroEnglishPhonemizer.IsBritishSpeaker(voiceSettings.Load().SpeakerId));
                pronunciationAssessment = new FallbackPronunciationAssessmentService(
                    azurePronunciation,
                    localPronunciation,
                    canUsePrimary: () => azurePronunciation.IsAvailable,
                    onPrimaryFailure: error => ApplicationLog.Error("Azure pronunciation API failed; falling back to local Wav2Vec2-GOP.", error));

                Func<string> describePronunciationBackend = () =>
                {
                    AzurePronunciationOptions azure = pronunciationSettings.Load();
                    if (azure != null && azure.IsConfigured) return "online";
                    return LocalPronunciationOptions.IsModelAvailable(pronunciationDir)
                        ? "本地声学评测 (Wav2Vec2-GOP)"
                        : string.Empty;
                };

                var profiles = new FileAudioQualityProfileStore(profilePath);
                return new TutorWindowServices(
                    GetTranslationService(),
                    recognizer,
                    conversationService,
                    grammarService,
                    speechSynthesis,
                    audioPlayback,
                    forcedAlignment,
                    pronunciationAssessment,
                    profiles,
                    // The UI submits the recording at the 10-minute safety guard. Leave time for its dispatcher tick.
                    deviceNumber => new WindowsAudioCaptureService(new WindowsAudioOptions(deviceNumber, maximumDurationSeconds: 615)),
                    _document?.Title ?? string.Empty,
                    modelRoot,
                    hasEnglishSpeechVoice,
                    ownsConversation: true,
                    openTranslationSettings: OpenTranslationApiSettings,
                    describeTranslationBackend: DescribeTranslationBackend,
                    hasNeuralSpeechModel: hasNeuralSpeechModel,
                    voiceSettings: voiceSettings,
                    hasDedicatedChineseSpeechModel: hasDedicatedChineseSpeechModel,
                    isOnlineApiEnabled: IsOnlineTranslationEnabled,
                    pronunciationSettings: pronunciationSettings,
                    describePronunciationBackend: describePronunciationBackend,
                    insertSummaryToWhiteboard: InsertTutorSummaryToWhiteboard,
                    ownsSpeechRecognition: false,
                    ownsSpeechSynthesis: false,
                    getClassRosterNames: () => Roster?.GetLoadedNames() ?? Array.Empty<string>(),
                    openTranslationWindow: () => OpenTranslationFromCompanion(dockRight: true),
                    onMinimizedToOrb: RefreshAiCompanionOrbState,
                    openClassroomPreflight: owner => OpenClassroomPreflightWindow(owner),
                    insertWordFlashcard: data => InsertWordFlashcardToWhiteboard(data),
                    setOnlineMode: SetOnlineModeEnabled,
                    getCoursewareContext: BuildLiveCoursewareContextForTutor,
                    getCoursewareStatus: GetLiveCoursewareStatusForTutor,
                    warmUpLocalTutor: () => localTutor.WarmUpTutorInBackground(),
                    warmUpLocalTutorAsync: token => localTutor.WarmUpTutorAsync(token),
                    dictionaryProvider: new WhiteboardTutorDictionaryProvider());
            }
            catch
            {
                if (pronunciationAssessment != null)
                {
                    try { pronunciationAssessment.Dispose(); } catch { }
                }
                else
                {
                    try { localPronunciation?.Dispose(); } catch { }
                    try { azurePronunciation?.Dispose(); } catch { }
                }
                try { forcedAlignment?.DisposeAsync().GetAwaiter().GetResult(); } catch { }
                try { audioPlayback?.Dispose(); } catch { }
                if (grammarService is IDisposable disposableGrammar)
                {
                    try { disposableGrammar.Dispose(); } catch { }
                }
                else
                {
                    try { onlineGrammar?.Dispose(); } catch { }
                }
                if (conversationService != null)
                {
                    try { conversationService.Dispose(); } catch { }
                }
                else
                {
                    try { onlineConversation?.Dispose(); } catch { }
                }
                throw;
            }
        }

        private sealed class WhiteboardTutorDictionaryProvider : IContextualTutorDictionaryProvider
        {
            public TutorDictionaryEntry LookupWord(string word) => LookupWord(word, null);

            public TutorDictionaryEntry LookupWord(string word, string sourceText, int wordStartIndex = -1) =>
                TutorDictionaryLookup.LookupWord(word, sourceText, wordStartIndex, LookupWordCore);

            private static TutorDictionaryEntry LookupWordCore(string word)
            {
                if (string.IsNullOrWhiteSpace(word)) return null;
                BoardEnglishWord entry = EnglishDictionaryStore.LookupWordExactOrInflection(word);
                if (entry == null) return null;
                return new TutorDictionaryEntry
                {
                    Word = entry.Word,
                    Phonetic = EnglishDictionaryStore.NormalizePhoneticToIpa(entry.Phonetic ?? string.Empty),
                    Translation = entry.Translation ?? string.Empty,
                    Definition = entry.Definition ?? string.Empty
                };
            }

            public void AppendOfflineSpellingCorrections(string sourceText, List<GrammarCorrection> targetCorrections)
            {
                EnglishDictionaryStore.AppendOfflineSpellingCorrections(sourceText, targetCorrections);
            }
        }

        private CoursewareContextResult BuildLiveCoursewareContextForTutor(string studentQuery, bool isOnlineModel)
        {
            if (_document == null || _document.Pages == null || _document.Pages.Count == 0)
                return null;
            int activeIndex = _document.Pages.FindIndex(p => p != null && p.Id == _activePageId);
            if (activeIndex < 0) activeIndex = 0;
            CoursewareSnapshot snapshot = CoursewareContextBuilder.ExtractSnapshot(_document, activeIndex, _imageOcrCache);
            return CoursewareContextBuilder.BuildContext(snapshot, studentQuery, isOnlineModel);
        }

        private (int ActivePageNumber, int PageCount, string Title) GetLiveCoursewareStatusForTutor()
        {
            if (_document == null || _document.Pages == null || _document.Pages.Count == 0)
                return (0, 0, string.Empty);
            int activeIndex = _document.Pages.FindIndex(p => p != null && p.Id == _activePageId);
            if (activeIndex < 0) activeIndex = 0;
            return (activeIndex + 1, _document.Pages.Count, _document.Title ?? string.Empty);
        }

        private TutorVoiceSettingsStore GetSharedVoiceSettingsStore()
        {
            if (_sharedVoiceSettings != null) return _sharedVoiceSettings;
            ClassroomAiLog.OnInfo = ApplicationLog.Info;
            ClassroomAiLog.OnError = ApplicationLog.Error;
            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string aiClassroomDir = Path.Combine(localData, "ltpara", "Whiteboard", "AIClassroom");
            _sharedVoiceSettings = new TutorVoiceSettingsStore(Path.Combine(aiClassroomDir, "tutor-voice.json"));
            return _sharedVoiceSettings;
        }

        private ISpeechRecognitionService GetSharedSpeechRecognitionService(out bool hasAnyAsrModel)
        {
            if (_sharedSpeechRecognition != null)
            {
                hasAnyAsrModel = _sharedHasAnyAsrModel;
                return _sharedSpeechRecognition;
            }

            string modelRoot = GetClassroomAiModelRoot();
            string speechRoot = Path.Combine(modelRoot, "ASR");
            string senseVoiceDirectory = Path.Combine(speechRoot, "sensevoice");
            bool hasSenseVoice = SenseVoiceSpeechRecognitionOptions.IsModelAvailable(senseVoiceDirectory);
            bool hasVoskZh = HasVoskModelAt(Path.Combine(speechRoot, "zh"));
            bool hasVoskEn = HasVoskModelAt(Path.Combine(speechRoot, "en"));
            _sharedHasAnyAsrModel = hasSenseVoice || hasVoskZh || hasVoskEn;

            var senseVoice = new SenseVoiceSpeechRecognitionService(
                new SenseVoiceSpeechRecognitionOptions(senseVoiceDirectory, numberOfThreads: 4));
            var vosk = new VoskSpeechRecognitionService(new VoskSpeechRecognitionOptions(
                Path.Combine(speechRoot, "zh"), Path.Combine(speechRoot, "en"), numberOfThreads: 2));
            _sharedSpeechRecognition = new FallbackSpeechRecognitionService(
                senseVoice,
                vosk,
                canUsePrimary: () => SenseVoiceSpeechRecognitionOptions.IsModelAvailable(senseVoiceDirectory),
                onPrimaryFailure: error => ApplicationLog.Error("SenseVoice ASR failed; falling back to Vosk.", error));

            hasAnyAsrModel = _sharedHasAnyAsrModel;
            return _sharedSpeechRecognition;
        }

        private ILocalSpeechSynthesisService GetSharedSpeechSynthesisService(
            out bool hasEnglishSpeechVoice, out bool hasNeuralSpeechModel,
            out bool hasDedicatedChineseSpeechModel)
        {
            if (_sharedSpeechSynthesis != null)
            {
                hasEnglishSpeechVoice = _sharedHasEnglishSpeechVoice;
                hasNeuralSpeechModel = _sharedHasNeuralSpeechModel;
                hasDedicatedChineseSpeechModel = _sharedHasDedicatedChineseSpeechModel;
                return _sharedSpeechSynthesis;
            }

            _sharedSpeechSynthesis = CreateSpeechSynthesisService(
                GetClassroomAiModelRoot(),
                GetSharedVoiceSettingsStore(),
                out _sharedHasEnglishSpeechVoice,
                out _sharedHasNeuralSpeechModel,
                out _sharedHasDedicatedChineseSpeechModel);
            hasEnglishSpeechVoice = _sharedHasEnglishSpeechVoice;
            hasNeuralSpeechModel = _sharedHasNeuralSpeechModel;
            hasDedicatedChineseSpeechModel = _sharedHasDedicatedChineseSpeechModel;
            return _sharedSpeechSynthesis;
        }

        private Task DisposeSharedAudioServicesAsync(Task tutorWindowCleanup)
        {
            ISpeechRecognitionService asr = _sharedSpeechRecognition;
            _sharedSpeechRecognition = null;
            ILocalSpeechSynthesisService tts = _sharedSpeechSynthesis;
            _sharedSpeechSynthesis = null;
            return DisposeSharedAudioServicesAfterTutorCleanupAsync(tutorWindowCleanup, asr, tts);
        }

        private async Task DisposeSharedAudioServicesAfterTutorCleanupAsync(Task tutorWindowCleanup,
            ISpeechRecognitionService asr, ILocalSpeechSynthesisService tts)
        {
            if (tutorWindowCleanup != null)
            {
                try { await tutorWindowCleanup.ConfigureAwait(false); }
                catch (Exception ex) { ApplicationLog.Error("Tutor window cleanup failed before shared audio release.", ex); }
            }

            Task recognitionCleanup = asr == null ? Task.CompletedTask : DisposeSpeechRecognitionAsync(asr);
            Task synthesisCleanup = tts == null ? Task.CompletedTask : DisposeSpeechSynthesisAsync(tts);
            await Task.WhenAll(recognitionCleanup, synthesisCleanup).ConfigureAwait(false);
        }

        private async Task DisposeSpeechRecognitionAsync(ISpeechRecognitionService service)
        {
            try
            {
                await Task.Run(async () => await service.DisposeAsync().ConfigureAwait(false))
                    .ConfigureAwait(false);
            }
            catch (Exception ex) { ApplicationLog.Error("Failed to release shared speech recognition service.", ex); }
        }

        internal void InsertTutorSummaryToWhiteboard(TutorTranscriptDocument doc)
        {
            if (ActivePage == null || doc == null || doc.Turns == null || doc.Turns.Count == 0) return;

            EndCanvasTextEdit();
            CommitSelectedTextEdit();
            CommitSelectedElementGeometry();

            BoardPage page = ActivePage;
            double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
            double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
            double cardWidth = Math.Min(620, Math.Max(420, canvasW - 100));

            var plainLines = new List<string>();
            var paragraphs = new List<BoardTextParagraph>();

            string header = $"🤖 AI 英语外教课堂重点 · {doc.ScenarioLabel}";
            plainLines.Add(header);
            paragraphs.Add(MakeSummaryParagraph(header, 19, "#FF1E3A8A", bold: true));

            string avgStr = doc.AveragePronunciationScore.HasValue
                ? $"｜平均发音 {doc.AveragePronunciationScore.Value:F0} 分"
                : string.Empty;
            string meta = $"共 {doc.Turns.Count} 轮互动｜能量星 {doc.EnergyStars} ⭐{avgStr}｜语法润色 {doc.GrammarCorrectionCount} 处";
            plainLines.Add(meta);
            paragraphs.Add(MakeSummaryParagraph(meta, 13.5, "#FF64748B", bold: false));

            // Pick up to the last 6 key turns so the card remains readable on a classroom slide
            var keyTurns = doc.Turns.Skip(Math.Max(0, doc.Turns.Count - 6)).ToList();
            foreach (TutorTranscriptTurn turn in keyTurns)
            {
                string line = $"[{turn.SpeakerLabel}] {turn.Text}";
                if (line.Length > 92) line = line.Substring(0, 91) + "…";
                plainLines.Add(line);
                string color = turn.ParseClassroomRole() == ClassroomRole.Student
                    ? "#FF1D4ED8"
                    : (turn.ParseClassroomRole() == ClassroomRole.Teacher ? "#FFC2410C" : "#FF0F766E");
                paragraphs.Add(MakeSummaryParagraph(line, 15, color, bold: true));

                if (!string.IsNullOrWhiteSpace(turn.Translation))
                {
                    string transLine = "  译：" + turn.Translation;
                    if (transLine.Length > 72) transLine = transLine.Substring(0, 71) + "…";
                    plainLines.Add(transLine);
                    paragraphs.Add(MakeSummaryParagraph(transLine, 13.5, "#FF475569", bold: false));
                }

                if (turn.GrammarCorrections != null && turn.GrammarCorrections.Count > 0)
                {
                    string fixLine = "  ✨ 地道建议：" + turn.GrammarCorrectedText;
                    if (fixLine.Length > 84) fixLine = fixLine.Substring(0, 83) + "…";
                    plainLines.Add(fixLine);
                    paragraphs.Add(MakeSummaryParagraph(fixLine, 13.5, "#FFB45309", bold: false));
                }
            }

            List<string> weakWords = doc.CollectAllWeakWords();
            if (weakWords.Count > 0)
            {
                string weakLine = "🎯 重点跟读薄弱词：" + string.Join("、", weakWords.Take(8));
                plainLines.Add(weakLine);
                paragraphs.Add(MakeSummaryParagraph(weakLine, 14, "#FFBE123C", bold: true));
            }

            double cardHeight = Math.Min(canvasH - 64, Math.Max(180, 44 + paragraphs.Count * 24));
            double left = Math.Max(24, (canvasW - cardWidth) * 0.5);
            double top = Math.Max(24, (canvasH - cardHeight) * 0.5);

            BoardElement card = BoardElement.CreateText(left, top);
            card.Width = cardWidth;
            card.Height = cardHeight;
            card.Content = string.Join("\n", plainLines);
            card.FontFamily = "Microsoft YaHei UI";
            card.FontSize = 15;
            card.TextColor = "#FF1E293B";
            card.FillColor = "#FFF8FAFC";
            card.TextVerticalAlignment = BoardTextVerticalAlignment.Top;
            card.RichText = new BoardRichText { Paragraphs = paragraphs };

            page.Elements.Add(card);
            string capacityError = DocumentCapacity.GetPageError(page);
            page.Elements.Remove(card);
            if (capacityError != null)
            {
                CapacityRejected(capacityError);
                return;
            }

            string cardId = card.Id;
            _history.Execute(new UndoableCommand("汇总外教对话到白板",
                () =>
                {
                    if (!page.Elements.Any(item => item.Id == cardId))
                        page.Elements.Add(card);
                },
                () => page.Elements.RemoveAll(item => item.Id == cardId)));

            if (!_isTeachingMode && !_isPreviewMode)
                SelectOnly(cardId);
            RenderAll();
        }

        private static BoardTextParagraph MakeSummaryParagraph(string text, double fontSize, string color, bool bold)
        {
            return new BoardTextParagraph
            {
                Alignment = BoardTextAlignment.Left,
                Runs = new List<BoardTextRun>
                {
                    new BoardTextRun
                    {
                        Text = text,
                        FontFamily = "Microsoft YaHei UI",
                        FontSize = fontSize,
                        Color = color,
                        Bold = bold
                    }
                }
            };
        }

        private static ILocalSpeechSynthesisService CreateSpeechSynthesisService(
            string modelRoot, TutorVoiceSettingsStore voiceSettings,
            out bool hasEnglishSpeechVoice, out bool hasNeuralSpeechModel,
            out bool hasDedicatedChineseSpeechModel)
        {
            hasNeuralSpeechModel = false;
            hasDedicatedChineseSpeechModel = false;
            var systemSpeech = new SystemSpeechSynthesisService(
                new SystemSpeechSynthesisOptions(speedProvider: () => voiceSettings.GetEffectiveSpeed()));
            try
            {
                hasEnglishSpeechVoice = systemSpeech.GetAvailableEnglishVoices().Count > 0;
            }
            catch (Exception exception)
            {
                hasEnglishSpeechVoice = false;
                ApplicationLog.Error("Unable to enumerate installed Windows English voices.", exception);
            }

            string ttsDirectory = Path.Combine(modelRoot, "TTS", "en");
            if (OfflineSpeechSynthesisOptions.IsModelAvailable(ttsDirectory))
            {
                try
                {
                    string modelFile = OfflineSpeechSynthesisOptions.ResolveModelFileName(ttsDirectory);
                    OfflineTtsModelKind kind = OfflineSpeechSynthesisOptions.DetectModelKind(ttsDirectory);
                    string lexicon = kind == OfflineTtsModelKind.Kokoro
                        ? "lexicon-us-en.txt,lexicon-gb-en.txt"
                        : null;
                    string voicesFile = kind == OfflineTtsModelKind.Kokoro ? "voices.bin" : null;

                    // Manifest SHA-256 validation happens off the UI thread during warm-up or first synthesis.
                    int ttsThreads = Math.Max(4, Math.Min(6, Environment.ProcessorCount / 2));
                    var offlineSpeech = new OfflineSpeechSynthesisService(
                        new OfflineSpeechSynthesisOptions(
                            ttsDirectory,
                            modelFile,
                            numberOfThreads: ttsThreads,
                            speakerId: voiceSettings.Load().SpeakerId,
                            speed: voiceSettings.Load().Speed,
                            maximumCharacters: 800,
                            tokensFileName: "tokens.txt",
                            dataDirectoryName: "espeak-ng-data",
                            lexiconFileName: lexicon,
                            voicesFileName: voicesFile,
                            language: "en",
                            modelKind: kind,
                            speakerIdProvider: () => voiceSettings.Load().SpeakerId,
                            speedProvider: () => voiceSettings.GetEffectiveSpeed(),
                            chineseSpeakerIdProvider: () => voiceSettings.Load().ChineseSpeakerId,
                            silenceScaleProvider: () => voiceSettings.Load().SilenceScale));
                    hasEnglishSpeechVoice = true;
                    hasNeuralSpeechModel = true;

                    ILocalSpeechSynthesisService primarySpeech = offlineSpeech;
                    string zhTtsDirectory = Path.Combine(modelRoot, "TTS", "zh");
                    if (OfflineSpeechSynthesisOptions.IsModelAvailable(zhTtsDirectory))
                    {
                        try
                        {
                            string zhModelFile = OfflineSpeechSynthesisOptions.ResolveModelFileName(zhTtsDirectory);
                            OfflineTtsModelKind zhKind = OfflineSpeechSynthesisOptions.DetectModelKind(zhTtsDirectory);
                            var offlineChineseSpeech = new OfflineSpeechSynthesisService(
                                new OfflineSpeechSynthesisOptions(
                                    zhTtsDirectory,
                                    zhModelFile,
                                    numberOfThreads: ttsThreads,
                                    speakerId: voiceSettings.Load().ChineseSpeakerId,
                                    speed: voiceSettings.Load().Speed,
                                    maximumCharacters: 800,
                                    tokensFileName: "tokens.txt",
                                    dataDirectoryName: null,
                                    lexiconFileName: "lexicon-us-en.txt,lexicon-zh.txt",
                                    voicesFileName: "voices.bin",
                                    language: "zh",
                                    modelKind: zhKind,
                                    speakerIdProvider: () => voiceSettings.Load().ChineseSpeakerId,
                                    speedProvider: () => voiceSettings.GetEffectiveSpeed(),
                                    chineseSpeakerIdProvider: () => voiceSettings.Load().ChineseSpeakerId,
                                    silenceScaleProvider: () => voiceSettings.Load().SilenceScale));
                            primarySpeech = new LanguageRoutingSpeechSynthesisService(offlineSpeech, offlineChineseSpeech);
                            hasDedicatedChineseSpeechModel = true;
                        }
                        catch (Exception zhException)
                        {
                            ApplicationLog.Error("The optional dedicated Chinese speech model could not be configured.", zhException);
                        }
                    }

                    return new FallbackSpeechSynthesisService(primarySpeech, systemSpeech,
                        onPrimaryFailure: error => ApplicationLog.Error("Offline neural TTS failed; using Windows speech.", error));
                }
                catch (Exception exception)
                {
                    ApplicationLog.Error("The optional offline English speech model could not be configured.", exception);
                }
            }

            return systemSpeech;
        }

        private Task ResetTutorTool()
        {
            TutorWindow window = _tutorWindow;
            _tutorWindow = null;
            if (window != null)
            {
                window.Close();
                _tutorWindowCleanupTask = ChainCleanupTask(_tutorWindowCleanupTask, window.ShutdownCleanupTask);
            }
            return _tutorWindowCleanupTask ?? Task.CompletedTask;
        }
    }
}
