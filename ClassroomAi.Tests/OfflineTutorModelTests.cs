using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using ClassroomAi.Llm;
using ClassroomAi.Sherpa;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Tests;

internal static partial class Program
{
    private static async Task RunInstalledOfflineTutorSmokeAsync(string modelRoot,
        string englishWaveFile, string chineseWaveFile)
    {
        string senseVoiceDirectory = Path.Combine(modelRoot, "ASR", "sensevoice");
        True(SenseVoiceSpeechRecognitionOptions.IsModelAvailable(senseVoiceDirectory),
            "Installed SenseVoice model is detected.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var recognizer = new SenseVoiceSpeechRecognitionService(
            new SenseVoiceSpeechRecognitionOptions(senseVoiceDirectory, numberOfThreads: 4));
        string englishText = null;
        try
        {
            foreach (var sample in new[]
            {
                (Path: englishWaveFile, Language: SpeechLanguage.English),
                (Path: chineseWaveFile, Language: SpeechLanguage.Chinese)
            })
            {
                SpeechRecognitionResult result = await recognizer.TranscribeAsync(
                    new SpeechRecognitionRequest(ReadWaveFile(sample.Path), sample.Language), timeout.Token);
                True(!string.IsNullOrWhiteSpace(result.Text) && result.Segments.Count > 0,
                    "Installed SenseVoice produces a nonempty transcript.");
                Equal(sample.Language, result.DetectedLanguage, "Recognition language matches the request.");
                Console.WriteLine($"OFFLINE_ASR_PASS language={sample.Language} text={result.Text}");
                if (sample.Language == SpeechLanguage.English) englishText = result.Text;
            }
        }
        finally { await recognizer.DisposeAsync(); }

        var tutor = new LocalEnglishTutorService(new LocalTutorOptions(Path.Combine(modelRoot, "Tutor"),
            numberOfThreads: 4, contextSize: 2048, maximumResponseTokens: 48,
            maximumHistoryMessages: 2, maximumMessageCharacters: 240));
        try
        {
            var request = new TutorRequest(englishText, "English conversation",
                Array.Empty<ConversationMessage>(), difficulty: TutorDifficultyLevel.Beginner);
            TutorReply reply = await tutor.ReplyAsync(request, timeout.Token);
            True(!string.IsNullOrWhiteSpace(reply.Text), "Installed local tutor generates a reply.");
            Console.WriteLine("OFFLINE_TUTOR_PASS text=" + reply.Text.Replace(Environment.NewLine, " "));
        }
        finally { await tutor.DisposeAsync(); }
        Console.WriteLine("OFFLINE_TUTOR_SMOKE status=PASS microphone=not_tested input=local_wav_files");
    }
}
