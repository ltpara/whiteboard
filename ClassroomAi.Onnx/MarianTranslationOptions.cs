using System;
using System.IO;

namespace ClassroomAi.Onnx
{
    public sealed class MarianTranslationOptions
    {
        public string ModelDirectory { get; }
        public string TemporaryDirectory { get; }
        public int IntraOpNumThreads { get; }
        public int InterOpNumThreads { get; }

        public MarianTranslationOptions(
            string modelDirectory,
            string temporaryDirectory = null,
            int intraOpNumThreads = 4,
            int interOpNumThreads = 1)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new ArgumentException("An explicit translation model directory is required.", nameof(modelDirectory));
            if (intraOpNumThreads < 1 || intraOpNumThreads > 64)
                throw new ArgumentOutOfRangeException(nameof(intraOpNumThreads));
            if (interOpNumThreads < 1 || interOpNumThreads > 64)
                throw new ArgumentOutOfRangeException(nameof(interOpNumThreads));

            ModelDirectory = Path.GetFullPath(modelDirectory);
            TemporaryDirectory = Path.GetFullPath(temporaryDirectory ?? Path.GetTempPath());
            IntraOpNumThreads = intraOpNumThreads;
            InterOpNumThreads = interOpNumThreads;
        }
    }
}
