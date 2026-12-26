using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using ClassroomAi.Sherpa;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Tests;

internal static partial class Program
{
    private static void RunOfflineSpeechOptionsTests()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            var options = new OfflineSpeechSynthesisOptions(directory, "model.onnx");
            Equal(0.6f, options.SilenceScale, "Neural speech default pause scale");
            foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, 0f, 3f })
            {
                bool rejected = false;
                try { _ = new OfflineSpeechSynthesisOptions(directory, "model.onnx", silenceScale: invalid); }
                catch (ArgumentOutOfRangeException) { rejected = true; }
                True(rejected, "Rejects invalid speech pause scale");
            }

            float pause = float.NaN;
            using (var service = new OfflineSpeechSynthesisService(new OfflineSpeechSynthesisOptions(
                directory, "model.onnx", silenceScaleProvider: () => pause)))
            {
                MethodInfo resolve = typeof(OfflineSpeechSynthesisService).GetMethod("ResolveSilenceScale",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Equal(0.6f, (float)resolve.Invoke(service, null), "Invalid provider pause uses configured default");
                pause = 0.01f;
                Equal(0.1f, (float)resolve.Invoke(service, null), "Provider pause lower bound");
                pause = 5f;
                Equal(2f, (float)resolve.Invoke(service, null), "Provider pause upper bound");
            }

            MethodInfo resolveKokoroSpeed = typeof(OfflineSpeechSynthesisService).GetMethod("ResolveEffectiveKokoroSpeed",
                BindingFlags.Static | BindingFlags.NonPublic);
            Equal(0.95f, (float)resolveKokoroSpeed.Invoke(null, new object[] { 0.78f, new[] { new[] { 1, 2, 3, 4 } } }),
                "Short isolated word clamps slow Kokoro speed to avoid leading-vowel hallucination");
            Equal(1.10f, (float)resolveKokoroSpeed.Invoke(null, new object[] { 1.10f, new[] { new[] { 1, 2, 3, 4 } } }),
                "Short isolated word keeps faster requested speed");
            Equal(0.78f, (float)resolveKokoroSpeed.Invoke(null, new object[] { 0.78f, new[] { new int[20] } }),
                "Full sentence retains 0.78x slow demonstration speed");

            string preferred = Path.Combine(directory, "packaged");
            string shared = Path.Combine(directory, "shared");
            Directory.CreateDirectory(preferred);
            Directory.CreateDirectory(shared);
            foreach (string name in new[] { "manifest.json", "tokens.txt", "model.int8.onnx" })
                File.WriteAllText(Path.Combine(shared, name), string.Empty);
            Equal(shared, OfflineSpeechSynthesisOptions.ResolveModelDirectory(preferred, shared),
                "Incomplete packaged speech directory uses shared model");
            foreach (string name in new[] { "manifest.json", "tokens.txt", "model.int8.onnx" })
                File.WriteAllText(Path.Combine(preferred, name), string.Empty);
            Equal(preferred, OfflineSpeechSynthesisOptions.ResolveModelDirectory(preferred, shared),
                "Complete preferred speech model keeps priority");

            string sentence = new string('a', 112) + ", " + new string('b', 60) + " together.";
            IReadOnlyList<string> chunks = SpeechSentenceSplitter.SplitIntoSentences(sentence);
            Equal(1, chunks.Count, "Keeps medium-length sentence context across a comma");
            Equal(sentence, chunks[0], "Sentence context is preserved without changing text");
            Equal(1, SpeechSentenceSplitter.SplitIntoSentences(
                "Please introduce the U.S. student who is joining our class today.").Count,
                "Dotted acronym before a lowercase continuation keeps the spoken sentence together");
            var incremental = new SpeechSentenceSplitter.IncrementalSentenceBuffer();
            Equal(1, incremental.Append(new string('a', 180) + ", another phrase").Count,
                "Long streamed clauses still start speaking before the reply ends");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static async Task RunSpeechDiagnosticsTests()
    {
        int failureCount = 0;
        var primary = new DiagnosticSpeechService("Kokoro", new InvalidOperationException("Model integrity failure."));
        var fallback = new DiagnosticSpeechService("Windows 系统语音");
        using (var service = new FallbackSpeechSynthesisService(primary, fallback, _ => failureCount++))
        {
            SpeechSynthesisResult result = await service.SynthesizeAsync("Hello, class.", CancellationToken.None);
            Equal(1, failureCount, "Speech fallback reports the primary failure");
            Equal("Windows 系统语音", result.EngineName, "Speech result records the engine that generated audio");
            True(result.UsedFallback, "Speech result records degradation");
            Equal("Model integrity failure.", result.FallbackReason, "Speech result preserves degradation reason");
            await service.DisposeAsync();
        }

        using (var service = new FallbackSpeechSynthesisService(new DiagnosticSpeechService("Kokoro"),
            new DiagnosticSpeechService("Windows 系统语音"), _ => throw new Exception("Unexpected fallback.")))
        {
            SpeechSynthesisResult result = await service.SynthesizeAsync("Hello.", CancellationToken.None);
            Equal("Kokoro", result.EngineName, "Primary success preserves engine metadata");
            True(!result.UsedFallback, "Primary success is not marked degraded");
            await service.DisposeAsync();
        }

        using (var service = new FallbackSpeechSynthesisService(new DiagnosticSpeechService("Kokoro",
            new InvalidOperationException("Primary failed.")), new DiagnosticSpeechService("Windows 系统语音"),
            _ => throw new Exception("Logger failed.")))
        {
            True((await service.SynthesizeAsync("Hello.", CancellationToken.None)).UsedFallback,
                "A failing diagnostic callback does not prevent recovery");
            await service.DisposeAsync();
        }

        var english = new DiagnosticSpeechService("Kokoro");
        var chinese = new DiagnosticSpeechService("Kokoro", usedFallback: true, fallbackReason: "Chinese model failed.");
        using (var service = new LanguageRoutingSpeechSynthesisService(english, chinese))
        {
            await service.WarmUpAsync(CancellationToken.None);
            Equal(1, english.WarmupCount, "English speech is prewarmed");
            Equal(1, chinese.WarmupCount, "Chinese speech is prewarmed");
            SpeechSynthesisResult result = await service.SynthesizeAsync("Good job! 你真棒。", CancellationToken.None);
            Equal("Kokoro", result.EngineName, "Mixed speech keeps engine metadata");
            True(result.UsedFallback, "Mixed speech keeps segment degradation metadata");
            Equal("Chinese model failed.", result.FallbackReason, "Mixed speech keeps segment degradation reason");
            await service.DisposeAsync();
        }
    }

    private static async Task RunOfflineSpeechModelSmokeAsync(string modelRoot, string outputDirectory)
    {
        modelRoot = Path.GetFullPath(modelRoot);
        outputDirectory = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(outputDirectory);
        string enDirectory = Path.Combine(modelRoot, "TTS", "en");
        string zhDirectory = Path.Combine(modelRoot, "TTS", "zh");
        True(OfflineSpeechSynthesisOptions.IsModelAvailable(enDirectory), "Real English model is installed");
        True(OfflineSpeechSynthesisOptions.IsModelAvailable(zhDirectory), "Real Chinese model is installed");

        int speaker = 21;
        float speed = 0.95f;
        float pause = 0.6f;
        int threads = Math.Max(2, Math.Min(6, Environment.ProcessorCount / 2));
        using var english = new OfflineSpeechSynthesisService(new OfflineSpeechSynthesisOptions(
            enDirectory, OfflineSpeechSynthesisOptions.ResolveModelFileName(enDirectory),
            numberOfThreads: threads, speakerId: 21, modelKind: OfflineTtsModelKind.Kokoro,
            lexiconFileName: "lexicon-us-en.txt,lexicon-gb-en.txt", voicesFileName: "voices.bin",
            speakerIdProvider: () => speaker, speedProvider: () => speed, silenceScaleProvider: () => pause));
        using var chinese = new OfflineSpeechSynthesisService(new OfflineSpeechSynthesisOptions(
            zhDirectory, OfflineSpeechSynthesisOptions.ResolveModelFileName(zhDirectory),
            numberOfThreads: threads, speakerId: 4, modelKind: OfflineTtsModelKind.Kokoro,
            language: "zh", dataDirectoryName: null, voicesFileName: "voices.bin",
            lexiconFileName: "lexicon-us-en.txt,lexicon-zh.txt", chineseSpeakerIdProvider: () => 4,
            speedProvider: () => speed, silenceScaleProvider: () => pause));
        var report = new List<string> { "sample\tengine\tspeaker\tspeed\tpause\tduration_seconds\tsynthesis_ms\trms\ttext" };
        var watch = Stopwatch.StartNew();
        await english.WarmUpAsync(CancellationToken.None);
        Console.WriteLine($"TTS_WARMUP language=en elapsed_ms={watch.ElapsedMilliseconds}");
        watch.Restart();
        await chinese.WarmUpAsync(CancellationToken.None);
        Console.WriteLine($"TTS_WARMUP language=zh elapsed_ms={watch.ElapsedMilliseconds}");

        async Task<SpeechSynthesisResult> SaveAsync(string name, string text, ILocalSpeechSynthesisService service, int voice)
        {
            SpeechSynthesisResult result = await service.SynthesizeAsync(text, CancellationToken.None);
            True(result.EngineName.Contains("Kokoro", StringComparison.Ordinal), "Real model reports Kokoro");
            True(!result.UsedFallback, "Real model generates speech without Windows fallback");
            Equal(24000, result.Audio.SampleRate, "Neural speech preserves native sample rate");
            Equal(16, result.Audio.BitsPerSample, "Neural speech uses PCM16");
            True(result.Audio.Duration.TotalSeconds > 0.1, "Real model produces nonempty audio");
            AudioQualityReport quality = AudioQualityAnalyzer.Analyze(result.Audio, null);
            True(quality.OverallRms > 0.001, "Real speech contains audible samples");
            File.WriteAllBytes(Path.Combine(outputDirectory, name + ".wav"), result.Audio.CopyWaveData());
            report.Add(string.Join("\t", name, result.EngineName, voice,
                speed.ToString("F2", CultureInfo.InvariantCulture), pause.ToString("F2", CultureInfo.InvariantCulture),
                result.Audio.Duration.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture),
                result.Elapsed.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture),
                quality.OverallRms.ToString("F4", CultureInfo.InvariantCulture), text));
            Console.WriteLine($"TTS_SAMPLE name={name} duration={result.Audio.Duration.TotalSeconds:F2}s elapsed={result.Elapsed.TotalMilliseconds:F0}ms rms={quality.OverallRms:F3}");
            return result;
        }

        foreach (var sample in new[]
        {
            ("emma_greeting", "Hello! I'm Emma, your English tutor. Let's practice speaking together today!"),
            ("emma_comparison", "Hello! How was your day? Let's practice speaking together today!"),
            ("emma_question", "How was your day? Would you like to tell me about your favourite animal?"),
            ("emma_encouragement", "That's a great answer! Take your time, and let's try it once more."),
            ("emma_numbers", "The lesson starts at 9:30. You need three books, and the ticket costs $3.50."),
            ("emma_long_sentence", "When you have finished reading the story, tell me which character you liked best and explain why you chose that character."),
            ("emma_pronunciation", "Think about the three things you can see through the window."),
            ("emma_word", "water")
        })
            await SaveAsync(sample.Item1, sample.Item2, english, speaker);
        speed = 0.78f;
        await SaveAsync("emma_slow_demo", "Think about the three things you can see through the window.", english, speaker);
        speed = 0.95f;
        foreach (var voice in new[] { (3, "heart"), (26, "george") })
        {
            speaker = voice.Item1;
            await SaveAsync(voice.Item2 + "_greeting",
                "Hello! How was your day? Let's practice speaking together today!", english, speaker);
        }
        speaker = 21;
        foreach (float scale in new[] { 0.25f, 0.6f, 1.0f })
        {
            pause = scale;
            await SaveAsync("emma_pause_" + scale.ToString("F2", CultureInfo.InvariantCulture),
                "You did a great job. Let's try another sentence.", english, speaker);
        }
        pause = 0.6f;
        await SaveAsync("chinese_greeting", "你好！我们一起练习英语。慢慢来，你可以做到。", chinese, 4);
        await SaveAsync("chinese_numbers", "今天是十二月二十六日，上午九点半开始上课。", chinese, 4);
        using (var mixed = new LanguageRoutingSpeechSynthesisService(english, chinese))
            await SaveAsync("mixed_classroom", "Good job! 你说得很清楚。Let's try again.", mixed, speaker);
        File.WriteAllLines(Path.Combine(outputDirectory, "report.tsv"), report, new UTF8Encoding(false));
        WriteOfflineSpeechAuditionPage(outputDirectory, report);
        await english.DisposeAsync();
        await chinese.DisposeAsync();
        Console.WriteLine($"TTS_MODEL_SMOKE status=PASS samples={report.Count - 1} output={outputDirectory}");
    }

    private static void WriteOfflineSpeechAuditionPage(string directory, IReadOnlyList<string> report)
    {
        var names = new Dictionary<string, string>
        {
            ["emma_greeting"] = "Emma 的课堂问候",
            ["emma_comparison"] = "Emma 英音女声的同句对比",
            ["heart_greeting"] = "Heart 美音女声的同句对比",
            ["george_greeting"] = "George 英音男声的同句对比",
            ["emma_question"] = "问句与邀请",
            ["emma_encouragement"] = "鼓励与反馈",
            ["emma_numbers"] = "时间、数字与金额",
            ["emma_long_sentence"] = "完整长句",
            ["emma_pronunciation"] = "英语发音示范",
            ["emma_word"] = "单词独立示范",
            ["emma_slow_demo"] = "慢速跟读示范",
            ["chinese_greeting"] = "中文课堂问候",
            ["chinese_numbers"] = "中文日期与时间",
            ["mixed_classroom"] = "中英混合课堂反馈"
        };
        var page = new StringBuilder("""
            <!doctype html><html lang="zh-CN"><meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1">
            <title>离线外教语音试听</title>
            <style>
            body{margin:0;background:#f1f5f9;color:#0f172a;font:16px/1.6 "Microsoft YaHei",sans-serif}
            main{max-width:1080px;margin:40px auto;padding:0 24px}h1{font-size:30px;margin:0 0 12px}
            .intro{color:#475569;margin-bottom:28px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(300px,1fr));gap:18px}
            article{background:white;border:1px solid #e2e8f0;border-radius:16px;padding:20px}h2{font-size:18px;margin:0 0 12px}
            p{margin:12px 0}small{color:#64748b}audio{width:100%;margin-top:12px}a{color:#2563eb;text-decoration:none}
            </style><main><h1>离线外教语音试听</h1>
            <p class="intro">这些音频均由本机 Kokoro 模型生成，朗读无需在线语音服务。保留 Emma 英音作为默认声音。
            可以对比不同音色、慢速示范和句间停顿。自然度需通过试听确认，合成耗时受设备性能影响。</p><div class="grid">
            """);
        foreach (string row in report.Skip(1))
        {
            string[] columns = row.Split('\t');
            string name = columns[0];
            string title = names.TryGetValue(name, out string value) ? value
                : "Emma 的句间停顿对比 " + columns[4] + "x";
            string text = System.Net.WebUtility.HtmlEncode(columns[8]);
            page.Append($"""
                <article><h2>{System.Net.WebUtility.HtmlEncode(title)}</h2><p>{text}</p>
                <small>语速 {columns[3]}x · 停顿 {columns[4]}x<br>音频 {columns[5]} 秒 · 合成 {columns[6]} 毫秒</small>
                <audio controls preload="none" src="{name}.wav"></audio><p><a href="{name}.wav" download>下载音频</a></p></article>
                """);
        }
        page.Append("</div></main></html>");
        File.WriteAllText(Path.Combine(directory, "index.html"), page.ToString(), new UTF8Encoding(false));
    }

    private sealed class DiagnosticSpeechService : ILocalSpeechSynthesisService, ISpeechSynthesisWarmup
    {
        private readonly string _engineName;
        private readonly Exception _error;
        private readonly bool _usedFallback;
        private readonly string _fallbackReason;
        public int WarmupCount { get; private set; }

        public DiagnosticSpeechService(string engineName, Exception error = null,
            bool usedFallback = false, string fallbackReason = null)
        {
            _engineName = engineName;
            _error = error;
            _usedFallback = usedFallback;
            _fallbackReason = fallbackReason;
        }

        public Task WarmUpAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            WarmupCount++;
            return Task.CompletedTask;
        }

        public Task<SpeechSynthesisResult> SynthesizeAsync(string text, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_error != null) throw _error;
            AudioClip clip = CreatePcm16Clip(16000, 1, index => (short)(Math.Sin(index / 10.0) * 3000));
            return Task.FromResult(new SpeechSynthesisResult(clip, text, TimeSpan.Zero,
                _engineName, _usedFallback, _fallbackReason));
        }

        public void Dispose() { }
        public Task DisposeAsync() => Task.CompletedTask;
    }
}
