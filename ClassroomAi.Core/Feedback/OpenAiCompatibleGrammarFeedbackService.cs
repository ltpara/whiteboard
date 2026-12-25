using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Translation;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Core.Feedback
{
    /// <summary>
    /// Online K12 English grammar reviewer backed by any OpenAI-compatible Chat Completions API.
    /// Focuses on singular/plural, tense, preposition, agreement, and article mistakes with concise
    /// Simplified Chinese explanations, and merges with <see cref="RuleBasedGrammarFeedbackService"/>
    /// for guaranteed coverage of high-frequency classroom patterns.
    /// </summary>
    public sealed class OpenAiCompatibleGrammarFeedbackService : IGrammarFeedbackService, IDisposable
    {
        private readonly Func<OpenAiCompatibleTranslationOptions> _optionsProvider;
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;
        private readonly RuleBasedGrammarFeedbackService _ruleChecker =
            new RuleBasedGrammarFeedbackService(GrammarRuleMode.StrictHighPrecision);
        private int _disposed;

        static OpenAiCompatibleGrammarFeedbackService()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
            }
        }

        public OpenAiCompatibleGrammarFeedbackService(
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

        public async Task<GrammarFeedbackResult> ReviewAsync(
            GrammarFeedbackRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();

            string source = (request.OriginalText ?? string.Empty).Trim();
            if (source.Length == 0 || GrammarCorrectionValidator.IsStandardSpokenFormula(source))
                return new GrammarFeedbackResult(request, Array.Empty<GrammarCorrection>(), request.OriginalText, TimeSpan.Zero);

            OpenAiCompatibleTranslationOptions options = _optionsProvider();
            if (options == null || !options.IsConfigured)
                throw new InvalidOperationException("Online grammar review API is not configured.");

            var stopwatch = Stopwatch.StartNew();
            Uri endpoint = options.ResolveChatCompletionsUri();

            string systemPrompt =
                "你是严谨、实事求是的 K12 英语考试标准语法老师，负责检查中小学生英语句子中的真实语法、拼写、固定搭配、中式英语及非规范缩略（如 wanna/gonna/gotta）错误，重点关注【单复数】、【时态】、【介词】、【主谓一致】、【冠词】、【拼写】、【搭配】。" +
                "只返回严格 JSON：{\"corrections\":[{\"original\":\"原句中错误片段\",\"suggestion\":\"修改后片段\",\"category\":\"单复数|时态|介词|主谓一致|冠词|拼写|搭配|规范表达|语序|语法\",\"severity\":\"error|style\",\"explanation\":\"25字以内准确简体中文解释\"}]}。" +
                "规则：1) original 必须逐字复制自原句，尽量拆分到最小错误短语；2) 凡考试会扣分的语法、搭配、中式英语及非规范缩略错误必须全部标 \"error\"，绝不放水；只有完全正确句子的纯同义润色才标 \"style\"；3) 仅当原句在标准英语中完全无误时才返回 {\"corrections\":[]}；4) 不要点评发音或标点风格。保留原句的否定含义和数量。结合上下文判断动名词，My speaking English helps her learn 和 I appreciate his speaking English 都是正确结构。";

            string userPrompt = string.IsNullOrWhiteSpace(request.ConversationContext)
                ? "请检查这句学生英语的语法错误（只输出 JSON）：\n" + source
                : "对话上下文：\n" + LimitContext(request.ConversationContext) + "\n\n请检查学生这句话的语法错误（只输出 JSON）：\n" + source;

            var payload = new
            {
                model = options.Model,
                temperature = 0.1,
                // Reasoning models (e.g. deepseek-flash / deepseek-v4-pro / deepseek-reasoner) count
                // internal reasoning_tokens against max_tokens; keep a generous budget so content is never truncated.
                max_tokens = 4096,
                stream = false,
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                }
            };

            string jsonBody = JsonSerializer.Serialize(payload);
            using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeoutCts.CancelAfter(options.Timeout);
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
                            string responseBody = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                            if (!response.IsSuccessStatusCode)
                                throw new InvalidOperationException($"Online grammar API returned HTTP {(int)response.StatusCode}.");

                            string content = TutorPromptPolicy.StripThinkBlocks(ExtractAssistantContent(responseBody));
                            ValidateCorrectionsContent(content);
                            IReadOnlyList<GrammarCorrection> modelCorrections = ParseCorrections(request.OriginalText, content);
                            GrammarFeedbackResult ruleResult = await _ruleChecker.ReviewAsync(request, cancellationToken)
                                .ConfigureAwait(false);
                            IReadOnlyList<GrammarCorrection> merged = GrammarCorrectionValidator.Merge(
                                request.OriginalText, ruleResult.Corrections, modelCorrections);
                            string correctedText = GrammarCorrectionValidator.Apply(request.OriginalText, merged);
                            stopwatch.Stop();
                            return new GrammarFeedbackResult(request, merged, correctedText, stopwatch.Elapsed);
                        }
                    }
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException($"Online grammar API timed out after {options.Timeout.TotalSeconds:0.#} seconds.");
                }
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            if (_ownsHttpClient) _httpClient.Dispose();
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

            throw new InvalidOperationException("Online grammar API response did not contain choices[0].message.content.");
        }

        private static void ValidateCorrectionsContent(string content)
        {
            content = TutorPromptPolicy.StripThinkBlocks(content);
            int firstBrace = content.IndexOf('{');
            int lastBrace = content.LastIndexOf('}');
            if (firstBrace < 0 || lastBrace <= firstBrace)
                throw new InvalidOperationException("Online grammar API returned invalid corrections JSON.");
            using (JsonDocument document = JsonDocument.Parse(content.Substring(firstBrace, lastBrace - firstBrace + 1)))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object ||
                    !document.RootElement.TryGetProperty("corrections", out JsonElement array) ||
                    array.ValueKind != JsonValueKind.Array)
                    throw new InvalidOperationException("Online grammar API response did not contain a corrections array.");
                foreach (JsonElement item in array.EnumerateArray())
                    if (item.ValueKind != JsonValueKind.Object ||
                        !TryGetString(item, "original", out string original) || string.IsNullOrWhiteSpace(original) ||
                        !TryGetString(item, "suggestion", out string suggestion) ||
                        (suggestion.Length > 0 && string.IsNullOrWhiteSpace(suggestion)))
                        throw new InvalidOperationException("Online grammar API response contained an invalid correction.");
            }
        }

        public static IReadOnlyList<GrammarCorrection> ParseCorrections(string source, string content)
        {
            content = TutorPromptPolicy.StripThinkBlocks(content);
            if (string.IsNullOrWhiteSpace(content)) return Array.Empty<GrammarCorrection>();

            int firstBrace = content.IndexOf('{');
            int lastBrace = content.LastIndexOf('}');
            if (firstBrace < 0 || lastBrace <= firstBrace) return Array.Empty<GrammarCorrection>();

            string jsonSlice = content.Substring(firstBrace, lastBrace - firstBrace + 1);
            try
            {
                using (JsonDocument document = JsonDocument.Parse(jsonSlice))
                {
                    if (!document.RootElement.TryGetProperty("corrections", out JsonElement array) ||
                        array.ValueKind != JsonValueKind.Array)
                        return Array.Empty<GrammarCorrection>();

                    var list = new List<GrammarCorrection>();
                    foreach (JsonElement item in array.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object) continue;
                        if (!TryGetString(item, "original", out string original) ||
                            !TryGetString(item, "suggestion", out string suggestion))
                            continue;
                        if (TryGetString(item, "severity", out string severity) &&
                            GrammarCorrectionValidator.IsNonErrorSeverity(severity))
                            continue;

                        int hintedStart = TryGetInt(item, "startIndex", out int start) ? start : -1;
                        int hintedLength = TryGetInt(item, "length", out int length) ? length : original.Length;
                        string category = TryGetString(item, "category", out string cat) ? cat : "语法";
                        string explanation = TryGetString(item, "explanation", out string exp) ? exp : string.Empty;

                        GrammarCorrection located = GrammarCorrectionValidator.LocateAndNormalize(
                            source, hintedStart, hintedLength, original, suggestion, category, explanation);
                        if (located != null && !GrammarSentenceEdits.IsPurelyStylisticEdit(source, located))
                            list.Add(located);
                    }

                    return GrammarCorrectionValidator.KeepMatchingRanges(source, list);
                }
            }
            catch (JsonException)
            {
                return Array.Empty<GrammarCorrection>();
            }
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

        private static string LimitContext(string context)
        {
            if (string.IsNullOrEmpty(context)) return string.Empty;
            return context.Length <= 400 ? context : context.Substring(context.Length - 400);
        }

        private void ThrowIfDisposed()
        {
            if (Volatile.Read(ref _disposed) != 0)
                throw new ObjectDisposedException(nameof(OpenAiCompatibleGrammarFeedbackService));
        }
    }
}
