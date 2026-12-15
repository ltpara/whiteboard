using System;
using System.IO;

namespace ClassroomAi.Sherpa
{
    public sealed class ForcedAlignmentOptions
    {
        public string ModelDirectory { get; }
        public int ExpectedSampleRate { get; }

        public ForcedAlignmentOptions(string modelDirectory, int expectedSampleRate = 16000)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new ArgumentException("An explicit forced alignment model directory is required.", nameof(modelDirectory));
            if (expectedSampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(expectedSampleRate));
            ModelDirectory = Path.GetFullPath(modelDirectory);
            ExpectedSampleRate = expectedSampleRate;
        }
    }
}
