using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Translation;
using ClassroomAi.Llm;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Tests;

internal static partial class Program
{
    private static void RunLlamaAcceleratorUnitTests()
    {
        // 1. Environment override parsing
        Equal(LlamaAcceleratorMode.Auto, LlamaBackendRuntime.ResolveEffectiveMode(LlamaAcceleratorMode.Auto, ""),
            "Empty env keeps Auto mode");
        Equal(LlamaAcceleratorMode.CpuOnly, LlamaBackendRuntime.ResolveEffectiveMode(LlamaAcceleratorMode.Auto, "cpu"),
            "cpu env forces CpuOnly");
        Equal(LlamaAcceleratorMode.CpuOnly, LlamaBackendRuntime.ResolveEffectiveMode(LlamaAcceleratorMode.Auto, "CpuOnly"),
            "CpuOnly env forces CpuOnly");
        Equal(LlamaAcceleratorMode.Auto, LlamaBackendRuntime.ResolveEffectiveMode(LlamaAcceleratorMode.CpuOnly, "vulkan"),
            "vulkan env switches to Auto");
        Equal(24, LlamaBackendRuntime.ResolveEffectiveGpuLayerOverride(null, "24"),
            "Valid integer GPU layer env override");
        Equal(0, LlamaBackendRuntime.ResolveEffectiveGpuLayerOverride(16, "0"),
            "Zero GPU layer env override");
        Equal(16, LlamaBackendRuntime.ResolveEffectiveGpuLayerOverride(16, "-5"),
            "Invalid negative GPU layer env keeps configured value");

        // 2. Fallback ladder construction
        var autoGpuLadder = LlamaBackendRuntime.BuildGpuLayerFallbackLadder(LlamaAcceleratorMode.Auto, null, gpuAvailable: true);
        True(autoGpuLadder.SequenceEqual(new[] { LlamaBackendRuntime.AllGpuLayersSentinel, 24, 12, 0 }),
            "Auto GPU ladder must end with CPU fallback 0");

        var autoNoGpuLadder = LlamaBackendRuntime.BuildGpuLayerFallbackLadder(LlamaAcceleratorMode.Auto, null, gpuAvailable: false);
        True(autoNoGpuLadder.SequenceEqual(new[] { 0 }),
            "Unavailable GPU must directly use CPU layer count 0");

        var cpuOnlyLadder = LlamaBackendRuntime.BuildGpuLayerFallbackLadder(LlamaAcceleratorMode.CpuOnly, 32, gpuAvailable: true);
        True(cpuOnlyLadder.SequenceEqual(new[] { 0 }),
            "CpuOnly mode must ignore GPU availability");

        var customGpuLadder = LlamaBackendRuntime.BuildGpuLayerFallbackLadder(LlamaAcceleratorMode.Auto, 20, gpuAvailable: true);
        True(customGpuLadder.SequenceEqual(new[] { 20, 10, 0 }),
            "Explicit GPU layer count must halve once then fall back to 0");

        // 3. Runtime device classification
        var vulkanInfo = LlamaBackendRuntime.ParseRuntimeDevices(true, new[] { "Vulkan0", "CPU" });
        True(vulkanInfo.IsGpuBackendLoaded && vulkanInfo.BackendKind == "Vulkan" && vulkanInfo.PrimaryGpuDeviceName == "Vulkan0",
            "Vulkan0 should be classified as active Vulkan GPU");

        var cpuInfo = LlamaBackendRuntime.ParseRuntimeDevices(false, new[] { "CPU" });
        True(!cpuInfo.IsGpuBackendLoaded && cpuInfo.BackendKind == "CPU" && cpuInfo.PrimaryGpuDeviceName == null,
            "CPU-only device list must report GPU unavailable");

        var unsupportedOffload = LlamaBackendRuntime.ParseRuntimeDevices(false, new[] { "Vulkan0", "CPU" });
        True(!unsupportedOffload.IsGpuBackendLoaded,
            "When llama_supports_gpu_offload is false, GPU must not be reported active");

        // 4. Execution summary formatting
        var gpuExec = new LlamaModelExecutionInfo(true, "Vulkan", "Vulkan0", LlamaBackendRuntime.AllGpuLayersSentinel, false, "", new[] { "Vulkan0", "CPU" });
        Equal("Vulkan (Vulkan0, gpuLayers=all)", gpuExec.Summary, "GPU execution summary");

        var fallbackExec = new LlamaModelExecutionInfo(false, "CPU", "CPU", 0, true, "out of VRAM", new[] { "Vulkan0", "CPU" });
        Equal("CPU (fallback: out of VRAM)", fallbackExec.Summary, "CPU fallback summary");

        // 5. Options validation
        var opts = new LocalTutorOptions(Path.GetTempPath(), acceleratorMode: LlamaAcceleratorMode.CpuOnly, gpuLayerCount: 0);
        Equal(LlamaAcceleratorMode.CpuOnly, opts.AcceleratorMode, "LocalTutorOptions stores AcceleratorMode");
        Equal(0, opts.GpuLayerCount, "LocalTutorOptions stores GpuLayerCount");

        bool invalidLayersThrew = false;
        try { _ = new LocalTutorOptions(Path.GetTempPath(), gpuLayerCount: -1); }
        catch (ArgumentOutOfRangeException) { invalidLayersThrew = true; }
        True(invalidLayersThrew, "Negative gpuLayerCount must throw ArgumentOutOfRangeException");
    }

    private static async Task RunGpuVsCpuBenchmarkAsync(string modelRoot)
    {
        if (string.IsNullOrWhiteSpace(modelRoot))
        {
            modelRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ltpara", "Whiteboard", "Models", "ClassroomAi");
        }
        string tutorDir = Path.Combine(modelRoot, "Tutor");
        string translatorDir = Path.Combine(modelRoot, "Translator");
        True(Directory.Exists(tutorDir), "Tutor model directory must exist: " + tutorDir);

        Console.WriteLine("=== LLAMA GPU (VULKAN) VS CPU FALLBACK BENCHMARK ===");
        Console.WriteLine("ModelRoot: " + modelRoot);

        // 1. Gemma 4 E2B on Auto (Vulkan GPU preferred)
        double tutorGpuReplyMs, tutorGpuGrammarMs, tutorGpuLoadMs;
        using (var tutorGpu = new LocalEnglishTutorService(new LocalTutorOptions(
            tutorDir, numberOfThreads: 6, contextSize: 4096,
            acceleratorMode: LlamaAcceleratorMode.Auto)))
        {
            var swLoad = Stopwatch.StartNew();
            await tutorGpu.WarmUpAsync(CancellationToken.None);
            swLoad.Stop();
            tutorGpuLoadMs = swLoad.Elapsed.TotalMilliseconds;
            Console.WriteLine($"[TUTOR AUTO] Backend={tutorGpu.ActiveExecutionInfo?.Summary} Load={tutorGpuLoadMs:F0}ms Devices=[{string.Join(", ", tutorGpu.ActiveExecutionInfo?.AvailableDevices ?? Array.Empty<string>())}]");
            True(tutorGpu.ActiveExecutionInfo != null, "Tutor execution info should be populated");

            var reply = await tutorGpu.ReplyAsync(
                new TutorRequest("Hi! I like reading science books about space.", "Science", Array.Empty<ConversationMessage>()),
                CancellationToken.None);
            tutorGpuReplyMs = reply.Elapsed.TotalMilliseconds;
            True(!string.IsNullOrWhiteSpace(reply.Text), "GPU tutor reply must not be empty");
            Console.WriteLine($"[TUTOR AUTO] Reply ({tutorGpuReplyMs:F0}ms): {reply.Text.Replace("\r", " ").Replace("\n", " ")}");

            var grammar = await tutorGpu.ReviewAsync(
                new GrammarFeedbackRequest("Yesterday I go to the library and read two book.", ""),
                CancellationToken.None);
            tutorGpuGrammarMs = grammar.Elapsed.TotalMilliseconds;
            True(grammar.Corrections.Count > 0, "GPU grammar review should detect mistakes");
            Console.WriteLine($"[TUTOR AUTO] Grammar ({tutorGpuGrammarMs:F0}ms): '{grammar.CorrectedText}' (corrections={grammar.Corrections.Count})");
        }

        // 2. HY-MT1.5-1.8B on Auto (Vulkan GPU preferred) if present
        if (LocalHunyuanTranslationService.FindModelFile(translatorDir) != null)
        {
            using var hyGpu = new LocalHunyuanTranslationService(translatorDir, numberOfThreads: 6, contextSize: 1024,
                acceleratorMode: LlamaAcceleratorMode.Auto);
            var trGpu = await hyGpu.TranslateAsync(
                new TranslationRequest("Never have I seen such a breathtaking sunrise on the top of the mountain.",
                    TranslationDirection.EnglishToChinese),
                CancellationToken.None);
            Console.WriteLine($"[HY-MT AUTO] Backend={hyGpu.ActiveExecutionInfo?.Summary} FirstCallWithLoad={trGpu.Elapsed.TotalMilliseconds:F0}ms => {trGpu.TranslatedText}");

            var trGpuWarm = await hyGpu.TranslateAsync(
                new TranslationRequest("在老师的帮助下，我的英语口语提高了很多。",
                    TranslationDirection.ChineseToEnglish),
                CancellationToken.None);
            Console.WriteLine($"[HY-MT AUTO] WarmCall={trGpuWarm.Elapsed.TotalMilliseconds:F0}ms => {trGpuWarm.TranslatedText}");
            True(!string.IsNullOrWhiteSpace(trGpuWarm.TranslatedText), "GPU HY-MT translation must not be empty");
        }

        // 3. Gemma 4 E2B on explicit CpuOnly fallback
        double tutorCpuReplyMs, tutorCpuGrammarMs, tutorCpuLoadMs;
        using (var tutorCpu = new LocalEnglishTutorService(new LocalTutorOptions(
            tutorDir, numberOfThreads: 6, contextSize: 4096,
            acceleratorMode: LlamaAcceleratorMode.CpuOnly)))
        {
            var swLoad = Stopwatch.StartNew();
            await tutorCpu.WarmUpAsync(CancellationToken.None);
            swLoad.Stop();
            tutorCpuLoadMs = swLoad.Elapsed.TotalMilliseconds;
            Console.WriteLine($"[TUTOR CPU ] Backend={tutorCpu.ActiveExecutionInfo?.Summary} Load={tutorCpuLoadMs:F0}ms");
            True(tutorCpu.ActiveExecutionInfo != null && !tutorCpu.ActiveExecutionInfo.IsUsingGpu,
                "CpuOnly tutor must report IsUsingGpu=false");

            var reply = await tutorCpu.ReplyAsync(
                new TutorRequest("Hi! I like reading science books about space.", "Science", Array.Empty<ConversationMessage>()),
                CancellationToken.None);
            tutorCpuReplyMs = reply.Elapsed.TotalMilliseconds;
            True(!string.IsNullOrWhiteSpace(reply.Text), "CPU tutor reply must not be empty");
            Console.WriteLine($"[TUTOR CPU ] Reply ({tutorCpuReplyMs:F0}ms): {reply.Text.Replace("\r", " ").Replace("\n", " ")}");

            var grammar = await tutorCpu.ReviewAsync(
                new GrammarFeedbackRequest("Yesterday I go to the library and read two book.", ""),
                CancellationToken.None);
            tutorCpuGrammarMs = grammar.Elapsed.TotalMilliseconds;
            True(grammar.Corrections.Count > 0, "CPU grammar review should detect mistakes");
            Console.WriteLine($"[TUTOR CPU ] Grammar ({tutorCpuGrammarMs:F0}ms): '{grammar.CorrectedText}' (corrections={grammar.Corrections.Count})");
        }

        if (LocalHunyuanTranslationService.FindModelFile(translatorDir) != null)
        {
            using var hyCpu = new LocalHunyuanTranslationService(translatorDir, numberOfThreads: 6, contextSize: 1024,
                acceleratorMode: LlamaAcceleratorMode.CpuOnly);
            await hyCpu.TranslateAsync(
                new TranslationRequest("Good morning, everyone!", TranslationDirection.EnglishToChinese),
                CancellationToken.None);
            var trCpuWarm = await hyCpu.TranslateAsync(
                new TranslationRequest("在老师的帮助下，我的英语口语提高了很多。",
                    TranslationDirection.ChineseToEnglish),
                CancellationToken.None);
            Console.WriteLine($"[HY-MT CPU ] Backend={hyCpu.ActiveExecutionInfo?.Summary} WarmCall={trCpuWarm.Elapsed.TotalMilliseconds:F0}ms => {trCpuWarm.TranslatedText}");
            True(hyCpu.ActiveExecutionInfo != null && !hyCpu.ActiveExecutionInfo.IsUsingGpu,
                "CpuOnly HY-MT must report IsUsingGpu=false");
        }

        Console.WriteLine($"=== SUMMARY: Tutor Reply CPU/GPU speedup = {(tutorCpuReplyMs / Math.Max(1.0, tutorGpuReplyMs)):F2}x, Grammar speedup = {(tutorCpuGrammarMs / Math.Max(1.0, tutorGpuGrammarMs)):F2}x ===");
    }
}
