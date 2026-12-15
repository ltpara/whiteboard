using System;

namespace ClassroomAi.SystemSpeech
{
    public sealed class SpeechSynthesisUnavailableException : Exception
    {
        public SpeechSynthesisUnavailableException(string message) : base(message) { }
        public SpeechSynthesisUnavailableException(string message, Exception innerException)
            : base(message, innerException) { }
    }
}
