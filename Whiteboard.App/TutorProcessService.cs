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
    // LLamaSharp's native bindings require the modern .NET runtime. Keep two lightweight
    // dedicated channels (Qwen tutor worker + HY-MT1.5 translator worker) so subtitle
    // translation never contends with tutor dialogue, grammar review, or reply hints.
    internal sealed class TutorProcessService : ILocalConversationService, IGrammarFeedbackService, ITranslationService, IReplyHintService
    {
        private readonly string _modelDirectory;
        private readonly Func<bool> _isDedicatedTranslatorEnabled;
        private readonly WorkerChannel _tutorChannel;
        private readonly WorkerChannel _translatorChannel;
        private readonly RuleBasedGrammarFeedbackService _fallback = new RuleBasedGrammarFeedbackService();
        private volatile bool _disposed;

        public TutorProcessService(string modelDirectory, Func<bool> isDedicatedTranslatorEnabled = null)
        {
            _modelDirectory = modelDirectory;
            _isDedicatedTranslatorEnabled = isDedicatedTranslatorEnabled;
            _tutorChannel = new WorkerChannel(() => "--tutor \"" + _modelDirectory + "\" --no-translator", "本地外教进程");
            _translatorChannel = new WorkerChannel(() => "--translator \"" + GetTranslatorDirectory() + "\"", "本地翻译进程");
        }

        private string GetTranslatorDirectory()
        {
            if (string.IsNullOrWhiteSpace(_modelDirectory)) return string.Empty;
            try
            {
                string parentDir = Path.GetDirectoryName(Path.GetFullPath(_modelDirectory));
                return string.IsNullOrWhiteSpace(parentDir) ? string.Empty : Path.Combine(parentDir, "Translator");
            }
            catch
            {
                return string.Empty;
            }
        }

        public bool IsModelAvailable => HasTutorModelFile(_modelDirectory);

        internal static bool HasTutorModelFile(string directory) => !string.IsNullOrWhiteSpace(FindTutorModelFile(directory));

        internal static string FindTutorModelFile(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return null;
            try
            {
                string best = null;
                int bestPriority = int.MaxValue;
                foreach (string path in Directory.GetFiles(directory, "*.gguf"))
                {
                    if (new FileInfo(path).Length <= 100L * 1024L * 1024L)
                        continue;
                    string lower = (Path.GetFileName(path) ?? string.Empty).ToLowerInvariant();
                    int priority = (lower.Contains("gemma-4") || lower.Contains("gemma4")) ? (lower.Contains("e4b") || lower.Contains("4b") ? 2 : 3)
                        : ((lower.Contains("qwen3.5") || lower.Contains("qwen35")) ? (lower.Contains("4b") ? 5 : 6)
                        : (lower.Contains("qwen3") ? (lower.Contains("4b") ? 10 : 11)
                        : (lower.Contains("gemma") ? 15
                        : (lower.Contains("qwen2.5") ? (lower.Contains("3b") ? 20 : 25) : 50))));
                    if (priority < bestPriority)
                    {
                        bestPriority = priority;
                        best = path;
                    }
                }
                return best;
            }
            catch
            {
                return null;
            }
        }

        public bool IsDedicatedTranslatorAvailable
        {
            get
            {
                string translatorDir = GetTranslatorDirectory();
                if (string.IsNullOrWhiteSpace(translatorDir) || !Directory.Exists(translatorDir))
                    return false;
                try
                {
                    foreach (string path in Directory.GetFiles(translatorDir, "*.gguf"))
                    {
                        if (new FileInfo(path).Length > 100L * 1024L * 1024L)
                            return true;
                    }
                    return false;
                }
                catch
                {
                    return false;
                }
            }
        }

        public bool IsTranslationAvailable => IsModelAvailable || IsDedicatedTranslatorAvailable;

        public bool ShouldUseDedicatedTranslator
        {
            get
            {
                if (!IsDedicatedTranslatorAvailable) return false;
                // If no general tutor model (Gemma/Qwen) is installed, still fall back to HY-MT so offline translation works.
                if (!IsModelAvailable) return true;
                return _isDedicatedTranslatorEnabled != null && _isDedicatedTranslatorEnabled();
            }
        }

        public Task ReleaseDedicatedTranslatorAsync()
        {
            return _translatorChannel.CloseWorkerAsync();
        }

        public async Task<(string Kind, double Confidence)> ClassifySolidSketchAsync(
            string featurePrompt, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(featurePrompt) || !IsModelAvailable)
                return (string.Empty, 0.0);

            JsonElement response = await ExchangeTutorAsync(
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
            if (!IsTranslationAvailable)
                throw new TranslationResourceException("本地翻译模型未安装。");

            var clock = Stopwatch.StartNew();
            WorkerChannel channel = ShouldUseDedicatedTranslator ? _translatorChannel : _tutorChannel;
            JsonElement response = await ExchangeOnChannelAsync(
                channel,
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

            JsonElement response = await ExchangeTutorAsync(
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
            JsonElement response = await ExchangeTutorAsync(request, progress, token).ConfigureAwait(false);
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
                JsonElement response = await ExchangeTutorAsync(request, null, token).ConfigureAwait(false);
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

        private Task<JsonElement> ExchangeTutorAsync(object request, IProgress<string> progress, CancellationToken token) =>
            ExchangeOnChannelAsync(_tutorChannel, request, progress, token);

        private Task<JsonElement> ExchangeOnChannelAsync(
            WorkerChannel channel, object request, IProgress<string> progress, CancellationToken token)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TutorProcessService));
            return channel.ExchangeAsync(request, progress, token, () => _disposed);
        }

        public void Dispose() => _ = DisposeAsync();

        public async Task DisposeAsync()
        {
            _disposed = true;
            await Task.WhenAll(
                _tutorChannel.DisposeAsync(),
                _translatorChannel.DisposeAsync()).ConfigureAwait(false);
        }

        private sealed class WorkerChannel
        {
            private readonly Func<string> _argumentsFactory;
            private readonly string _workerLabel;
            private readonly SemaphoreSlim _queue = new SemaphoreSlim(1, 1);
            private Process _worker;

            public WorkerChannel(Func<string> argumentsFactory, string workerLabel)
            {
                _argumentsFactory = argumentsFactory;
                _workerLabel = workerLabel;
            }

            public async Task<JsonElement> ExchangeAsync(
                object request, IProgress<string> progress, CancellationToken token, Func<bool> isParentDisposed)
            {
                await _queue.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    if (isParentDisposed()) throw new ObjectDisposedException(nameof(TutorProcessService));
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
                        Arguments = _argumentsFactory(),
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
                int exchangeCompleted = 0;
                Timer cancelKillTimer = null;
                try
                {
                    // System.Text.Json escapes non-ASCII input, including Chinese course titles.
                    worker.StandardInput.WriteLine(JsonSerializer.Serialize(request));
                    int acknowledged = 0;
                    void Acknowledge(string command)
                    {
                        if (Interlocked.Exchange(ref acknowledged, 1) == 0) SendControl(worker, command);
                    }
                    using (token.Register(() =>
                    {
                        Acknowledge("cancel");
                        if (Volatile.Read(ref exchangeCompleted) == 0)
                        {
                            try
                            {
                                cancelKillTimer = new Timer(_ =>
                                {
                                    if (Volatile.Read(ref exchangeCompleted) == 0)
                                        ForceKillWorker(worker);
                                }, null, 3500, Timeout.Infinite);
                            }
                            catch { }
                        }
                    }))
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
                    token.ThrowIfCancellationRequested();
                    throw new IOException($"{_workerLabel}已退出，请检查 .NET 10 x64 运行时和模型文件。");
                }
                catch (OperationCanceledException)
                {
                    if (worker.HasExited) CloseWorker();
                    throw;
                }
                catch
                {
                    CloseWorker();
                    throw;
                }
                finally
                {
                    Interlocked.Exchange(ref exchangeCompleted, 1);
                    cancelKillTimer?.Dispose();
                }
            }

            private static void ForceKillWorker(Process worker)
            {
                if (worker == null) return;
                try
                {
                    if (!worker.HasExited)
                        worker.Kill();
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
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

            public async Task CloseWorkerAsync()
            {
                await _queue.WaitAsync().ConfigureAwait(false);
                try { await Task.Run(CloseWorker).ConfigureAwait(false); }
                finally { _queue.Release(); }
            }

            public Task DisposeAsync() => CloseWorkerAsync();
        }
    }
}
