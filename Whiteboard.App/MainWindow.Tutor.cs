using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Resources;
using ClassroomAi.Core.Speech;
using ClassroomAi.Llm;
using ClassroomAi.Sherpa;
using ClassroomAi.SystemSpeech;
using ClassroomAi.Windows;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private TutorWindow _tutorWindow;

        private void TeachingTutor_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            FinishCanvasInteraction();

            if (_tutorWindow != null)
            {
                if (_tutorWindow.WindowState == WindowState.Minimized)
                    _tutorWindow.WindowState = WindowState.Normal;
                _tutorWindow.Activate();
                return;
            }

            try
            {
                var window = new TutorWindow(CreateTutorWindowServices()) { Owner = this };
                _tutorWindow = window;
                window.Closed += (closedSender, closedArgs) =>
                {
                    if (ReferenceEquals(_tutorWindow, window))
                        _tutorWindow = null;
                };
                window.Show();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Unable to open the AI English tutor window.", exception);
                ResourceMessage("AI 英语外教暂时无法启动。请检查本地模型组件和系统语音依赖。");
            }
        }

        private TutorWindowServices CreateTutorWindowServices()
        {
            string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string modelRoot = Path.Combine(localData, "ltpara", "Whiteboard", "Models", "ClassroomAi");
            string applicationModelRoot = modelRoot;
            string speechRoot = Path.Combine(applicationModelRoot, "ASR");
            string alignmentDirectory = Path.Combine(applicationModelRoot, "Alignment");
            string tutorDirectory = Path.Combine(applicationModelRoot, "Tutor");
            string profilePath = Path.Combine(localData, "ltpara", "Whiteboard", "AIClassroom", "audio-profiles.json");

            var localTutor = new LocalEnglishTutorService(new LocalTutorOptions(
                tutorDirectory, numberOfThreads: 4, contextSize: 3072));
            var recognizer = new VoskSpeechRecognitionService(new VoskSpeechRecognitionOptions(
                Path.Combine(speechRoot, "zh"), Path.Combine(speechRoot, "en"), numberOfThreads: 2));
            bool hasEnglishSpeechVoice;
            ILocalSpeechSynthesisService speechSynthesis = CreateSpeechSynthesisService(
                applicationModelRoot, out hasEnglishSpeechVoice);
            var audioPlayback = new WindowsAudioPlaybackService();
            var forcedAlignment = new SherpaForcedAlignmentService(
                new ForcedAlignmentOptions(alignmentDirectory, expectedSampleRate: 16000));
            var pronunciationAssessment = new UnavailablePronunciationAssessmentService();
            var profiles = new FileAudioQualityProfileStore(profilePath);
            return new TutorWindowServices(GetTranslationService(), recognizer, localTutor, localTutor,
                speechSynthesis, audioPlayback, forcedAlignment, pronunciationAssessment, profiles,
                deviceNumber => new WindowsAudioCaptureService(new WindowsAudioOptions(deviceNumber)),
                _document?.Title ?? string.Empty, applicationModelRoot, hasEnglishSpeechVoice);
        }

        private static ILocalSpeechSynthesisService CreateSpeechSynthesisService(
            string modelRoot, out bool hasEnglishSpeechVoice)
        {
            var systemSpeech = new SystemSpeechSynthesisService();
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
            if (Directory.Exists(ttsDirectory) && File.Exists(Path.Combine(ttsDirectory, "manifest.json")))
            {
                try
                {
                    ModelFileManifestValidator.ValidateDirectory(ttsDirectory);
                    var offlineSpeech = new OfflineSpeechSynthesisService(
                        new OfflineSpeechSynthesisOptions(ttsDirectory, "model.onnx",
                            numberOfThreads: 2, tokensFileName: "tokens.txt",
                            dataDirectoryName: "espeak-ng-data"));
                    hasEnglishSpeechVoice = true;
                    return new FallbackSpeechSynthesisService(offlineSpeech, systemSpeech);
                }
                catch (Exception exception)
                {
                    ApplicationLog.Error("The optional offline English speech model could not be loaded.", exception);
                }
            }

            return systemSpeech;
        }

        private void ResetTutorTool()
        {
            TutorWindow window = _tutorWindow;
            _tutorWindow = null;
            if (window != null && window.IsVisible)
                window.Close();
        }

    }
}
