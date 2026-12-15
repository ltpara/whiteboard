using System;
using System.IO;

namespace ClassroomAi.Sherpa
{
    public sealed class OfflineSpeechSynthesisOptions
    {
        public string ModelDirectory { get; }
        public string ModelFileName { get; }
        public string TokensFileName { get; }
        public string DataDirectoryName { get; }
        public string LexiconFileName { get; }
        public int NumberOfThreads { get; }
        public int SpeakerId { get; }
        public float Speed { get; }
        public int MaximumCharacters { get; }

        public OfflineSpeechSynthesisOptions(string modelDirectory, string modelFileName,
            int numberOfThreads = 2, int speakerId = 0, float speed = 1.0f,
            int maximumCharacters = 500, string tokensFileName = "tokens.txt",
            string dataDirectoryName = "espeak-ng-data", string lexiconFileName = null)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new ArgumentException("An explicit speech synthesis model directory is required.", nameof(modelDirectory));
            if (numberOfThreads < 1 || numberOfThreads > 64)
                throw new ArgumentOutOfRangeException(nameof(numberOfThreads));
            if (speakerId < 0) throw new ArgumentOutOfRangeException(nameof(speakerId));
            if (speed < 0.5f || speed > 2.0f) throw new ArgumentOutOfRangeException(nameof(speed));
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
            NumberOfThreads = numberOfThreads;
            SpeakerId = speakerId;
            Speed = speed;
            MaximumCharacters = maximumCharacters;
        }
    }
}
