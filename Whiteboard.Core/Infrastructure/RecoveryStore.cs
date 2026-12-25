using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Infrastructure
{
    public sealed class RecoveryStore : IDisposable
    {
        private readonly BoardDocumentStore _documentStore = new BoardDocumentStore();
        private FileStream _lease;

        public RecoveryStore(string directoryPath = null)
        {
            DirectoryPath = string.IsNullOrWhiteSpace(directoryPath)
                ? DefaultDirectoryPath
                : Path.GetFullPath(directoryPath);
            Directory.CreateDirectory(DirectoryPath);
            RecoveryPath = Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + ".recovery.wboard");
            _lease = AcquireLease(RecoveryPath);
        }

        private RecoveryStore(string path, FileStream lease)
        {
            DirectoryPath = Path.GetDirectoryName(path);
            RecoveryPath = path;
            _lease = lease;
        }

        public string DirectoryPath { get; private set; }
        public string RecoveryPath { get; private set; }

        public static string DefaultDirectoryPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Whiteboard", "Recovery");
            }
        }

        public static IEnumerable<string> FindSnapshots(string directoryPath)
        {
            if (!Directory.Exists(directoryPath)) return new string[0];
            return Directory.GetFiles(directoryPath, "*.recovery.wboard")
                .OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
        }

        public static RecoveryStore TryClaim(string path)
        {
            string fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath)) return null;
            try
            {
                FileStream lease = AcquireLease(fullPath);
                if (File.Exists(fullPath)) return new RecoveryStore(fullPath, lease);
                lease.Dispose();
                return null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static FileStream AcquireLease(string path)
        {
            return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                4096, FileOptions.DeleteOnClose);
        }

        public bool Exists
        {
            get { return File.Exists(RecoveryPath); }
        }

        public void Save(BoardDocument document)
        {
            EnsureLease();
            if (document == null) throw new ArgumentNullException("document");
            _documentStore.Save(RecoveryPath, document);
        }

        public BoardDocument Open()
        {
            EnsureLease();
            if (!Exists) throw new FileNotFoundException("没有找到可恢复的课件。", RecoveryPath);
            return _documentStore.Open(RecoveryPath);
        }

        public void Delete()
        {
            EnsureLease();
            if (File.Exists(RecoveryPath)) File.Delete(RecoveryPath);
            string temporaryPath = RecoveryPath + ".tmp";
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }

        private void EnsureLease()
        {
            if (_lease == null) throw new ObjectDisposedException(nameof(RecoveryStore));
        }

        public void Dispose()
        {
            if (_lease == null) return;
            _lease.Dispose();
            _lease = null;
            try { File.Delete(RecoveryPath + ".lock"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
