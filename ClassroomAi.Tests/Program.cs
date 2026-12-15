using ClassroomAi.Core.Translation;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Resources;
using ClassroomAi.Onnx;
using ClassroomAi.Sherpa;
using ClassroomAi.Llm;
using ClassroomAi.Windows;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Tests;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            RunCoreTests();
            await RunAudioQualityTests();
            await RunSpeechSynthesisFallbackTest();
            await RunCancellationTest();
            await RunMissingModelTest();

            string modelDirectory = GetModelDirectory(args);
            if (modelDirectory != null)
                await RunModelSmokeTest(modelDirectory);

            string[] fullModelSmokeArguments = GetFullModelSmokeArguments(args);
            if (fullModelSmokeArguments != null)
                await RunFullModelSmokeTest(fullModelSmokeArguments[0], fullModelSmokeArguments[1]);

            Console.WriteLine("Classroom AI module checks passed.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static async Task RunAudioQualityTests()
    {
        AudioClip ambient = CreatePcm16Clip(16000, 2, sampleIndex =>
            (short)(Math.Sin(sampleIndex * 2.0 * Math.PI * 190 / 16000) * 320));
        AudioClip spokenPhrase = CreatePcm16Clip(16000, 4, sampleIndex =>
        {
            int sampleRate = 16000;
            return sampleIndex < sampleRate * 2
                ? (short)(Math.Sin(sampleIndex * 2.0 * Math.PI * 190 / sampleRate) * 160)
                : (short)(Math.Sin(sampleIndex * 2.0 * Math.PI * 220 / sampleRate) * 6000);
        });
        AudioQualityProfile profile = AudioQualityCalibration.CreateProfile(
            "winmm:test-device", "Test microphone", "Near field", ambient, spokenPhrase,
            new DateTimeOffset(2026, 12, 15, 8, 0, 0, TimeSpan.Zero));
        True(profile.IsCalibrated, "Completed microphone calibration profile");
        AudioQualityReport calibrated = AudioQualityAnalyzer.Analyze(spokenPhrase, profile);
        Equal(AudioQualityStatus.Usable, calibrated.Status, "Audio meeting calibrated quality thresholds");
        AudioQualityReport uncalibrated = AudioQualityAnalyzer.Analyze(spokenPhrase, null);
        Equal(AudioQualityStatus.Uncalibrated, uncalibrated.Status, "Audio without a matching profile");

        var request = new PronunciationAssessmentRequest("The quick brown fox.", spokenPhrase,
            calibrated, Guid.NewGuid(), Guid.NewGuid());
        using (var assessmentService = new UnavailablePronunciationAssessmentService())
        {
            PronunciationAssessmentResult assessment = await assessmentService.AssessAsync(
                request, CancellationToken.None);
            Equal(PronunciationAssessmentStatus.EngineUnavailable, assessment.Status,
                "Usable audio without an authorized pronunciation scoring engine");
            Equal(0, assessment.Feedback.Count, "No fabricated pronunciation score");
        }

        string temporaryDirectory = CreateTemporaryDirectory();
        try
        {
            string profileFile = Path.Combine(temporaryDirectory, "audio-profiles.json");
            var store = new FileAudioQualityProfileStore(profileFile);
            store.SaveProfile(profile);
            IReadOnlyList<AudioQualityProfile> savedProfiles = store.LoadProfiles();
            Equal(1, savedProfiles.Count, "Saved microphone profile count");
            Equal(profile.DeviceId, savedProfiles[0].DeviceId, "Saved microphone identity");
            Equal(profile.Placement, savedProfiles[0].Placement, "Saved microphone placement");

            string traversalDirectory = Path.Combine(temporaryDirectory, "traversal");
            Directory.CreateDirectory(traversalDirectory);
            File.WriteAllText(Path.Combine(traversalDirectory, "manifest.json"),
                "{\"schemaVersion\":1,\"files\":[{\"path\":\"../outside.bin\",\"size\":0,\"sha256\":\"" +
                new string('0', 64) + "\"}]}");
            bool rejectedTraversal = false;
            try { ModelFileManifestValidator.ValidateDirectory(traversalDirectory); }
            catch (ModelResourceException) { rejectedTraversal = true; }
            True(rejectedTraversal, "Model package manifest cannot read outside its directory");
        }
        finally
        {
            Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    private static AudioClip CreatePcm16Clip(int sampleRate, int durationSeconds, Func<int, short> getSample)
    {
        int sampleCount = sampleRate * durationSeconds;
        byte[] pcm = new byte[sampleCount * 2];
        for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
        {
            short sample = getSample(sampleIndex);
            pcm[sampleIndex * 2] = (byte)(sample & 0xff);
            pcm[sampleIndex * 2 + 1] = (byte)((sample >> 8) & 0xff);
        }

        using var wave = new MemoryStream(44 + pcm.Length);
        using (var writer = new BinaryWriter(wave, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + pcm.Length);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(sampleRate);
            writer.Write(sampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(pcm.Length);
            writer.Write(pcm);
        }

        return new AudioClip(wave.ToArray(), sampleRate, 1, 16, TimeSpan.FromSeconds(durationSeconds));
    }

    private static async Task RunSpeechSynthesisFallbackTest()
    {
        var primary = new StubSpeechSynthesisService(new InvalidOperationException("Primary model unavailable."));
        var fallback = new StubSpeechSynthesisService(null);
        var service = new FallbackSpeechSynthesisService(primary, fallback);
        SpeechSynthesisResult result = await service.SynthesizeAsync("Hello, class.", CancellationToken.None);
        Equal("Hello, class.", result.Text, "Local speech fallback text");
        Equal(1, primary.CallCount, "Primary local speech calls");
        Equal(1, fallback.CallCount, "Fallback local speech calls");
        await service.DisposeAsync();
        True(primary.IsDisposed && fallback.IsDisposed, "Both local speech services are disposed");

        var cancelledPrimary = new StubSpeechSynthesisService(new OperationCanceledException());
        var unusedFallback = new StubSpeechSynthesisService(null);
        var cancelledService = new FallbackSpeechSynthesisService(cancelledPrimary, unusedFallback);
        bool cancellationPropagated = false;
        try
        {
            await cancelledService.SynthesizeAsync("Hello.", CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            cancellationPropagated = true;
        }
        True(cancellationPropagated, "Speech cancellation propagates");
        Equal(0, unusedFallback.CallCount, "Speech cancellation does not start fallback");
        await cancelledService.DisposeAsync();
    }

    private static void RunCoreTests()
    {
        Equal(TranslationDirection.ChineseToEnglish,
            LanguageDirectionDetector.Detect("請兩人一組，轮流提问。"), "Chinese direction");
        Equal(TranslationDirection.EnglishToChinese,
            LanguageDirectionDetector.Detect("Please turn to page twelve."), "English direction");
        Equal(TranslationDirection.EnglishToChinese,
            LanguageDirectionDetector.Detect("这是一个AI classroom example"), "Majority-English mixed input");
        Equal(TranslationDirection.ChineseToEnglish,
            LanguageDirectionDetector.Detect("这是AI课堂"), "Majority-Chinese mixed input");
        Equal(TranslationDirection.Unknown,
            LanguageDirectionDetector.Detect("AI你好"), "Ambiguous mixed input");
        Equal(TranslationDirection.Unknown,
            LanguageDirectionDetector.Detect("مرحبا"), "Unsupported script");
        True(LanguageDirectionDetector.IsNumericOrPunctuationOnly(" １２，345! 😀 "), "Numeric and punctuation input");
        True(!LanguageDirectionDetector.IsNumericOrPunctuationOnly("page 12"), "Text with digits");

        const string catalogJson = "{\"schemaVersion\":1,\"phrases\":[" +
            "{\"direction\":\"en-zh\",\"source\":\"Please turn to page twelve.\",\"translation\":\"请翻到第十二页。\",\"approval\":\"approved\"}," +
            "{\"direction\":\"zh-en\",\"source\":\"先别打开课本。\",\"translation\":\"Do not open your books yet.\",\"approval\":\"candidate\"}]}";
        using var phraseStream = new MemoryStream(Encoding.UTF8.GetBytes(catalogJson));
        ClassroomPhraseCatalog catalog = ClassroomPhraseCatalog.Load(phraseStream);
        True(catalog.TryTranslate("  PLEASE   TURN TO PAGE TWELVE? ",
            TranslationDirection.EnglishToChinese, out string knownPhrase), "Approved phrase match");
        Equal("请翻到第十二页。", knownPhrase, "Approved phrase output");
        True(!catalog.TryTranslate("先别打开课本。", TranslationDirection.ChineseToEnglish, out _),
            "Unapproved phrase must not be used");

        Guid sessionId = Guid.NewGuid();
        Guid turnId = Guid.NewGuid();
        var request = new TranslationRequest("AI你好", TranslationDirection.Auto, sessionId, turnId, revision: 12);
        var result = new TranslationResult(request, request.Text, TranslationDirection.Unknown,
            TranslationStatus.DirectionRequired, TimeSpan.Zero);
        Equal(sessionId, result.SessionId, "Session correlation");
        Equal(turnId, result.TurnId, "Turn correlation");
        Equal(12L, result.Revision, "Revision correlation");
    }

    private static async Task RunCancellationTest()
    {
        string temporaryDirectory = CreateTemporaryDirectory();
        var service = new MarianTranslationService(new MarianTranslationOptions(temporaryDirectory));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        bool cancelled = false;
        try
        {
            await service.TranslateAsync(new TranslationRequest("Hello", TranslationDirection.Auto), cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        finally
        {
            await service.DisposeAsync();
            Directory.Delete(temporaryDirectory, true);
        }

        True(cancelled, "Cancelled translation request");
    }

    private static async Task RunMissingModelTest()
    {
        string temporaryDirectory = CreateTemporaryDirectory();
        var service = new MarianTranslationService(new MarianTranslationOptions(temporaryDirectory));
        bool unavailable = false;
        try
        {
            await service.TranslateAsync(new TranslationRequest("请翻译这句话", TranslationDirection.ChineseToEnglish),
                CancellationToken.None);
        }
        catch (TranslationResourceException)
        {
            unavailable = true;
        }
        finally
        {
            await service.DisposeAsync();
            Directory.Delete(temporaryDirectory, true);
        }

        True(unavailable, "Missing translation model status");
    }

    private static async Task RunModelSmokeTest(string modelDirectory)
    {
        var service = new MarianTranslationService(new MarianTranslationOptions(modelDirectory));
        try
        {
            await TranslateAndPrint(service, TranslationDirection.EnglishToChinese,
                "Please turn to page twelve.");
            await TranslateAndPrint(service, TranslationDirection.ChineseToEnglish,
                "我最喜欢的科目是英语。");
            await TranslateAndPrint(service, TranslationDirection.EnglishToChinese,
                "There are thirteen students in the classroom, not thirty.");
            await TranslateAndPrint(service, TranslationDirection.ChineseToEnglish,
                "请两人一组，轮流提问。");
        }
        finally
        {
            await service.DisposeAsync();
        }
    }

    private static async Task RunFullModelSmokeTest(string modelRoot, string waveFilePath)
    {
        AudioClip audio = ReadWaveFile(waveFilePath);
        const string referenceText = "Ask not what your country can do for you, ask what you can do for your country.";

        var recognizer = new VoskSpeechRecognitionService(new VoskSpeechRecognitionOptions(
            Path.Combine(modelRoot, "ASR", "zh"),
            Path.Combine(modelRoot, "ASR", "en"),
            numberOfThreads: 1));
        try
        {
            SpeechRecognitionResult recognition = await recognizer.TranscribeAsync(
                new SpeechRecognitionRequest(audio, SpeechLanguage.English), CancellationToken.None);
            if (string.IsNullOrWhiteSpace(recognition.Text))
                throw new InvalidOperationException("The English Vosk smoke recording returned an empty transcript.");
            Console.WriteLine("English ASR smoke: " + recognition.Text);
        }
        finally
        {
            await recognizer.DisposeAsync();
        }

        var aligner = new SherpaForcedAlignmentService(new ForcedAlignmentOptions(
            Path.Combine(modelRoot, "Alignment"), expectedSampleRate: audio.SampleRate));
        try
        {
            ForcedAlignmentResult alignment = await aligner.AlignAsync(
                new ForcedAlignmentRequest(referenceText, audio), CancellationToken.None);
            if (alignment.Status != ForcedAlignmentStatus.Completed || alignment.Words.Count == 0)
                throw new InvalidOperationException("The MFA smoke recording was not aligned: " + alignment.Message);
            Console.WriteLine($"Forced alignment smoke: {alignment.Words.Count} words with timing only. No pronunciation score was produced.");
        }
        finally
        {
            await aligner.DisposeAsync();
        }

        var tutor = new LocalEnglishTutorService(new LocalTutorOptions(
            Path.Combine(modelRoot, "Tutor"), numberOfThreads: 2, contextSize: 2048,
            maximumResponseTokens: 64, maximumHistoryMessages: 2, maximumMessageCharacters: 240));
        try
        {
            var conversationRequest = new TutorRequest("Hello. Please ask me one short question about animals.",
                "English conversation", Array.Empty<ConversationMessage>());
            TutorReply reply = await tutor.ReplyAsync(conversationRequest, CancellationToken.None);
            if (string.IsNullOrWhiteSpace(reply.Text))
                throw new InvalidOperationException("The local tutor smoke test returned an empty reply.");
            Console.WriteLine("Local tutor smoke: " + reply.Text.Replace(Environment.NewLine, " "));

            var grammarRequest = new GrammarFeedbackRequest("I have two apple.", "", conversationRequest.SessionId,
                Guid.NewGuid());
            GrammarFeedbackResult grammar = await tutor.ReviewAsync(grammarRequest, CancellationToken.None);
            if (!string.Equals(grammar.OriginalText, grammarRequest.OriginalText, StringComparison.Ordinal))
                throw new InvalidOperationException("The grammar smoke test did not preserve the original text.");
            Console.WriteLine($"Grammar feedback smoke: {grammar.Corrections.Count} correction suggestions returned for the unchanged source sentence.");
        }
        finally
        {
            await tutor.DisposeAsync();
        }
    }

    private static AudioClip ReadWaveFile(string waveFilePath)
    {
        byte[] wave = File.ReadAllBytes(waveFilePath);
        if (wave.Length < 12 || Encoding.ASCII.GetString(wave, 0, 4) != "RIFF" ||
            Encoding.ASCII.GetString(wave, 8, 4) != "WAVE")
            throw new InvalidDataException("The AI classroom smoke recording is not a RIFF/WAVE file.");

        short encoding = 0;
        short channels = 0;
        short bitsPerSample = 0;
        int sampleRate = 0;
        byte[] samples = null;
        int offset = 12;
        while (offset + 8 <= wave.Length)
        {
            string chunkId = Encoding.ASCII.GetString(wave, offset, 4);
            int chunkLength = BitConverter.ToInt32(wave, offset + 4);
            if (chunkLength < 0 || offset + 8L + chunkLength > wave.Length)
                throw new InvalidDataException("The AI classroom smoke recording has an invalid WAV chunk length.");

            int chunkOffset = offset + 8;
            if (chunkId == "fmt " && chunkLength >= 16)
            {
                encoding = BitConverter.ToInt16(wave, chunkOffset);
                channels = BitConverter.ToInt16(wave, chunkOffset + 2);
                sampleRate = BitConverter.ToInt32(wave, chunkOffset + 4);
                bitsPerSample = BitConverter.ToInt16(wave, chunkOffset + 14);
            }
            else if (chunkId == "data")
            {
                samples = new byte[chunkLength];
                Buffer.BlockCopy(wave, chunkOffset, samples, 0, chunkLength);
            }

            offset += 8 + chunkLength + (chunkLength & 1);
        }

        if (encoding != 1 || channels != 1 || bitsPerSample != 16 || sampleRate <= 0 || samples == null)
            throw new InvalidDataException("The smoke audio must be mono PCM16 with a valid sample rate.");
        TimeSpan duration = TimeSpan.FromSeconds((double)samples.Length / (sampleRate * 2));
        return new AudioClip(wave, sampleRate, channels, bitsPerSample, duration);
    }

    private static async Task TranslateAndPrint(
        ITranslationService service,
        TranslationDirection direction,
        string text)
    {
        TranslationResult result = await service.TranslateAsync(
            new TranslationRequest(text, direction), CancellationToken.None);
        if (result.Status != TranslationStatus.Translated && result.Status != TranslationStatus.PhraseMatched)
            throw new InvalidOperationException("The model smoke test did not return a translation for: " + text);
        Console.WriteLine($"{direction}: {text} -> {result.TranslatedText} ({result.Elapsed.TotalMilliseconds:F0} ms)");
    }

    private static string GetModelDirectory(string[] args)
    {
        int optionIndex = Array.FindIndex(args, value => value == "--model-smoke");
        if (optionIndex < 0) return null;
        if (optionIndex + 1 >= args.Length)
            throw new ArgumentException("--model-smoke requires the Models/Translation directory.");
        return Path.GetFullPath(args[optionIndex + 1]);
    }

    private static string[] GetFullModelSmokeArguments(string[] args)
    {
        int optionIndex = Array.FindIndex(args, value => value == "--ai-classroom-smoke");
        if (optionIndex < 0) return null;
        if (optionIndex + 2 >= args.Length)
            throw new ArgumentException("--ai-classroom-smoke requires a model root and a PCM16 WAV recording.");
        return new[] { Path.GetFullPath(args[optionIndex + 1]), Path.GetFullPath(args[optionIndex + 2]) };
    }

    private static string CreateTemporaryDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "ClassroomAi.Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void Equal<T>(T expected, T actual, string name)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{name} failed. Expected {expected}, received {actual}.");
    }

    private static void True(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name + " failed.");
    }

    private sealed class StubSpeechSynthesisService : ILocalSpeechSynthesisService
    {
        private readonly Exception _error;

        public int CallCount { get; private set; }
        public bool IsDisposed { get; private set; }

        public StubSpeechSynthesisService(Exception error)
        {
            _error = error;
        }

        public Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            if (_error != null) throw _error;
            var audio = new AudioClip(Array.Empty<byte>(), 16000, 1, 16, TimeSpan.Zero);
            return Task.FromResult(new SpeechSynthesisResult(audio, text, TimeSpan.Zero));
        }

        public void Dispose()
        {
            IsDisposed = true;
        }

        public Task DisposeAsync()
        {
            Dispose();
            return Task.CompletedTask;
        }
    }
}
