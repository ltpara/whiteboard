using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Speech;
using ClassroomAi.Core.Translation;

namespace ClassroomAi.Tests;

internal static partial class Program
{
    private static OpenAiCompatibleTranslationOptions ProtocolOptions() =>
        new(true, "https://protocol.invalid/v1", "test-key", "test-model", TimeSpan.FromMilliseconds(50));

    private static string ProtocolEnvelope(string content) => JsonSerializer.Serialize(new
    {
        choices = new[] { new { message = new { content } } }
    });

    private static HttpResponseMessage ProtocolResponse(string body, int status = 200) =>
        new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static async Task RunOnlineProtocolTests()
    {
        int checks = 0;
        foreach (int status in new[] { 401, 429, 500 })
        {
            using var client = new HttpClient(new ProtocolHandler((_, _) => Task.FromResult(ProtocolResponse("{}", status))));
            using var grammar = new OpenAiCompatibleGrammarFeedbackService(ProtocolOptions, client);
            var fallback = new ProtocolGrammarFallback();
            using var routed = new FallbackGrammarFeedbackService(grammar, fallback, () => true, ownsPrimary: false);
            var request = new GrammarFeedbackRequest("I have two apple.", "", Guid.NewGuid(), Guid.NewGuid());
            GrammarFeedbackResult result = await routed.ReviewAsync(request, CancellationToken.None);
            Equal(1, fallback.Calls, "Grammar HTTP fallback " + status);
            Equal("I have two apples.", result.CorrectedText, "Grammar HTTP correction " + status);
            Equal(request.SessionId, result.SessionId, "Grammar HTTP session " + status);
            checks++;

            using var translation = new OpenAiCompatibleTranslationService(ProtocolOptions, client);
            var localTranslation = new StubTranslationService("本地结果");
            using var translator = new FallbackTranslationService(new[] {
                new TranslationProviderStage("HTTP", translation, owned: false),
                new TranslationProviderStage("Local", localTranslation, owned: false) });
            TranslationResult translated = await translator.TranslateAsync(new TranslationRequest("A classroom sentence.", TranslationDirection.EnglishToChinese), CancellationToken.None);
            Equal("本地结果", translated.TranslatedText, "Translation HTTP fallback " + status);
            Equal(1, localTranslation.CallCount, "Translation HTTP fallback count " + status);
            checks++;

            using var conversation = new OpenAiCompatibleConversationService(ProtocolOptions, client);
            var localConversation = new StubConversationService("Hello. How are you?");
            var tutor = new FallbackConversationService(conversation, localConversation, () => true, ownsPrimary: false, ownsFallback: false);
            TutorReply reply = await tutor.ReplyAsync(new TutorRequest("Hello.", "Classroom", Array.Empty<ConversationMessage>()), CancellationToken.None);
            Equal(1, localConversation.CallCount, "Tutor HTTP fallback " + status);
            True(reply.Text.Length > 0, "Tutor HTTP empty fallback " + status);
            checks++;
        }

        foreach (string malformed in new[] { "", "not json", "{", "[]", "{}", "{\"corrections\":null}", "{\"corrections\":\"bad\"}",
            "{\"corrections\":[null]}", "{\"corrections\":[{}]}", "{\"corrections\":[{\"original\":\"apple\"}]}",
            "{\"corrections\":[{\"original\":\"apple\",\"suggestion\":3}]}", "{\"corrections\":[{\"original\":\"apple\",\"suggestion\":\" \"}]}" })
        {
            using var client = new HttpClient(new ProtocolHandler((_, _) => Task.FromResult(ProtocolResponse(ProtocolEnvelope(malformed)))));
            using var grammar = new OpenAiCompatibleGrammarFeedbackService(ProtocolOptions, client);
            var fallback = new ProtocolGrammarFallback();
            using var routed = new FallbackGrammarFeedbackService(grammar, fallback, () => true, ownsPrimary: false);
            GrammarFeedbackResult result = await routed.ReviewAsync(new GrammarFeedbackRequest("I have two apple.", ""), CancellationToken.None);
            Equal(1, fallback.Calls, "Malformed grammar response must invoke fallback " + malformed);
            Equal("I have two apples.", result.CorrectedText, "Malformed grammar response hid an error " + malformed);
            checks++;
        }

        foreach (string malformed in new[] { "not json", "{}", "{\"choices\":[]}", ProtocolEnvelope("") })
        {
            using var client = new HttpClient(new ProtocolHandler((_, _) => Task.FromResult(ProtocolResponse(malformed))));
            using var translation = new OpenAiCompatibleTranslationService(ProtocolOptions, client);
            var local = new StubTranslationService("本地结果");
            using var routed = new FallbackTranslationService(new[] { new TranslationProviderStage("HTTP", translation, owned: false), new TranslationProviderStage("Local", local, owned: false) });
            await routed.TranslateAsync(new TranslationRequest("A classroom sentence.", TranslationDirection.EnglishToChinese), CancellationToken.None);
            Equal(1, local.CallCount, "Malformed translation fallback " + malformed);
            checks++;
        }

        using (var client = new HttpClient(new ProtocolHandler(async (request, _) =>
        {
            Equal("Bearer", request.Headers.Authorization.Scheme, "Grammar authorization scheme");
            Equal("test-key", request.Headers.Authorization.Parameter, "Grammar authorization key");
            Equal("/v1/chat/completions", request.RequestUri.AbsolutePath, "Grammar endpoint");
            using JsonDocument payload = JsonDocument.Parse(await request.Content.ReadAsStringAsync());
            Equal(false, payload.RootElement.GetProperty("stream").GetBoolean(), "Grammar streaming flag");
            return ProtocolResponse(ProtocolEnvelope("```json\n{\"corrections\":[{\"original\":\"don't\",\"suggestion\":\"doesn't\",\"severity\":\"error\"}]}\n```"));
        })))
        using (var grammar = new OpenAiCompatibleGrammarFeedbackService(ProtocolOptions, client))
        {
            GrammarFeedbackResult result = await grammar.ReviewAsync(new GrammarFeedbackRequest("She don't like apples.", ""), CancellationToken.None);
            Equal("She doesn't like apples.", result.CorrectedText, "Valid grammar response merge");
            checks++;
        }

        using (var client = new HttpClient(new ProtocolHandler((_, _) => Task.FromResult(ProtocolResponse(ProtocolEnvelope("{\"corrections\":[]}"))))))
        using (var grammar = new OpenAiCompatibleGrammarFeedbackService(ProtocolOptions, client))
        {
            var fallback = new ProtocolGrammarFallback();
            using var routed = new FallbackGrammarFeedbackService(grammar, fallback, () => true, ownsPrimary: false);
            GrammarFeedbackResult result = await routed.ReviewAsync(new GrammarFeedbackRequest("I don't like apples.", ""), CancellationToken.None);
            Equal(0, fallback.Calls, "Valid empty corrections must remain valid");
            Equal(0, result.Corrections.Count, "Correct sentence must remain unchanged");
            checks++;
        }

        using (var client = new HttpClient(new ProtocolHandler((_, _) => Task.FromResult(ProtocolResponse(ProtocolEnvelope("{\"corrections\":[{\"original\":\"are\",\"suggestion\":\"were\",\"severity\":\"error\"}]}"))))))
        using (var grammar = new OpenAiCompatibleGrammarFeedbackService(ProtocolOptions, client))
        {
            GrammarFeedbackResult result = await grammar.ReviewAsync(new GrammarFeedbackRequest("He are happy.", ""), CancellationToken.None);
            Equal("He is happy.", result.CorrectedText, "Conflicting model correction must preserve strict agreement rule");
            checks++;
        }

        using (var client = new HttpClient(new ProtocolHandler(async (_, token) => { await Task.Delay(Timeout.Infinite, token); return ProtocolResponse("{}"); })))
        {
            using var grammar = new OpenAiCompatibleGrammarFeedbackService(ProtocolOptions, client);
            var local = new ProtocolGrammarFallback();
            int reportedTimeouts = 0;
            using var routed = new FallbackGrammarFeedbackService(
                grammar, local, () => true,
                onPrimaryFailure: error => { if (error is TimeoutException) reportedTimeouts++; },
                ownsPrimary: false);
            await routed.ReviewAsync(new GrammarFeedbackRequest("I have two apple.", ""), CancellationToken.None);
            Equal(1, local.Calls, "Grammar internal timeout must fall back");
            Equal(1, reportedTimeouts, "Grammar internal timeout must be reported as TimeoutException");
            checks++;
            using var canceled = new CancellationTokenSource();
            canceled.CancelAfter(10);
            bool observed = false;
            try { await routed.ReviewAsync(new GrammarFeedbackRequest("I have two apple.", ""), canceled.Token); }
            catch (OperationCanceledException) { observed = true; }
            True(observed, "User grammar cancellation must be propagated");
            Equal(1, local.Calls, "User grammar cancellation invoked fallback");
            checks++;

            using var translation = new OpenAiCompatibleTranslationService(ProtocolOptions, client);
            var localTranslation = new StubTranslationService("本地结果");
            using var translator = new FallbackTranslationService(new[] { new TranslationProviderStage("HTTP", translation, owned: false), new TranslationProviderStage("Local", localTranslation, owned: false) });
            await translator.TranslateAsync(new TranslationRequest("A classroom sentence.", TranslationDirection.EnglishToChinese), CancellationToken.None);
            Equal(1, localTranslation.CallCount, "Translation internal timeout must fall back");
            checks++;
            using var translationCanceled = new CancellationTokenSource();
            translationCanceled.CancelAfter(10);
            observed = false;
            try { await translator.TranslateAsync(new TranslationRequest("A classroom sentence.", TranslationDirection.EnglishToChinese), translationCanceled.Token); }
            catch (OperationCanceledException) { observed = true; }
            True(observed, "User translation cancellation must be propagated");
            Equal(1, localTranslation.CallCount, "User translation cancellation invoked fallback");
            checks++;
        }

        string sse = ": keep-alive\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"Hello. \"}}]}\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"How are you?\"}}]}\n\ndata: [DONE]\n\n";
        foreach (string body in new[] { sse, ProtocolEnvelope("Hello. How are you?") })
        {
            using var client = new HttpClient(new ProtocolHandler((_, _) => Task.FromResult(ProtocolResponse(body))));
            using var conversation = new OpenAiCompatibleConversationService(ProtocolOptions, client);
            var progress = new ProtocolProgress();
            TutorReply reply = await conversation.ReplyAsync(new TutorRequest("Hello.", "Classroom", Array.Empty<ConversationMessage>()), progress, CancellationToken.None);
            Equal("Hello. How are you?", reply.Text, "SSE or JSON gateway response");
            Equal("Hello. How are you?", string.Join(" ", progress.Chunks), "SSE progress content");
            checks++;
        }

        foreach (bool emit in new[] { false, true })
        {
            string prefix = emit ? "data: {\"choices\":[{\"delta\":{\"content\":\"Hello. How are you? \"}}]}\n\n" : ": keep-alive\n\n";
            using var client = new HttpClient(new ProtocolHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new ProtocolBrokenStream(prefix)) })));
            using var conversation = new OpenAiCompatibleConversationService(ProtocolOptions, client);
            var local = new StubConversationService("Hello. How are you?");
            var routed = new FallbackConversationService(conversation, local, () => true, ownsPrimary: false, ownsFallback: false);
            var progress = new ProtocolProgress();
            bool failed = false;
            try { await routed.ReplyAsync(new TutorRequest("Hello.", "Classroom", Array.Empty<ConversationMessage>()), progress, CancellationToken.None); }
            catch (IOException) { failed = true; }
            Equal(emit, failed, "Interrupted SSE failure after output " + emit);
            Equal(emit ? 0 : 1, local.CallCount, "Interrupted SSE fallback count " + emit);
            if (emit) True(progress.Chunks.Count > 0, "Interrupted SSE did not exercise emitted progress");
            checks++;
        }
        {
            string prefix = "data: {\"choices\":[{\"delta\":{\"content\":\"Hello. \"}}]}\n\n" +
                "data: {\"choices\":[{\"delta\":{\"content\":\"How are you? \"}}]}\n\n";
            using var cancelCts = new CancellationTokenSource();
            var firstChunkObserved = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var client = new HttpClient(new ProtocolHandler((_, _) => Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new ProtocolStalledStream(prefix)) })));
            using var conversation = new OpenAiCompatibleConversationService(ProtocolOptions, client);
            var local = new StubConversationService("Fallback should not run.");
            int primaryFailures = 0;
            var routed = new FallbackConversationService(
                conversation, local, () => true,
                onPrimaryFailure: _ => primaryFailures++,
                ownsPrimary: false, ownsFallback: false);
            var progress = new ProtocolSignalProgress(chunk =>
            {
                if (!string.IsNullOrEmpty(chunk))
                    firstChunkObserved.TrySetResult(true);
            });
            Task<TutorReply> pendingReply = routed.ReplyAsync(
                new TutorRequest("Hello.", "Classroom", Array.Empty<ConversationMessage>()),
                progress, cancelCts.Token);
            try
            {
                await firstChunkObserved.Task.WaitAsync(TimeSpan.FromSeconds(2));
            }
            catch (TimeoutException)
            {
                cancelCts.Cancel();
                throw new InvalidOperationException("The streaming cancellation test did not observe its first chunk.");
            }
            cancelCts.Cancel();
            bool canceledCleanly = false;
            try { await pendingReply; }
            catch (OperationCanceledException) { canceledCleanly = true; }
            True(canceledCleanly, "Canceling a streaming online reply must throw OperationCanceledException");
            Equal(0, primaryFailures, "User-canceled streaming online reply must not trigger onPrimaryFailure");
            Equal(0, local.CallCount, "User-canceled streaming online reply must not invoke local fallback");
            checks++;
        }

        // Streaming and non-streaming <think>...</think> stripping across split SSE chunks
        {
            string splitThinkSse =
                "data: {\"choices\":[{\"delta\":{\"content\":\"<th\"}}]}\n\n" +
                "data: {\"choices\":[{\"delta\":{\"content\":\"ink>hidden chain of thought</th\"}}]}\n\n" +
                "data: {\"choices\":[{\"delta\":{\"content\":\"ink>\\nHello! \"}}]}\n\n" +
                "data: {\"choices\":[{\"delta\":{\"content\":\"How are you?\"}}]}\n\n" +
                "data: [DONE]\n\n";
            using var sseClient = new HttpClient(new ProtocolHandler((_, _) => Task.FromResult(ProtocolResponse(splitThinkSse))));
            using var sseConversation = new OpenAiCompatibleConversationService(ProtocolOptions, sseClient);
            var progress = new ProtocolProgress();
            TutorReply sseReply = await sseConversation.ReplyAsync(
                new TutorRequest("Hi!", "Greetings", Array.Empty<ConversationMessage>()), progress, CancellationToken.None);
            Equal("Hello! How are you?", sseReply.Text, "Streaming reply must strip split <think> tags");
            True(progress.Chunks.TrueForAll(c => !c.Contains("think", StringComparison.OrdinalIgnoreCase) && !c.Contains("hidden", StringComparison.OrdinalIgnoreCase)),
                "Streaming progress must not emit <think> contents");
            Equal("Hello! How are you?", string.Join(" ", progress.Chunks), "Streaming progress visible text after <think>");
            checks++;

            using var nonStreamClient = new HttpClient(new ProtocolHandler((_, _) =>
                Task.FromResult(ProtocolResponse(ProtocolEnvelope("<think>draft reply</think>\nGood job!")))));
            using var nonStreamConversation = new OpenAiCompatibleConversationService(ProtocolOptions, nonStreamClient);
            TutorReply nonStreamReply = await nonStreamConversation.ReplyAsync(
                new TutorRequest("Hi!", "Greetings", Array.Empty<ConversationMessage>()), CancellationToken.None);
            Equal("Good job!", nonStreamReply.Text, "Non-streaming reply must strip <think> blocks");
            checks++;
        }

        // Grammar <think> stripping before JSON extraction & deletion edits (suggestion == "")
        {
            string thinkAndDeleteJson =
                "<think>Maybe {\"original\":\"ignored\"} is wrong.</think>\n" +
                "{\"corrections\":[{\"original\":\"about\",\"suggestion\":\"\",\"category\":\"介词\",\"severity\":\"error\",\"explanation\":\"discuss 直接接讨论内容，不加 about。\"}]}";
            using var grammarClient = new HttpClient(new ProtocolHandler((_, _) =>
                Task.FromResult(ProtocolResponse(ProtocolEnvelope(thinkAndDeleteJson)))));
            using var grammarService = new OpenAiCompatibleGrammarFeedbackService(ProtocolOptions, grammarClient);
            GrammarFeedbackResult deletionResult = await grammarService.ReviewAsync(
                new GrammarFeedbackRequest("I discussed about the problem.", ""), CancellationToken.None);
            Equal("I discussed the problem.", deletionResult.CorrectedText,
                "Online grammar must strip <think> and apply empty-suggestion deletion edits");
            True(deletionResult.Corrections.Count == 1 && deletionResult.Corrections[0].SuggestedFragment == "",
                "Deletion correction must keep empty SuggestedFragment");
            checks++;
        }

        // Injected HttpClient.Timeout shorter than options.Timeout must translate to TimeoutException (not user cancel)
        {
            Func<OpenAiCompatibleTranslationOptions> longTimeoutOptions = () =>
                new OpenAiCompatibleTranslationOptions(true, "https://protocol.invalid/v1", "test-key", "test-model", TimeSpan.FromSeconds(10));
            using var shortClient = new HttpClient(new ProtocolHandler(async (_, token) =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return ProtocolResponse("{}");
            }))
            {
                Timeout = TimeSpan.FromMilliseconds(35)
            };

            using var convSvc = new OpenAiCompatibleConversationService(longTimeoutOptions, shortClient);
            bool convTimedOut = false;
            try { await convSvc.ReplyAsync(new TutorRequest("Hello.", "Class", Array.Empty<ConversationMessage>()), CancellationToken.None); }
            catch (TimeoutException) { convTimedOut = true; }
            True(convTimedOut, "Injected HttpClient.Timeout in conversation service must throw TimeoutException");
            checks++;

            using var grammarSvc = new OpenAiCompatibleGrammarFeedbackService(longTimeoutOptions, shortClient);
            bool grammarTimedOut = false;
            try { await grammarSvc.ReviewAsync(new GrammarFeedbackRequest("I have two apple.", ""), CancellationToken.None); }
            catch (TimeoutException) { grammarTimedOut = true; }
            True(grammarTimedOut, "Injected HttpClient.Timeout in grammar service must throw TimeoutException");
            checks++;

            using var transSvc = new OpenAiCompatibleTranslationService(longTimeoutOptions, shortClient);
            bool transTimedOut = false;
            try { await transSvc.TranslateAsync(new TranslationRequest("Hello world.", TranslationDirection.EnglishToChinese), CancellationToken.None); }
            catch (TranslationEngineException ex) when (ex.InnerException is TimeoutException) { transTimedOut = true; }
            True(transTimedOut, "Injected HttpClient.Timeout in translation service must translate to timeout TranslationEngineException");
            checks++;

            Func<AzurePronunciationOptions> longAzureOptions = () =>
                new AzurePronunciationOptions(true, "eastasia", "test-azure-key", timeout: TimeSpan.FromSeconds(10));
            using var azureSvc = new AzurePronunciationAssessmentService(longAzureOptions, shortClient);
            AudioClip clip = CreatePcm16Clip(16000, 1, i => (short)(Math.Sin(i * 0.1) * 4000));
            AudioQualityReport quality = AudioQualityAnalyzer.Analyze(clip, null);
            bool azureTimedOut = false;
            try { await azureSvc.AssessAsync(new PronunciationAssessmentRequest("Hello.", clip, quality), CancellationToken.None); }
            catch (TimeoutException) { azureTimedOut = true; }
            True(azureTimedOut, "Injected HttpClient.Timeout in Azure pronunciation service must throw TimeoutException");
            checks++;
        }

        Console.WriteLine("ONLINE_PROTOCOL scenarios=" + checks + " failures=0");
    }

    private sealed class ProtocolStalledStream : Stream
    {
        private readonly byte[] _prefix;
        private int _offset;
        private readonly TaskCompletionSource<bool> _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _isDisposed;

        public ProtocolStalledStream(string prefix) => _prefix = Encoding.UTF8.GetBytes(prefix);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _prefix.Length;
        public override long Position { get => _offset; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count)
            => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (_isDisposed) throw new ObjectDisposedException(nameof(ProtocolStalledStream));
            if (_offset < _prefix.Length)
            {
                int n = Math.Min(count, _prefix.Length - _offset);
                Buffer.BlockCopy(_prefix, _offset, buffer, offset, n);
                _offset += n;
                return n;
            }
            await _disposed.Task.ConfigureAwait(false);
            throw new ObjectDisposedException(nameof(ProtocolStalledStream));
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_isDisposed) throw new ObjectDisposedException(nameof(ProtocolStalledStream));
            if (_offset < _prefix.Length)
            {
                int n = Math.Min(buffer.Length, _prefix.Length - _offset);
                _prefix.AsMemory(_offset, n).CopyTo(buffer);
                _offset += n;
                return n;
            }
            await _disposed.Task.ConfigureAwait(false);
            throw new ObjectDisposedException(nameof(ProtocolStalledStream));
        }

        protected override void Dispose(bool disposing)
        {
            _isDisposed = true;
            _disposed.TrySetResult(true);
            base.Dispose(disposing);
        }
    }

    private sealed class ProtocolHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;
        public ProtocolHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) => _send = send;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => _send(request, token);
    }

    private sealed class ProtocolGrammarFallback : IGrammarFeedbackService
    {
        public int Calls;
        public Task<GrammarFeedbackResult> ReviewAsync(GrammarFeedbackRequest request, CancellationToken token)
        { Calls++; return new RuleBasedGrammarFeedbackService().ReviewAsync(request, token); }
    }

    private sealed class ProtocolProgress : IProgress<string>
    {
        public readonly List<string> Chunks = new();
        public void Report(string value) { if (!string.IsNullOrWhiteSpace(value)) Chunks.Add(value.Trim()); }
    }

    private sealed class ProtocolSignalProgress : IProgress<string>
    {
        private readonly Action<string> _onReport;
        public ProtocolSignalProgress(Action<string> onReport) => _onReport = onReport;
        public void Report(string value) => _onReport(value);
    }

    private sealed class ProtocolBrokenStream : MemoryStream
    {
        public ProtocolBrokenStream(string prefix) : base(Encoding.UTF8.GetBytes(prefix)) { }
        public override int Read(byte[] buffer, int offset, int count)
        { if (Position == Length) throw new IOException("Simulated interrupted SSE"); return base.Read(buffer, offset, count); }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) => Task.FromResult(Read(buffer, offset, count));
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        { if (Position == Length) throw new IOException("Simulated interrupted SSE"); return base.ReadAsync(buffer, token); }
    }
}
