using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Translation;
using ClassroomAi.Llm;
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.ConsoleHost;

internal sealed class TutorHost : IProgress<string>
{
    public static async Task<int> RunAsync(string modelDirectory, bool loadDedicatedTranslator = true)
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        LlamaBackendRuntime.EnsureBackendConfigured(LlamaAcceleratorMode.Auto);
        var service = new LocalEnglishTutorService(new LocalTutorOptions(modelDirectory));
        LocalHunyuanTranslationService dedicatedTranslator = null;
        try
        {
            service.WarmUpInBackground();
            string parentDir = Path.GetDirectoryName(Path.GetFullPath(modelDirectory));
            string translatorDir = string.IsNullOrWhiteSpace(parentDir)
                ? null
                : Path.Combine(parentDir, "Translator");
            dedicatedTranslator = loadDedicatedTranslator && LocalHunyuanTranslationService.FindModelFile(translatorDir) != null
                ? new LocalHunyuanTranslationService(translatorDir)
                : null;
            dedicatedTranslator?.WarmUpInBackground();
            var progress = new TutorHost();
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                using var cancellation = new CancellationTokenSource();
                // Keep stdin responsive during model loading and prompt evaluation.
                Task current = Task.Run(() => ProcessAsync(service, dedicatedTranslator, progress, line, cancellation.Token));
                string command = Console.ReadLine();
                if (command != "done") cancellation.Cancel();
                await current;
                if (command == null) break;
            }
            return 0;
        }
        finally
        {
            Exception disposeError = null;
            if (dedicatedTranslator != null)
            {
                try { await dedicatedTranslator.DisposeAsync(); }
                catch (Exception ex) { disposeError = ex; }
            }
            try { await service.DisposeAsync(); }
            catch (Exception ex) { disposeError ??= ex; }
            if (disposeError != null) throw disposeError;
        }
    }

    public static async Task<int> RunTranslatorOnlyAsync(string translatorDirectory)
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        LlamaBackendRuntime.EnsureBackendConfigured(LlamaAcceleratorMode.Auto);
        var dedicatedTranslator = new LocalHunyuanTranslationService(translatorDirectory);
        try
        {
            dedicatedTranslator.WarmUpInBackground();
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                using var cancellation = new CancellationTokenSource();
                Task current = Task.Run(() => ProcessTranslationOnlyAsync(dedicatedTranslator, line, cancellation.Token));
                string command = Console.ReadLine();
                if (command != "done") cancellation.Cancel();
                await current;
                if (command == null) break;
            }
            return 0;
        }
        finally
        {
            await dedicatedTranslator.DisposeAsync();
        }
    }

    private static async Task ProcessTranslationOnlyAsync(
        LocalHunyuanTranslationService dedicatedTranslator,
        string line,
        CancellationToken token)
    {
        try
        {
            string cleanedLine = line.TrimStart('\uFEFF');
            using var json = JsonDocument.Parse(cleanedLine);
            var input = json.RootElement;
            if (input.TryGetProperty("TranslateText", out var translateText))
            {
                TranslationDirection direction = input.TryGetProperty("Direction", out var dirProp)
                    ? (TranslationDirection)dirProp.GetInt32()
                    : TranslationDirection.Auto;
                var request = new TranslationRequest(translateText.GetString(), direction);
                var result = await dedicatedTranslator.TranslateAsync(request, token);
                Send(new
                {
                    result.TranslatedText,
                    Direction = (int)result.Direction,
                    Status = (int)result.Status,
                    result.ProviderName
                });
            }
            else
            {
                Send(new { Error = "Translator worker only supports TranslateText requests." });
            }
        }
        catch (OperationCanceledException)
        {
            Send(new { Canceled = true });
        }
        catch (Exception error)
        {
            Send(new { Error = error.Message });
        }
    }

    private static async Task ProcessAsync(
        LocalEnglishTutorService service,
        LocalHunyuanTranslationService dedicatedTranslator,
        TutorHost progress,
        string line,
        CancellationToken token)
    {
        try
        {
            string cleanedLine = line.TrimStart('\uFEFF');
            using var json = JsonDocument.Parse(cleanedLine);
            var input = json.RootElement;
            if (input.TryGetProperty("WarmUp", out _))
            {
                await service.WarmUpAsync(token);
                var exec = service.ActiveExecutionInfo;
                if (exec != null)
                    Console.Error.WriteLine("[TutorHost] Local tutor backend: " + exec.Summary);
                Send(new
                {
                    Ready = true,
                    IsGpu = exec?.IsUsingGpu ?? false,
                    Device = exec?.Summary ?? "CPU"
                });
            }
            else if (input.TryGetProperty("ProbeGrammarLogit", out var probeText))
            {
                string ctx = input.TryGetProperty("ConversationContext", out var ctxProp)
                    ? (ctxProp.GetString() ?? string.Empty)
                    : string.Empty;
                var (pError, topToken, elapsedMs) = await service.ProbeSpokenGrammarLogitAsync(
                    probeText.GetString(), ctx, token);
                Send(new { ErrorProbability = pError, TopToken = topToken, ElapsedMs = elapsedMs });
            }
            else if (input.TryGetProperty("ClassifySolidSketchPrompt", out var sketchPrompt))
            {
                var (kind, confidence) = await service.ClassifySolidSketchAsync(sketchPrompt.GetString(), token);
                Send(new { Kind = kind, Confidence = confidence });
            }
            else if (input.TryGetProperty("TranslateText", out var translateText))
            {
                TranslationDirection direction = input.TryGetProperty("Direction", out var dirProp)
                    ? (TranslationDirection)dirProp.GetInt32()
                    : TranslationDirection.Auto;
                var request = new TranslationRequest(translateText.GetString(), direction);
                var result = dedicatedTranslator != null
                    ? await dedicatedTranslator.TranslateAsync(request, token)
                    : await service.TranslateAsync(request, token);
                Send(new
                {
                    result.TranslatedText,
                    Direction = (int)result.Direction,
                    Status = (int)result.Status,
                    result.ProviderName
                });
            }
            else if (input.TryGetProperty("SuggestHintsTutorReply", out var hintTutorReply))
            {
                var history = input.TryGetProperty("History", out var histProp)
                    ? histProp.Deserialize<ConversationMessage[]>()
                    : Array.Empty<ConversationMessage>();
                string lastStudent = input.TryGetProperty("LastStudentText", out var lastStuProp)
                    ? lastStuProp.GetString()
                    : string.Empty;
                string topic = input.TryGetProperty("ClassroomTopic", out var topicProp)
                    ? topicProp.GetString()
                    : string.Empty;
                TutorDifficultyLevel difficulty = input.TryGetProperty("Difficulty", out var diffProp)
                    ? (TutorDifficultyLevel)diffProp.GetInt32()
                    : TutorDifficultyLevel.Intermediate;
                var request = new ReplyHintRequest(hintTutorReply.GetString(), lastStudent, topic, difficulty, history);
                var hints = await service.SuggestRepliesAsync(request, token);
                Send(new { Hints = hints });
            }
            else if (input.TryGetProperty("StudentText", out var text))
            {
                var history = input.GetProperty("History").Deserialize<ConversationMessage[]>();
                string topic = input.GetProperty("ClassroomTopic").GetString();
                TutorDifficultyLevel difficulty = input.TryGetProperty("Difficulty", out var diffProp)
                    ? (TutorDifficultyLevel)diffProp.GetInt32()
                    : TutorDifficultyLevel.Intermediate;
                string tutorName = input.TryGetProperty("TutorName", out var nameProp)
                    ? nameProp.GetString()
                    : "Emma";
                string referenceContext = input.TryGetProperty("ReferenceContext", out var refProp)
                    ? refProp.GetString()
                    : null;
                var request = new TutorRequest(text.GetString(), topic, history,
                    difficulty: difficulty, tutorName: tutorName, referenceContext: referenceContext);
                var reply = await service.ReplyAsync(request, progress, token);
                Send(new { reply.Text });
            }
            else
            {
                var request = input.Deserialize<GrammarFeedbackRequest>();
                var result = await service.ReviewAsync(request, token);
                Send(new { result.Corrections });
            }
        }
        catch (OperationCanceledException)
        {
            Send(new { Canceled = true });
        }
        catch (Exception error)
        {
            Send(new { Error = error.Message });
        }
    }

    public void Report(string value) => Send(new { Chunk = value });

    private static void Send(object message) => Console.WriteLine(JsonSerializer.Serialize(message));
}
