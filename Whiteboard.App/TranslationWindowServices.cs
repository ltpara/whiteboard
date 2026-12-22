using ClassroomAi.Wpf;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;
using System;
using System.Threading.Tasks;
using System.Windows;

namespace Whiteboard.App
{
    internal sealed class TranslationWindowServices
    {
        private readonly object _gate = new object();
        private readonly bool _ownsVoiceServices;
        private readonly bool _ownsPlayback;
        private Task _disposeTask;

        public ITranslationService Translation { get; }
        public ITranslationService PreviewTranslation { get; }
        public bool EnableLivePreviewTranslation { get; }
        public ISpeechRecognitionService SpeechRecognition { get; }
        public ILocalSpeechSynthesisService SpeechSynthesis { get; }
        public IAudioPlaybackService AudioPlayback { get; }
        public Func<int, IAudioCaptureService> CreateAudioCapture { get; }
        public Func<int?> ResolveCaptureDeviceNumber { get; }
        public bool HasSpeechRecognitionModel { get; }
        public bool HasSpeechSynthesis { get; }
        public Action<Window> OpenSettings { get; }
        public Func<string> DescribeBackend { get; }
        public Func<bool> IsOnlineEnabled { get; }
        public Func<bool, Window, bool> SetOnlineMode { get; }
        public Action<string, string> InsertToWhiteboard { get; }
        public Action<WordFlashcardData> InsertWordFlashcard { get; }
        public Action OpenTutorWindow { get; }
        public Action<string> SendToTutorPractice { get; }
        public Action OnMinimizedToOrb { get; }
        public Func<Action<Guid, long, bool>, IDisposable> SubscribeTranslationQueueState { get; }
        public Func<bool> IsTutorReplyActive { get; }

        public TranslationWindowServices(
            ITranslationService translation,
            ITranslationService previewTranslation = null,
            ISpeechRecognitionService speechRecognition = null,
            ILocalSpeechSynthesisService speechSynthesis = null,
            IAudioPlaybackService audioPlayback = null,
            Func<int, IAudioCaptureService> createAudioCapture = null,
            Func<int?> resolveCaptureDeviceNumber = null,
            bool hasSpeechRecognitionModel = false,
            bool hasSpeechSynthesis = false,
            Action<Window> openSettings = null,
            Func<string> describeBackend = null,
            Func<bool> isOnlineEnabled = null,
            Action<string, string> insertToWhiteboard = null,
            bool ownsVoiceServices = true,
            bool ownsPlayback = true,
            Action openTutorWindow = null,
            Action<string> sendToTutorPractice = null,
            Action onMinimizedToOrb = null,
            Action<WordFlashcardData> insertWordFlashcard = null,
            Func<bool, Window, bool> setOnlineMode = null,
            bool enableLivePreviewTranslation = true,
            Func<Action<Guid, long, bool>, IDisposable> subscribeTranslationQueueState = null,
            Func<bool> isTutorReplyActive = null)
        {
            Translation = translation ?? throw new ArgumentNullException(nameof(translation));
            PreviewTranslation = enableLivePreviewTranslation ? (previewTranslation ?? translation) : previewTranslation;
            EnableLivePreviewTranslation = enableLivePreviewTranslation;
            SpeechRecognition = speechRecognition;
            SpeechSynthesis = speechSynthesis;
            AudioPlayback = audioPlayback;
            CreateAudioCapture = createAudioCapture;
            ResolveCaptureDeviceNumber = resolveCaptureDeviceNumber;
            HasSpeechRecognitionModel = hasSpeechRecognitionModel;
            HasSpeechSynthesis = hasSpeechSynthesis;
            OpenSettings = openSettings;
            DescribeBackend = describeBackend;
            IsOnlineEnabled = isOnlineEnabled;
            SetOnlineMode = setOnlineMode;
            InsertToWhiteboard = insertToWhiteboard;
            InsertWordFlashcard = insertWordFlashcard;
            OpenTutorWindow = openTutorWindow;
            SendToTutorPractice = sendToTutorPractice;
            OnMinimizedToOrb = onMinimizedToOrb;
            SubscribeTranslationQueueState = subscribeTranslationQueueState;
            IsTutorReplyActive = isTutorReplyActive;
            _ownsVoiceServices = ownsVoiceServices;
            _ownsPlayback = ownsPlayback;
        }

        public bool CanUseVoiceInput =>
            SpeechRecognition != null && CreateAudioCapture != null && HasSpeechRecognitionModel;

        public bool CanSpeak =>
            SpeechSynthesis != null && AudioPlayback != null && HasSpeechSynthesis;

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
            if (_ownsVoiceServices)
            {
                if (SpeechRecognition != null)
                {
                    try { await SpeechRecognition.DisposeAsync().ConfigureAwait(false); }
                    catch (Exception error) { firstError ??= error; }
                }
                if (SpeechSynthesis != null)
                {
                    try { await SpeechSynthesis.DisposeAsync().ConfigureAwait(false); }
                    catch (Exception error) { firstError ??= error; }
                }
            }
            if ((_ownsVoiceServices || _ownsPlayback) && AudioPlayback != null)
            {
                try { AudioPlayback.Dispose(); }
                catch (Exception error) { firstError ??= error; }
            }
            if (firstError != null) throw firstError;
        }
    }
}
