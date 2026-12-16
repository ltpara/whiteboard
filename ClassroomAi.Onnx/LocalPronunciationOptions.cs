using System;
using System.IO;

namespace ClassroomAi.Onnx
{
    public sealed class LocalPronunciationOptions
    {
        public string ModelDirectory { get; }
        public string OptionalLexiconDirectory { get; }
        public int NumberOfThreads { get; }
        public double MaximumDurationSeconds { get; }

        public LocalPronunciationOptions(
            string modelDirectory,
            string optionalLexiconDirectory = null,
            int numberOfThreads = 4,
            double maximumDurationSeconds = 30.0)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new ArgumentException("An explicit pronunciation model directory is required.", nameof(modelDirectory));
            ModelDirectory = Path.GetFullPath(modelDirectory);
            OptionalLexiconDirectory = string.IsNullOrWhiteSpace(optionalLexiconDirectory)
                ? null
                : Path.GetFullPath(optionalLexiconDirectory);
            NumberOfThreads = Math.Max(1, Math.Min(8, numberOfThreads));
            MaximumDurationSeconds = Math.Max(5.0, Math.Min(60.0, maximumDurationSeconds));
        }

        public static string ResolveModelFile(string modelDirectory)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory) || !Directory.Exists(modelDirectory))
                return null;
            string int8 = Path.Combine(modelDirectory, "model.int8.onnx");
            if (File.Exists(int8)) return int8;
            string quant = Path.Combine(modelDirectory, "model_int8.onnx");
            if (File.Exists(quant)) return quant;
            string fp32 = Path.Combine(modelDirectory, "model.onnx");
            if (File.Exists(fp32)) return fp32;
            return null;
        }

        public static bool IsModelAvailable(string modelDirectory)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory) || !Directory.Exists(modelDirectory))
                return false;
            return ResolveModelFile(modelDirectory) != null &&
                File.Exists(Path.Combine(modelDirectory, "vocab.json")) &&
                File.Exists(Path.Combine(modelDirectory, "manifest.json"));
        }
    }
}
