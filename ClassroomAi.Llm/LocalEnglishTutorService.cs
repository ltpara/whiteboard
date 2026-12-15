using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Resources;
using LLama;
using LLama.Common;
using LLama.Sampling;
using LLama.Transformers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Llm
{
    public sealed class LocalEnglishTutorService : ILocalConversationService, IGrammarFeedbackService
    {
        private readonly LocalTutorOptions _options;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly object _disposeLock = new object();
        private readonly RuleBasedGrammarFeedbackService _fallbackGrammar = new RuleBasedGrammarFeedbackService();
        private LLamaWeights _model;
        private ModelParams _modelParameters;
        private Task _disposeTask;
        private int _disposeRequested;

        public LocalEnglishTutorService(LocalTutorOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public Task<TutorReply> ReplyAsync(TutorRequest request, CancellationToken cancellationToken)
        {
            return ReplyAsync(request, null, cancellationToken);
        }

        public async Task<TutorReply> ReplyAsync(TutorRequest request, IProgress<string> partialText,
            CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            string studentText = request.StudentText ?? string.Empty;
            if (studentText.Trim().Length == 0) throw new ArgumentException("The student message is empty.", nameof(request));
            if (studentText.Length > _options.MaximumMessageCharacters)
                throw new ArgumentException("The student message exceeds the configured context limit.", nameof(request));
            ThrowIfDisposing();

            await _workQueue.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposing();
                cancellationToken.ThrowIfCancellationRequested();
                var stopwatch = Stopwatch.StartNew();
                string answer = await Task.Run(() => GenerateTutorReplyAsync(request, studentText,
                    partialText, cancellationToken), CancellationToken.None).ConfigureAwait(false);
                stopwatch.Stop();
                return new TutorReply(request, answer, stopwatch.Elapsed);
            }
            finally
            {
                _workQueue.Release();
            }
        }

        public async Task<GrammarFeedbackResult> ReviewAsync(GrammarFeedbackRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            string source = request.OriginalText ?? string.Empty;
            if (source.Length == 0)
                return new GrammarFeedbackResult(request, Array.Empty<GrammarCorrection>(), request.OriginalText, TimeSpan.Zero);
            if (source.Length > _options.MaximumMessageCharacters)
                return await _fallbackGrammar.ReviewAsync(request, cancellationToken).ConfigureAwait(false);
            ThrowIfDisposing();

            await _workQueue.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposing();
                cancellationToken.ThrowIfCancellationRequested();
                var stopwatch = Stopwatch.StartNew();
                IReadOnlyList<GrammarCorrection> corrections;
                try
                {
                    string response = await Task.Run(() => GenerateGrammarJsonAsync(source,
                        LimitText(request.ConversationContext), cancellationToken), CancellationToken.None)
                        .ConfigureAwait(false);
                    corrections = ParseGrammarCorrections(source, response);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    corrections = Array.Empty<GrammarCorrection>();
                }

                if (corrections.Count == 0)
                {
                    GrammarFeedbackResult fallback = await _fallbackGrammar.ReviewAsync(request, cancellationToken)
                        .ConfigureAwait(false);
                    corrections = fallback.Corrections;
                }

                corrections = GrammarCorrectionValidator.KeepMatchingRanges(source, corrections);
                string correctedText = GrammarCorrectionValidator.Apply(source, corrections);
                stopwatch.Stop();
                return new GrammarFeedbackResult(request, corrections, correctedText, stopwatch.Elapsed);
            }
            finally
            {
                _workQueue.Release();
            }
        }

        public void Dispose()
        {
            _ = DisposeAsync();
        }

        public Task DisposeAsync()
        {
            lock (_disposeLock)
            {
                if (_disposeTask != null) return _disposeTask;
                Interlocked.Exchange(ref _disposeRequested, 1);
                _disposeTask = DisposeCoreAsync();
                return _disposeTask;
            }
        }

        private async Task<string> GenerateTutorReplyAsync(TutorRequest request, string studentText,
            IProgress<string> partialText, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureModelLoaded();
            using (LLamaContext context = _model.CreateContext(_modelParameters))
            {
                var history = new ChatHistory();
                history.AddMessage(AuthorRole.System, BuildTutorSystemPrompt(request.ClassroomTopic));
                foreach (ConversationMessage message in SelectRecentHistory(request.History))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    AuthorRole role = message.Role == ClassroomRole.Tutor ? AuthorRole.Assistant : AuthorRole.User;
                    string prefix = message.Role == ClassroomRole.Teacher ? "Teacher: " : string.Empty;
                    history.AddMessage(role, prefix + LimitText(message.Text));
                }

                var session = new ChatSession(new InteractiveExecutor(context), history);
                session.HistoryTransform = new PromptTemplateTransformer(_model);
                var inference = CreateInferenceParameters(_options.MaximumResponseTokens);
                var output = new System.Text.StringBuilder();
                IAsyncEnumerable<string> generation = session.ChatAsync(
                    new ChatHistory.Message(AuthorRole.User, studentText), inference, cancellationToken);
                return await CollectGenerationAsync(generation, output, partialText, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        private async Task<string> GenerateGrammarJsonAsync(string source, string conversationContext,
            CancellationToken cancellationToken)
        {
            EnsureModelLoaded();
            using (LLamaContext context = _model.CreateContext(_modelParameters))
            {
                var history = new ChatHistory();
                history.AddMessage(AuthorRole.System,
                    "You review short English sentences written by school-age English learners. Return only JSON with a corrections array. Each correction must include startIndex, length, original, suggestion, category, and explanation. startIndex and length count UTF-16 code units in the exact original string. Keep the original meaning. Correct only clear grammar errors. Do not silently rewrite the sentence. If unsure, return an empty corrections array. Do not score pronunciation, accent, or speaking quality.");
                string prompt = "Context: " + conversationContext + "\nOriginal sentence: " + source +
                    "\nReturn JSON only. Example: {\"corrections\":[{\"startIndex\":10,\"length\":5,\"original\":\"apple\",\"suggestion\":\"apples\",\"category\":\"number\",\"explanation\":\"Use a plural noun after two.\"}]}";
                var session = new ChatSession(new InteractiveExecutor(context), history);
                session.HistoryTransform = new PromptTemplateTransformer(_model);
                var inference = CreateInferenceParameters(384);
                var output = new System.Text.StringBuilder();
                IAsyncEnumerable<string> generation = session.ChatAsync(
                    new ChatHistory.Message(AuthorRole.User, prompt), inference, cancellationToken);
                return await CollectGenerationAsync(generation, output, null, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        private static async Task<string> CollectGenerationAsync(IAsyncEnumerable<string> generation,
            System.Text.StringBuilder output, IProgress<string> partialText, CancellationToken cancellationToken)
        {
            await foreach (string chunk in generation)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(chunk)) continue;
                output.Append(chunk);
                partialText?.Report(chunk);
            }

            string result = output.ToString().Trim();
            if (result.Length == 0)
                throw new InvalidOperationException("The local tutor model returned an empty response.");
            return result;
        }

        private IEnumerable<ConversationMessage> SelectRecentHistory(IReadOnlyList<ConversationMessage> history)
        {
            if (history == null || history.Count == 0) return Array.Empty<ConversationMessage>();
            int start = Math.Max(0, history.Count - _options.MaximumHistoryMessages);
            var selected = new List<ConversationMessage>(history.Count - start);
            for (int index = start; index < history.Count; index++)
                selected.Add(history[index]);
            return selected;
        }

        private static string BuildTutorSystemPrompt(string topic)
        {
            string subject = string.IsNullOrWhiteSpace(topic) ? "the student's current lesson" : topic.Trim();
            return "You are a friendly offline English teacher helping a school-age student practise conversation. " +
                "The classroom topic is " + subject + ". Reply in clear, natural English using short sentences. " +
                "Answer the student's latest message, use the recent conversation when it helps, and ask at most one simple follow-up question. " +
                "Do not invent facts about the classroom. Do not silently rewrite the student's words. Keep the reply under three sentences.";
        }

        private InferenceParams CreateInferenceParameters(int maxTokens)
        {
            return new InferenceParams
            {
                MaxTokens = maxTokens,
                AntiPrompts = new[] { "<|im_end|>", "<|endoftext|>" },
                SamplingPipeline = new DefaultSamplingPipeline()
            };
        }

        private IReadOnlyList<GrammarCorrection> ParseGrammarCorrections(string source, string response)
        {
            int firstBrace = response.IndexOf('{');
            int lastBrace = response.LastIndexOf('}');
            if (firstBrace < 0 || lastBrace <= firstBrace) return Array.Empty<GrammarCorrection>();

            using (JsonDocument document = JsonDocument.Parse(response.Substring(firstBrace, lastBrace - firstBrace + 1)))
            {
                if (!document.RootElement.TryGetProperty("corrections", out JsonElement correctionsElement) ||
                    correctionsElement.ValueKind != JsonValueKind.Array)
                    return Array.Empty<GrammarCorrection>();

                var corrections = new List<GrammarCorrection>();
                foreach (JsonElement item in correctionsElement.EnumerateArray())
                {
                    if (!TryGetInt(item, "startIndex", out int startIndex) ||
                        !TryGetInt(item, "length", out int length) ||
                        !TryGetString(item, "original", out string original) ||
                        !TryGetString(item, "suggestion", out string suggestion))
                        continue;

                    string category = TryGetString(item, "category", out string categoryValue) ? categoryValue : "Grammar";
                    string explanation = TryGetString(item, "explanation", out string explanationValue) ? explanationValue : string.Empty;
                    corrections.Add(new GrammarCorrection(startIndex, length, original, suggestion,
                        category, explanation));
                }

                return GrammarCorrectionValidator.KeepMatchingRanges(source, corrections);
            }
        }

        private string LimitText(string value)
        {
            string text = value ?? string.Empty;
            if (text.Length <= _options.MaximumMessageCharacters) return text;
            return text.Substring(text.Length - _options.MaximumMessageCharacters);
        }

        private static bool TryGetInt(JsonElement element, string name, out int value)
        {
            value = 0;
            return element.TryGetProperty(name, out JsonElement property) && property.TryGetInt32(out value);
        }

        private static bool TryGetString(JsonElement element, string name, out string value)
        {
            value = null;
            if (!element.TryGetProperty(name, out JsonElement property) || property.ValueKind != JsonValueKind.String)
                return false;
            value = property.GetString();
            return value != null;
        }

        private void EnsureModelLoaded()
        {
            if (_model != null) return;
            ModelFileManifestValidator.ValidateDirectory(_options.ModelDirectory);
            string modelPath = Path.Combine(_options.ModelDirectory, "qwen2.5-1.5b-instruct-q4_k_m.gguf");
            if (!File.Exists(modelPath))
                throw new FileNotFoundException("The local English tutor model is missing. Install the offline tutor model pack.", modelPath);

            var parameters = new ModelParams(modelPath)
            {
                ContextSize = _options.ContextSize,
                Threads = _options.NumberOfThreads,
                BatchThreads = _options.NumberOfThreads,
                GpuLayerCount = 0
            };
            _model = LLamaWeights.LoadFromFile(parameters);
            _modelParameters = parameters;
        }

        private async Task DisposeCoreAsync()
        {
            await _workQueue.WaitAsync().ConfigureAwait(false);
            try
            {
                _model?.Dispose();
                _model = null;
                _modelParameters = null;
            }
            finally
            {
                _workQueue.Release();
            }
        }

        private void ThrowIfDisposing()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(LocalEnglishTutorService));
        }
    }
}
