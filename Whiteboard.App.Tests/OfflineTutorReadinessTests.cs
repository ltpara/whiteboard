using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using ClassroomAi.Windows;
using ClassroomAi.Wpf;
using System;
using System.IO;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void TutorReadinessDistinguishesRecognitionSpeechAndConversation()
        {
            var tutor = new TutorWindow(new TutorWindowServices(new AiRegressionTranslation(),
                new CoverageRecognition(), new CoverageConversation(), new RuleBasedGrammarFeedbackService(),
                new StubPhase3SpeechSynthesisService(), new StubPhase3AudioPlaybackService(), null, null,
                new FileAudioQualityProfileStore(Path.Combine(_directory, "readiness-profiles.json")),
                _ => new CoverageCapture(), "Readiness", _directory, true, hasNeuralSpeechModel: true));
            tutor.Show(); tutor.Hide();
            try
            {
                tutor.MicrophoneSelector.ItemsSource = Array.Empty<ClassroomAi.Windows.AudioInputDevice>();
                Call(tutor, "UpdateFeatureReadiness");
                Assert(tutor.SessionStatusText.Text.Contains("语音识别模型未安装"),
                    "Missing ASR is explicitly identified as speech recognition.");
                Assert(!tutor.SessionStatusText.Text.Contains("离线语音包未安装") &&
                    !tutor.SessionStatusText.Text.Contains("无可用英语语音"),
                    "Missing recognition does not report installed speech synthesis as unavailable.");
                Assert(tutor.SessionStatusText.Text.Contains("外教对话模型未安装"),
                    "Missing conversation is reported separately.");
                Assert(tutor.SessionStatusText.Text.Contains("连接或启用录音设备"),
                    "Missing hardware provides an actionable microphone message.");
                SetAiField(tutor, "_hasSenseVoiceModel", true);
                SetAiField(tutor, "_hasTutorModel", true);
                Call(tutor, "UpdateFeatureReadiness");
                Assert(!tutor.SessionStatusText.Text.Contains("模型未安装") &&
                    tutor.SessionStatusText.Text.Contains("麦克风"),
                    "Installed models clear model warnings while missing hardware remains visible.");
                Assert(!tutor.RecordButton.IsEnabled,
                    "Installing models does not enable recording without a microphone.");
                SetAiField(tutor, "_hasSenseVoiceModel", false);
                SetAiField(tutor, "_hasChineseSpeechModel", true);
                Call(tutor, "UpdateFeatureReadiness");
                Assert(tutor.SessionStatusText.Text.Contains("英语语音识别模型未安装"),
                    "A Chinese-only recognizer reports missing English recognition.");
            }
            finally { tutor.Close(); }
        }
    }
}
