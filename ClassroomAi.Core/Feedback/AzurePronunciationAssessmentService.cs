using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using ClassroomAi.Core.Speech;

namespace ClassroomAi.Core.Feedback
{
    public sealed class AzurePronunciationOptions
    {
        public const string DefaultRegion = "eastasia";
        public const string DefaultLanguage = "en-US";

        public bool Enabled { get; }
        public string Region { get; }
        public string SubscriptionKey { get; }
        public string Language { get; }
        public TimeSpan Timeout { get; }

        public bool IsConfigured =>
            Enabled &&
            !string.IsNullOrWhiteSpace(Region) &&
            !string.IsNullOrWhiteSpace(SubscriptionKey);

        public AzurePronunciationOptions(
            bool enabled = false,
            string region = DefaultRegion,
            string subscriptionKey = "",
            string language = DefaultLanguage,
            TimeSpan? timeout = null)
        {
            Enabled = enabled;
            Region = string.IsNullOrWhiteSpace(region) ? DefaultRegion : region.Trim();
            SubscriptionKey = (subscriptionKey ?? string.Empty).Trim();
            Language = string.IsNullOrWhiteSpace(language) ? DefaultLanguage : language.Trim();
            Timeout = timeout ?? TimeSpan.FromSeconds(15);
            if (Timeout < TimeSpan.FromSeconds(3)) Timeout = TimeSpan.FromSeconds(3);
            if (Timeout > TimeSpan.FromSeconds(60)) Timeout = TimeSpan.FromSeconds(60);
        }

        public Uri ResolveEndpointUri()
        {
            string safeRegion = Uri.EscapeDataString(Region);
            string safeLang = Uri.EscapeDataString(Language);
            return new Uri(
                $"https://{safeRegion}.stt.speech.microsoft.com/speech/recognition/conversation/cognitiveservices/v1?language={safeLang}&format=detailed");
        }
    }

    /// <summary>
    /// Optional online pronunciation scorer backed by Azure AI Speech REST Pronunciation Assessment API.
    /// Requires no heavyweight native SDK; falls back seamlessly to the local acoustic scorer when
    /// unconfigured or offline.
    /// </summary>
    public sealed class AzurePronunciationAssessmentService : IPronunciationAssessmentService
    {
        private readonly Func<AzurePronunciationOptions> _optionsProvider;
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;
        private int _disposed;

        static AzurePronunciationAssessmentService()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
            catch { }
        }

        public AzurePronunciationAssessmentService(
            Func<AzurePronunciationOptions> optionsProvider,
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
                AzurePronunciationOptions options = _optionsProvider();
                return options != null && options.IsConfigured;
            }
        }

        public async Task<PronunciationAssessmentResult> AssessAsync(
            PronunciationAssessmentRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();

            if (request.Quality.Status != AudioQualityStatus.Usable &&
                request.Quality.Status != AudioQualityStatus.Uncalibrated)
            {
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.AudioRejected,
                    "当前录音未通过音频质量检查，请调整麦克风或重录。",
                    Array.Empty<PronunciationFeedback>(), TimeSpan.Zero);
            }

            string referenceText = (request.ReferenceText ?? string.Empty).Trim();
            if (referenceText.Length == 0)
            {
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.AlignmentUnavailable,
                    "缺少跟读参考句，无法进行发音评分。",
                    Array.Empty<PronunciationFeedback>(), TimeSpan.Zero);
            }

            AzurePronunciationOptions options = _optionsProvider();
            if (options == null || !options.IsConfigured)
            {
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.EngineUnavailable,
                    "未配置在线发音评测密钥。",
                    Array.Empty<PronunciationFeedback>(), TimeSpan.Zero);
            }

            var stopwatch = Stopwatch.StartNew();
            byte[] wavBytes = BuildWavBytes(request.Audio);

            var assessmentParams = new
            {
                ReferenceText = referenceText,
                GradingSystem = "HundredMark",
                Granularity = "Phoneme",
                Dimension = "Comprehensive",
                EnableMiscue = true
            };
            string assessmentHeader = Convert.ToBase64String(
                Encoding.UTF8.GetBytes(JsonSerializer.Serialize(assessmentParams)));

            using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeoutCts.CancelAfter(options.Timeout);
                try
                {
                    using (var httpRequest = new HttpRequestMessage(HttpMethod.Post, options.ResolveEndpointUri()))
                    {
                        httpRequest.Headers.Add("Ocp-Apim-Subscription-Key", options.SubscriptionKey);
                        httpRequest.Headers.Add("Pronunciation-Assessment", assessmentHeader);
                        httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                        httpRequest.Content = new ByteArrayContent(wavBytes);
                        httpRequest.Content.Headers.TryAddWithoutValidation(
                            "Content-Type",
                            $"audio/wav; codecs=audio/pcm; samplerate={request.Audio.SampleRate}");

                        HttpResponseMessage response = await _httpClient.SendAsync(httpRequest, timeoutCts.Token)
                            .ConfigureAwait(false);
                        using (response)
                        {
                            string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                            if (!response.IsSuccessStatusCode)
                                throw new InvalidOperationException($"Azure pronunciation API returned HTTP {(int)response.StatusCode}.");

                            stopwatch.Stop();
                            return ParseAzureResponse(request, body, stopwatch.Elapsed);
                        }
                    }
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException($"Azure pronunciation API timed out after {options.Timeout.TotalSeconds:0.#} seconds.");
                }
            }
        }

        public static PronunciationAssessmentResult ParseAzureResponse(
            PronunciationAssessmentRequest request, string responseJson, TimeSpan elapsed)
        {
            if (string.IsNullOrWhiteSpace(responseJson))
            {
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.AlignmentUnavailable,
                    "在线发音评测返回内容为空。",
                    Array.Empty<PronunciationFeedback>(), elapsed);
            }

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(responseJson);
            }
            catch (JsonException)
            {
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.AlignmentUnavailable,
                    "在线发音评测返回格式无法解析。",
                    Array.Empty<PronunciationFeedback>(), elapsed);
            }

            using (doc)
            {
                JsonElement root = doc.RootElement;
                if (!root.TryGetProperty("NBest", out JsonElement nbest) ||
                    nbest.ValueKind != JsonValueKind.Array ||
                    nbest.GetArrayLength() == 0)
                {
                    return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.AudioRejected,
                        "未检测到清晰英文发音，请靠近麦克风重读。",
                        Array.Empty<PronunciationFeedback>(), elapsed);
                }

                JsonElement best = nbest[0];
                JsonElement bestScores = ResolveScoreContainer(best);
                double accuracy = TryReadDouble(bestScores, "AccuracyScore");
                double fluency = TryReadDouble(bestScores, "FluencyScore");
                double completeness = TryReadDouble(bestScores, "CompletenessScore");
                double overall = TryReadDouble(bestScores, "PronScore");
                if (overall <= 0 && (accuracy > 0 || completeness > 0))
                    overall = accuracy * 0.60 + completeness * 0.25 + fluency * 0.15;

                var words = new List<WordPronunciationScore>();
                var feedbacks = new List<PronunciationFeedback>();
                int searchOffset = 0;

                if (best.TryGetProperty("Words", out JsonElement wordArray) && wordArray.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement w in wordArray.EnumerateArray())
                    {
                        string wordText = TryReadString(w, "Word");
                        if (string.IsNullOrWhiteSpace(wordText)) continue;
                        JsonElement wordScores = ResolveScoreContainer(w);
                        string errorType = TryReadString(wordScores, "ErrorType");
                        if (string.IsNullOrEmpty(errorType)) errorType = TryReadString(w, "ErrorType");
                        if (string.Equals(errorType, "Insertion", StringComparison.OrdinalIgnoreCase)) continue;

                        bool omitted = string.Equals(errorType, "Omission", StringComparison.OrdinalIgnoreCase);
                        double wordScore = omitted ? 0.0 : TryReadDouble(wordScores, "AccuracyScore");
                        long offsetTicks = TryReadLong(w, "Offset");
                        long durationTicks = TryReadLong(w, "Duration");
                        TimeSpan start = TimeSpan.FromTicks(Math.Max(0, offsetTicks));
                        TimeSpan end = TimeSpan.FromTicks(Math.Max(offsetTicks, offsetTicks + durationTicks));

                        var phonemes = new List<PhonemePronunciationScore>();
                        if (w.TryGetProperty("Phonemes", out JsonElement phonemeArray) && phonemeArray.ValueKind == JsonValueKind.Array)
                        {
                            foreach (JsonElement p in phonemeArray.EnumerateArray())
                            {
                                string sym = TryReadString(p, "Phoneme");
                                JsonElement pScores = ResolveScoreContainer(p);
                                double pScore = TryReadDouble(pScores, "AccuracyScore");
                                if (!string.IsNullOrWhiteSpace(sym))
                                    phonemes.Add(new PhonemePronunciationScore(sym, pScore, PhonemeArticulationTips.GetTip(sym)));
                            }
                        }

                        PronunciationWordStatus wordStatus = WordPronunciationScore.ClassifyScore(wordScore, omitted);
                        words.Add(new WordPronunciationScore(wordText, wordScore, start, end, wordStatus, phonemes));

                        int idx = FindWholeWordIndex(request.ReferenceText, wordText, searchOffset);
                        if (idx >= 0) searchOffset = idx + wordText.Length;
                        else idx = 0;

                        PronunciationFeedbackCategory cat = wordStatus == PronunciationWordStatus.Good
                            ? PronunciationFeedbackCategory.Acceptable
                            : PronunciationFeedbackCategory.NeedsPractice;
                        string tip = omitted
                            ? $"漏读了单词「{wordText}」，请注意完整朗读。"
                            : wordStatus == PronunciationWordStatus.Good
                                ? $"单词「{wordText}」发音准确（{wordScore:F0} 分）。"
                                : $"单词「{wordText}」得分 {wordScore:F0} 分，点击可听慢速示范。";
                        feedbacks.Add(new PronunciationFeedback(idx, Math.Min(wordText.Length, Math.Max(0, request.ReferenceText.Length - idx)),
                            wordText, cat, tip));
                    }
                }

                var summary = new PronunciationScoreSummary(
                    overall, accuracy, completeness, fluency, "Azure 发音评测", words);
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.Completed,
                    $"发音评测完成：{summary.OverallScore:F0} 分（{summary.GradeTitle}）",
                    feedbacks, elapsed, summary);
            }
        }

        private static int FindWholeWordIndex(string referenceText, string wordText, int startIndex)
        {
            if (string.IsNullOrEmpty(referenceText) || string.IsNullOrEmpty(wordText))
                return -1;
            int pos = Math.Max(0, startIndex);
            while (pos <= referenceText.Length - wordText.Length)
            {
                int idx = referenceText.IndexOf(wordText, pos, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return -1;
                int end = idx + wordText.Length;
                if (IsWordBoundary(referenceText, idx, isLeft: true) &&
                    IsWordBoundary(referenceText, end, isLeft: false))
                {
                    return idx;
                }
                pos = idx + 1;
            }
            return -1;
        }

        private static bool IsWordBoundary(string text, int boundaryIndex, bool isLeft)
        {
            if (isLeft)
            {
                if (boundaryIndex <= 0) return true;
                char prev = text[boundaryIndex - 1];
                if (char.IsLetterOrDigit(prev)) return false;
                if ((prev == '\'' || prev == '\u2019') && boundaryIndex >= 2 && char.IsLetterOrDigit(text[boundaryIndex - 2]))
                    return false;
                return true;
            }
            else
            {
                if (boundaryIndex >= text.Length) return true;
                char next = text[boundaryIndex];
                if (char.IsLetterOrDigit(next)) return false;
                if ((next == '\'' || next == '\u2019') && boundaryIndex + 1 < text.Length && char.IsLetterOrDigit(text[boundaryIndex + 1]))
                    return false;
                return true;
            }
        }

        private static JsonElement ResolveScoreContainer(JsonElement parent)
        {
            if (parent.TryGetProperty("PronunciationAssessment", out JsonElement nested) &&
                nested.ValueKind == JsonValueKind.Object)
            {
                return nested;
            }
            return parent;
        }

        private static byte[] BuildWavBytes(AudioClip clip)
        {
            byte[] data = clip.CopyWaveData();
            if (data.Length >= 44 && data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F')
                return data;

            int sampleRate = clip.SampleRate;
            short channels = (short)clip.Channels;
            short bitsPerSample = (short)clip.BitsPerSample;
            int byteRate = sampleRate * channels * (bitsPerSample / 8);
            short blockAlign = (short)(channels * (bitsPerSample / 8));

            using (var ms = new MemoryStream(44 + data.Length))
            using (var writer = new BinaryWriter(ms, Encoding.ASCII))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + data.Length);
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write(channels);
                writer.Write(sampleRate);
                writer.Write(byteRate);
                writer.Write(blockAlign);
                writer.Write(bitsPerSample);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(data.Length);
                writer.Write(data);
                return ms.ToArray();
            }
        }

        private static double TryReadDouble(JsonElement element, string name)
        {
            if (element.TryGetProperty(name, out JsonElement prop) && prop.TryGetDouble(out double val))
                return val;
            if (element.TryGetProperty("PronunciationAssessment", out JsonElement nested) &&
                nested.ValueKind == JsonValueKind.Object &&
                nested.TryGetProperty(name, out JsonElement nestedProp) &&
                nestedProp.TryGetDouble(out double nestedVal))
                return nestedVal;
            return 0.0;
        }

        private static long TryReadLong(JsonElement element, string name) =>
            element.TryGetProperty(name, out JsonElement prop) && prop.TryGetInt64(out long val) ? val : 0L;

        private static string TryReadString(JsonElement element, string name) =>
            element.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.String
                ? prop.GetString() ?? string.Empty
                : string.Empty;

        private void ThrowIfDisposed()
        {
            if (Volatile.Read(ref _disposed) != 0)
                throw new ObjectDisposedException(nameof(AzurePronunciationAssessmentService));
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
    }
}
