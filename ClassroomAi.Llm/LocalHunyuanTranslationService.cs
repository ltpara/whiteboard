using ClassroomAi.Core.Translation;
using LLama;
using LLama.Common;
using LLama.Native;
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
            ("《背影》", "The Sight of Father's Back"),
            ("春望", "Spring View"),
            ("静夜思", "Quiet Night Thought"),
            ("水调歌头", "Prelude to Water Melody"),
            ("一次函数", "linear function"),
            ("二次函数", "quadratic function"),
            ("三角函数", "trigonometric function"),
            ("立体几何", "solid geometry"),
            ("三视图", "three-view orthographic projection"),
            ("展开图", "net diagram"),
            ("斜率", "slope"), ("平方根", "square root"), ("分母", "denominator"),
            ("加速度", "acceleration"), ("电流", "electric current"), ("电压", "voltage"),
            ("光合作用", "photosynthesis"), ("细胞核", "cell nucleus"),
            ("催化剂", "catalyst"), ("反应速率", "reaction rate"), ("化学方程式", "chemical equation"),
            ("赤道", "equator"), ("经度", "longitude"), ("纬度", "latitude"),
            // High-frequency K12 English idioms / phrasal traps where small 2B models often mistranslate literally
            ("熟能生巧", "practice makes perfect"),
            ("一分耕耘，一分收获（没有付出就没有收获）", "No pains, no gains"),
            ("俗话说", "As the saying goes"),
            ("推迟", "put off"),
            ("已经结束", "has been over"),
            ("再小心也不为过", "cannot be too careful"),
            ("运动会", "sports meeting"),
            ("全心全意", "heart and soul")
        };

        private static readonly System.Text.RegularExpressions.Regex EnToZhLowercaseLeakRegex =
            new System.Text.RegularExpressions.Regex(
                @"(?<![A-Za-z0-9\\/_-])([a-z]{4,})(?![A-Za-z0-9_-])",
                System.Text.RegularExpressions.RegexOptions.Compiled);

        private static readonly HashSet<string> AllowedLowercaseLoanwordsInZh = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "http", "https", "www", "email", "wifi", "blog", "vlog", "quiz", "test", "mol", "sin", "cos", "tan", "log", "max", "min", "ppm", "bar", "rad", "cal", "ohm", "watt", "volt", "inch", "foot", "yard", "mile"
        };

        private static readonly string[] HunyuanAntiPrompts =
        {
            "<｜hy_end▁of▁sentence｜>",
            "<｜hy_place▁holder▁no▁2｜>",
            "<｜hy_User｜>",
            "<|im_end|>",
            "<|endoftext|>",
            "</s>"
        };

        private readonly string _modelDirectory;
        private readonly int _threads;
        private readonly uint _contextSize;
        private readonly LlamaAcceleratorMode _acceleratorMode;
        private readonly int? _gpuLayerCount;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _disposeCts = new CancellationTokenSource();
        private readonly object _disposeLock = new object();
        private LLamaWeights _model;
        private ModelParams _modelParameters;
        private LLamaContext _context;
        private LlamaModelExecutionInfo _executionInfo;
        private Task _disposeTask;
        private int _disposeRequested;

        public LlamaModelExecutionInfo ActiveExecutionInfo => _executionInfo;

        public LocalHunyuanTranslationService(
            string modelDirectory,
            int numberOfThreads = 6,
            uint contextSize = 1024,
            LlamaAcceleratorMode acceleratorMode = LlamaAcceleratorMode.Auto,
            int? gpuLayerCount = null)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new ArgumentException("Translator model directory is required.", nameof(modelDirectory));
            if (gpuLayerCount.HasValue && (gpuLayerCount.Value < 0 || gpuLayerCount.Value > 1000))
                throw new ArgumentOutOfRangeException(nameof(gpuLayerCount));
            _modelDirectory = Path.GetFullPath(modelDirectory);
            _threads = Math.Max(1, Math.Min(16, numberOfThreads));
            _contextSize = Math.Max(512u, Math.Min(4096u, contextSize));
            _acceleratorMode = acceleratorMode;
            _gpuLayerCount = gpuLayerCount;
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
                    await _workQueue.WaitAsync(_disposeCts.Token).ConfigureAwait(false);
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

            if (string.IsNullOrWhiteSpace(request.Text) ||
                LanguageDirectionDetector.IsNumericOrPunctuationOnly(request.Text))
                return new TranslationResult(request, request.Text, direction,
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

            CancellationTokenSource linkedCts;
            try
            {
                linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposeCts.Token);
            }
            catch (ObjectDisposedException)
            {
                throw new ObjectDisposedException(nameof(LocalHunyuanTranslationService));
            }

            using (linkedCts)
            {
                try
                {
                    await _workQueue.WaitAsync(linkedCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (Volatile.Read(ref _disposeRequested) != 0 && !cancellationToken.IsCancellationRequested)
                {
                    throw new ObjectDisposedException(nameof(LocalHunyuanTranslationService));
                }

                try
                {
                    ThrowIfDisposed();
                    linkedCts.Token.ThrowIfCancellationRequested();

                    string cleaned = await Task.Run(
                        () => TranslateParagraphsAsync(normalizedSource, direction, linkedCts.Token),
                        CancellationToken.None).ConfigureAwait(false);

                    linkedCts.Token.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(cleaned))
                        throw new TranslationEngineException("The local HY-MT translation model returned an empty result.");

                    return new TranslationResult(request, cleaned, direction, TranslationStatus.Translated,
                        stopwatch.Elapsed, "本地 HY-MT");
                }
                catch (ObjectDisposedException)
                {
                    throw;
                }
                catch (OperationCanceledException) when (Volatile.Read(ref _disposeRequested) != 0 && !cancellationToken.IsCancellationRequested)
                {
                    throw new ObjectDisposedException(nameof(LocalHunyuanTranslationService));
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
        }

        private async Task<string> TranslateParagraphsAsync(
            string source,
            TranslationDirection direction,
            CancellationToken cancellationToken)
        {
            EnsureModelLoaded();
            List<(string Text, bool StartsNewParagraph)> chunks = SplitIntoParagraphChunks(source, maxCharsPerChunk: 240);
            if (chunks.Count == 1)
            {
                string single = await GenerateChunkWithCjkGuardAsync(chunks[0].Text, direction, cancellationToken).ConfigureAwait(false);
                return single;
            }

            var translatedPieces = new List<(string Text, bool StartsNewParagraph)>(chunks.Count);
            for (int i = 0; i < chunks.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                (string chunk, bool startsNewParagraph) = chunks[i];
                if (string.IsNullOrWhiteSpace(chunk))
                    continue;

                string piece = await GenerateChunkWithCjkGuardAsync(chunk, direction, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(piece))
                    translatedPieces.Add((piece, startsNewParagraph));
            }
            return JoinTranslatedChunks(translatedPieces, direction);
        }

        private async Task<string> GenerateChunkWithCjkGuardAsync(
            string chunk,
            TranslationDirection direction,
            CancellationToken cancellationToken)
        {
            string raw = await GenerateChunkAsync(chunk, direction, cancellationToken).ConfigureAwait(false);
            string cleaned = CleanHunyuanOutput(chunk, raw, direction);

            // If ZH->EN leaked untranslated Chinese glued to an ASCII acronym (e.g. "DNA图谱"),
            // insert spaces at ASCII-CJK boundaries and retry that chunk once.
            if (direction == TranslationDirection.ChineseToEnglish &&
                !cancellationToken.IsCancellationRequested &&
                TranslationTextCleaner.ContainsCjkCharacters(cleaned))
            {
                string spaced = TranslationTextCleaner.InsertSpacesBetweenAsciiAndCjk(chunk);
                if (!string.Equals(spaced, chunk, StringComparison.Ordinal))
                {
                    string retryRaw = await GenerateChunkAsync(spaced, direction, cancellationToken).ConfigureAwait(false);
                    string retryCleaned = CleanHunyuanOutput(chunk, retryRaw, direction);
                    if (!string.IsNullOrWhiteSpace(retryCleaned) &&
                        !TranslationTextCleaner.ContainsCjkCharacters(retryCleaned))
                    {
                        return retryCleaned;
                    }
                }
            }

            // If EN->ZH leaked an untranslated lowercase English content word (e.g. "maternity福利")
            // in a non-formula sentence, retry once with explicit Chinese-only guidance.
            if (direction == TranslationDirection.EnglishToChinese &&
                !cancellationToken.IsCancellationRequested &&
                chunk.IndexOf('$') < 0 && chunk.IndexOf('\\') < 0 &&
                HasUntranslatedEnglishWordLeak(cleaned))
            {
                string retryRaw = await GenerateChunkAsync(chunk, direction, cancellationToken, strictNoEnglishLeak: true).ConfigureAwait(false);
                string retryCleaned = CleanHunyuanOutput(chunk, retryRaw, direction);
                if (!string.IsNullOrWhiteSpace(retryCleaned) &&
                    !HasUntranslatedEnglishWordLeak(retryCleaned))
                {
                    return retryCleaned;
                }
            }

            return cleaned;
        }

        private static bool HasUntranslatedEnglishWordLeak(string chineseOutput)
        {
            if (string.IsNullOrWhiteSpace(chineseOutput) || !TranslationTextCleaner.ContainsCjkCharacters(chineseOutput))
                return false;
            foreach (System.Text.RegularExpressions.Match m in EnToZhLowercaseLeakRegex.Matches(chineseOutput))
            {
                string w = m.Groups[1].Value;
                if (!AllowedLowercaseLoanwordsInZh.Contains(w))
                    return true;
            }
            return false;
        }

        private LLamaContext EnsureContext()
        {
            if (_context == null)
                _context = _model.CreateContext(_modelParameters);
            return _context;
        }

        private void ResetContext()
        {
            if (_context != null)
            {
                try { _context.Dispose(); }
                catch { }
                _context = null;
            }
        }

        private async Task<string> GenerateChunkAsync(
            string chunk,
            TranslationDirection direction,
            CancellationToken cancellationToken,
            bool strictNoEnglishLeak = false)
        {
            string promptBody = BuildHunyuanPrompt(chunk, direction);
            if (strictNoEnglishLeak && direction == TranslationDirection.EnglishToChinese)
                promptBody = promptBody.Replace("不要额外解释：", "不要额外解释，并将所有英文单词完整翻译为简体中文，不要残留英文词：");
            string formattedPrompt = "<｜hy_begin▁of▁sentence｜><｜hy_User｜>" + promptBody + "<｜hy_Assistant｜>";

            int maxTokens = Math.Min(640, Math.Max(96, chunk.Length * 3 + 48));
            LLamaContext context = EnsureContext();
            try
            {
                context.NativeHandle.MemoryClear(false);
                LLamaToken[] promptTokens = context.Tokenize(formattedPrompt, addBos: false, special: true);
                if (promptTokens == null || promptTokens.Length == 0)
                    throw new InvalidOperationException("Failed to tokenize HY-MT prompt.");

                int contextLimit = (int)context.ContextSize;
                int promptLen = Math.Min(promptTokens.Length, Math.Max(1, contextLimit - 4));
                int chunkSize = Math.Min(64, Math.Max(1, (int)context.BatchSize));
                var batch = new LLamaBatch();
                int lastLogitIndex = 0;

                for (int offset = 0; offset < promptLen; offset += chunkSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    batch.Clear();
                    int count = Math.Min(chunkSize, promptLen - offset);
                    for (int i = 0; i < count; i++)
                    {
                        int pos = offset + i;
                        bool needLogits = pos == promptLen - 1;
                        int idx = batch.Add(promptTokens[pos], pos, LLamaSeqId.Zero, needLogits);
                        if (needLogits) lastLogitIndex = idx;
                    }
                    DecodeResult prefillResult = await context.DecodeAsync(batch, cancellationToken).ConfigureAwait(false);
                    if (prefillResult != DecodeResult.Ok)
                        throw new InvalidOperationException($"HY-MT prefill failed ({prefillResult}).");
                }

                using (var sampler = CreateSampler(temperature: 0.2f, topK: 20, topP: 0.6f, repeatPenalty: 1.05f))
                {
                    sampler.Reset();
                    var decoder = new StreamingTokenDecoder(context);
                    var output = new StringBuilder();
                    int cursor = promptLen;

                    for (int step = 0; step < maxTokens; step++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        LLamaToken next = sampler.Sample(context.NativeHandle, lastLogitIndex);
                        sampler.Accept(next);

                        if (next.IsEndOfGeneration(_model.Vocab))
                            break;

                        decoder.Add(next);
                        string piece = decoder.Read();
                        if (!string.IsNullOrEmpty(piece))
                        {
                            output.Append(piece);
                            string current = output.ToString();
                            int stopIdx = FindEarliestAntiPrompt(current);
                            if (stopIdx >= 0)
                                return current.Substring(0, stopIdx).Trim();
                        }

                        if (step + 1 >= maxTokens || cursor >= contextLimit)
                            break;

                        batch.Clear();
                        lastLogitIndex = batch.Add(next, cursor, LLamaSeqId.Zero, true);
                        DecodeResult stepResult = await context.DecodeAsync(batch, cancellationToken).ConfigureAwait(false);
                        if (stepResult != DecodeResult.Ok)
                            throw new InvalidOperationException($"HY-MT decode failed ({stepResult}).");
                        cursor++;
                    }

                    string remaining = decoder.Read();
                    if (!string.IsNullOrEmpty(remaining))
                        output.Append(remaining);
                    string finalText = output.ToString();
                    int finalStop = FindEarliestAntiPrompt(finalText);
                    if (finalStop >= 0)
                        finalText = finalText.Substring(0, finalStop);
                    return finalText.Trim();
                }
            }
            catch
            {
                ResetContext();
                throw;
            }
        }

        private static int FindEarliestAntiPrompt(string text)
        {
            int earliest = -1;
            for (int i = 0; i < HunyuanAntiPrompts.Length; i++)
            {
                int idx = text.IndexOf(HunyuanAntiPrompts[i], StringComparison.Ordinal);
                if (idx >= 0 && (earliest < 0 || idx < earliest))
                    earliest = idx;
            }
            return earliest;
        }

        public static string BuildGlossaryBlock(string source, TranslationDirection direction)
        {
            if (string.IsNullOrWhiteSpace(source)) return string.Empty;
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
            if (glossaryMatches.Count == 0) return string.Empty;

            var sb = new StringBuilder();
            foreach (var pair in glossaryMatches)
                sb.Append(pair.Src).Append(" => ").AppendLine(pair.Dst);
            return sb.ToString().TrimEnd();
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
            return SplitIntoParagraphChunks(text, maxCharsPerChunk).ConvertAll(c => c.Text);
        }

        public static List<(string Text, bool StartsNewParagraph)> SplitIntoParagraphChunks(
            string text, int maxCharsPerChunk = 240)
        {
            var result = new List<(string Text, bool StartsNewParagraph)>();
            if (string.IsNullOrEmpty(text)) return result;

            string[] paragraphs = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var current = new StringBuilder();

            void FlushCurrent()
            {
                if (current.Length > 0)
                {
                    result.Add((current.ToString(), true));
                    current.Clear();
                }
            }

            foreach (string rawPara in paragraphs)
            {
                string para = rawPara.Trim();
                if (para.Length == 0) continue;

                // Keep every explicit newline-delimited paragraph as its own translation chunk so
                // HY-MT1.5 cannot silently collapse multi-line layouts into a single line.
                FlushCurrent();
                if (para.Length <= maxCharsPerChunk)
                {
                    result.Add((para, true));
                }
                else
                {
                    // Split overly long single paragraph cleanly on sentence boundaries while marking
                    // continuation slices so joining does not inject hard line breaks mid-paragraph.
                    int start = 0;
                    bool isFirstSlice = true;
                    while (start < para.Length)
                    {
                        int remain = para.Length - start;
                        string slice;
                        if (remain <= maxCharsPerChunk)
                        {
                            slice = para.Substring(start).Trim();
                            start = para.Length;
                        }
                        else
                        {
                            int cut = FindSentenceBoundary(para, start, start + maxCharsPerChunk);
                            slice = para.Substring(start, cut - start).Trim();
                            start = cut;
                        }

                        if (slice.Length > 0)
                        {
                            result.Add((slice, isFirstSlice));
                            isFirstSlice = false;
                        }
                    }
                }
            }

            FlushCurrent();
            if (result.Count == 0) result.Add((text.Trim(), true));
            return result;
        }

        public static string JoinTranslatedChunks(
            IReadOnlyList<(string Text, bool StartsNewParagraph)> pieces,
            TranslationDirection direction)
        {
            if (pieces == null || pieces.Count == 0) return string.Empty;

            var sb = new StringBuilder();
            for (int i = 0; i < pieces.Count; i++)
            {
                string piece = pieces[i].Text;
                if (string.IsNullOrWhiteSpace(piece)) continue;

                if (sb.Length > 0)
                {
                    if (pieces[i].StartsNewParagraph)
                    {
                        sb.Append('\n');
                    }
                    else if (direction == TranslationDirection.ChineseToEnglish)
                    {
                        char prev = sb[sb.Length - 1];
                        char next = piece[0];
                        if (!char.IsWhiteSpace(prev) && !char.IsWhiteSpace(next) &&
                            next != '.' && next != ',' && next != '!' && next != '?' &&
                            next != ';' && next != ':' && next != ')')
                        {
                            sb.Append(' ');
                        }
                    }
                    else
                    {
                        char prev = sb[sb.Length - 1];
                        char next = piece[0];
                        if (prev < 128 && next < 128 &&
                            char.IsLetterOrDigit(prev) && char.IsLetterOrDigit(next))
                        {
                            sb.Append(' ');
                        }
                    }
                }

                sb.Append(piece);
            }

            return sb.ToString();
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
            cleaned = TranslationTextCleaner.CleanModelOutput(source, cleaned, direction);
            // Single-line chunks must not introduce stray internal newlines.
            if (source.IndexOf('\n') < 0 && (cleaned.IndexOf('\n') >= 0 || cleaned.IndexOf('\r') >= 0))
            {
                string joiner = direction == TranslationDirection.ChineseToEnglish ? " " : string.Empty;
                cleaned = string.Join(joiner, cleaned.Replace("\r\n", "\n").Replace('\r', '\n')
                    .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => s.Trim()));
            }
            return cleaned;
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

            _model = LlamaBackendRuntime.LoadModelWithFallback(
                modelPath,
                _contextSize,
                _threads,
                _acceleratorMode,
                _gpuLayerCount,
                retainInitialContext: true,
                out ModelParams parameters,
                out LLamaContext initialContext,
                out LlamaModelExecutionInfo executionInfo);
            _modelParameters = parameters;
            _executionInfo = executionInfo;
            if (initialContext != null)
            {
                ResetContext();
                _context = initialContext;
            }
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
            try { _disposeCts.Cancel(); }
            catch (ObjectDisposedException) { }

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
                ResetContext();
                _model?.Dispose();
                _model = null;
                _modelParameters = null;
            }
            finally
            {
                _workQueue.Release();
                _workQueue.Dispose();
                _disposeCts.Dispose();
            }
        }
    }
}
