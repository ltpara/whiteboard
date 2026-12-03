using System;
using System.IO;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Infrastructure
{
    public sealed class RecoveryStore
    {
        private const string RecoveryFileName = "draft.recovery.wboard";
        private readonly BoardDocumentStore _documentStore = new BoardDocumentStore();

        public RecoveryStore(string directoryPath = null)
        {
            DirectoryPath = string.IsNullOrWhiteSpace(directoryPath)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Whiteboard", "Recovery")
                : Path.GetFullPath(directoryPath);
        }

        public string DirectoryPath { get; private set; }

        public string RecoveryPath
        {
            get { return Path.Combine(DirectoryPath, RecoveryFileName); }
        }

        public bool Exists
        {
            get { return File.Exists(RecoveryPath); }
        }

        public void Save(BoardDocument document)
        {
            if (document == null) throw new ArgumentNullException("document");
            _documentStore.Save(RecoveryPath, document);
        }

        public BoardDocument Open()
        {
            if (!Exists) throw new FileNotFoundException("没有找到可恢复的课件。", RecoveryPath);
            return _documentStore.Open(RecoveryPath);
        }

        public void Delete()
        {
            if (File.Exists(RecoveryPath)) File.Delete(RecoveryPath);
            string temporaryPath = RecoveryPath + ".tmp";
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }
}
