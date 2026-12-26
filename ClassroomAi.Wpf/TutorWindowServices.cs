using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Wpf
{
    public sealed class TutorWindowServices
    {
        private readonly object _gate = new object();
        private readonly bool _ownsConversation;
        private readonly bool _ownsSpeechRecognition;
        private readonly bool _ownsSpeechSynthesis;
        private readonly bool _ownsTranslation;
        private Task _disposeTask;

        public ITranslationService Translation { get; }
        public ISpeechRecognitionService SpeechRecognition { get; }
        public ILocalConversationService Conversation { get; }
        public IGrammarFeedbackService GrammarFeedback { get; }
        public ILocalSpeechSynthesisService SpeechSynthesis { get; }
        public IAudioPlaybackService AudioPlayback { get; }
        public IForcedAlignmentService ForcedAlignment { get; }
        public IPronunciationAssessmentService PronunciationAssessment { get; }
        public IAudioQualityProfileStore AudioProfiles { get; }
        public Func<int, IAudioCaptureService> CreateAudioCapture { get; }
        public string ClassroomTopic { get; }
        public string ModelDirectory { get; }
        public bool HasEnglishSpeechVoice { get; }
        public bool HasNeuralSpeechModel { get; }
        public bool HasDedicatedChineseSpeechModel { get; }
        public TutorVoiceSettingsStore VoiceSettings { get; }
        public PronunciationApiSettingsStore PronunciationSettings { get; }
        public Action<System.Windows.Window> OpenTranslationSettings { get; }
        public Func<string> DescribeTranslationBackend { get; }
        public Func<string> DescribePronunciationBackend { get; }
        public Func<bool> IsOnlineApiEnabled { get; }
        public Func<bool, System.Windows.Window, bool> SetOnlineMode { get; }
        public Action<TutorTranscriptDocument> InsertSummaryToWhiteboard { get; }
        public Action<WordFlashcardData> InsertWordFlashcard { get; }
        public Func<System.Collections.Generic.IReadOnlyList<string>> GetClassRosterNames { get; }
        public Action OpenTranslationWindow { get; }
        public Action OnMinimizedToOrb { get; }
        public Action<System.Windows.Window> OpenClassroomPreflight { get; }
        public Func<string, bool, CoursewareContextResult> GetCoursewareContext { get; }
        public Func<(int ActivePageNumber, int PageCount, string Title)> GetCoursewareStatus { get; }
        public Action WarmUpLocalTutor { get; }
        public Func<CancellationToken, Task> WarmUpLocalTutorAsync { get; }
        public ITutorDictionaryProvider DictionaryProvider { get; }

        public TutorWindowServices(ITranslationService translation,
            ISpeechRecognitionService speechRecognition, ILocalConversationService conversation,
            IGrammarFeedbackService grammarFeedback, ILocalSpeechSynthesisService speechSynthesis,
            IAudioPlaybackService audioPlayback, IForcedAlignmentService forcedAlignment,
            IPronunciationAssessmentService pronunciationAssessment,
            IAudioQualityProfileStore audioProfiles, Func<int, IAudioCaptureService> createAudioCapture,
            string classroomTopic, string modelDirectory, bool hasEnglishSpeechVoice,
            bool ownsConversation = true,
            Action<System.Windows.Window> openTranslationSettings = null,
            Func<string> describeTranslationBackend = null,
            bool hasNeuralSpeechModel = false,
            TutorVoiceSettingsStore voiceSettings = null,
            bool hasDedicatedChineseSpeechModel = false,
            Func<bool> isOnlineApiEnabled = null,
            PronunciationApiSettingsStore pronunciationSettings = null,
            Func<string> describePronunciationBackend = null,
            Action<TutorTranscriptDocument> insertSummaryToWhiteboard = null,
            bool ownsSpeechRecognition = true,
            bool ownsSpeechSynthesis = true,
            Func<System.Collections.Generic.IReadOnlyList<string>> getClassRosterNames = null,
            Action openTranslationWindow = null,
            Action onMinimizedToOrb = null,
            Action<System.Windows.Window> openClassroomPreflight = null,
            Action<WordFlashcardData> insertWordFlashcard = null,
            Func<bool, System.Windows.Window, bool> setOnlineMode = null,
            Func<string, bool, CoursewareContextResult> getCoursewareContext = null,
            Func<(int ActivePageNumber, int PageCount, string Title)> getCoursewareStatus = null,
            Action warmUpLocalTutor = null,
            ITutorDictionaryProvider dictionaryProvider = null,
            bool ownsTranslation = false,
            Func<CancellationToken, Task> warmUpLocalTutorAsync = null)
        {
            Translation = translation ?? throw new ArgumentNullException(nameof(translation));
            SpeechRecognition = speechRecognition ?? throw new ArgumentNullException(nameof(speechRecognition));
            Conversation = conversation ?? throw new ArgumentNullException(nameof(conversation));
            GrammarFeedback = grammarFeedback ?? throw new ArgumentNullException(nameof(grammarFeedback));
            SpeechSynthesis = speechSynthesis ?? throw new ArgumentNullException(nameof(speechSynthesis));
            AudioPlayback = audioPlayback ?? throw new ArgumentNullException(nameof(audioPlayback));
            ForcedAlignment = forcedAlignment;
            PronunciationAssessment = pronunciationAssessment;
            AudioProfiles = audioProfiles ?? throw new ArgumentNullException(nameof(audioProfiles));
            CreateAudioCapture = createAudioCapture ?? throw new ArgumentNullException(nameof(createAudioCapture));
            ClassroomTopic = classroomTopic ?? string.Empty;
            HasEnglishSpeechVoice = hasEnglishSpeechVoice;
            HasNeuralSpeechModel = hasNeuralSpeechModel;
            HasDedicatedChineseSpeechModel = hasDedicatedChineseSpeechModel;
            VoiceSettings = voiceSettings;
            PronunciationSettings = pronunciationSettings;
            _ownsConversation = ownsConversation;
            _ownsSpeechRecognition = ownsSpeechRecognition;
            _ownsSpeechSynthesis = ownsSpeechSynthesis;
            _ownsTranslation = ownsTranslation;
            OpenTranslationSettings = openTranslationSettings;
            DescribeTranslationBackend = describeTranslationBackend;
            DescribePronunciationBackend = describePronunciationBackend;
            IsOnlineApiEnabled = isOnlineApiEnabled;
            SetOnlineMode = setOnlineMode;
            InsertSummaryToWhiteboard = insertSummaryToWhiteboard;
            InsertWordFlashcard = insertWordFlashcard;
            GetClassRosterNames = getClassRosterNames;
            OpenTranslationWindow = openTranslationWindow;
            OnMinimizedToOrb = onMinimizedToOrb;
            OpenClassroomPreflight = openClassroomPreflight;
            GetCoursewareContext = getCoursewareContext;
            GetCoursewareStatus = getCoursewareStatus;
            WarmUpLocalTutor = warmUpLocalTutor;
            WarmUpLocalTutorAsync = warmUpLocalTutorAsync;
            DictionaryProvider = dictionaryProvider;
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new ArgumentException("An explicit AI classroom model directory is required.", nameof(modelDirectory));
            ModelDirectory = System.IO.Path.GetFullPath(modelDirectory);
        }

        public Task DisposeAsync()
        {
            lock (_gate)
            {
                if (_disposeTask != null) return _disposeTask;
                _disposeTask = DisposeCoreAsync();
                return _disposeTask;
            }
        }

        private async Task DisposeCoreAsync()
        {
            Exception firstError = null;
            await DisposeServiceAsync(PronunciationAssessment, service => service.DisposeAsync(), error => firstError ??= error)
                .ConfigureAwait(false);
            await DisposeServiceAsync(ForcedAlignment, service => service.DisposeAsync(), error => firstError ??= error)
                .ConfigureAwait(false);
            if (_ownsTranslation)
                await DisposeServiceAsync(Translation, service => service.DisposeAsync(), error => firstError ??= error)
                    .ConfigureAwait(false);
            if (_ownsSpeechRecognition)
                await DisposeServiceAsync(SpeechRecognition, service => service.DisposeAsync(), error => firstError ??= error)
                    .ConfigureAwait(false);
            if (_ownsConversation)
                await DisposeServiceAsync(Conversation, service => service.DisposeAsync(), error => firstError ??= error)
                    .ConfigureAwait(false);
            if (GrammarFeedback is IDisposable disposableGrammar && !ReferenceEquals(GrammarFeedback, Conversation))
            {
                try { disposableGrammar.Dispose(); }
                catch (Exception error) { firstError ??= error; }
            }
            if (_ownsSpeechSynthesis)
                await DisposeServiceAsync(SpeechSynthesis, service => service.DisposeAsync(), error => firstError ??= error)
                    .ConfigureAwait(false);
            try { AudioPlayback.Dispose(); }
            catch (Exception error) { firstError ??= error; }
            if (firstError != null) throw firstError;
        }

        private static async Task DisposeServiceAsync<T>(T service, Func<T, Task> dispose, Action<Exception> recordError)
            where T : class
        {
            if (service == null) return;
            try
            {
                await dispose(service).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                recordError(error);
            }
        }
    }
}
