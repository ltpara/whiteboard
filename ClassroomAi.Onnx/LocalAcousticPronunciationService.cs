using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Resources;
using ClassroomAi.Core.Speech;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace ClassroomAi.Onnx
{
    /// <summary>
    /// 100% offline local English pronunciation scorer powered by Wav2Vec2-LV60-eSpeak CTC ONNX + GOP.
    /// Serializes model loading, inference, and disposal safely on an async work queue.
    /// </summary>
    public sealed class LocalAcousticPronunciationService : IPronunciationAssessmentService
    {
        private readonly LocalPronunciationOptions _options;
        private readonly EnglishPronunciationG2p _g2p;
        private readonly GopCalibrationParameters _calibration;
        private readonly bool _hasCustomCalibration;
        private readonly SemaphoreSlim _workQueue = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _disposeCts = new CancellationTokenSource();
        private readonly object _disposeLock = new object();

        private InferenceSession _session;
        private string _inputName;
        private string _outputName;
        private Dictionary<string, int> _vocab;
        private int _blankTokenId;
        private Task _disposeTask;
        private int _disposeRequested;

        public LocalAcousticPronunciationService(
            LocalPronunciationOptions options,
            GopCalibrationParameters calibration = null,
            Func<string, string> fallbackIpaLookup = null,
            Func<bool> preferBritishProvider = null)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _g2p = new EnglishPronunciationG2p(
                optionalLexiconDirectory: options.OptionalLexiconDirectory,
                primaryModelDirectory: options.ModelDirectory,
                fallbackIpaLookup: fallbackIpaLookup,
                preferBritishProvider: preferBritishProvider);
            _hasCustomCalibration = calibration != null;
            _calibration = calibration ?? new GopCalibrationParameters();
        }

        public bool IsModelAvailable => LocalPronunciationOptions.IsModelAvailable(_options.ModelDirectory);

        public async Task<PronunciationAssessmentResult> AssessAsync(
            PronunciationAssessmentRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();

            bool hasRecognizedSpeech = !string.IsNullOrWhiteSpace(request.RecognizedText);
            if (request.Quality.Status == AudioQualityStatus.UnsupportedFormat ||
                (!hasRecognizedSpeech &&
                 request.Quality.Status != AudioQualityStatus.Usable &&
                 request.Quality.Status != AudioQualityStatus.Uncalibrated))
            {
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.AudioRejected,
                    "当前录音未通过音频质量检查，请调整麦克风或重录。",
                    Array.Empty<PronunciationFeedback>(), TimeSpan.Zero);
            }

            if (string.IsNullOrWhiteSpace(request.ReferenceText))
            {
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.AlignmentUnavailable,
                    "缺少跟读参考句，无法评分。",
                    Array.Empty<PronunciationFeedback>(), TimeSpan.Zero);
            }

            if (!IsModelAvailable)
            {
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.EngineUnavailable,
                    "本机尚未安装离线发音打分模型，请运行 Get-PronunciationScorerModel.ps1 或配置在线评测。",
                    Array.Empty<PronunciationFeedback>(), TimeSpan.Zero);
            }

            CancellationTokenSource linkedCts;
            try
            {
                linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposeCts.Token);
            }
            catch (ObjectDisposedException)
            {
                throw new ObjectDisposedException(nameof(LocalAcousticPronunciationService));
            }

            using (linkedCts)
            {
                try
                {
                    await _workQueue.WaitAsync(linkedCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (Volatile.Read(ref _disposeRequested) != 0 && !cancellationToken.IsCancellationRequested)
                {
                    throw new ObjectDisposedException(nameof(LocalAcousticPronunciationService));
                }

                try
                {
                    ThrowIfDisposed();
                    linkedCts.Token.ThrowIfCancellationRequested();
                    return await Task.Run(() => AssessCore(request, linkedCts.Token), CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (Volatile.Read(ref _disposeRequested) != 0 && !cancellationToken.IsCancellationRequested)
                {
                    throw new ObjectDisposedException(nameof(LocalAcousticPronunciationService));
                }
                finally
                {
                    _workQueue.Release();
                }
            }
        }

        public void Dispose()
        {
            _ = DisposeAsync();
        }

        public Task DisposeAsync()
        {
            Interlocked.Exchange(ref _disposeRequested, 1);
            try { _disposeCts.Cancel(); }
            catch (ObjectDisposedException) { }

            lock (_disposeLock)
            {
                if (_disposeTask != null) return _disposeTask;
                _disposeTask = DisposeCoreAsync();
                return _disposeTask;
            }
        }

        private PronunciationAssessmentResult AssessCore(
            PronunciationAssessmentRequest request, CancellationToken cancellationToken)
        {
            var stopwatch = Stopwatch.StartNew();
            cancellationToken.ThrowIfCancellationRequested();

            float[] samples = ExtractMono16kFloat(request.Audio);
            if (samples.Length < 2400) // < 0.15s
            {
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.AudioRejected,
                    "录音时长过短，请完整朗读目标句。",
                    Array.Empty<PronunciationFeedback>(), stopwatch.Elapsed);
            }

            // Trim leading/trailing silence and reject pure silence / ultra-low digital noise.
            // Keep threshold low enough (0.00015 RMS ≈ -76 dBFS) so quiet USB microphones
            // whose gain is 0.0003-0.003 RMS still get normalized and scored accurately.
            float[] trimmed = TrimSilenceAndCheckEnergy(samples, request.Audio.SampleRate, out TimeSpan trimOffset, out double activeRms);
            if (trimmed.Length < 1600 || activeRms < 0.00015)
            {
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.AudioRejected,
                    "未检测到有效人声，请靠近麦克风清晰朗读。",
                    Array.Empty<PronunciationFeedback>(), stopwatch.Elapsed);
            }

            // Truncate overly long audio to bounded memory budget
            int maxSamples = (int)(_options.MaximumDurationSeconds * 16000.0);
            if (trimmed.Length > maxSamples)
            {
                var truncated = new float[maxSamples];
                Array.Copy(trimmed, truncated, maxSamples);
                trimmed = truncated;
            }

            // Wav2Vec2FeatureExtractor normalization: zero-mean, unit-variance
            NormalizeZeroMeanUnitVariance(trimmed);

            EnsureModelLoaded();
            cancellationToken.ThrowIfCancellationRequested();

            IReadOnlyList<ReferenceWordPhonemes> referenceWords = _g2p.ConvertSentence(request.ReferenceText);
            if (referenceWords.Count == 0)
            {
                return new PronunciationAssessmentResult(request, PronunciationAssessmentStatus.AlignmentUnavailable,
                    "参考句中没有可评测的英文单词。",
                    Array.Empty<PronunciationFeedback>(), stopwatch.Elapsed);
            }

            var inputTensor = new DenseTensor<float>(trimmed, new[] { 1, trimmed.Length });
            var inputs = new[] { NamedOnnxValue.CreateFromTensor(_inputName, inputTensor) };

            float[] logitsData;
            int frameCount;
            int vocabSize;
            using (IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = _session.Run(inputs))
            {
                DisposableNamedOnnxValue logitsOutput = outputs.FirstOrDefault(o =>
                    string.Equals(o.Name, _outputName, StringComparison.Ordinal)) ?? outputs.First();
                Tensor<float> tensor = logitsOutput.AsTensor<float>();
                if (tensor.Rank != 3)
                    throw new InvalidOperationException($"Unexpected acoustic model output rank {tensor.Rank}.");
                frameCount = tensor.Dimensions[1];
                vocabSize = tensor.Dimensions[2];
                logitsData = tensor.ToArray();
            }

            GopCalibrationParameters effectiveCalibration = _hasCustomCalibration
                ? _calibration
                : GopCalibrationParameters.ForDifficulty(request.Difficulty);

            PronunciationScoreSummary summary = CtcGopScorer.ScoreFromLogits(
                logitsData,
                frameCount,
                vocabSize,
                _blankTokenId,
                _vocab,
                referenceWords,
                request.RecognizedText,
                trimOffset,
                "本地声学评测 (Wav2Vec2-GOP)",
                effectiveCalibration);

            var feedbacks = new List<PronunciationFeedback>(summary.Words.Count);
            for (int i = 0; i < summary.Words.Count && i < referenceWords.Count; i++)
            {
                WordPronunciationScore w = summary.Words[i];
                ReferenceWordPhonemes rw = referenceWords[i];
                PronunciationFeedbackCategory category = w.Status == PronunciationWordStatus.Good
                    ? PronunciationFeedbackCategory.Acceptable
                    : PronunciationFeedbackCategory.NeedsPractice;

                string tip;
                if (w.Status == PronunciationWordStatus.Omitted)
                {
                    tip = $"漏读了单词「{w.Word}」，请注意完整读出。";
                }
                else if (w.Status == PronunciationWordStatus.Good)
                {
                    tip = $"单词「{w.Word}」发音清晰准确（{w.AccuracyScore:F0} 分）。";
                }
                else
                {
                    PhonemePronunciationScore weakest = w.Phonemes.OrderBy(p => p.Score).FirstOrDefault();
                    tip = weakest != null && !string.IsNullOrEmpty(weakest.Tip)
                        ? $"「{w.Word}」({w.AccuracyScore:F0} 分) · /{weakest.Phoneme}/：{weakest.Tip}"
                        : $"单词「{w.Word}」得分 {w.AccuracyScore:F0} 分，点击可听慢速示范。";
                }

                feedbacks.Add(new PronunciationFeedback(
                    rw.StartIndexInReference,
                    rw.LengthInReference,
                    rw.Word,
                    category,
                    tip));
            }

            stopwatch.Stop();
            return new PronunciationAssessmentResult(
                request,
                PronunciationAssessmentStatus.Completed,
                $"发音评测完成：{summary.OverallScore:F0} 分（{summary.GradeTitle}）",
                feedbacks,
                stopwatch.Elapsed,
                summary);
        }

        private void EnsureModelLoaded()
        {
            if (_session != null) return;

            ModelFileManifestValidator.ValidateDirectory(_options.ModelDirectory);
            string modelPath = LocalPronunciationOptions.ResolveModelFile(_options.ModelDirectory);
            string vocabPath = Path.Combine(_options.ModelDirectory, "vocab.json");
            if (modelPath == null || !File.Exists(vocabPath))
                throw new FileNotFoundException("Pronunciation acoustic ONNX model or vocab.json not found.", _options.ModelDirectory);

            _vocab = LoadVocab(vocabPath);
            _blankTokenId = _vocab.TryGetValue("<pad>", out int padId) ? padId : 0;

            using (var sessionOptions = new SessionOptions())
            {
                sessionOptions.IntraOpNumThreads = _options.NumberOfThreads;
                sessionOptions.InterOpNumThreads = 1;
                sessionOptions.GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL;
                _session = new InferenceSession(modelPath, sessionOptions);
            }

            _inputName = _session.InputMetadata.Keys.FirstOrDefault() ?? "input_values";
            _outputName = _session.OutputMetadata.Keys.FirstOrDefault() ?? "logits";
        }

        private static Dictionary<string, int> LoadVocab(string vocabPath)
        {
            string json = File.ReadAllText(vocabPath);
            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.TryGetInt32(out int id))
                        map[prop.Name] = id;
                }
            }
            if (map.Count < 10)
                throw new InvalidDataException("The pronunciation model vocab.json contains too few tokens.");
            return map;
        }

        private static float[] ExtractMono16kFloat(AudioClip clip)
        {
            byte[] waveData = clip.CopyWaveData();
            int pcmOffset = 0;
            int pcmLength = waveData.Length;

            if (waveData.Length >= 44 && waveData[0] == 'R' && waveData[1] == 'I' &&
                waveData[2] == 'F' && waveData[3] == 'F')
            {
                if (!TryFindPcmDataChunk(waveData, out pcmOffset, out pcmLength))
                    return Array.Empty<float>();
            }

            int channels = Math.Max(1, clip.Channels);
            int bytesPerSample = Math.Max(1, clip.BitsPerSample / 8);
            int frameBytes = bytesPerSample * channels;
            if (frameBytes <= 0 || pcmLength < frameBytes)
                return Array.Empty<float>();

            int totalFrames = pcmLength / frameBytes;
            var mono = new float[totalFrames];

            for (int i = 0; i < totalFrames; i++)
            {
                float sum = 0;
                for (int ch = 0; ch < channels; ch++)
                {
                    int byteIdx = pcmOffset + (i * channels + ch) * bytesPerSample;
                    if (bytesPerSample == 2)
                    {
                        short sample = unchecked((short)(waveData[byteIdx] | (waveData[byteIdx + 1] << 8)));
                        sum += sample / 32768f;
                    }
                    else if (bytesPerSample == 1)
                    {
                        sum += (waveData[byteIdx] - 128) / 128f;
                    }
                }
                mono[i] = sum / channels;
            }

            if (clip.SampleRate == 16000 || totalFrames == 0)
                return mono;

            // Linear resample to 16kHz if capture rate differs
            double ratio = 16000.0 / clip.SampleRate;
            int targetLen = Math.Max(1, (int)Math.Round(totalFrames * ratio));
            var resampled = new float[targetLen];
            for (int i = 0; i < targetLen; i++)
            {
                double srcPos = i / ratio;
                int idx0 = Math.Min(totalFrames - 1, (int)srcPos);
                int idx1 = Math.Min(totalFrames - 1, idx0 + 1);
                double frac = srcPos - idx0;
                resampled[i] = (float)(mono[idx0] * (1.0 - frac) + mono[idx1] * frac);
            }
            return resampled;
        }

        private static bool TryFindPcmDataChunk(byte[] waveData, out int dataOffset, out int dataLength)
        {
            dataOffset = 0;
            dataLength = 0;
            int offset = 12;
            while (offset + 8 <= waveData.Length)
            {
                bool isData = waveData[offset] == 'd' && waveData[offset + 1] == 'a' &&
                              waveData[offset + 2] == 't' && waveData[offset + 3] == 'a';
                int chunkSize = waveData[offset + 4] | (waveData[offset + 5] << 8) |
                                (waveData[offset + 6] << 16) | (waveData[offset + 7] << 24);
                if (isData)
                {
                    dataOffset = offset + 8;
                    int remaining = waveData.Length - dataOffset;
                    dataLength = chunkSize > 0 ? Math.Min(chunkSize, remaining) : remaining;
                    return dataLength > 0;
                }
                if (chunkSize < 0 || offset + 8L + chunkSize > waveData.Length)
                    return false;
                offset += 8 + chunkSize + (chunkSize & 1);
            }
            return false;
        }

        private static float[] TrimSilenceAndCheckEnergy(
            float[] samples, int sampleRate, out TimeSpan trimOffset, out double activeRms)
        {
            const int windowSize = 320; // 20ms at 16kHz
            int windows = samples.Length / windowSize;
            if (windows == 0)
            {
                trimOffset = TimeSpan.Zero;
                activeRms = 0;
                return Array.Empty<float>();
            }

            // Remove DC offset first
            double dc = 0;
            for (int i = 0; i < samples.Length; i++) dc += samples[i];
            dc /= samples.Length;
            var centered = new float[samples.Length];
            for (int i = 0; i < samples.Length; i++) centered[i] = (float)(samples[i] - dc);

            double[] rms = new double[windows];
            double peakRms = 0;
            for (int w = 0; w < windows; w++)
            {
                double sq = 0;
                int offset = w * windowSize;
                for (int i = 0; i < windowSize; i++)
                {
                    double v = centered[offset + i];
                    sq += v * v;
                }
                rms[w] = Math.Sqrt(sq / windowSize);
                if (rms[w] > peakRms) peakRms = rms[w];
            }

            if (peakRms < 0.00025)
            {
                trimOffset = TimeSpan.Zero;
                activeRms = peakRms;
                return Array.Empty<float>();
            }

            double threshold = Math.Max(0.0002, peakRms * 0.10);
            int firstActive = -1;
            int lastActive = -1;
            for (int w = 0; w < windows; w++)
            {
                if (rms[w] >= threshold)
                {
                    if (firstActive < 0) firstActive = w;
                    lastActive = w;
                }
            }

            if (firstActive < 0 || lastActive < firstActive)
            {
                trimOffset = TimeSpan.Zero;
                activeRms = peakRms;
                return Array.Empty<float>();
            }

            // Keep 120ms (6 windows) safety padding around speech
            int startWin = Math.Max(0, firstActive - 6);
            int endWin = Math.Min(windows - 1, lastActive + 6);
            int startSample = startWin * windowSize;
            int endSample = Math.Min(centered.Length, (endWin + 1) * windowSize);
            int length = endSample - startSample;

            double sumSq = 0;
            var trimmed = new float[length];
            for (int i = 0; i < length; i++)
            {
                float v = centered[startSample + i];
                trimmed[i] = v;
                sumSq += v * v;
            }
            activeRms = Math.Sqrt(sumSq / Math.Max(1, length));
            trimOffset = TimeSpan.FromSeconds((double)startSample / 16000.0);
            return trimmed;
        }

        private static void NormalizeZeroMeanUnitVariance(float[] samples)
        {
            if (samples.Length == 0) return;
            double mean = 0;
            for (int i = 0; i < samples.Length; i++) mean += samples[i];
            mean /= samples.Length;

            double variance = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                double diff = samples[i] - mean;
                variance += diff * diff;
            }
            variance /= samples.Length;
            float invStd = (float)(1.0 / Math.Sqrt(variance + 1e-7));
            for (int i = 0; i < samples.Length; i++)
                samples[i] = (float)((samples[i] - mean) * invStd);
        }

        private async Task DisposeCoreAsync()
        {
            await Task.Yield();
            await _workQueue.WaitAsync().ConfigureAwait(false);
            try
            {
                _session?.Dispose();
                _session = null;
                _vocab = null;
            }
            finally
            {
                _workQueue.Release();
                _workQueue.Dispose();
                _disposeCts.Dispose();
            }
        }

        private void ThrowIfDisposed()
        {
            if (Volatile.Read(ref _disposeRequested) != 0)
                throw new ObjectDisposedException(nameof(LocalAcousticPronunciationService));
        }
    }
}
