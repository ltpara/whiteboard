using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Infrastructure
{
    public sealed class BoardDocumentStore
    {
        private const int MaximumPageCount = 500;
        private const long MaximumManifestBytes = 1024 * 1024;
        private const long MaximumPageBytes = 8 * 1024 * 1024;

        public void Save(string path, BoardDocument document)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("必须指定课件保存位置。", "path");
            if (document == null)
                throw new ArgumentNullException("document");

            document.Validate();
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            Directory.CreateDirectory(directory);
            string temporaryPath = fullPath + ".tmp";

            try
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);

                using (var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create, true))
                {
                    var manifest = new DocumentManifest
                    {
                        SchemaVersion = document.SchemaVersion,
                        DocumentId = document.Id,
                        Title = document.Title,
                        CanvasWidth = document.CanvasWidth,
                        CanvasHeight = document.CanvasHeight,
                        PageCount = document.Pages.Count
                    };
                    WriteJson(archive, "manifest.json", manifest);

                    for (int i = 0; i < document.Pages.Count; i++)
                        WriteJson(archive, GetPageEntryName(i), document.Pages[i]);
                }

                if (File.Exists(fullPath))
                    File.Replace(temporaryPath, fullPath, null);
                else
                    File.Move(temporaryPath, fullPath);
            }
            catch
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
                throw;
            }
        }

        public BoardDocument Open(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("必须指定课件文件。", "path");

            using (var file = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Read, false))
            {
                var manifest = ReadJson<DocumentManifest>(archive, "manifest.json", MaximumManifestBytes);
                if (manifest.SchemaVersion != BoardDocument.CurrentSchemaVersion)
                    throw new InvalidDataException("此课件版本暂不支持。");
                if (manifest.PageCount < 1 || manifest.PageCount > MaximumPageCount)
                    throw new InvalidDataException("课件页面数量无效。");

                var document = new BoardDocument
                {
                    SchemaVersion = manifest.SchemaVersion,
                    Id = manifest.DocumentId,
                    Title = manifest.Title,
                    CanvasWidth = manifest.CanvasWidth,
                    CanvasHeight = manifest.CanvasHeight,
                    Pages = new System.Collections.Generic.List<BoardPage>()
                };

                for (int i = 0; i < manifest.PageCount; i++)
                    document.Pages.Add(ReadJson<BoardPage>(archive, GetPageEntryName(i), MaximumPageBytes));

                document.Validate();
                return document;
            }
        }

        private static string GetPageEntryName(int index)
        {
            return "pages/page-" + (index + 1).ToString("D4") + ".json";
        }

        private static void WriteJson<T>(ZipArchive archive, string entryName, T value)
        {
            var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
            using (var stream = entry.Open())
                CreateSerializer(typeof(T)).WriteObject(stream, value);
        }

        private static T ReadJson<T>(ZipArchive archive, string entryName, long maximumBytes)
        {
            var entry = archive.GetEntry(entryName);
            if (entry == null)
                throw new InvalidDataException("课件缺少必要内容：" + entryName);
            if (entry.Length < 0 || entry.Length > maximumBytes)
                throw new InvalidDataException("课件内容超出允许大小：" + entryName);

            using (var stream = entry.Open())
                return (T)CreateSerializer(typeof(T)).ReadObject(stream);
        }

        private static DataContractJsonSerializer CreateSerializer(Type type)
        {
            return new DataContractJsonSerializer(type);
        }

        [DataContract]
        private sealed class DocumentManifest
        {
            [DataMember(Order = 0)] public int SchemaVersion { get; set; }
            [DataMember(Order = 1)] public string DocumentId { get; set; }
            [DataMember(Order = 2)] public string Title { get; set; }
            [DataMember(Order = 3)] public double CanvasWidth { get; set; }
            [DataMember(Order = 4)] public double CanvasHeight { get; set; }
            [DataMember(Order = 5)] public int PageCount { get; set; }
        }
    }
}
