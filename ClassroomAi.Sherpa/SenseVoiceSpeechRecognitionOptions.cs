using System;
using System.IO;

namespace ClassroomAi.Sherpa
{
    public sealed class SenseVoiceSpeechRecognitionOptions
    {
        public string ModelDirectory { get; }
        public int NumberOfThreads { get; }
        public bool UseInverseTextNormalization { get; }

        public SenseVoiceSpeechRecognitionOptions(
            string modelDirectory,
            int numberOfThreads = 4,
            bool useInverseTextNormalization = true)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new ArgumentException("A SenseVoice model directory is required.", nameof(modelDirectory));
            if (numberOfThreads < 1 || numberOfThreads > 32)
                throw new ArgumentOutOfRangeException(nameof(numberOfThreads));

            ModelDirectory = Path.GetFullPath(modelDirectory);
            NumberOfThreads = numberOfThreads;
            UseInverseTextNormalization = useInverseTextNormalization;
        }

        public static string ResolveModelFile(string modelDirectory)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory) || !Directory.Exists(modelDirectory))
                return null;
            string int8Path = Path.Combine(modelDirectory, "model.int8.onnx");
            if (File.Exists(int8Path)) return int8Path;
            string fp32Path = Path.Combine(modelDirectory, "model.onnx");
            if (File.Exists(fp32Path)) return fp32Path;
            return null;
        }

        public static bool IsModelAvailable(string modelDirectory)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory) || !Directory.Exists(modelDirectory))
                return false;
            return File.Exists(Path.Combine(modelDirectory, "manifest.json")) &&
                   File.Exists(Path.Combine(modelDirectory, "tokens.txt")) &&
                   ResolveModelFile(modelDirectory) != null;
        }
    }
}
