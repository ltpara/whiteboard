using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Translation;
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Whiteboard.App
{
    // LLamaSharp's native bindings require the modern .NET runtime. Keep one local
    // worker per tutor window and serialize inference so the weights stay loaded.
    internal sealed class TutorProcessService : ILocalConversationService, IGrammarFeedbackService, ITranslationService, IReplyHintService
    {
        private readonly string _modelDirectory;
        private readonly SemaphoreSlim _queue = new SemaphoreSlim(1, 1);
        private readonly RuleBasedGrammarFeedbackService _fallback = new RuleBasedGrammarFeedbackService();
        private Process _worker;
        private volatile bool _disposed;

        public TutorProcessService(string modelDirectory) => _modelDirectory = modelDirectory;

        public bool IsModelAvailable =>
            !string.IsNullOrWhiteSpace(_modelDirectory) &&
            File.Exists(Path.Combine(_modelDirectory, "manifest.json")) &&
            File.Exists(Path.Combine(_modelDirectory, "qwen2.5-1.5b-instruct-q4_k_m.gguf"));

        public async Task<(string Kind, double Confidence)> ClassifySolidSketchAsync(
            string featurePrompt, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(featurePrompt) || !IsModelAvailable)
                return (string.Empty, 0.0);

            JsonElement response = await ExchangeAsync(
                new { ClassifySolidSketchPrompt = featurePrompt },
                null,
                token).ConfigureAwait(false);
            string kind = response.TryGetProperty("Kind", out JsonElement k) ? (k.GetString() ?? string.Empty) : string.Empty;
            double confidence = response.TryGetProperty("Confidence", out JsonElement c) && c.ValueKind == JsonValueKind.Number
                ? c.GetDouble()
                : 0.0;
            return (kind, confidence);
        }

        public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (!IsModelAvailable)
                throw new TranslationResourceException("本地 Qwen 外教模型未安装。");

            var clock = Stopwatch.StartNew();
            JsonElement response = await ExchangeAsync(
                new { TranslateText = request.Text, Direction = (int)request.Direction },
                null,
                token).ConfigureAwait(false);
            string translated = response.GetProperty("TranslatedText").GetString();
            TranslationDirection direction = (TranslationDirection)response.GetProperty("Direction").GetInt32();
            TranslationStatus status = (TranslationStatus)response.GetProperty("Status").GetInt32();
            string provider = response.TryGetProperty("ProviderName", out JsonElement p) ? p.GetString() : "本地 Qwen";
            return new TranslationResult(request, translated, direction, status, clock.Elapsed, provider);
        }

        public Task<TutorReply> ReplyAsync(TutorRequest request, CancellationToken token) =>
            ReplyAsync(request, null, token);

        public async Task<System.Collections.Generic.IReadOnlyList<string>> SuggestRepliesAsync(
            ReplyHintRequest request, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (!IsModelAvailable) return Array.Empty<string>();

            JsonElement response = await ExchangeAsync(
                new
                {
                    SuggestHintsTutorReply = request.TutorReply,
                    request.LastStudentText,
                    request.ClassroomTopic,
                    Difficulty = (int)request.Difficulty,
                    request.History
                },
                null,
                token).ConfigureAwait(false);
            string[] hints = response.TryGetProperty("Hints", out JsonElement hintsProp)
                ? hintsProp.Deserialize<string[]>()
                : null;
            return hints ?? Array.Empty<string>();
        }

        public async Task<TutorReply> ReplyAsync(TutorRequest request, IProgress<string> progress, CancellationToken token)
        {
            var clock = Stopwatch.StartNew();
            JsonElement response = await ExchangeAsync(request, progress, token).ConfigureAwait(false);
            return new TutorReply(request, response.GetProperty("Text").GetString(), clock.Elapsed);
        }

        public async Task<GrammarFeedbackResult> ReviewAsync(GrammarFeedbackRequest request, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (!IsModelAvailable)
                return await _fallback.ReviewAsync(request, token).ConfigureAwait(false);
            var clock = Stopwatch.StartNew();
            try
            {
                JsonElement response = await ExchangeAsync(request, null, token).ConfigureAwait(false);
                var corrections = response.GetProperty("Corrections").Deserialize<GrammarCorrection[]>();
                return new GrammarFeedbackResult(request, corrections,
                    GrammarCorrectionValidator.Apply(request.OriginalText, corrections), clock.Elapsed);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                ApplicationLog.Error("Local Qwen grammar review failed; falling back to K12 rule engine.", error);
                return await _fallback.ReviewAsync(request, token).ConfigureAwait(false);
            }
        }

        private async Task<JsonElement> ExchangeAsync(object request, IProgress<string> progress, CancellationToken token)
        {
            await _queue.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (_disposed) throw new ObjectDisposedException(nameof(TutorProcessService));
                return await Task.Run(() => Exchange(request, progress, token), token).ConfigureAwait(false);
            }
            finally { _queue.Release(); }
        }

        private JsonElement Exchange(object request, IProgress<string> progress, CancellationToken token)
        {
            if (_worker == null || _worker.HasExited)
            {
                _worker?.Dispose();
                string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TutorHost");
                _worker = Process.Start(new ProcessStartInfo
                {
                    FileName = Path.Combine(directory, "ClassroomAi.ConsoleHost.exe"),
                    Arguments = "--tutor \"" + _modelDirectory + "\"",
                    WorkingDirectory = directory,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8
                });
                _worker.BeginErrorReadLine();
            }
            Process worker = _worker;
            try
            {
                // System.Text.Json escapes non-ASCII input, including Chinese course titles.
                worker.StandardInput.WriteLine(JsonSerializer.Serialize(request));
                int acknowledged = 0;
                void Acknowledge(string command)
                {
                    if (Interlocked.Exchange(ref acknowledged, 1) == 0) SendControl(worker, command);
                }
                using (token.Register(() => Acknowledge("cancel")))
                {
                    string line;
                    while ((line = worker.StandardOutput.ReadLine()) != null)
                    {
                        using var json = JsonDocument.Parse(line);
                        JsonElement message = json.RootElement;
                        if (message.TryGetProperty("Chunk", out var chunk))
                        {
                            if (!token.IsCancellationRequested) progress?.Report(chunk.GetString());
                            continue;
                        }
                        Acknowledge("done");
                        token.ThrowIfCancellationRequested();
                        if (message.TryGetProperty("Error", out var error))
                            throw new InvalidOperationException(error.GetString());
                        return message.Clone();
                    }
                }
                throw new IOException("本地外教进程已退出，请检查 .NET 10 x64 运行时和模型文件。");
            }
            catch (OperationCanceledException) { throw; }
            catch
            {
                CloseWorker();
                throw;
            }
        }

        private static void SendControl(Process worker, string command)
        {
            try { worker.StandardInput.WriteLine(command); }
            catch (IOException) { }
            catch (InvalidOperationException) { }
        }

        private void CloseWorker()
        {
            if (_worker == null) return;
            using (Process worker = _worker)
            {
                _worker = null;
                try { worker.StandardInput.Close(); }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }

                try
                {
                    if (!worker.HasExited && !worker.WaitForExit(2000))
                        worker.Kill();
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }

        public void Dispose() => _ = DisposeAsync();

        public async Task DisposeAsync()
        {
            _disposed = true;
            await _queue.WaitAsync().ConfigureAwait(false);
            try { await Task.Run(CloseWorker).ConfigureAwait(false); }
            finally { _queue.Release(); }
        }
    }
}
