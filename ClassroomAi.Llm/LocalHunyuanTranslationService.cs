using ClassroomAi.Core.Translation;
using LLama;
using LLama.Common;
using LLama.Sampling;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Llm
{
    /// <summary>
    /// Dedicated offline Chinese-English translation service powered by Tencent HY-MT1.5-1.8B GGUF
    /// via LLamaSharp (hunyuan-dense architecture). Supports paragraph-preserving chunking for long
    /// courseware slides and HY-MT1.5 native terminology intervention for K12 curriculum proper nouns.
    /// </summary>
    public sealed class LocalHunyuanTranslationService : ITranslationService, IDisposable
    {
        private static readonly string[] PreferredModelFiles =
        {
            "HY-MT1.5-1.8B-Q6_K.gguf",
            "HY-MT1.5-1.8B-Q8_0.gguf",
            "HY-MT1.5-1.8B-Q4_K_M.gguf",
            "HY-MT1.5-1.8B.Q6_K.gguf",
            "HY-MT1.5-1.8B.Q5_K_M.gguf",
            "HY-MT1.5-1.8B.Q4_K_M.gguf"
        };

        // High-frequency K12 Chinese literature, classics, and subject terms injected ONLY when present
        // in the source text via HY-MT1.5's native terminology intervention prompt.
        private static readonly (string Zh, string En)[] K12Glossary =
        {
            ("世说新语", "A New Account of the Tales of the World (Shishuo Xinyu)"),
            ("咏雪", "Ode to Snow"),
            ("陈太丘与友期行", "Chen Taiqiu and His Friend"),
            ("谢太傅", "Grand Tutor Xie (Xie An)"),
            ("谢道韫", "Xie Daoyun"),
            ("论语", "The Analects"),
            ("红楼梦", "Dream of the Red Chamber"),
            ("三国演义", "Romance of the Three Kingdoms"),
            ("水浒传", "Water Margin"),
            ("西游记", "Journey to the West"),
            ("岳阳楼记", "Memorial to Yueyang Tower"),
            ("桃花源记", "Peach Blossom Spring"),
            ("出师表", "Memorial on Sending Out the Troops"),
            ("陋室铭", "Inscription on a Humble Dwelling"),
            ("爱莲说", "On the Love of the Lotus"),
            ("醉翁亭记", "Notes of the Old Drunkard's Pavilion"),
            ("小石潭记", "Notes of the Little Stone Pond"),
            ("朝花夕拾", "Dawn Blossoms Plucked at Dusk"),
            ("背影", "The Sight of Father's Back"),
            ("春望", "Spring View"),
            ("静夜思", "Quiet Night Thought"),
            ("水调歌头", "Prelude to Water Melody"),
            ("一次函数", "linear function"),
            ("二次函数", "quadratic function"),
            ("三角函数", "trigonometric function"),
            ("立体几何", "solid geometry"),
            ("三视图", "three-view orthographic projection"),
            ("展开图", "net diagram")
        };

        private readonly string _modelDirectory;
        private readonly int _threads;
        private readonly uint _contextSize;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly object _disposeLock = new object();
        private LLamaWeights _model;
        private ModelParams _modelParameters;
        private Task _disposeTask;
        private int _disposeRequested;

        public LocalHunyuanTranslationService(string modelDirectory, int numberOfThreads = 6, uint contextSize = 1024)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new ArgumentException("Translator model directory is required.", nameof(modelDirectory));
            _modelDirectory = Path.GetFullPath(modelDirectory);
            _threads = Math.Max(1, Math.Min(16, numberOfThreads));
            _contextSize = Math.Max(512u, Math.Min(4096u, contextSize));
        }

        /// <summary>
        /// Pre-loads HY-MT1.5 GGUF weights asynchronously on a background thread so the very first
        /// classroom translation skips the 2-4s cold disk load.
        /// </summary>
        public void WarmUpInBackground()
        {
            if (Volatile.Read(ref _disposeRequested) != 0 || _model != null)
                return;
            _ = Task.Run(async () =>
            {
                try
                {
                    await _workQueue.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        if (Volatile.Read(ref _disposeRequested) == 0)
                            EnsureModelLoaded();
                    }
                    finally
                    {
                        _workQueue.Release();
                    }
                }
                catch
                {
                }
            });
        }

        public static string FindModelFile(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return null;

            foreach (string preferred in PreferredModelFiles)
            {
                string candidate = Path.Combine(directory, preferred);
                if (File.Exists(candidate) && new FileInfo(candidate).Length > 100 * 1024 * 1024)
                    return candidate;
            }

            string anyGguf = Directory.GetFiles(directory, "*.gguf")
                .Where(path => new FileInfo(path).Length > 100 * 1024 * 1024)
                .OrderByDescending(path => path.IndexOf("HY-MT", StringComparison.OrdinalIgnoreCase) >= 0)
                .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            return anyGguf;
        }

        public async Task<TranslationResult> TranslateAsync(
            TranslationRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ThrowIfDisposed();

            Stopwatch stopwatch = Stopwatch.StartNew();
            TranslationDirection direction = request.Direction == TranslationDirection.Auto
                ? LanguageDirectionDetector.Detect(request.Text)
                : request.Direction;

            if (direction == TranslationDirection.Unknown && string.IsNullOrWhiteSpace(request.Text))
                return new TranslationResult(request, request.Text, TranslationDirection.Unknown,
                    TranslationStatus.Unchanged, stopwatch.Elapsed, "本地 HY-MT");

            if (direction == TranslationDirection.Unknown || direction == TranslationDirection.Auto)
                return new TranslationResult(request, request.Text, TranslationDirection.Unknown,
                    TranslationStatus.DirectionRequired, stopwatch.Elapsed, "本地 HY-MT");

            if (direction != TranslationDirection.ChineseToEnglish &&
                direction != TranslationDirection.EnglishToChinese)
                throw new ArgumentOutOfRangeException(nameof(request));

            string normalizedSource = TranslationTextCleaner.NormalizeSourceForDirection(request.Text, direction);
            if (string.IsNullOrWhiteSpace(normalizedSource))
                throw new TranslationIncompleteException("The translation request text is empty.");

            await _workQueue.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposed();
                cancellationToken.ThrowIfCancellationRequested();

                string cleaned = await Task.Run(
                    () => TranslateParagraphsAsync(normalizedSource, direction, cancellationToken),
                    CancellationToken.None).ConfigureAwait(false);

                if (string.IsNullOrWhiteSpace(cleaned))
                    throw new TranslationEngineException("The local HY-MT translation model returned an empty result.");

                return new TranslationResult(request, cleaned, direction, TranslationStatus.Translated,
                    stopwatch.Elapsed, "本地 HY-MT");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (TranslationResourceException)
            {
                throw;
            }
            catch (TranslationIncompleteException)
            {
                throw;
            }
            catch (TranslationEngineException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new TranslationEngineException("Local HY-MT translation failed: " + ex.Message, ex);
            }
            finally
            {
                _workQueue.Release();
            }
        }

        private async Task<string> TranslateParagraphsAsync(
            string source,
            TranslationDirection direction,
            CancellationToken cancellationToken)
        {
            EnsureModelLoaded();
            List<string> chunks = SplitIntoChunks(source, maxCharsPerChunk: 240);
            if (chunks.Count == 1)
            {
                string single = await GenerateChunkAsync(chunks[0], direction, cancellationToken).ConfigureAwait(false);
                return CleanHunyuanOutput(chunks[0], single, direction);
            }

            var sb = new StringBuilder();
            for (int i = 0; i < chunks.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string chunk = chunks[i];
                if (string.IsNullOrWhiteSpace(chunk))
                {
                    if (sb.Length > 0) sb.Append('\n');
                    continue;
                }
                string piece = await GenerateChunkAsync(chunk, direction, cancellationToken).ConfigureAwait(false);
                piece = CleanHunyuanOutput(chunk, piece, direction);
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(piece);
            }
            return sb.ToString();
        }

        private async Task<string> GenerateChunkAsync(
            string chunk,
            TranslationDirection direction,
            CancellationToken cancellationToken)
        {
            string promptBody = BuildHunyuanPrompt(chunk, direction);
            string formattedPrompt = "<｜hy_begin▁of▁sentence｜><｜hy_User｜>" + promptBody + "<｜hy_Assistant｜>";

            int maxTokens = Math.Min(640, Math.Max(96, chunk.Length * 3 + 48));
            var executor = new StatelessExecutor(_model, _modelParameters);
            using (var sampler = CreateSampler(temperature: 0.2f, topK: 20, topP: 0.6f, repeatPenalty: 1.05f))
            {
                var inference = new InferenceParams
                {
                    MaxTokens = maxTokens,
                    AntiPrompts = new[]
                    {
                        "<｜hy_end▁of▁sentence｜>",
                        "<｜hy_place▁holder▁no▁2｜>",
                        "<｜hy_User｜>",
                        "<|im_end|>",
                        "<|endoftext|>",
                        "</s>"
                    },
                    SamplingPipeline = sampler
                };

                var output = new StringBuilder();
                await foreach (string token in executor.InferAsync(formattedPrompt, inference, cancellationToken))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!string.IsNullOrEmpty(token))
                        output.Append(token);
                }
                return output.ToString().Trim();
            }
        }

        public static string BuildHunyuanPrompt(string source, TranslationDirection direction)
        {
            string targetLang = direction == TranslationDirection.ChineseToEnglish ? "英语" : "中文";
            var glossaryMatches = new List<(string Src, string Dst)>();

            foreach (var entry in K12Glossary)
            {
                if (direction == TranslationDirection.ChineseToEnglish)
                {
                    if (source.IndexOf(entry.Zh, StringComparison.Ordinal) >= 0)
                        glossaryMatches.Add((entry.Zh, entry.En));
                }
                else
                {
                    if (source.IndexOf(entry.En, StringComparison.OrdinalIgnoreCase) >= 0)
                        glossaryMatches.Add((entry.En, entry.Zh));
                }
                if (glossaryMatches.Count >= 6) break;
            }

            if (glossaryMatches.Count > 0)
            {
                var sb = new StringBuilder();
                sb.AppendLine("参考下面的翻译：");
                foreach (var pair in glossaryMatches)
                {
                    sb.Append(pair.Src).Append(" 翻译成 ").AppendLine(pair.Dst);
                }
                sb.AppendLine();
                sb.Append("将以下文本翻译为").Append(targetLang).AppendLine("，注意只需要输出翻译后的结果，不要额外解释：");
                sb.Append(source);
                return sb.ToString();
            }

            return "将以下文本翻译为" + targetLang + "，注意只需要输出翻译后的结果，不要额外解释：\n\n" + source;
        }

        public static List<string> SplitIntoChunks(string text, int maxCharsPerChunk = 240)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(text)) return result;

            string[] paragraphs = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var current = new StringBuilder();

            void FlushCurrent()
            {
                if (current.Length > 0)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }
            }

            foreach (string rawPara in paragraphs)
            {
                string para = rawPara.Trim();
                if (para.Length == 0) continue;

                if (para.Length <= maxCharsPerChunk)
                {
                    if (current.Length > 0 && current.Length + 1 + para.Length > maxCharsPerChunk)
                        FlushCurrent();
                    if (current.Length > 0) current.Append('\n');
                    current.Append(para);
                }
                else
                {
                    FlushCurrent();
                    // Split overly long single paragraph cleanly on sentence boundaries
                    int start = 0;
                    while (start < para.Length)
                    {
                        int remain = para.Length - start;
                        if (remain <= maxCharsPerChunk)
                        {
                            result.Add(para.Substring(start).Trim());
                            break;
                        }
                        int cut = FindSentenceBoundary(para, start, start + maxCharsPerChunk);
                        result.Add(para.Substring(start, cut - start).Trim());
                        start = cut;
                    }
                }
            }

            FlushCurrent();
            if (result.Count == 0) result.Add(text.Trim());
            return result;
        }

        private static int FindSentenceBoundary(string text, int start, int maxEnd)
        {
            for (int i = maxEnd - 1; i > start + 40; i--)
            {
                char c = text[i];
                if (c == '。' || c == '！' || c == '？' || c == '；' || c == '.' || c == '!' || c == '?' || c == ';')
                    return i + 1;
            }
            for (int i = maxEnd - 1; i > start + 40; i--)
            {
                char c = text[i];
                if (c == '，' || c == ',' || c == ' ')
                    return i + 1;
            }
            return maxEnd;
        }

        private static string CleanHunyuanOutput(string source, string raw, TranslationDirection direction)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string cleaned = raw
                .Replace("<｜hy_end▁of▁sentence｜>", string.Empty)
                .Replace("<｜hy_place▁holder▁no▁2｜>", string.Empty)
                .Replace("<｜hy_Assistant｜>", string.Empty)
                .Replace("<｜hy_User｜>", string.Empty)
                .Replace("<｜hy_begin▁of▁sentence｜>", string.Empty)
                .Trim();
            return TranslationTextCleaner.CleanModelOutput(source, cleaned, direction);
        }

        private static DefaultSamplingPipeline CreateSampler(float temperature, int topK, float topP, float repeatPenalty)
        {
            var sampler = new DefaultSamplingPipeline();
            typeof(DefaultSamplingPipeline).GetProperty("Temperature")?.SetValue(sampler, temperature);
            typeof(DefaultSamplingPipeline).GetProperty("TopK")?.SetValue(sampler, topK);
            typeof(DefaultSamplingPipeline).GetProperty("TopP")?.SetValue(sampler, topP);
            typeof(DefaultSamplingPipeline).GetProperty("RepeatPenalty")?.SetValue(sampler, repeatPenalty);
            return sampler;
        }

        private void EnsureModelLoaded()
        {
            if (_model != null) return;
            ThrowIfDisposed();
            string modelPath = FindModelFile(_modelDirectory);
            if (string.IsNullOrWhiteSpace(modelPath))
                throw new TranslationResourceException("未找到本地 HY-MT1.5 翻译模型文件：" + _modelDirectory);

            _modelParameters = new ModelParams(modelPath)
            {
                ContextSize = _contextSize,
                GpuLayerCount = 0,
                Threads = _threads,
                BatchThreads = _threads
            };
            _model = LLamaWeights.LoadFromFile(_modelParameters);
        }

        private void ThrowIfDisposed()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(LocalHunyuanTranslationService));
        }

        public void Dispose()
        {
            DisposeAsync().GetAwaiter().GetResult();
        }

        public Task DisposeAsync()
        {
            Interlocked.Exchange(ref _disposeRequested, 1);
            lock (_disposeLock)
            {
                if (_disposeTask == null)
                    _disposeTask = DisposeCoreAsync();
                return _disposeTask;
            }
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
    }
}
