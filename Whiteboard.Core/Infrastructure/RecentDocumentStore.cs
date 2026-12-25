using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Whiteboard.Core.Infrastructure
{
    public sealed class RecentDocumentStore
    {
        private const int MaximumRecentDocuments = 20;
        private static readonly TimeSpan MutexTimeout = TimeSpan.FromSeconds(5);
        private readonly string _metadataDirectory;
        private readonly string _indexPath;
        private readonly string _mutexName;

        public RecentDocumentStore(string metadataDirectoryPath = null, string libraryDirectoryPath = null)
        {
            string localDataDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string documentsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            _metadataDirectory = string.IsNullOrWhiteSpace(metadataDirectoryPath)
                ? Path.Combine(localDataDirectory, "Whiteboard", "Library")
                : Path.GetFullPath(metadataDirectoryPath);
            _indexPath = Path.Combine(_metadataDirectory, "recent.json");
            _mutexName = BuildMutexName(_indexPath);
            LibraryDirectory = string.IsNullOrWhiteSpace(libraryDirectoryPath)
                ? Path.Combine(documentsDirectory, "Whiteboard")
                : Path.GetFullPath(libraryDirectoryPath);
        }

        public string LibraryDirectory { get; private set; }

        public IList<RecentDocumentEntry> GetRecentDocuments()
        {
            if (!File.Exists(_indexPath)) return new List<RecentDocumentEntry>();

            try
            {
                using (var stream = new FileStream(_indexPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var serializer = new DataContractJsonSerializer(typeof(RecentDocumentManifest));
                    var manifest = serializer.ReadObject(stream) as RecentDocumentManifest;
                    return Normalize(manifest == null ? null : manifest.Documents);
                }
            }
            catch (Exception)
            {
                return new List<RecentDocumentEntry>();
            }
        }

        public void Add(string documentPath)
        {
            if (string.IsNullOrWhiteSpace(documentPath))
                throw new ArgumentException("必须指定课件路径。", "documentPath");

            string fullPath = Path.GetFullPath(documentPath);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("最近课件必须是现存文件。", fullPath);

            using (var mutex = new Mutex(false, _mutexName))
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

                    if (!acquired)
                        throw new IOException("无法获取最近课件列表写入锁。");

                    var recent = GetRecentDocuments()
                        .Where(item => !string.Equals(item.Path, fullPath, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    recent.Insert(0, new RecentDocumentEntry
                    {
                        Path = fullPath,
                        LastOpenedUtc = DateTime.UtcNow
                    });
                    recent = recent.Take(MaximumRecentDocuments).ToList();

                    Directory.CreateDirectory(_metadataDirectory);
                    string temporaryPath = _indexPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            var serializer = new DataContractJsonSerializer(typeof(RecentDocumentManifest));
                            serializer.WriteObject(stream, new RecentDocumentManifest { Documents = recent });
                        }

                        if (File.Exists(_indexPath))
                            File.Replace(temporaryPath, _indexPath, null);
                        else
                            File.Move(temporaryPath, _indexPath);
                    }
                    catch
                    {
                        try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
                        catch { }
                        throw;
                    }
                }
                finally
                {
                    if (acquired) mutex.ReleaseMutex();
                }
            }
        }

        private static string BuildMutexName(string path)
        {
            string normalized = Path.GetFullPath(path)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .ToUpperInvariant();
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(normalized));
                var builder = new StringBuilder("Local\\Whiteboard.RecentDocuments.", 64);
                for (int i = 0; i < 16; i++)
                    builder.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return builder.ToString();
            }
        }

        private static List<RecentDocumentEntry> Normalize(IEnumerable<RecentDocumentEntry> entries)
        {
            if (entries == null) return new List<RecentDocumentEntry>();

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var normalized = new List<RecentDocumentEntry>();
            foreach (var entry in entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Path) || entry.Path.Length > 4096)
                    continue;

                string path;
                try
                {
                    path = Path.GetFullPath(entry.Path);
                }
                catch (Exception)
                {
                    continue;
                }

                if (!File.Exists(path) || !seen.Add(path)) continue;
                normalized.Add(new RecentDocumentEntry
                {
                    Path = path,
                    LastOpenedUtc = entry.LastOpenedUtc
                });
                if (normalized.Count == MaximumRecentDocuments) break;
            }

            return normalized;
        }

        [DataContract]
        private sealed class RecentDocumentManifest
        {
            [DataMember(Order = 0)]
            public List<RecentDocumentEntry> Documents { get; set; }
        }
    }

    [DataContract]
    public sealed class RecentDocumentEntry
    {
        [DataMember(Order = 0)]
        public string Path { get; set; }

        [DataMember(Order = 1)]
        public DateTime LastOpenedUtc { get; set; }
    }
}
