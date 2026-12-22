using System;
using System.Diagnostics;

namespace Whiteboard.App
{
    /// <summary>
    /// Lightweight log shim for shared ONNX recognizer files linked into TeachingBoard.Host.
    /// </summary>
    internal static class ApplicationLog
    {
        public static void Info(string message) => Trace.WriteLine($"[TeachingBoard.Host] INFO: {message}");
        public static void Warn(string message) => Trace.WriteLine($"[TeachingBoard.Host] WARN: {message}");
        public static void Error(string message, Exception ex = null) =>
            Trace.WriteLine($"[TeachingBoard.Host] ERROR: {message}{(ex != null ? " | " + ex : string.Empty)}");
    }
}
