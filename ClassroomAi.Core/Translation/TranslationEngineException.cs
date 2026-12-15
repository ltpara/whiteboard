using System;

namespace ClassroomAi.Core.Translation
{
    public sealed class TranslationEngineException : Exception
    {
        public TranslationEngineException(string message) : base(message) { }
        public TranslationEngineException(string message, Exception innerException) : base(message, innerException) { }
    }

    public sealed class TranslationIncompleteException : Exception
    {
        public TranslationIncompleteException(string message) : base(message) { }
    }
}
