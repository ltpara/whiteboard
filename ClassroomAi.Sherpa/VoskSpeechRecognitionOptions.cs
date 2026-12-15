using System;
using System.IO;

namespace ClassroomAi.Sherpa
{
    public sealed class VoskSpeechRecognitionOptions
    {
        public string ChineseModelDirectory { get; }
        public string EnglishModelDirectory { get; }
        public int NumberOfThreads { get; }

        public VoskSpeechRecognitionOptions(string chineseModelDirectory, string englishModelDirectory,
            int numberOfThreads = 2)
        {
            if (string.IsNullOrWhiteSpace(chineseModelDirectory))
                throw new ArgumentException("An explicit Chinese Vosk model directory is required.", nameof(chineseModelDirectory));
            if (string.IsNullOrWhiteSpace(englishModelDirectory))
                throw new ArgumentException("An explicit English Vosk model directory is required.", nameof(englishModelDirectory));
            if (numberOfThreads < 1 || numberOfThreads > 64)
                throw new ArgumentOutOfRangeException(nameof(numberOfThreads));

            ChineseModelDirectory = Path.GetFullPath(chineseModelDirectory);
            EnglishModelDirectory = Path.GetFullPath(englishModelDirectory);
            NumberOfThreads = numberOfThreads;
        }
    }
}
