using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using ClassroomAi.Core.Translation;
using Tokenizers.DotNet;

namespace ClassroomAi.Onnx
{
    internal sealed class MarianDirectionModel : IDisposable
    {
        private const int MaximumInputTokenCount = 448;
        private const int MaximumOutputTokenCount = 511;
        private readonly TranslationDirection _direction;
        private readonly string _directionKey;
        private readonly MarianModelConfiguration _configuration;
        private readonly InferenceSession _encoder;
        private readonly InferenceSession _decoder;
        private readonly Tokenizer _tokenizer;
        private readonly string _temporaryTokenizerDirectory;
        private bool _disposed;

        public MarianDirectionModel(MarianTranslationOptions options, TranslationDirection direction, string directionKey)
        {
            _direction = direction;
            _directionKey = directionKey;
            ModelResourceManifest.ValidateDirection(options.ModelDirectory, directionKey);

            string configurationPath = GetAssetPath(options.ModelDirectory, directionKey, "config.json");
            string generationConfigurationPath = GetAssetPath(options.ModelDirectory, directionKey, "generation_config.json");
            string tokenizerPath = GetAssetPath(options.ModelDirectory, directionKey, "tokenizer.json");
            string encoderPath = GetAssetPath(options.ModelDirectory, directionKey, "encoder_model_quantized.onnx");
            string decoderPath = GetAssetPath(options.ModelDirectory, directionKey, "decoder_model_merged_quantized.onnx");
            _configuration = MarianModelConfiguration.Load(configurationPath, generationConfigurationPath);

            _temporaryTokenizerDirectory = Path.Combine(options.TemporaryDirectory,
                "ClassroomAi", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_temporaryTokenizerDirectory);
            string normalizedTokenizerPath = Path.Combine(_temporaryTokenizerDirectory, "tokenizer.json");

            try
            {
                WriteNormalizedTokenizer(tokenizerPath, normalizedTokenizerPath);
                _tokenizer = new Tokenizer(normalizedTokenizerPath);
                VerifyTokenizerContract();

                using (SessionOptions sessionOptions = CreateSessionOptions(options))
                {
                    _encoder = new InferenceSession(encoderPath, sessionOptions);
                    _decoder = new InferenceSession(decoderPath, sessionOptions);
                }

                VerifyModelContract();
            }
            catch (Exception exception)
            {
                DisposeResources();
                if (exception is TranslationResourceException || exception is TranslationEngineException)
                    throw;
                throw new TranslationEngineException("The offline translation model could not be loaded.", exception);
            }
        }

        public string Translate(string text, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            string[] paragraphs = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n')
                .Split(new[] { '\n' }, StringSplitOptions.None);
            var translatedParagraphs = new List<string>(paragraphs.Length);

            foreach (string paragraph in paragraphs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(paragraph))
                {
                    translatedParagraphs.Add(string.Empty);
                    continue;
                }

                List<string> chunks = SplitLongParagraph(paragraph);
                var translations = new List<string>(chunks.Count);
                foreach (string chunk in chunks)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    translations.Add(TranslateChunk(chunk, cancellationToken));
                }

                string separator = _direction == TranslationDirection.ChineseToEnglish ? " " : string.Empty;
                translatedParagraphs.Add(string.Join(separator, translations));
            }

            return string.Join("\n", translatedParagraphs);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            DisposeResources();
        }

        private string TranslateChunk(string text, CancellationToken cancellationToken)
        {
            uint[] inputIds = EncodeSource(text);
            if (inputIds.Length > _configuration.MaxPositionEmbeddings)
                throw new TranslationIncompleteException("The input is longer than the model's supported sequence length.");

            long[] inputValues = inputIds.Select(id => (long)id).ToArray();
            long[] maskValues = Enumerable.Repeat(1L, inputIds.Length).ToArray();
            var inputTensor = new DenseTensor<long>(inputValues, new[] { 1, inputIds.Length });
            var maskTensor = new DenseTensor<long>(maskValues, new[] { 1, maskValues.Length });

            using (IDisposableReadOnlyCollection<DisposableNamedOnnxValue> encoderOutputs = _encoder.Run(new[]
            {
                NamedOnnxValue.CreateFromTensor("input_ids", inputTensor),
                NamedOnnxValue.CreateFromTensor("attention_mask", maskTensor)
            }))
            {
                DisposableNamedOnnxValue hiddenStateOutput = encoderOutputs.FirstOrDefault(output =>
                    string.Equals(output.Name, "last_hidden_state", StringComparison.Ordinal));
                if (hiddenStateOutput == null)
                    throw new TranslationEngineException("The translation encoder returned no last_hidden_state tensor.");

                Tensor<float> hiddenStates = hiddenStateOutput.AsTensor<float>();
                return DecodeAutoregressively(hiddenStates, maskTensor, inputIds.Length, cancellationToken);
            }
        }

        private string DecodeAutoregressively(
            Tensor<float> encoderHiddenStates,
            Tensor<long> encoderAttentionMask,
            int inputTokenCount,
            CancellationToken cancellationToken)
        {
            int maximumTokens = Math.Min(MaximumOutputTokenCount,
                Math.Max(64, inputTokenCount * 3 + 10));
            var generatedTokens = new List<uint>(Math.Min(maximumTokens, 128));
            var cache = new Dictionary<string, DenseTensor<float>>(StringComparer.Ordinal);
            int currentToken = _configuration.DecoderStartTokenId;

            for (int step = 0; step < maximumTokens; step++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool useCache = step > 0;
                var decoderIds = new DenseTensor<long>(new[] { (long)currentToken }, new[] { 1, 1 });
                var decoderInputs = CreateDecoderInputs(decoderIds, encoderHiddenStates,
                    encoderAttentionMask, useCache, cache);

                using (IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = _decoder.Run(decoderInputs))
                {
                    DisposableNamedOnnxValue logitsOutput = outputs.FirstOrDefault(output =>
                        string.Equals(output.Name, "logits", StringComparison.Ordinal));
                    if (logitsOutput == null)
                        throw new TranslationEngineException("The translation decoder returned no logits tensor.");

                    Tensor<float> logits = logitsOutput.AsTensor<float>();
                    currentToken = SelectNextToken(logits);
                    if (currentToken == _configuration.EosTokenId)
                    {
                        string result = _tokenizer.Decode(generatedTokens.ToArray());
                        return result.Trim();
                    }

                    generatedTokens.Add((uint)currentToken);
                    if (HasRepeatedLoop(generatedTokens))
                        throw new TranslationIncompleteException("The offline translation stopped because the model repeated a token sequence.");

                    CaptureDecoderCache(outputs, cache);
                }
            }

            throw new TranslationIncompleteException("The offline translation reached its token limit before completing the sentence.");
        }

        private List<NamedOnnxValue> CreateDecoderInputs(
            Tensor<long> decoderIds,
            Tensor<float> encoderHiddenStates,
            Tensor<long> encoderAttentionMask,
            bool useCache,
            IReadOnlyDictionary<string, DenseTensor<float>> cache)
        {
            var inputs = new List<NamedOnnxValue>();
            foreach (KeyValuePair<string, NodeMetadata> metadata in _decoder.InputMetadata)
            {
                string name = metadata.Key;
                if (name == "input_ids")
                    inputs.Add(NamedOnnxValue.CreateFromTensor(name, decoderIds));
                else if (name == "encoder_hidden_states")
                    inputs.Add(NamedOnnxValue.CreateFromTensor(name, encoderHiddenStates));
                else if (name == "encoder_attention_mask")
                    inputs.Add(NamedOnnxValue.CreateFromTensor(name, encoderAttentionMask));
                else if (name == "use_cache_branch")
                    inputs.Add(CreateBooleanInput(name, metadata.Value, useCache));
                else if (name.StartsWith("past_key_values.", StringComparison.Ordinal))
                {
                    if (useCache)
                    {
                        if (!cache.TryGetValue(name, out DenseTensor<float> cachedTensor))
                            throw new TranslationEngineException("The translation decoder cache is missing " + name + ".");
                        inputs.Add(NamedOnnxValue.CreateFromTensor(name, cachedTensor));
                    }
                    else
                    {
                        inputs.Add(NamedOnnxValue.CreateFromTensor(name, CreateEmptyCache(metadata.Value)));
                    }
                }
                else
                    throw new TranslationEngineException("The translation decoder has an unsupported input: " + name);
            }

            return inputs;
        }

        private static NamedOnnxValue CreateBooleanInput(string name, NodeMetadata metadata, bool value)
        {
            int[] shape = metadata.Dimensions.ToArray();
            for (int i = 0; i < shape.Length; i++)
                if (shape[i] < 0) shape[i] = 1;
            int count = shape.Length == 0 ? 1 : shape.Aggregate(1, (product, dimension) => product * dimension);
            return NamedOnnxValue.CreateFromTensor(name, new DenseTensor<bool>(Enumerable.Repeat(value, count).ToArray(), shape));
        }

        private DenseTensor<float> CreateEmptyCache(NodeMetadata metadata)
        {
            int[] shape = metadata.Dimensions.ToArray();
            if (shape.Length != 4)
                throw new TranslationEngineException("The translation decoder cache has an unsupported tensor rank.");

            for (int i = 0; i < shape.Length; i++)
            {
                if (shape[i] >= 0) continue;
                if (i == 0) shape[i] = 1;
                else if (i == 1) shape[i] = _configuration.DecoderAttentionHeads;
                else if (i == 2) shape[i] = 0;
                else if (i == 3) shape[i] = _configuration.ModelWidth / _configuration.DecoderAttentionHeads;
            }

            return new DenseTensor<float>(Array.Empty<float>(), shape);
        }

        private void CaptureDecoderCache(IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs,
            Dictionary<string, DenseTensor<float>> cache)
        {
            foreach (KeyValuePair<string, NodeMetadata> input in _decoder.InputMetadata)
            {
                if (!input.Key.StartsWith("past_key_values.", StringComparison.Ordinal)) continue;
                // The cached branch emits empty encoder tensors. Reuse the first step's cross-attention keys and values.
                if (input.Key.Contains(".encoder.") && cache.ContainsKey(input.Key)) continue;
                string outputName = "present." + input.Key.Substring("past_key_values.".Length);
                DisposableNamedOnnxValue output = outputs.FirstOrDefault(item =>
                    string.Equals(item.Name, outputName, StringComparison.Ordinal));
                if (output == null)
                    throw new TranslationEngineException("The translation decoder returned no cache tensor for " + input.Key + ".");
                cache[input.Key] = CloneTensor(output.AsTensor<float>());
            }
        }

        private static DenseTensor<float> CloneTensor(Tensor<float> tensor)
        {
            return new DenseTensor<float>(tensor.ToArray(), tensor.Dimensions.ToArray());
        }

        private int SelectNextToken(Tensor<float> logits)
        {
            int vocabularySize = logits.Dimensions[logits.Rank - 1];
            if (vocabularySize <= 0)
                throw new TranslationEngineException("The translation decoder returned an empty logits tensor.");

            float[] values = logits.ToArray();
            int offset = values.Length - vocabularySize;
            float highest = float.NegativeInfinity;
            int selected = -1;
            for (int tokenId = 0; tokenId < vocabularySize; tokenId++)
            {
                if (tokenId == _configuration.PadTokenId) continue;
                float score = values[offset + tokenId];
                if (score > highest)
                {
                    highest = score;
                    selected = tokenId;
                }
            }

            if (selected < 0)
                throw new TranslationEngineException("The translation decoder returned no usable next token.");
            return selected;
        }

        private static bool HasRepeatedLoop(IReadOnlyList<uint> tokens)
        {
            if (tokens.Count >= 6)
            {
                int last = tokens.Count - 1;
                if (tokens[last] == tokens[last - 1] && tokens[last - 1] == tokens[last - 2] &&
                    tokens[last - 2] == tokens[last - 3] && tokens[last - 3] == tokens[last - 4] &&
                    tokens[last - 4] == tokens[last - 5])
                    return true;
            }

            if (tokens.Count < 8) return false;
            int start = tokens.Count - 6;
            return tokens[start] == tokens[start + 3] && tokens[start + 1] == tokens[start + 4] &&
                tokens[start + 2] == tokens[start + 5];
        }

        private List<string> SplitLongParagraph(string paragraph)
        {
            var chunks = new List<string>();
            int start = 0;
            while (start < paragraph.Length)
            {
                while (start < paragraph.Length && char.IsWhiteSpace(paragraph[start])) start++;
                if (start >= paragraph.Length) break;

                string remainder = paragraph.Substring(start);
                if (EncodeSource(remainder).Length <= MaximumInputTokenCount)
                {
                    chunks.Add(remainder.Trim());
                    break;
                }

                int end = FindMaximumCharacterEnd(paragraph, start);
                int boundary = FindPreferredBoundary(paragraph, start, end);
                string chunk = paragraph.Substring(start, boundary - start).Trim();
                if (chunk.Length == 0)
                {
                    boundary = end;
                    chunk = paragraph.Substring(start, boundary - start).Trim();
                }
                if (chunk.Length == 0)
                    throw new TranslationIncompleteException("The input could not be split into a supported model sequence.");

                chunks.Add(chunk);
                start = boundary;
            }

            return chunks;
        }

        private int FindMaximumCharacterEnd(string paragraph, int start)
        {
            int low = start + 1;
            int high = paragraph.Length;
            int best = char.IsSurrogatePair(paragraph, start) ? Math.Min(paragraph.Length, start + 2) : low;
            while (low <= high)
            {
                int rawMiddle = low + (high - low) / 2;
                int candidate = rawMiddle;
                if (candidate < paragraph.Length && char.IsHighSurrogate(paragraph[candidate - 1]) && char.IsLowSurrogate(paragraph[candidate]))
                    candidate = candidate - 1 > start ? candidate - 1 : Math.Min(paragraph.Length, candidate + 1);

                int tokenCount = EncodeSource(paragraph.Substring(start, candidate - start)).Length;
                if (tokenCount <= MaximumInputTokenCount)
                {
                    best = candidate;
                    low = Math.Max(rawMiddle, candidate) + 1;
                }
                else
                {
                    high = Math.Min(rawMiddle, candidate) - 1;
                }
            }

            return best;
        }

        private static int FindPreferredBoundary(string text, int start, int maximumEnd)
        {
            int boundary = -1;
            for (int index = start + 1; index < maximumEnd; index++)
            {
                char character = text[index - 1];
                if (char.IsWhiteSpace(character))
                    boundary = index - 1;
                else if (IsSentencePunctuation(character))
                    boundary = index;
            }

            return boundary > start ? boundary : maximumEnd;
        }

        private static bool IsSentencePunctuation(char character)
        {
            return character == '.' || character == '?' || character == '!' || character == ';' ||
                character == '。' || character == '？' || character == '！' || character == '；';
        }

        private uint[] EncodeSource(string text)
        {
            try
            {
                uint[] tokens = _tokenizer.Encode(text);
                // Marian expects the target language ID before the tokenized source.
                return _direction == TranslationDirection.EnglishToChinese
                    ? new uint[] { 5 }.Concat(tokens).ToArray() : tokens;
            }
            catch (Exception exception)
            {
                throw new TranslationEngineException("The offline translation tokenizer could not encode the input.", exception);
            }
        }

        private void VerifyTokenizerContract()
        {
            if (_direction != TranslationDirection.EnglishToChinese) return;
            uint[] probe = EncodeSource("Hello");
            if (_tokenizer.Decode(new uint[] { 5 }).Trim() != ">>cmn_Hans<<" || probe[probe.Length - 1] != (uint)_configuration.EosTokenId)
                throw new TranslationResourceException("The English-to-Chinese tokenizer does not match the expected target-language prefix.");
        }

        private void VerifyModelContract()
        {
            if (!_encoder.InputMetadata.ContainsKey("input_ids") || !_encoder.InputMetadata.ContainsKey("attention_mask"))
                throw new TranslationEngineException("The translation encoder input contract is not recognized.");
            string[] requiredDecoderInputs = { "input_ids", "encoder_hidden_states", "encoder_attention_mask", "use_cache_branch" };
            if (requiredDecoderInputs.Any(name => !_decoder.InputMetadata.ContainsKey(name)) ||
                !_decoder.InputMetadata.Keys.Any(name => name.StartsWith("past_key_values.", StringComparison.Ordinal)))
                throw new TranslationEngineException("The translation decoder input contract is not recognized.");
            if (!_encoder.OutputMetadata.ContainsKey("last_hidden_state") || !_decoder.OutputMetadata.ContainsKey("logits"))
                throw new TranslationEngineException("The translation model output contract is not recognized.");
        }

        private static SessionOptions CreateSessionOptions(MarianTranslationOptions options)
        {
            var sessionOptions = new SessionOptions
            {
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                IntraOpNumThreads = options.IntraOpNumThreads,
                InterOpNumThreads = options.InterOpNumThreads,
                EnableCpuMemArena = false,
                EnableMemoryPattern = false
            };
            sessionOptions.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
            return sessionOptions;
        }

        private static string GetAssetPath(string root, string directionKey, string fileName)
        {
            ModelAsset asset = ModelResourceManifest.FindAsset(directionKey, fileName);
            return Path.Combine(root, asset.Path.Replace('/', Path.DirectorySeparatorChar));
        }

        private void WriteNormalizedTokenizer(string sourcePath, string destinationPath)
        {
            try
            {
                JsonNode root = JsonNode.Parse(File.ReadAllText(sourcePath));
                JsonObject normalizer = root?["normalizer"] as JsonObject;
                if (normalizer == null)
                    throw new TranslationResourceException("The offline tokenizer has no normalizer configuration.");

                JsonNode typeNode = normalizer["type"];
                string normalizerType = typeNode == null ? null : typeNode.GetValue<string>();
                if (normalizerType == "Precompiled" && normalizer["precompiled_charsmap"] == null)
                    root["normalizer"] = new JsonObject { ["type"] = "NFKC" };

                File.WriteAllText(destinationPath, root.ToJsonString());
            }
            catch (TranslationResourceException)
            {
                throw;
            }
            catch (Exception exception) when (exception is IOException || exception is JsonException || exception is InvalidOperationException)
            {
                throw new TranslationResourceException("The offline tokenizer configuration could not be prepared.", exception);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(MarianDirectionModel));
        }

        private void DisposeResources()
        {
            try { _decoder?.Dispose(); } catch { }
            try { _encoder?.Dispose(); } catch { }
            try { _tokenizer?.Dispose(); } catch { }
            if (!string.IsNullOrWhiteSpace(_temporaryTokenizerDirectory) && Directory.Exists(_temporaryTokenizerDirectory))
            {
                try { Directory.Delete(_temporaryTokenizerDirectory, true); }
                catch { }
            }
        }
    }

    internal sealed class MarianModelConfiguration
    {
        public int DecoderStartTokenId { get; private set; }
        public int EosTokenId { get; private set; }
        public int PadTokenId { get; private set; }
        public int MaxPositionEmbeddings { get; private set; }
        public int DecoderAttentionHeads { get; private set; }
        public int ModelWidth { get; private set; }

        public static MarianModelConfiguration Load(string path, string generationConfigurationPath)
        {
            try
            {
                using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(path)))
                using (JsonDocument generationDocument = JsonDocument.Parse(File.ReadAllText(generationConfigurationPath)))
                {
                    JsonElement root = document.RootElement;
                    JsonElement generationRoot = generationDocument.RootElement;
                    var configuration = new MarianModelConfiguration
                    {
                        DecoderStartTokenId = root.GetProperty("decoder_start_token_id").GetInt32(),
                        EosTokenId = root.GetProperty("eos_token_id").GetInt32(),
                        PadTokenId = root.GetProperty("pad_token_id").GetInt32(),
                        MaxPositionEmbeddings = root.GetProperty("max_position_embeddings").GetInt32(),
                        DecoderAttentionHeads = root.GetProperty("decoder_attention_heads").GetInt32(),
                        ModelWidth = root.GetProperty("d_model").GetInt32()
                    };
                    if (generationRoot.GetProperty("decoder_start_token_id").GetInt32() != configuration.DecoderStartTokenId ||
                        generationRoot.GetProperty("eos_token_id").GetInt32() != configuration.EosTokenId ||
                        generationRoot.GetProperty("pad_token_id").GetInt32() != configuration.PadTokenId ||
                        generationRoot.GetProperty("max_length").GetInt32() < 2)
                        throw new TranslationResourceException("The offline translation generation configuration does not match the model.");
                    return configuration;
                }
            }
            catch (TranslationResourceException)
            {
                throw;
            }
            catch (Exception exception) when (exception is IOException || exception is JsonException || exception is KeyNotFoundException || exception is InvalidOperationException)
            {
                throw new TranslationResourceException("The offline translation model configuration is invalid.", exception);
            }
        }
    }
}
