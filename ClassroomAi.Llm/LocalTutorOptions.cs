using System;
using System.IO;

namespace ClassroomAi.Llm
{
    public sealed class LocalTutorOptions
    {
        public string ModelDirectory { get; }
        public int NumberOfThreads { get; }
        public uint ContextSize { get; }
        public int MaximumResponseTokens { get; }
        public int MaximumHistoryMessages { get; }
        public int MaximumMessageCharacters { get; }

        public LocalTutorOptions(string modelDirectory, int numberOfThreads = 4, uint contextSize = 4096,
            int maximumResponseTokens = 320, int maximumHistoryMessages = 10,
            int maximumMessageCharacters = 1200)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new ArgumentException("An explicit local tutor model directory is required.", nameof(modelDirectory));
            if (numberOfThreads < 1 || numberOfThreads > 64)
                throw new ArgumentOutOfRangeException(nameof(numberOfThreads));
            if (contextSize < 512 || contextSize > 32768)
                throw new ArgumentOutOfRangeException(nameof(contextSize));
            if (maximumResponseTokens < 1 || maximumResponseTokens > 2048)
                throw new ArgumentOutOfRangeException(nameof(maximumResponseTokens));
            if (maximumHistoryMessages < 0 || maximumHistoryMessages > 50)
                throw new ArgumentOutOfRangeException(nameof(maximumHistoryMessages));
            if (maximumMessageCharacters < 1 || maximumMessageCharacters > 8192)
                throw new ArgumentOutOfRangeException(nameof(maximumMessageCharacters));

            ModelDirectory = Path.GetFullPath(modelDirectory);
            NumberOfThreads = numberOfThreads;
            ContextSize = contextSize;
            MaximumResponseTokens = maximumResponseTokens;
            MaximumHistoryMessages = maximumHistoryMessages;
            MaximumMessageCharacters = maximumMessageCharacters;
        }
    }
}
