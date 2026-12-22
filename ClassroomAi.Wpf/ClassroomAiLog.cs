using System;

namespace ClassroomAi.Wpf
{
    /// <summary>
    /// Host-injectable logging hook so ClassroomAi.Wpf has zero dependency on any specific host logger.
    /// </summary>
    public static class ClassroomAiLog
    {
        public static Action<string> OnInfo { get; set; }
        public static Action<string, Exception> OnError { get; set; }

        public static void Info(string message)
        {
            try { OnInfo?.Invoke(message); }
            catch { }
        }

        public static void Error(string message, Exception exception = null)
        {
            try { OnError?.Invoke(message, exception); }
            catch { }
        }
    }
}
