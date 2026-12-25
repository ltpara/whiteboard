using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FunctionGraph.Core.Models;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Whiteboard.App
{
    /// <summary>
    /// Offline end-to-end handwritten math formula recognizer powered by Pix2Text-MFR 1.5
    /// (DeiT 384x384 vision encoder + TrOCR 6-layer decoder) running locally on Microsoft.ML.OnnxRuntime.
    /// Recognizes full multi-character equations (including superscripts, cursive x/y, trig functions,
    /// fractions, and pi) directly from the rendered ink image without brittle per-character segmentation.
    /// </summary>
    internal sealed class OnnxMathFormulaRecognizer : IDisposable
    {
        private const int ImageSize = 384;
        private const int MaxRenderBitmapSide = 2048;
        private const long BosTokenId = 1;
        private const long EosTokenId = 2;
        private const int MaxDecodeTokens = 64;

        private readonly string _modelDirectory;
        private readonly object _lock = new object();
        private InferenceSession _encoder;
        private InferenceSession _decoder;
        private Task<bool> _sessionInitialization;
        private string[] _idToToken;
        private string _encoderInputName;
        private string _decoderInputIdsName;
        private string _decoderEncoderStatesName;
        private bool _loadAttempted;
        private volatile bool _isReady;
        private volatile bool _disposed;

        private static readonly Dictionary<char, byte> Gpt2UnicodeToByte = BuildGpt2UnicodeToByteMap();

        public OnnxMathFormulaRecognizer(string modelDirectory = null)
        {
            _modelDirectory = ResolveModelDirectory(modelDirectory);
        }

        public string ModelDirectory => _modelDirectory;

        internal string LastError { get; private set; }

        public bool IsModelAvailable =>
            !string.IsNullOrWhiteSpace(_modelDirectory) &&
            File.Exists(Path.Combine(_modelDirectory, "encoder_model.onnx")) &&
            File.Exists(Path.Combine(_modelDirectory, "decoder_model.onnx")) &&
            File.Exists(Path.Combine(_modelDirectory, "tokenizer.json"));

        public static string GetDefaultLocalModelDirectory()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, "ltpara", "Whiteboard", "Models", "MathFormula", "pix2text-mfr-1.5");
        }

        private static string ResolveModelDirectory(string explicitDir)
        {
            if (!string.IsNullOrWhiteSpace(explicitDir))
                return explicitDir;

            string[] candidates =
            {
                GetDefaultLocalModelDirectory(),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Models", "MathFormula", "pix2text-mfr-1.5")
            };

            foreach (string dir in candidates)
            {
                if (File.Exists(Path.Combine(dir, "encoder_model.onnx")) &&
                    File.Exists(Path.Combine(dir, "decoder_model.onnx")) &&
                    File.Exists(Path.Combine(dir, "tokenizer.json")))
                {
                    return dir;
                }
            }

            return candidates[0];
        }

        public void WarmUpInBackground()
        {
            if (!IsModelAvailable || _disposed) return;
            Task.Run(() =>
            {
                try { EnsureSessionsLoaded(); }
                catch { }
            });
        }

        public IReadOnlyList<string> RecognizeStrokes(
            IReadOnlyList<HandwritingStroke2D> strokes,
            CancellationToken cancellationToken = default)
        {
            if (strokes == null || strokes.Count == 0 || !IsModelAvailable)
                return Array.Empty<string>();

            cancellationToken.ThrowIfCancellationRequested();
            if (!EnsureSessionsLoaded(cancellationToken))
                return Array.Empty<string>();

            var hypotheses = new List<string>(2);

            using (Bitmap bmp = RenderStrokesToBitmap(strokes, padRatio: 0.14))
            {
                if (bmp != null)
                {
                    string latex = RecognizeBitmapCore(bmp, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(latex))
                        hypotheses.Add(latex);
                }
            }

            return hypotheses;
        }

        internal string RecognizeBitmap(Bitmap bitmap, CancellationToken cancellationToken = default)
        {
            if (bitmap == null || !IsModelAvailable)
                return string.Empty;
            if (!EnsureSessionsLoaded(cancellationToken))
                return string.Empty;
            return RecognizeBitmapCore(bitmap, cancellationToken);
        }

        private string RecognizeBitmapCore(Bitmap source, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            float[] pixelData = PreprocessBitmapToNchw(source);
            var pixelTensor = new DenseTensor<float>(pixelData, new[] { 1, 3, ImageSize, ImageSize });

            float[] encoderHidden;
            int[] encoderShape;

            EnterLock(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_disposed || _encoder == null || _decoder == null)
                    return string.Empty;

                using (IDisposableReadOnlyCollection<DisposableNamedOnnxValue> encOut = RunSessionWithCancellation(
                    _encoder,
                    new[] { NamedOnnxValue.CreateFromTensor(_encoderInputName, pixelTensor) },
                    cancellationToken))
                {
                    Tensor<float> hiddenTensor = encOut.First().AsTensor<float>();
                    encoderShape = hiddenTensor.Dimensions.ToArray();
                    encoderHidden = hiddenTensor.ToArray();
                }
            }
            finally { Monitor.Exit(_lock); }

            var encoderStatesTensor = new DenseTensor<float>(encoderHidden, encoderShape);
            var generatedIds = new List<long>(32) { BosTokenId };

            for (int step = 0; step < MaxDecodeTokens; step++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var inputIdsTensor = new DenseTensor<long>(generatedIds.ToArray(), new[] { 1, generatedIds.Count });
                var decInputs = new[]
                {
                    NamedOnnxValue.CreateFromTensor(_decoderInputIdsName, inputIdsTensor),
                    NamedOnnxValue.CreateFromTensor(_decoderEncoderStatesName, encoderStatesTensor)
                };

                long nextTokenId;
                EnterLock(cancellationToken);
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (_disposed || _decoder == null)
                        return string.Empty;

                    using (IDisposableReadOnlyCollection<DisposableNamedOnnxValue> decOut =
                        RunSessionWithCancellation(_decoder, decInputs, cancellationToken))
                    {
                        Tensor<float> logits = decOut.First().AsTensor<float>();
                        int seqLen = logits.Dimensions[1];
                        int vocabSize = logits.Dimensions[2];
                        int lastPos = seqLen - 1;

                        int bestIdx = 0;
                        float bestVal = float.NegativeInfinity;
                        for (int v = 0; v < vocabSize; v++)
                        {
                            float val = logits[0, lastPos, v];
                            if (val > bestVal)
                            {
                                bestVal = val;
                                bestIdx = v;
                            }
                        }

                        nextTokenId = bestIdx;
                    }
                }
                finally { Monitor.Exit(_lock); }

                generatedIds.Add(nextTokenId);
                if (nextTokenId == EosTokenId)
                    break;

                // Repetitive-loop guard against degenerate strokes
                if (generatedIds.Count >= 14 && IsTrailingRepetitionLoop(generatedIds))
                    break;
            }

            return DecodeTokenIds(generatedIds);
        }

        private static IDisposableReadOnlyCollection<DisposableNamedOnnxValue> RunSessionWithCancellation(
            InferenceSession session,
            IReadOnlyCollection<NamedOnnxValue> inputs,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var runOptionsLock = new object();
            bool runOptionsDisposed = false;
            var options = new RunOptions();
            try
            {
                using (cancellationToken.Register(() =>
                {
                    lock (runOptionsLock)
                    {
                        if (!runOptionsDisposed)
                            options.Terminate = true;
                    }
                }))
                {
                    try
                    {
                        return session.Run(inputs, session.OutputMetadata.Keys.ToArray(), options);
                    }
                    catch (OnnxRuntimeException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException(cancellationToken);
                    }
                }
            }
            finally
            {
                lock (runOptionsLock)
                {
                    runOptionsDisposed = true;
                    options.Dispose();
                }
            }
        }

        private static bool IsTrailingRepetitionLoop(List<long> ids)
        {
            int n = ids.Count;
            // Same token repeated 8 times consecutively
            long last = ids[n - 1];
            int sameCount = 1;
            for (int i = n - 2; i >= Math.Max(0, n - 9); i--)
            {
                if (ids[i] == last) sameCount++;
                else break;
            }
            if (sameCount >= 8) return true;

            // 2-token pattern repeated 5 times
            if (n >= 11)
            {
                long a = ids[n - 2], b = ids[n - 1];
                bool repeat2 = true;
                for (int k = 1; k <= 4; k++)
                {
                    if (ids[n - 2 - 2 * k] != a || ids[n - 1 - 2 * k] != b)
                    {
                        repeat2 = false;
                        break;
                    }
                }
                if (repeat2) return true;
            }

            return false;
        }

        internal static Bitmap RenderStrokesToBitmap(IReadOnlyList<HandwritingStroke2D> strokes, double padRatio = 0.14)
        {
            double minX = double.MaxValue, maxX = double.MinValue;
            double minY = double.MaxValue, maxY = double.MinValue;
            int totalPts = 0;
            foreach (HandwritingStroke2D s in strokes)
            {
                if (s?.Points == null) continue;
                foreach (HandwritingPoint2D p in s.Points)
                {
                    if (double.IsNaN(p.X) || double.IsInfinity(p.X) || double.IsNaN(p.Y) || double.IsInfinity(p.Y))
                        continue;
                    if (p.X < minX) minX = p.X;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.Y > maxY) maxY = p.Y;
                    totalPts++;
                }
            }
            if (totalPts == 0) return null;

            double rawW = Math.Max(16.0, maxX - minX);
            double rawH = Math.Max(16.0, maxY - minY);
            double maxDim = Math.Max(rawW, rawH);

            double padX = Math.Max(16.0, maxDim * padRatio);
            double padY = Math.Max(16.0, maxDim * padRatio);

            double contentW = rawW + padX * 2.0;
            double contentH = rawH + padY * 2.0;

            // Keep aspect ratio within Pix2Text's comfortable horizontal formula range so 384x384 resize stays crisp
            if (contentH < contentW * 0.28)
            {
                double extraY = (contentW * 0.28 - contentH) * 0.5;
                padY += extraY;
                contentH = rawH + padY * 2.0;
            }
            if (contentW < contentH * 1.15)
            {
                double extraX = (contentH * 1.15 - contentW) * 0.5;
                padX += extraX;
                contentW = rawW + padX * 2.0;
            }

            // Render at clean high resolution before bicubic resize to 384x384,
            // scaling down below 1.0 when strokes span huge coordinates to prevent OOM.
            double maxContentSide = Math.Max(contentW, contentH);
            double targetMaxSide = 560.0;
            double scale = maxContentSide > MaxRenderBitmapSide
                ? MaxRenderBitmapSide / maxContentSide
                : Math.Min(2.5, Math.Max(1.0, targetMaxSide / maxContentSide));
            int bmpW = Math.Max(64, Math.Min(MaxRenderBitmapSide, (int)Math.Ceiling(contentW * scale)));
            int bmpH = Math.Max(64, Math.Min(MaxRenderBitmapSide, (int)Math.Ceiling(contentH * scale)));

            var bmp = new Bitmap(bmpW, bmpH, PixelFormat.Format24bppRgb);
            try
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.CompositingQuality = CompositingQuality.HighQuality;

                    // Pen thickness tuned to match natural stylus/blackboard ink weight
                    float penWidth = (float)Math.Max(3.2, Math.Min(8.5, Math.Min(bmpW, bmpH) * 0.022));
                    using (var pen = new Pen(Color.FromArgb(15, 23, 42), penWidth))
                    using (var dotBrush = new SolidBrush(Color.FromArgb(15, 23, 42)))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;

                        foreach (HandwritingStroke2D s in strokes)
                        {
                            if (s?.Points == null || s.Points.Count == 0) continue;
                            var validPts = new List<PointF>(s.Points.Count);
                            for (int i = 0; i < s.Points.Count; i++)
                            {
                                HandwritingPoint2D pt = s.Points[i];
                                if (double.IsNaN(pt.X) || double.IsInfinity(pt.X) || double.IsNaN(pt.Y) || double.IsInfinity(pt.Y))
                                    continue;
                                validPts.Add(new PointF(
                                    (float)((pt.X - minX + padX) * scale),
                                    (float)((pt.Y - minY + padY) * scale)));
                            }
                            if (validPts.Count == 0) continue;
                            if (validPts.Count == 1)
                            {
                                float r = Math.Max(2.2f, penWidth * 0.65f);
                                g.FillEllipse(dotBrush, validPts[0].X - r, validPts[0].Y - r, r * 2f, r * 2f);
                                continue;
                            }
                            g.DrawLines(pen, validPts.ToArray());
                        }
                    }
                }

                return bmp;
            }
            catch
            {
                bmp.Dispose();
                throw;
            }
        }

        private static float[] PreprocessBitmapToNchw(Bitmap source)
        {
            using (var resized = new Bitmap(ImageSize, ImageSize, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(resized))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    using (var attrs = new ImageAttributes())
                    {
                        attrs.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(
                            source,
                            new Rectangle(0, 0, ImageSize, ImageSize),
                            0, 0, source.Width, source.Height,
                            GraphicsUnit.Pixel,
                            attrs);
                    }
                }

                var rect = new Rectangle(0, 0, ImageSize, ImageSize);
                BitmapData bmpData = resized.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    int stride = bmpData.Stride;
                    byte[] raw = new byte[stride * ImageSize];
                    Marshal.Copy(bmpData.Scan0, raw, 0, raw.Length);

                    int planeSize = ImageSize * ImageSize;
                    var nchw = new float[3 * planeSize];
                    const float invScale = 1.0f / 127.5f;

                    for (int y = 0; y < ImageSize; y++)
                    {
                        int srcRow = y * stride;
                        int dstRow = y * ImageSize;
                        for (int x = 0; x < ImageSize; x++)
                        {
                            int srcIdx = srcRow + x * 3;
                            int dstIdx = dstRow + x;
                            // Format24bppRgb stores BGR in memory; model expects RGB in [-1, 1]
                            float b = raw[srcIdx] * invScale - 1.0f;
                            float gg = raw[srcIdx + 1] * invScale - 1.0f;
                            float r = raw[srcIdx + 2] * invScale - 1.0f;
                            nchw[dstIdx] = r;
                            nchw[planeSize + dstIdx] = gg;
                            nchw[2 * planeSize + dstIdx] = b;
                        }
                    }

                    return nchw;
                }
                finally
                {
                    resized.UnlockBits(bmpData);
                }
            }
        }

        private void EnterLock(CancellationToken cancellationToken)
        {
            while (!Monitor.TryEnter(_lock, 50))
                cancellationToken.ThrowIfCancellationRequested();
        }

        private bool EnsureSessionsLoaded(CancellationToken cancellationToken = default)
        {
            if (_isReady)
                return true;

            Task<bool> initialization;
            EnterLock(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_disposed) return false;
                if (_isReady) return true;
                if (!_loadAttempted)
                {
                    _loadAttempted = true;
                    if (!IsModelAvailable) return false;
                    _sessionInitialization = Task.Run(InitializeSessions);
                }
                initialization = _sessionInitialization;
            }
            finally { Monitor.Exit(_lock); }

            if (initialization == null) return false;
            initialization.Wait(cancellationToken);
            return initialization.GetAwaiter().GetResult();
        }

        private bool InitializeSessions()
        {
            InferenceSession encoder = null;
            InferenceSession decoder = null;
            try
            {
                string[] vocab = LoadTokenizerVocab(Path.Combine(_modelDirectory, "tokenizer.json"));
                using (var options = new SessionOptions())
                {
                    options.GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL;
                    options.IntraOpNumThreads = Math.Max(1, Math.Min(8, Environment.ProcessorCount));
                    options.InterOpNumThreads = 1;

                    encoder = new InferenceSession(Path.Combine(_modelDirectory, "encoder_model.onnx"), options);
                    decoder = new InferenceSession(Path.Combine(_modelDirectory, "decoder_model.onnx"), options);
                }

                string encIn = encoder.InputMetadata.Keys.First();
                string decIds = decoder.InputMetadata.Keys.FirstOrDefault(k => k.IndexOf("input_ids", StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? decoder.InputMetadata.Keys.First();
                string decStates = decoder.InputMetadata.Keys.FirstOrDefault(k => k.IndexOf("encoder_hidden_states", StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? decoder.InputMetadata.Keys.Last();

                lock (_lock)
                {
                    if (_disposed)
                    {
                        try { encoder.Dispose(); } catch { }
                        try { decoder.Dispose(); } catch { }
                        return false;
                    }

                    _idToToken = vocab;
                    _encoder = encoder;
                    _decoder = decoder;
                    _encoderInputName = encIn;
                    _decoderInputIdsName = decIds;
                    _decoderEncoderStatesName = decStates;
                    _isReady = true;
                    return true;
                }
            }
            catch (Exception ex)
            {
                LastError = ex.ToString();
                try { encoder?.Dispose(); } catch { }
                try { decoder?.Dispose(); } catch { }
                return false;
            }
        }

        private static string[] LoadTokenizerVocab(string tokenizerJsonPath)
        {
            using (FileStream fs = File.OpenRead(tokenizerJsonPath))
            using (JsonDocument doc = JsonDocument.Parse(fs))
            {
                JsonElement root = doc.RootElement;
                var map = new Dictionary<int, string>();
                int maxId = 0;

                if (root.TryGetProperty("model", out JsonElement modelEl) &&
                    modelEl.TryGetProperty("vocab", out JsonElement vocabEl))
                {
                    if (vocabEl.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonProperty prop in vocabEl.EnumerateObject())
                        {
                            int id = prop.Value.GetInt32();
                            map[id] = prop.Name;
                            if (id > maxId) maxId = id;
                        }
                    }
                    else if (vocabEl.ValueKind == JsonValueKind.Array)
                    {
                        int idx = 0;
                        foreach (JsonElement item in vocabEl.EnumerateArray())
                        {
                            string tok = item.ValueKind == JsonValueKind.Array ? item[0].GetString() : item.GetString();
                            map[idx] = tok ?? string.Empty;
                            if (idx > maxId) maxId = idx;
                            idx++;
                        }
                    }
                }

                if (root.TryGetProperty("added_tokens", out JsonElement addedEl) &&
                    addedEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in addedEl.EnumerateArray())
                    {
                        if (item.TryGetProperty("id", out JsonElement idEl) &&
                            item.TryGetProperty("content", out JsonElement contentEl))
                        {
                            int id = idEl.GetInt32();
                            map[id] = contentEl.GetString() ?? string.Empty;
                            if (id > maxId) maxId = id;
                        }
                    }
                }

                var arr = new string[maxId + 1];
                foreach (var kv in map)
                    arr[kv.Key] = kv.Value;
                return arr;
            }
        }

        private string DecodeTokenIds(List<long> tokenIds)
        {
            if (_idToToken == null || tokenIds == null || tokenIds.Count == 0)
                return string.Empty;

            var rawText = new StringBuilder(tokenIds.Count * 3);
            foreach (long id in tokenIds)
            {
                // Skip special tokens: <pad>=0, <s>=1, </s>=2, <unk>=3, <mask>=4
                if (id <= 4 || id >= _idToToken.Length) continue;
                string piece = _idToToken[id];
                if (!string.IsNullOrEmpty(piece))
                    rawText.Append(piece);
            }

            string joined = rawText.ToString();
            if (joined.Length == 0) return string.Empty;

            // Decode GPT-2 byte-level BPE unicode characters back to UTF-8 text
            var byteBuffer = new List<byte>(joined.Length);
            var outBuilder = new StringBuilder(joined.Length);

            void FlushBytes()
            {
                if (byteBuffer.Count == 0) return;
                outBuilder.Append(Encoding.UTF8.GetString(byteBuffer.ToArray()));
                byteBuffer.Clear();
            }

            foreach (char ch in joined)
            {
                if (Gpt2UnicodeToByte.TryGetValue(ch, out byte b))
                {
                    byteBuffer.Add(b);
                }
                else
                {
                    FlushBytes();
                    outBuilder.Append(ch == '\u2581' ? ' ' : ch);
                }
            }
            FlushBytes();

            return outBuilder.ToString().Trim();
        }

        private static Dictionary<char, byte> BuildGpt2UnicodeToByteMap()
        {
            // Standard GPT-2 / RoBERTa byte-level BPE unicode mapping
            var bs = new List<int>(256);
            for (int i = '!'; i <= '~'; i++) bs.Add(i);
            for (int i = 0xA1; i <= 0xAC; i++) bs.Add(i);
            for (int i = 0xAE; i <= 0xFF; i++) bs.Add(i);

            var cs = new List<int>(bs);
            int n = 0;
            for (int b = 0; b < 256; b++)
            {
                if (!bs.Contains(b))
                {
                    bs.Add(b);
                    cs.Add(256 + n);
                    n++;
                }
            }

            var reverse = new Dictionary<char, byte>(256);
            for (int i = 0; i < bs.Count; i++)
                reverse[(char)cs[i]] = (byte)bs[i];
            return reverse;
        }

        private void DisposeSessionsLocked()
        {
            _isReady = false;
            try { _encoder?.Dispose(); } catch { }
            try { _decoder?.Dispose(); } catch { }
            _encoder = null;
            _decoder = null;
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                DisposeSessionsLocked();
            }
        }
    }
}
