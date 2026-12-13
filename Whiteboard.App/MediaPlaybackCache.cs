using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class MediaPlaybackCache : IDisposable
    {
        private static readonly string Root = Path.Combine(Path.GetTempPath(), "Whiteboard-Playback");
        private readonly string _directory = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        private readonly object _gate = new object();
        private bool _disposed;

        public string Prepare(BoardMedia item)
        {
            lock (_gate)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(MediaPlaybackCache));
                if (item == null) throw new InvalidDataException("课件缺少这段媒体，请重新插入素材。");
                Directory.CreateDirectory(_directory);
                string path = Path.Combine(_directory, item.Id + Path.GetExtension(item.FileName).ToLowerInvariant());
                if (File.Exists(path) && new FileInfo(path).Length == item.Length) return path;
                try
                {
                    using (var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                        item.CopyTo(output);
                    return path;
                }
                catch
                {
                    TryDelete(path);
                    throw;
                }
            }
        }

        private static bool TryDelete(string path)
        {
            try { File.Delete(path); return true; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static bool Clean(string folder)
        {
            try
            {
                if (!Directory.Exists(folder)) return true;
                if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) return false;
                foreach (var file in Directory.EnumerateFiles(folder))
                {
                    var stem = Path.GetFileNameWithoutExtension(file);
                    if (stem.Length != 64 || !stem.All(Uri.IsHexDigit)) continue;
                    TryDelete(file);
                }
                Directory.Delete(folder, false);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static void CleanExpired()
        {
            try
            {
                if (!Directory.Exists(Root)) return;
                foreach (var folder in Directory.EnumerateDirectories(Root))
                    if (Guid.TryParseExact(Path.GetFileName(folder), "N", out _) &&
                        Directory.GetLastWriteTimeUtc(folder) < DateTime.UtcNow.AddDays(-2)) Clean(folder);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                // WPF may release its decoder's file handle shortly after Close returns.
                if (!Clean(_directory)) Task.Run(() =>
                {
                    for (int i = 0; i < 5; i++)
                    {
                        Thread.Sleep(300);
                        if (Clean(_directory)) return;
                    }
                });
            }
        }
    }
}
