using System;
using System.IO;

namespace ClassroomAi.Sherpa
{
    public enum OfflineTtsModelKind
    {
        Auto = 0,
        Vits = 1,
        Kokoro = 2,
        Kitten = 3
    }

    public sealed class OfflineSpeechSynthesisOptions
    {
        public string ModelDirectory { get; }
        public string ModelFileName { get; }
        public string TokensFileName { get; }
        public string DataDirectoryName { get; }
        public string LexiconFileName { get; }
        public string VoicesFileName { get; }
        public string DictDirectoryName { get; }
        public string Language { get; }
        public OfflineTtsModelKind ModelKind { get; }
        public int NumberOfThreads { get; }
        public int SpeakerId { get; }
        public float Speed { get; }
        public int MaximumCharacters { get; }
        public Func<int> SpeakerIdProvider { get; }
        public Func<int> ChineseSpeakerIdProvider { get; }
        public Func<float> SpeedProvider { get; }
        public float SilenceScale { get; }
        public Func<float> SilenceScaleProvider { get; }

        public OfflineSpeechSynthesisOptions(
            string modelDirectory,
            string modelFileName,
            int numberOfThreads = 4,
            int speakerId = 0,
            float speed = 1.0f,
            int maximumCharacters = 800,
            string tokensFileName = "tokens.txt",
            string dataDirectoryName = "espeak-ng-data",
            string lexiconFileName = null,
            string voicesFileName = null,
            string dictDirectoryName = null,
            string language = "en",
            OfflineTtsModelKind modelKind = OfflineTtsModelKind.Auto,
            Func<int> speakerIdProvider = null,
            Func<float> speedProvider = null,
            Func<int> chineseSpeakerIdProvider = null,
            float silenceScale = 0.6f,
            Func<float> silenceScaleProvider = null)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new ArgumentException("An explicit speech synthesis model directory is required.", nameof(modelDirectory));
            if (numberOfThreads < 1 || numberOfThreads > 64)
                throw new ArgumentOutOfRangeException(nameof(numberOfThreads));
            if (speakerId < 0) throw new ArgumentOutOfRangeException(nameof(speakerId));
            if (float.IsNaN(speed) || float.IsInfinity(speed) || speed < 0.5f || speed > 2.0f)
                throw new ArgumentOutOfRangeException(nameof(speed));
            if (float.IsNaN(silenceScale) || float.IsInfinity(silenceScale) || silenceScale < 0.1f || silenceScale > 2.0f)
                throw new ArgumentOutOfRangeException(nameof(silenceScale));
            if (maximumCharacters < 1 || maximumCharacters > 10000)
                throw new ArgumentOutOfRangeException(nameof(maximumCharacters));
            if (string.IsNullOrWhiteSpace(modelFileName))
                throw new ArgumentException("An explicit TTS model file is required.", nameof(modelFileName));
            if (string.IsNullOrWhiteSpace(tokensFileName))
                throw new ArgumentException("An explicit TTS token file is required.", nameof(tokensFileName));

            ModelDirectory = Path.GetFullPath(modelDirectory);
            ModelFileName = modelFileName;
            TokensFileName = tokensFileName;
            DataDirectoryName = dataDirectoryName;
            LexiconFileName = lexiconFileName;
            VoicesFileName = voicesFileName;
            DictDirectoryName = dictDirectoryName;
            Language = language ?? string.Empty;
            ModelKind = modelKind;
            NumberOfThreads = numberOfThreads;
            SpeakerId = speakerId;
            Speed = speed;
            MaximumCharacters = maximumCharacters;
            SpeakerIdProvider = speakerIdProvider;
            ChineseSpeakerIdProvider = chineseSpeakerIdProvider;
            SpeedProvider = speedProvider;
            SilenceScale = silenceScale;
            SilenceScaleProvider = silenceScaleProvider;
        }

        public static string ResolveModelFileName(string modelDirectory)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory) || !Directory.Exists(modelDirectory))
                return null;
            if (File.Exists(Path.Combine(modelDirectory, "model.int8.onnx")))
                return "model.int8.onnx";
            if (File.Exists(Path.Combine(modelDirectory, "model.onnx")))
                return "model.onnx";
            return null;
        }

        public static string ResolveModelDirectory(string preferredDirectory, string fallbackDirectory)
        {
            if (IsModelAvailable(preferredDirectory)) return preferredDirectory;
            if (IsModelAvailable(fallbackDirectory)) return fallbackDirectory;
            return preferredDirectory;
        }

        public static OfflineTtsModelKind DetectModelKind(string modelDirectory)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory) || !Directory.Exists(modelDirectory))
                return OfflineTtsModelKind.Vits;
            if (File.Exists(Path.Combine(modelDirectory, "voices.bin")))
                return OfflineTtsModelKind.Kokoro;
            return OfflineTtsModelKind.Vits;
        }

        public static bool IsModelAvailable(string modelDirectory)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory) || !Directory.Exists(modelDirectory))
                return false;
            return File.Exists(Path.Combine(modelDirectory, "manifest.json")) &&
                   File.Exists(Path.Combine(modelDirectory, "tokens.txt")) &&
                   ResolveModelFileName(modelDirectory) != null;
        }
    }
}
