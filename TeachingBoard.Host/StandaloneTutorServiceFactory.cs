using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using ClassroomAi.Onnx;
using ClassroomAi.Sherpa;
using ClassroomAi.SystemSpeech;
using ClassroomAi.Windows;
using ClassroomAi.Wpf;
using System;
using System.IO;
using System.Threading.Tasks;

namespace TeachingBoard.Host
{
    /// <summary>
    /// Self-contained factory that wires all ClassroomAi.* services for the standalone mini-board host
    /// with zero dependency on Whiteboard.App or Whiteboard.Core.
    /// </summary>
    internal sealed class StandaloneTutorServiceFactory : IDisposable
    {
        private readonly string _modelRoot;
        private readonly string _tutorModelDirectory;
        private readonly string _settingsDir;
        private TutorProcessService _sharedLocalTutor;
        private ISpeechRecognitionService _sharedAsr;
        private ILocalSpeechSynthesisService _sharedTts;
        private TutorVoiceSettingsStore _voiceSettings;
        private bool _hasEnglishVoice;
        private bool _hasNeuralSpeech;
        private bool _hasDedicatedChineseSpeech;

        public StandaloneTutorServiceFactory(string customModelRoot = null)
        {
            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _modelRoot = ResolveModelRoot(customModelRoot, localData);
            _tutorModelDirectory = ResolveTutorModelDirectory(_modelRoot);
            _settingsDir = Path.Combine(localData, "ltpara", "TeachingBoardHost", "AIClassroom");
            Directory.CreateDirectory(_settingsDir);
        }

        public string ModelRoot => _modelRoot;
        internal string TutorModelDirectory => _tutorModelDirectory;

        internal static string ResolveTutorModelDirectory(string modelRoot)
        {
            if (string.IsNullOrWhiteSpace(modelRoot)) return modelRoot;
            string root = Path.GetFullPath(modelRoot);
            string tutorSubdirectory = Path.Combine(root, "Tutor");
            bool rootIsTutorDirectory = string.Equals(
                Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                "Tutor", StringComparison.OrdinalIgnoreCase);

            if (rootIsTutorDirectory && Directory.Exists(root)) return root;
            if (Directory.Exists(tutorSubdirectory) &&
                !string.IsNullOrWhiteSpace(TutorProcessService.FindTutorModelFile(tutorSubdirectory)))
                return tutorSubdirectory;
            if (!string.IsNullOrWhiteSpace(TutorProcessService.FindTutorModelFile(root))) return root;
            return Directory.Exists(tutorSubdirectory) ? tutorSubdirectory : root;
        }

        public static string ResolveModelRoot(string customModelRoot, string localAppData)
        {
            if (!string.IsNullOrWhiteSpace(customModelRoot) && Directory.Exists(customModelRoot))
                return Path.GetFullPath(customModelRoot);

            string besideExe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Models", "ClassroomAi");
            if (Directory.Exists(besideExe))
                return besideExe;

            return Path.Combine(localAppData, "ltpara", "Whiteboard", "Models", "ClassroomAi");
        }

        public TutorWindowServices CreateServices(
            string classroomTopic,
            Func<bool> hasActiveUiConsumer,
            Action<TutorTranscriptDocument> insertSummaryToBoard,
            Action<WordFlashcardData> insertWordFlashcardToBoard,
            Action onMinimizedToOrb)
        {
            if (_sharedLocalTutor == null)
            {
                _sharedLocalTutor = new TutorProcessService(
                    _tutorModelDirectory,
                    isDedicatedTranslatorEnabled: () => false,
                    hasActiveUiConsumer: hasActiveUiConsumer);
            }

            if (_voiceSettings == null)
                _voiceSettings = new TutorVoiceSettingsStore(Path.Combine(_settingsDir, "tutor-voice.json"));

            EnsureSpeechRecognition();
            EnsureSpeechSynthesis();

            WindowsAudioPlaybackService audioPlayback = null;
            SherpaForcedAlignmentService forcedAlignment = null;
            AzurePronunciationAssessmentService azurePronunciation = null;
            LocalAcousticPronunciationService localPronunciation = null;
            IPronunciationAssessmentService pronunciation = null;
            ITranslationService translation = null;

            try
            {
                audioPlayback = new WindowsAudioPlaybackService();
                string alignmentDir = Path.Combine(_modelRoot, "Alignment");
                forcedAlignment = new SherpaForcedAlignmentService(
                    new ForcedAlignmentOptions(alignmentDir, expectedSampleRate: 16000));

                string pronunciationDir = Path.Combine(_modelRoot, "Pronunciation");
                string ttsEnDir = Path.Combine(_modelRoot, "TTS", "en");
                var pronunciationSettings = new PronunciationApiSettingsStore(
                    Path.Combine(_settingsDir, "pronunciation-api.json"));
                azurePronunciation = new AzurePronunciationAssessmentService(() => pronunciationSettings.Load());
                localPronunciation = new LocalAcousticPronunciationService(
                    new LocalPronunciationOptions(pronunciationDir, ttsEnDir),
                    fallbackIpaLookup: StandaloneDictionaryProvider.TryGetNormalizedIpa,
                    preferBritishProvider: () => KokoroEnglishPhonemizer.IsBritishSpeaker(_voiceSettings.Load().SpeakerId));

                pronunciation = new FallbackPronunciationAssessmentService(
                    azurePronunciation,
                    localPronunciation,
                    canUsePrimary: () => azurePronunciation.IsAvailable,
                    onPrimaryFailure: err => ClassroomAiLog.Error("Azure pronunciation API failed; falling back to local.", err));

                Func<string> describePronunciation = () =>
                {
                    AzurePronunciationOptions azure = pronunciationSettings.Load();
                    if (azure != null && azure.IsConfigured) return "online";
                    return LocalPronunciationOptions.IsModelAvailable(pronunciationDir)
                        ? "本地声学评测 (Wav2Vec2-GOP)"
                        : string.Empty;
                };

                var profiles = new FileAudioQualityProfileStore(Path.Combine(_settingsDir, "audio-profiles.json"));
                translation = CreateTranslationService();

                return new TutorWindowServices(
                    translation: translation,
                    speechRecognition: _sharedAsr,
                    conversation: _sharedLocalTutor,
                    grammarFeedback: _sharedLocalTutor,
                    speechSynthesis: _sharedTts,
                    audioPlayback: audioPlayback,
                    forcedAlignment: forcedAlignment,
                    pronunciationAssessment: pronunciation,
                    audioProfiles: profiles,
                    createAudioCapture: deviceNumber => new WindowsAudioCaptureService(
                        new WindowsAudioOptions(deviceNumber, maximumDurationSeconds: 615)),
                    classroomTopic: classroomTopic ?? string.Empty,
                    modelDirectory: _modelRoot,
                    hasEnglishSpeechVoice: _hasEnglishVoice,
                    ownsConversation: false,
                    openTranslationSettings: null,
                    describeTranslationBackend: () => "本地离线翻译",
                    hasNeuralSpeechModel: _hasNeuralSpeech,
                    voiceSettings: _voiceSettings,
                    hasDedicatedChineseSpeechModel: _hasDedicatedChineseSpeech,
                    isOnlineApiEnabled: () => false,
                    pronunciationSettings: pronunciationSettings,
                    describePronunciationBackend: describePronunciation,
                    insertSummaryToWhiteboard: insertSummaryToBoard,
                    ownsSpeechRecognition: false,
                    ownsSpeechSynthesis: false,
                    getClassRosterNames: () => Array.Empty<string>(),
                    openTranslationWindow: null,
                    onMinimizedToOrb: onMinimizedToOrb,
                    openClassroomPreflight: null,
                    insertWordFlashcard: insertWordFlashcardToBoard,
                    setOnlineMode: null,
                    getCoursewareContext: null,
                    getCoursewareStatus: null,
                    warmUpLocalTutor: () => _sharedLocalTutor.WarmUpTutorInBackground(),
                    warmUpLocalTutorAsync: token => _sharedLocalTutor.WarmUpTutorAsync(token),
                    dictionaryProvider: new StandaloneDictionaryProvider(),
                    ownsTranslation: !ReferenceEquals(translation, _sharedLocalTutor));
            }
            catch
            {
                if (pronunciation != null)
                {
                    try { pronunciation.Dispose(); } catch { }
                }
                else
                {
                    try { localPronunciation?.Dispose(); } catch { }
                    try { azurePronunciation?.Dispose(); } catch { }
                }
                try { forcedAlignment?.DisposeAsync().GetAwaiter().GetResult(); } catch { }
                try { audioPlayback?.Dispose(); } catch { }
                if (!ReferenceEquals(translation, _sharedLocalTutor))
                {
                    try { translation?.DisposeAsync().GetAwaiter().GetResult(); } catch { }
                }
                throw;
            }
        }

        public void NotifyUiConsumersChanged()
        {
            _sharedLocalTutor?.NotifyUiConsumersChanged();
        }

        private ITranslationService CreateTranslationService()
        {
            string translationDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Models", "Translation");
            if (Directory.Exists(translationDir))
            {
                MarianTranslationService marian = null;
                try
                {
                    marian = new MarianTranslationService(new MarianTranslationOptions(translationDir));
                    return new FallbackTranslationService(
                        new[]
                        {
                            new TranslationProviderStage("Marian", marian, isEnabled: () => true, owned: true),
                            new TranslationProviderStage("LocalTutor", _sharedLocalTutor, isEnabled: () => true, owned: false)
                        },
                        onFallback: (stage, err) => ClassroomAiLog.Error($"Translation stage {stage} failed; falling back.", err));
                }
                catch (Exception ex)
                {
                    try { marian?.DisposeAsync().GetAwaiter().GetResult(); } catch { }
                    ClassroomAiLog.Error("Unable to initialize MarianTranslationService.", ex);
                }
            }
            return _sharedLocalTutor;
        }

        private void EnsureSpeechRecognition()
        {
            if (_sharedAsr != null) return;
            string speechRoot = Path.Combine(_modelRoot, "ASR");
            string senseVoiceDir = Path.Combine(speechRoot, "sensevoice");
            string voskZhDir = Path.Combine(speechRoot, "zh");
            string voskEnDir = Path.Combine(speechRoot, "en");

            var senseVoice = new SenseVoiceSpeechRecognitionService(
                new SenseVoiceSpeechRecognitionOptions(senseVoiceDir, numberOfThreads: 4));
            var vosk = new VoskSpeechRecognitionService(
                new VoskSpeechRecognitionOptions(voskZhDir, voskEnDir, numberOfThreads: 2));

            _sharedAsr = new FallbackSpeechRecognitionService(
                senseVoice,
                vosk,
                canUsePrimary: () => SenseVoiceSpeechRecognitionOptions.IsModelAvailable(senseVoiceDir),
                onPrimaryFailure: err => ClassroomAiLog.Error("SenseVoice ASR failed; falling back to Vosk.", err));
        }

        private void EnsureSpeechSynthesis()
        {
            if (_sharedTts != null) return;
            _hasNeuralSpeech = false;
            _hasDedicatedChineseSpeech = false;

            var systemSpeech = new SystemSpeechSynthesisService(
                new SystemSpeechSynthesisOptions(speedProvider: () => _voiceSettings.GetEffectiveSpeed()));
            try
            {
                _hasEnglishVoice = systemSpeech.GetAvailableEnglishVoices().Count > 0;
            }
            catch (Exception ex)
            {
                _hasEnglishVoice = false;
                ClassroomAiLog.Error("Unable to enumerate installed Windows English voices.", ex);
            }

            string ttsEnDir = Path.Combine(_modelRoot, "TTS", "en");
            string sharedModelRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ltpara", "Whiteboard", "Models", "ClassroomAi");
            ttsEnDir = OfflineSpeechSynthesisOptions.ResolveModelDirectory(ttsEnDir,
                Path.Combine(sharedModelRoot, "TTS", "en"));
            if (OfflineSpeechSynthesisOptions.IsModelAvailable(ttsEnDir))
            {
                try
                {
                    string modelFile = OfflineSpeechSynthesisOptions.ResolveModelFileName(ttsEnDir);
                    OfflineTtsModelKind kind = OfflineSpeechSynthesisOptions.DetectModelKind(ttsEnDir);
                    string lexicon = kind == OfflineTtsModelKind.Kokoro ? "lexicon-us-en.txt,lexicon-gb-en.txt" : null;
                    string voicesFile = kind == OfflineTtsModelKind.Kokoro ? "voices.bin" : null;
                    int ttsThreads = Math.Max(4, Math.Min(6, Environment.ProcessorCount / 2));

                    var offlineSpeech = new OfflineSpeechSynthesisService(
                        new OfflineSpeechSynthesisOptions(
                            ttsEnDir,
                            modelFile,
                            numberOfThreads: ttsThreads,
                            speakerId: _voiceSettings.Load().SpeakerId,
                            speed: _voiceSettings.Load().Speed,
                            maximumCharacters: 800,
                            tokensFileName: "tokens.txt",
                            dataDirectoryName: "espeak-ng-data",
                            lexiconFileName: lexicon,
                            voicesFileName: voicesFile,
                            language: "en",
                            modelKind: kind,
                            speakerIdProvider: () => _voiceSettings.Load().SpeakerId,
                            speedProvider: () => _voiceSettings.GetEffectiveSpeed(),
                            chineseSpeakerIdProvider: () => _voiceSettings.Load().ChineseSpeakerId,
                            silenceScaleProvider: () => _voiceSettings.Load().SilenceScale));

                    _hasEnglishVoice = true;
                    _hasNeuralSpeech = true;

                    ILocalSpeechSynthesisService primarySpeech = offlineSpeech;
                    string ttsZhDir = Path.Combine(_modelRoot, "TTS", "zh");
                    ttsZhDir = OfflineSpeechSynthesisOptions.ResolveModelDirectory(ttsZhDir,
                        Path.Combine(sharedModelRoot, "TTS", "zh"));
                    if (OfflineSpeechSynthesisOptions.IsModelAvailable(ttsZhDir))
                    {
                        try
                        {
                            string zhModelFile = OfflineSpeechSynthesisOptions.ResolveModelFileName(ttsZhDir);
                            OfflineTtsModelKind zhKind = OfflineSpeechSynthesisOptions.DetectModelKind(ttsZhDir);
                            var offlineChinese = new OfflineSpeechSynthesisService(
                                new OfflineSpeechSynthesisOptions(
                                    ttsZhDir,
                                    zhModelFile,
                                    numberOfThreads: ttsThreads,
                                    speakerId: _voiceSettings.Load().ChineseSpeakerId,
                                    speed: _voiceSettings.Load().Speed,
                                    maximumCharacters: 800,
                                    tokensFileName: "tokens.txt",
                                    dataDirectoryName: null,
                                    lexiconFileName: "lexicon-us-en.txt,lexicon-zh.txt",
                                    voicesFileName: "voices.bin",
                                    language: "zh",
                                    modelKind: zhKind,
                                    speakerIdProvider: () => _voiceSettings.Load().ChineseSpeakerId,
                                    speedProvider: () => _voiceSettings.GetEffectiveSpeed(),
                                    chineseSpeakerIdProvider: () => _voiceSettings.Load().ChineseSpeakerId,
                                    silenceScaleProvider: () => _voiceSettings.Load().SilenceScale));
                            primarySpeech = new LanguageRoutingSpeechSynthesisService(offlineSpeech, offlineChinese);
                            _hasDedicatedChineseSpeech = true;
                        }
                        catch (Exception zhEx)
                        {
                            ClassroomAiLog.Error("Unable to initialize offline Chinese TTS.", zhEx);
                        }
                    }

                    _sharedTts = new FallbackSpeechSynthesisService(primarySpeech, systemSpeech,
                        onPrimaryFailure: error => ClassroomAiLog.Error("Offline neural TTS failed; using Windows speech.", error));
                    return;
                }
                catch (Exception ex)
                {
                    ClassroomAiLog.Error("Unable to initialize offline English TTS.", ex);
                }
            }

            _sharedTts = systemSpeech;
        }

        public void Dispose()
        {
            try { _sharedLocalTutor?.DisposeAsync().GetAwaiter().GetResult(); } catch { }
            try { _sharedAsr?.DisposeAsync().GetAwaiter().GetResult(); } catch { }
            try { _sharedTts?.DisposeAsync().GetAwaiter().GetResult(); } catch { }
        }
    }
}
