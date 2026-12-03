using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Whiteboard.Core.Infrastructure
{
    public sealed class RollingLog
    {
        private static readonly TimeSpan MutexTimeout = TimeSpan.FromSeconds(2);
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        private readonly object _gate = new object();
        private readonly long _maximumFileSizeBytes;
        private readonly int _retainedFileCount;

        public RollingLog(string directoryPath = null, long maximumFileSizeBytes = 4 * 1024 * 1024,
            int retainedFileCount = 4)
        {
            if (maximumFileSizeBytes < 64)
                throw new ArgumentOutOfRangeException("maximumFileSizeBytes");
            if (retainedFileCount < 0)
                throw new ArgumentOutOfRangeException("retainedFileCount");

            DirectoryPath = string.IsNullOrWhiteSpace(directoryPath)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Whiteboard", "Logs")
                : Path.GetFullPath(directoryPath);
            _maximumFileSizeBytes = maximumFileSizeBytes;
            _retainedFileCount = retainedFileCount;
        }

        public string DirectoryPath { get; private set; }

        public string CurrentLogPath
        {
            get { return Path.Combine(DirectoryPath, "whiteboard.log"); }
        }

        public void Write(string level, string message, Exception exception = null)
        {
            try
            {
                string safeLevel = string.IsNullOrWhiteSpace(level) ? "INFO" :
                    level.Trim().Replace('\r', ' ').Replace('\n', ' ').ToUpperInvariant();
                var entry = new StringBuilder()
                    .Append(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture))
                    .Append(" [").Append(safeLevel).Append("] ")
                    .Append(message ?? string.Empty);
                if (exception != null)
                    entry.AppendLine().Append(exception);
                entry.AppendLine();

                byte[] bytes = EncodeEntry(entry.ToString());
                using (var mutex = new Mutex(false, "Local\\Whiteboard.RollingLog"))
                {
                    bool acquired = false;
                    try
                    {
                        try
                        {
                            acquired = mutex.WaitOne(MutexTimeout);
                        }
                        catch (AbandonedMutexException)
                        {
                            acquired = true;
                        }

                        if (!acquired) return;
                        lock (_gate)
                        {
                            Directory.CreateDirectory(DirectoryPath);
                            RollIfNeeded(bytes.LongLength);
                            using (var stream = new FileStream(CurrentLogPath, FileMode.Append,
                                FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                            {
                                stream.Write(bytes, 0, bytes.Length);
                                stream.Flush();
                            }
                        }
                    }
                    finally
                    {
                        if (acquired) mutex.ReleaseMutex();
                    }
                }
            }
            catch (Exception)
            {
                // Logging must not replace or hide the application error being recorded.
            }
        }

        private byte[] EncodeEntry(string entry)
        {
            byte[] bytes = Utf8.GetBytes(entry);
            if (bytes.LongLength <= _maximumFileSizeBytes) return bytes;

            const string truncationMarker = "\r\n[log entry truncated]\r\n";
            int maximumContentBytes = (int)Math.Min(int.MaxValue,
                _maximumFileSizeBytes - Utf8.GetByteCount(truncationMarker));
            int low = 0;
            int high = entry.Length;
            while (low < high)
            {
                int middle = low + (high - low + 1) / 2;
                if (Utf8.GetByteCount(entry.Substring(0, middle)) <= maximumContentBytes)
                    low = middle;
                else
                    high = middle - 1;
            }

            return Utf8.GetBytes(entry.Substring(0, low) + truncationMarker);
        }

        private void RollIfNeeded(long incomingBytes)
        {
            var current = new FileInfo(CurrentLogPath);
            if (!current.Exists || current.Length == 0 || current.Length + incomingBytes <= _maximumFileSizeBytes)
                return;

            if (_retainedFileCount == 0)
            {
                File.Delete(CurrentLogPath);
                return;
            }

            string oldestArchive = CurrentLogPath + "." + _retainedFileCount;
            if (File.Exists(oldestArchive)) File.Delete(oldestArchive);
            for (int index = _retainedFileCount; index > 1; index--)
            {
                string source = CurrentLogPath + "." + (index - 1);
                if (File.Exists(source)) File.Move(source, CurrentLogPath + "." + index);
            }

            string firstArchive = CurrentLogPath + ".1";
            if (File.Exists(firstArchive)) File.Delete(firstArchive);
            File.Move(CurrentLogPath, firstArchive);
        }
    }
}
