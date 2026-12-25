using ClassroomAi.Core.Safety;
using ClassroomAi.Core.Translation;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Conversation
{
    /// <summary>
    /// Online K12 English tutor conversation service backed by any OpenAI-compatible Chat Completions
    /// endpoint with Server-Sent Events (SSE) streaming into <see cref="IProgress{T}"/> for low-latency
    /// sentence-by-sentence TTS synthesis.
    /// </summary>
    public sealed class OpenAiCompatibleConversationService : ILocalConversationService, IReplyHintService
    {
        private readonly Func<OpenAiCompatibleTranslationOptions> _optionsProvider;
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;
        private int _disposed;

        static OpenAiCompatibleConversationService()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
            }
        }

        public OpenAiCompatibleConversationService(
            Func<OpenAiCompatibleTranslationOptions> optionsProvider,
            HttpClient httpClient = null)
        {
            _optionsProvider = optionsProvider ?? throw new ArgumentNullException(nameof(optionsProvider));
            if (httpClient != null)
            {
                _httpClient = httpClient;
                _ownsHttpClient = false;
            }
            else
            {
                _httpClient = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
                _ownsHttpClient = true;
            }
        }

        public bool IsAvailable
        {
            get
            {
                if (Volatile.Read(ref _disposed) != 0) return false;
                OpenAiCompatibleTranslationOptions options = _optionsProvider();
                return options != null && options.IsConfigured;
            }
        }

        public Task<TutorReply> ReplyAsync(TutorRequest request, CancellationToken cancellationToken)
        {
            return ReplyAsync(request, null, cancellationToken);
        }

        public async Task<IReadOnlyList<string>> SuggestRepliesAsync(
            ReplyHintRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();

            string tutorReply = (request.TutorReply ?? string.Empty).Trim();
            if (tutorReply.Length == 0)
                return Array.Empty<string>();

            OpenAiCompatibleTranslationOptions options = _optionsProvider();
            if (options == null || !options.IsConfigured)
                throw new InvalidOperationException("Online reply hint API is not configured.");

            Uri endpoint = options.ResolveChatCompletionsUri();
            string levelRule;
            switch (request.Difficulty)
            {
                case TutorDifficultyLevel.Beginner:
                    levelRule = "Each reply must be very short and simple (4-9 elementary words, grades 1-3).";
                    break;
                case TutorDifficultyLevel.Advanced:
                    levelRule = "Each reply should be a natural, expressive sentence (9-16 words, grades 7-9).";
                    break;
                case TutorDifficultyLevel.HighSchool:
                    levelRule = "Each reply should be a well-structured, idiomatic high-school speaking sentence (12-20 words, grades 10-12, CEFR B1-B2) giving a clear opinion with a brief reason.";
                    break;
                default:
                    levelRule = "Each reply should be short and natural (6-12 words, grades 4-6).";
                    break;
            }

            string systemPrompt =
                "You help K12 English learners answer their English tutor's latest message. " +
                "Generate exactly 3 distinct, natural spoken English replies that DIRECTLY answer the tutor's exact question or follow up on the exact topic just discussed. " +
                levelRule + " " +
                "Return ONLY strict JSON: {\"hints\":[\"reply 1\",\"reply 2\",\"reply 3\"]}. " +
                "Rules: 1) Every reply must be directly relevant to the tutor's latest question; 2) Provide 3 different angles/choices; 3) Plain English ONLY, zero Chinese, zero numbering, zero markdown.";

            var contextBuilder = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(request.ClassroomTopic))
                contextBuilder.AppendLine("Topic: " + request.ClassroomTopic.Trim());
            if (request.History != null && request.History.Count > 0)
            {
                int start = Math.Max(0, request.History.Count - 4);
                contextBuilder.AppendLine("Recent dialogue:");
                for (int i = start; i < request.History.Count; i++)
                {
                    ConversationMessage m = request.History[i];
                    string speaker = m.Role == ClassroomRole.Tutor ? "Tutor" : (m.Role == ClassroomRole.Teacher ? "Teacher" : "Student");
                    contextBuilder.AppendLine(speaker + ": " + LimitText(m.Text));
                }
            }
            else if (!string.IsNullOrWhiteSpace(request.LastStudentText))
            {
                contextBuilder.AppendLine("Student: " + LimitText(request.LastStudentText));
            }
            contextBuilder.AppendLine("Tutor's latest message to answer: " + LimitText(tutorReply));
            contextBuilder.Append("Return JSON with 3 direct student replies:");

            var payload = new
            {
                model = options.Model,
                temperature = 0.55,
                // Keep enough room for reasoning_tokens on reasoning-capable models (e.g. deepseek-flash).
                max_tokens = 2048,
                stream = false,
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = contextBuilder.ToString() }
                }
            };

            string jsonBody = JsonSerializer.Serialize(payload);
            using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                TimeSpan effectiveTimeout = options.Timeout < TimeSpan.FromSeconds(12)
                    ? TimeSpan.FromSeconds(12)
                    : options.Timeout;
                timeoutCts.CancelAfter(effectiveTimeout);

                try
                {
                    using (var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint))
                    {
                        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
                        httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                        httpRequest.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                        HttpResponseMessage response = await _httpClient.SendAsync(httpRequest, timeoutCts.Token)
                            .ConfigureAwait(false);
                        using (response)
                        {
                            if (!response.IsSuccessStatusCode)
                                throw new InvalidOperationException($"Online reply hint API returned HTTP {(int)response.StatusCode}.");

                            string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                            string content = ExtractAssistantContent(body);
                            return ParseReplyHints(content);
                        }
                    }
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException(
                        $"Online reply hint API timed out after {effectiveTimeout.TotalSeconds:0.#} seconds.");
                }
            }
        }

        public static IReadOnlyList<string> ParseReplyHints(string rawContent)
        {
            rawContent = TutorPromptPolicy.StripThinkBlocks(rawContent);
            if (string.IsNullOrWhiteSpace(rawContent)) return Array.Empty<string>();

            var results = new List<string>();
            int firstBrace = rawContent.IndexOf('{');
            int lastBrace = rawContent.LastIndexOf('}');
            if (firstBrace >= 0 && lastBrace > firstBrace)
            {
                try
                {
                    using (JsonDocument doc = JsonDocument.Parse(rawContent.Substring(firstBrace, lastBrace - firstBrace + 1)))
                    {
                        if (doc.RootElement.TryGetProperty("hints", out JsonElement hintsEl) &&
                            hintsEl.ValueKind == JsonValueKind.Array)
                        {
                            foreach (JsonElement item in hintsEl.EnumerateArray())
                            {
                                if (item.ValueKind == JsonValueKind.String)
                                    TryAddCleanHint(results, item.GetString());
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            if (results.Count == 0)
            {
                int firstBracket = rawContent.IndexOf('[');
                int lastBracket = rawContent.LastIndexOf(']');
                if (firstBracket >= 0 && lastBracket > firstBracket)
                {
                    try
                    {
                        using (JsonDocument doc = JsonDocument.Parse(rawContent.Substring(firstBracket, lastBracket - firstBracket + 1)))
                        {
                            if (doc.RootElement.ValueKind == JsonValueKind.Array)
                            {
                                foreach (JsonElement item in doc.RootElement.EnumerateArray())
                                {
                                    if (item.ValueKind == JsonValueKind.String)
                                        TryAddCleanHint(results, item.GetString());
                                }
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }

            return results.AsReadOnly();
        }

        private static void TryAddCleanHint(List<string> list, string raw)
        {
            if (list.Count >= 3 || string.IsNullOrWhiteSpace(raw)) return;
            string cleaned = raw.Replace("\r", " ").Replace("\n", " ").Trim();
            cleaned = cleaned.Trim('"', '\'', '“', '”', ' ');
            // Strip leading numbering like "1. " or "- "
            while (cleaned.Length > 2 &&
                   ((char.IsDigit(cleaned[0]) && (cleaned[1] == '.' || cleaned[1] == ')' || cleaned[1] == '、')) ||
                    ((cleaned[0] == '-' || cleaned[0] == '•') && cleaned[1] == ' ')))
            {
                cleaned = cleaned.Substring(2).TrimStart();
            }
            while (cleaned.Contains("  "))
                cleaned = cleaned.Replace("  ", " ");
            if (cleaned.Length < 2 || cleaned.Length > 110) return;

            bool hasAsciiLetter = false;
            for (int i = 0; i < cleaned.Length; i++)
            {
                char ch = cleaned[i];
                if ((ch >= '\u4E00' && ch <= '\u9FFF') || (ch >= '\u3400' && ch <= '\u4DBF'))
                    return; // Reject Chinese characters in English reply hints
                if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'))
                    hasAsciiLetter = true;
            }
            if (!hasAsciiLetter) return;
            if (K12ContentGuard.ContainsSensitiveContent(cleaned)) return;

            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], cleaned, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            list.Add(cleaned);
        }

        public async Task<TutorReply> ReplyAsync(
            TutorRequest request, IProgress<string> partialText, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();

            string studentText = (request.StudentText ?? string.Empty).Trim();
            if (studentText.Length == 0)
                throw new ArgumentException("The student message is empty.", nameof(request));

            OpenAiCompatibleTranslationOptions options = _optionsProvider();
            if (options == null || !options.IsConfigured)
                throw new InvalidOperationException("Online tutor API is not configured.");

            var stopwatch = Stopwatch.StartNew();
            Uri endpoint = options.ResolveChatCompletionsUri();

            bool isDetailedRequest = TutorPromptPolicy.IsDetailedRequest(studentText);
            string referenceContext = LimitOnlineReferenceContext(request.ReferenceContext);
            bool hasReferenceContext = referenceContext.Length > 0;
            var messages = new List<object>
            {
                new
                {
                    role = "system",
                    content = BuildTutorSystemPrompt(
                        request.ClassroomTopic, request.Difficulty, request.TutorName, isDetailedRequest, hasReferenceContext)
                }
            };
            if (hasReferenceContext)
            {
                messages.Add(new
                {
                    role = "system",
                    content = "Whiteboard Courseware Reference (use accurately when relevant to the student's question):\n" + referenceContext
                });
            }

            int historyCount = request.History == null ? 0 : request.History.Count;
            int start = Math.Max(0, historyCount - 16);
            for (int i = start; i < historyCount; i++)
            {
                ConversationMessage item = request.History[i];
                string role = item.Role == ClassroomRole.Tutor ? "assistant" : "user";
                string prefix = item.Role == ClassroomRole.Teacher ? "Teacher: " : string.Empty;
                string contentText = prefix + LimitText(item.Text);
                if (!string.IsNullOrWhiteSpace(contentText))
                    messages.Add(new { role, content = contentText });
            }
            messages.Add(new { role = "user", content = LimitText(studentText) });

            bool useStreaming = partialText != null;
            // Generous budget so reasoning-capable models never exhaust max_tokens before emitting assistant text.
            int maxTokens = isDetailedRequest ? 4096 : 2048;
            var payload = new
            {
                model = options.Model,
                temperature = 0.45,
                max_tokens = maxTokens,
                stream = useStreaming,
                messages
            };

            string jsonBody = JsonSerializer.Serialize(payload);
            using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                // Allow ample budget for streaming full responses, detailed lists, or large full-deck courseware context.
                TimeSpan minTimeout = hasReferenceContext && referenceContext.Length > 20000
                    ? TimeSpan.FromSeconds(60)
                    : (isDetailedRequest || hasReferenceContext ? TimeSpan.FromSeconds(45) : TimeSpan.FromSeconds(20));
                TimeSpan effectiveTimeout = options.Timeout < minTimeout
                    ? minTimeout
                    : options.Timeout;
                timeoutCts.CancelAfter(effectiveTimeout);

                using (var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint))
                {
                    httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
                    httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(
                        useStreaming ? "text/event-stream" : "application/json"));
                    httpRequest.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                    HttpCompletionOption completion = useStreaming
                        ? HttpCompletionOption.ResponseHeadersRead
                        : HttpCompletionOption.ResponseContentRead;

                    try
                    {
                        HttpResponseMessage response = await _httpClient.SendAsync(httpRequest, completion, timeoutCts.Token)
                            .ConfigureAwait(false);

                        using (response)
                        {
                            if (!response.IsSuccessStatusCode)
                            {
                                string errBody = await ReadContentStringWithCancellationAsync(response.Content, timeoutCts.Token)
                                    .ConfigureAwait(false);
                                throw new InvalidOperationException(
                                    $"Online tutor API returned HTTP {(int)response.StatusCode}: {Truncate(errBody, 160)}");
                            }

                            string fullText;
                            if (useStreaming)
                            {
                                fullText = await ReadSseStreamAsync(response, partialText, timeoutCts.Token)
                                    .ConfigureAwait(false);
                            }
                            else
                            {
                                string body = await ReadContentStringWithCancellationAsync(response.Content, timeoutCts.Token)
                                    .ConfigureAwait(false);
                                fullText = ExtractAssistantContent(body);
                            }

                            fullText = CleanReply(fullText);
                            fullText = K12ContentGuard.SanitizeTutorOutput(fullText, request.TutorName, request.ClassroomTopic);
                            if (string.IsNullOrWhiteSpace(fullText))
                                throw new InvalidOperationException("Online tutor API returned an empty reply.");

                            stopwatch.Stop();
                            return new TutorReply(request, fullText, stopwatch.Elapsed);
                        }
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        throw new TimeoutException(
                            $"Online tutor API timed out after {effectiveTimeout.TotalSeconds:0.#} seconds.");
                    }
                }
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            if (_ownsHttpClient) _httpClient.Dispose();
        }

        public Task DisposeAsync()
        {
            Dispose();
            return Task.CompletedTask;
        }

        private static async Task<string> ReadContentStringWithCancellationAsync(HttpContent content, CancellationToken token)
        {
            if (content == null) return string.Empty;
            using (Stream stream = await content.ReadAsStreamAsync().ConfigureAwait(false))
            using (token.Register(() => { try { stream.Dispose(); } catch { } }))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                try
                {
                    string text = await reader.ReadToEndAsync().ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return text;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception) when (token.IsCancellationRequested)
                {
                    throw new OperationCanceledException(token);
                }
            }
        }

        private static async Task<string> ReadSseStreamAsync(
            HttpResponseMessage response, IProgress<string> partialText, CancellationToken token)
        {
            var sb = new StringBuilder();
            var thinkFilter = new TutorPromptPolicy.ThinkStreamFilter();
            var safeStream = partialText != null ? new K12ContentGuard.SafeStreamBuffer() : null;
            using (Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (token.Register(() => { try { stream.Dispose(); } catch { } }))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                try
                {
                    bool sawSseLine = false;
                    string line;
                    while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
                    {
                        token.ThrowIfCancellationRequested();
                        if (line.Length == 0) continue;

                        // Handle non-SSE JSON fallback if a gateway ignores stream=true.
                        if (!sawSseLine && sb.Length == 0 && line.TrimStart().StartsWith("{", StringComparison.Ordinal))
                        {
                            string rest = await reader.ReadToEndAsync().ConfigureAwait(false);
                            string single = TutorPromptPolicy.StripThinkBlocks(ExtractAssistantContent(line + rest)).Trim();
                            if (!string.IsNullOrEmpty(single))
                            {
                                sb.Append(single);
                                if (safeStream != null)
                                {
                                    foreach (string safeSegment in safeStream.Push(single))
                                        partialText.Report(safeSegment);
                                }
                            }
                            break;
                        }

                        if (line.StartsWith(":", StringComparison.Ordinal))
                        {
                            sawSseLine = true;
                            continue;
                        }

                        if (!line.StartsWith("data:", StringComparison.Ordinal))
                            continue;
                        sawSseLine = true;

                        string data = line.Substring(5).Trim();
                        if (data.Length == 0) continue;
                        if (string.Equals(data, "[DONE]", StringComparison.Ordinal)) break;

                        string delta = TryExtractDeltaContent(data);
                        if (!string.IsNullOrEmpty(delta))
                        {
                            string visible = thinkFilter.Push(delta);
                            if (!string.IsNullOrEmpty(visible))
                            {
                                sb.Append(visible);
                                if (safeStream != null)
                                {
                                    foreach (string safeSegment in safeStream.Push(visible))
                                        partialText.Report(safeSegment);
                                }
                            }
                        }
                    }
                    token.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception) when (token.IsCancellationRequested)
                {
                    throw new OperationCanceledException(token);
                }
            }

            string filterTail = thinkFilter.Flush();
            if (!string.IsNullOrEmpty(filterTail))
            {
                sb.Append(filterTail);
                if (safeStream != null)
                {
                    foreach (string safeSegment in safeStream.Push(filterTail))
                        partialText.Report(safeSegment);
                }
            }

            if (safeStream != null)
            {
                string tail = safeStream.Flush();
                if (!string.IsNullOrEmpty(tail))
                    partialText.Report(tail);
            }

            return sb.ToString();
        }

        private static string TryExtractDeltaContent(string dataJson)
        {
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(dataJson))
                {
                    if (doc.RootElement.TryGetProperty("choices", out JsonElement choices) &&
                        choices.ValueKind == JsonValueKind.Array &&
                        choices.GetArrayLength() > 0)
                    {
                        JsonElement first = choices[0];
                        if (first.TryGetProperty("delta", out JsonElement delta) &&
                            delta.ValueKind == JsonValueKind.Object &&
                            delta.TryGetProperty("content", out JsonElement content) &&
                            content.ValueKind == JsonValueKind.String)
                        {
                            return content.GetString();
                        }
                        if (first.TryGetProperty("message", out JsonElement message) &&
                            message.ValueKind == JsonValueKind.Object &&
                            message.TryGetProperty("content", out JsonElement msgContent) &&
                            msgContent.ValueKind == JsonValueKind.String)
                        {
                            return msgContent.GetString();
                        }
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private static string ExtractAssistantContent(string responseBody)
        {
            using (JsonDocument doc = JsonDocument.Parse(responseBody))
            {
                if (doc.RootElement.TryGetProperty("choices", out JsonElement choices) &&
                    choices.ValueKind == JsonValueKind.Array &&
                    choices.GetArrayLength() > 0)
                {
                    JsonElement first = choices[0];
                    if (first.TryGetProperty("message", out JsonElement message) &&
                        message.ValueKind == JsonValueKind.Object &&
                        message.TryGetProperty("content", out JsonElement content) &&
                        content.ValueKind == JsonValueKind.String)
                    {
                        return content.GetString() ?? string.Empty;
                    }
                }
            }

            return string.Empty;
        }

        public const int MaximumOnlineReferenceContextCharacters = 120000;

        private static string CleanReply(string raw) => TutorPromptPolicy.CleanDisplayReply(raw);

        private static string BuildTutorSystemPrompt(
            string topic, TutorDifficultyLevel difficulty, string tutorName = "Emma",
            bool isDetailedRequest = false, bool hasReferenceContext = false) =>
            TutorPromptPolicy.BuildSystemPrompt(topic, difficulty, tutorName, isDetailedRequest, hasReferenceContext);

        private static string LimitOnlineReferenceContext(string referenceContext)
        {
            string trimmed = (referenceContext ?? string.Empty).Trim();
            if (trimmed.Length == 0) return string.Empty;
            return trimmed.Length <= MaximumOnlineReferenceContextCharacters
                ? trimmed
                : trimmed.Substring(0, MaximumOnlineReferenceContextCharacters);
        }

        private static string LimitText(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Length <= 3000 ? text : text.Substring(text.Length - 3000);
        }

        private static string Truncate(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Length <= maxLen ? text : text.Substring(0, maxLen);
        }

        private void ThrowIfDisposed()
        {
            if (Volatile.Read(ref _disposed) != 0)
                throw new ObjectDisposedException(nameof(OpenAiCompatibleConversationService));
        }
    }
}
