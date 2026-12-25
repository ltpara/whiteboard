using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Infrastructure
{
    public sealed class BoardDocumentSummary
    {
        public string Title { get; set; }
        public int PageCount { get; set; }
        public int SchemaVersion { get; set; }
    }

    public sealed class BoardDocumentPreview
    {
        public double CanvasWidth { get; set; }
        public double CanvasHeight { get; set; }
        public int PageCount { get; set; }
        public BoardPage FirstPage { get; set; }
        public IList<BoardAsset> Assets { get; set; }
    }

    public sealed class BoardDocumentStore
    {
        private const int MaximumPageCount = DocumentCapacity.MaximumPages;
        private const int MaximumAssetCount = DocumentCapacity.MaximumAssets;
        private const long MaximumManifestBytes = DocumentCapacity.MaximumManifestBytes;
        private const long MaximumPageBytes = DocumentCapacity.MaximumPageBytes;
        private const long MaximumTotalAssetBytes = DocumentCapacity.MaximumAssetBytes;
        private const long MaximumPreviewAssetBytes = 64 * 1024 * 1024;

        public void Save(string path, BoardDocument document)
        {
            WritePackage(path, document, false);
        }

        public void SaveFromEditor(string path, BoardDocument document)
        {
            WritePackage(path, document, true);
            // A recovery snapshot or an exported copy does not change the active file's version.
            document.SourceSchemaVersion = document.SchemaVersion;
        }

        private void WritePackage(string path, BoardDocument document, bool protectLegacy)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("必须指定课件保存位置。", "path");
            if (document == null)
                throw new ArgumentNullException("document");

            document.Validate();
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            Directory.CreateDirectory(directory);
            string temporaryPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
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
                        PageCount = document.Pages.Count,
                        Media = document.Media.Items.Select(item => new MediaManifestItem
                        {
                            Id = item.Id, FileName = item.FileName, ContentType = item.ContentType, Length = item.Length
                        }).ToList(),
                        Assets = document.Assets.Select((asset, index) => new AssetManifestItem
                        {
                            Id = asset.Id,
                            FileName = asset.FileName,
                            ContentType = asset.ContentType,
                            EntryIndex = index
                        }).ToList()
                    };
                    WriteJson(archive, "manifest.json", manifest);

                    for (int i = 0; i < document.Pages.Count; i++)
                        WriteJson(archive, GetPageEntryName(i), document.Pages[i]);

                    for (int i = 0; i < document.Assets.Count; i++)
                        WriteBytes(archive, GetAssetEntryName(i), document.Assets[i].Data);
                    foreach (var media in document.Media.Items)
                    {
                        var entry = archive.CreateEntry(MediaEntryName(media.Id), CompressionLevel.NoCompression);
                        using (var output = entry.Open()) media.CopyTo(output);
                    }
                }

                // Check the actual serialized sizes before replacing a readable document.
                using (var file = new FileStream(temporaryPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Read, false))
                {
                    GetJsonEntry(archive, "manifest.json", MaximumManifestBytes);
                    for (int i = 0; i < document.Pages.Count; i++)
                        GetJsonEntry(archive, GetPageEntryName(i), MaximumPageBytes);
                }

                if (File.Exists(fullPath))
                {
                    if (protectLegacy && IsLegacyPackage(fullPath))
                        throw new IOException("为保留旧版课件，不能覆盖此文件。请另选文件名。");
                    File.Replace(temporaryPath, fullPath, null);
                }
                else
                    File.Move(temporaryPath, fullPath);
            }
            catch
            {
                try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
                catch { }
                throw;
            }
        }

        private bool IsLegacyPackage(string fullPath)
        {
            try
            {
                return ReadSummary(fullPath).SchemaVersion < BoardDocument.CurrentSchemaVersion;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }

        public BoardDocument Open(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("必须指定课件文件。", "path");

            // Hold the original file object, not a path that can be renamed or replaced by a save.
            var file = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            ZipArchive archive = null;
            bool retained = false;
            try
            {
                archive = new ZipArchive(file, ZipArchiveMode.Read, false);
                var manifest = ReadJson<DocumentManifest>(archive, "manifest.json", MaximumManifestBytes);
                if (manifest == null || manifest.SchemaVersion < 1 || manifest.SchemaVersion > BoardDocument.CurrentSchemaVersion)
                    throw new InvalidDataException("此课件版本暂不支持。");
                if (manifest.PageCount < 1 || manifest.PageCount > MaximumPageCount)
                    throw new InvalidDataException("课件页面数量无效。");
                if (manifest.Assets == null)
                    manifest.Assets = new List<AssetManifestItem>();
                if (manifest.Assets.Count > MaximumAssetCount)
                    throw new InvalidDataException("课件资源数量超出限制。");

                var document = new BoardDocument
                {
                    SourceSchemaVersion = manifest.SchemaVersion,
                    SchemaVersion = manifest.SchemaVersion,
                    Id = manifest.DocumentId,
                    Title = manifest.Title,
                    CanvasWidth = manifest.CanvasWidth,
                    CanvasHeight = manifest.CanvasHeight,
                    Pages = new List<BoardPage>(),
                    Assets = new List<BoardAsset>()
                };

                for (int i = 0; i < manifest.PageCount; i++)
                    document.Pages.Add(ReadJson<BoardPage>(archive, GetPageEntryName(i), MaximumPageBytes));

                long totalAssetBytes = 0;
                for (int i = 0; i < manifest.Assets.Count; i++)
                {
                    var item = manifest.Assets[i];
                    if (item == null || item.EntryIndex != i || string.IsNullOrWhiteSpace(item.Id) ||
                        string.IsNullOrWhiteSpace(item.FileName) || item.FileName.Length > 255)
                        throw new InvalidDataException("课件资源清单无效。");

                    byte[] data = ReadBytes(archive, GetAssetEntryName(i), BoardAsset.MaximumContentLength);
                    totalAssetBytes += data.Length;
                    if (totalAssetBytes > MaximumTotalAssetBytes)
                        throw new InvalidDataException("课件资源总大小超出限制。");

                    document.Assets.Add(new BoardAsset
                    {
                        Id = item.Id,
                        FileName = item.FileName,
                        ContentType = item.ContentType,
                        Data = data
                    });
                }

                document.Validate();
                if (manifest.Media != null && manifest.Media.Count > 0)
                {
                    if (manifest.SchemaVersion < 14 || manifest.Media.Count > DocumentCapacity.MaximumMediaFiles)
                        throw new InvalidDataException("媒体资源清单无效。");
                    foreach (var item in manifest.Media)
                    {
                        if (item == null) throw new InvalidDataException("媒体资源清单不完整。");
                        document.Media.Add(new BoardMedia(item.Id, item.FileName, item.ContentType, item.Length,
                            output => CopyEmbeddedMedia(archive, item, output)));
                    }
                    document.Media.Own(archive);
                    retained = true;
                }
                return document;
            }
            finally
            {
                if (!retained)
                {
                    if (archive != null) archive.Dispose();
                    else file.Dispose();
                }
            }
        }

        private static string MediaEntryName(string id) => "media/" + id + ".bin";

        private static void CopyEmbeddedMedia(ZipArchive archive, MediaManifestItem item, Stream output)
        {
            // Background draft writing and classroom playback may read the same package.
            lock (archive)
            {
                var entry = archive.GetEntry(MediaEntryName(item.Id));
                if (entry == null || entry.Length != item.Length)
                    throw new InvalidDataException("课件中的媒体缺失或大小不符。请重新插入素材。");
                using (var input = entry.Open()) BoardMedia.Transfer(input, output, item.Length, item.Id);
            }
        }

        internal void CopyWithTitle(string sourcePath, string stagedPath, string title)
        {
            // Only the manifest changes. A content save would migrate the pages and schema.
            using (var source = File.OpenRead(sourcePath))
            using (var file = new FileStream(stagedPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                source.CopyTo(file);
                file.Position = 0;
                using (var archive = new ZipArchive(file, ZipArchiveMode.Update))
                {
                    var manifest = ReadJson<DocumentManifest>(archive, "manifest.json", MaximumManifestBytes);
                    if (manifest == null) throw new InvalidDataException("课件清单无效。");
                    manifest.Title = title;
                    archive.GetEntry("manifest.json").Delete();
                    WriteJson(archive, "manifest.json", manifest);
                }
            }
            Open(stagedPath).Dispose(); // Validate the completed package before moving the original.
        }

        public BoardDocumentSummary ReadSummary(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("必须指定课件文件。", "path");

            using (var file = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Read, false))
            {
                DocumentManifest manifest = ReadJson<DocumentManifest>(archive, "manifest.json", MaximumManifestBytes);
                if (manifest == null || manifest.SchemaVersion < 1 ||
                    manifest.SchemaVersion > BoardDocument.CurrentSchemaVersion)
                    throw new InvalidDataException("此课件版本暂不支持。");
                if (manifest.PageCount < 1 || manifest.PageCount > MaximumPageCount)
                    throw new InvalidDataException("课件页面数量无效。");

                return new BoardDocumentSummary
                {
                    Title = manifest.Title,
                    PageCount = manifest.PageCount,
                    SchemaVersion = manifest.SchemaVersion
                };
            }
        }

        public BoardDocumentPreview ReadPreview(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("必须指定课件文件。", "path");

            using (var file = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Read, false))
            {
                DocumentManifest manifest = ReadJson<DocumentManifest>(archive, "manifest.json", MaximumManifestBytes);
                if (manifest == null || manifest.SchemaVersion < 1 ||
                    manifest.SchemaVersion > BoardDocument.CurrentSchemaVersion)
                    throw new InvalidDataException("此课件版本暂不支持。");
                if (manifest.PageCount < 1 || manifest.PageCount > MaximumPageCount)
                    throw new InvalidDataException("课件页面数量无效。");

                BoardPage firstPage = ReadJson<BoardPage>(archive, GetPageEntryName(0), MaximumPageBytes);
                if (firstPage == null)
                    throw new InvalidDataException("课件首页数据无效。");

                if (manifest.Assets == null)
                    manifest.Assets = new List<AssetManifestItem>();
                if (manifest.Assets.Count > MaximumAssetCount)
                    throw new InvalidDataException("课件资源数量超出限制。");

                var assetManifestById = new Dictionary<string, AssetManifestItem>(StringComparer.Ordinal);
                for (int i = 0; i < manifest.Assets.Count; i++)
                {
                    AssetManifestItem item = manifest.Assets[i];
                    if (item == null || item.EntryIndex != i || string.IsNullOrWhiteSpace(item.Id) ||
                        string.IsNullOrWhiteSpace(item.FileName) || item.FileName.Length > 255 ||
                        assetManifestById.ContainsKey(item.Id))
                        throw new InvalidDataException("课件资源清单无效。");
                    assetManifestById.Add(item.Id, item);
                }

                var requiredAssetIds = new HashSet<string>(StringComparer.Ordinal);
                if (!string.IsNullOrWhiteSpace(firstPage.BackgroundAssetId))
                    requiredAssetIds.Add(firstPage.BackgroundAssetId);
                foreach (BoardElement element in firstPage.Elements ?? new List<BoardElement>())
                {
                    if (element != null) requiredAssetIds.UnionWith(element.ImageAssetIds);
                }

                var assets = new List<BoardAsset>();
                long totalAssetBytes = 0;
                foreach (string assetId in requiredAssetIds)
                {
                    AssetManifestItem item;
                    if (!assetManifestById.TryGetValue(assetId, out item))
                        throw new InvalidDataException("首页引用的图片资源不存在。");
                    if (item.ContentType != "image/png" && item.ContentType != "image/jpeg" &&
                        item.ContentType != "image/bmp" && item.ContentType != "image/gif")
                        throw new InvalidDataException("首页包含不支持的图片格式。");

                    byte[] data = ReadBytes(archive, GetAssetEntryName(item.EntryIndex), BoardAsset.MaximumContentLength);
                    totalAssetBytes += data.Length;
                    if (totalAssetBytes > MaximumPreviewAssetBytes)
                        throw new InvalidDataException("首页预览图片总大小超出限制。");
                    assets.Add(new BoardAsset
                    {
                        Id = item.Id,
                        FileName = item.FileName,
                        ContentType = item.ContentType,
                        Data = data
                    });
                }

                var previewDocument = new BoardDocument
                {
                    SchemaVersion = manifest.SchemaVersion,
                    Id = manifest.DocumentId,
                    Title = manifest.Title,
                    CanvasWidth = manifest.CanvasWidth,
                    CanvasHeight = manifest.CanvasHeight,
                    Pages = new List<BoardPage> { firstPage },
                    Assets = assets
                };
                previewDocument.Validate();

                return new BoardDocumentPreview
                {
                    CanvasWidth = previewDocument.CanvasWidth,
                    CanvasHeight = previewDocument.CanvasHeight,
                    PageCount = manifest.PageCount,
                    FirstPage = previewDocument.Pages[0],
                    Assets = previewDocument.Assets
                };
            }
        }

        private static string GetPageEntryName(int index)
        {
            return "pages/page-" + (index + 1).ToString("D4") + ".json";
        }

        private static string GetAssetEntryName(int index)
        {
            return "assets/asset-" + (index + 1).ToString("D4") + ".bin";
        }

        private static void WriteJson<T>(ZipArchive archive, string entryName, T value)
        {
            var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
            using (var stream = entry.Open())
                CreateSerializer(typeof(T)).WriteObject(stream, value);
        }

        private static void WriteBytes(ZipArchive archive, string entryName, byte[] data)
        {
            var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
            using (var stream = entry.Open())
                stream.Write(data, 0, data.Length);
        }

        private static byte[] ReadBytes(ZipArchive archive, string entryName, long maximumBytes)
        {
            var entry = archive.GetEntry(entryName);
            if (entry == null)
                throw new InvalidDataException("课件缺少必要资源：" + entryName);
            if (entry.Length < 1 || entry.Length > maximumBytes)
                throw new InvalidDataException("课件资源大小无效：" + entryName);

            int initialCapacity = (int)Math.Min(entry.Length, 65536);
            using (var input = entry.Open())
            using (var output = new MemoryStream(initialCapacity))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (output.Length + read > maximumBytes)
                        throw new InvalidDataException("课件资源解压后超出大小限制：" + entryName);
                    output.Write(buffer, 0, read);
                }
                return output.ToArray();
            }
        }

        private static T ReadJson<T>(ZipArchive archive, string entryName, long maximumBytes)
        {
            byte[] bytes = ReadBytes(archive, entryName, maximumBytes);
            using (var stream = new MemoryStream(bytes, false))
                return (T)CreateSerializer(typeof(T)).ReadObject(stream);
        }

        private static ZipArchiveEntry GetJsonEntry(ZipArchive archive, string entryName, long maximumBytes)
        {
            var entry = archive.GetEntry(entryName);
            if (entry == null)
                throw new InvalidDataException("课件缺少必要内容：" + entryName);
            if (entry.Length < 0 || entry.Length > maximumBytes)
                throw new InvalidDataException("课件内容超出允许大小：" + entryName);

            return entry;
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
            [DataMember(Order = 6)] public List<AssetManifestItem> Assets { get; set; }
            [DataMember(Order = 7, EmitDefaultValue = false)] public List<MediaManifestItem> Media { get; set; }
        }

        [DataContract]
        private sealed class MediaManifestItem
        {
            [DataMember(Order = 0)] public string Id { get; set; }
            [DataMember(Order = 1)] public string FileName { get; set; }
            [DataMember(Order = 2)] public string ContentType { get; set; }
            [DataMember(Order = 3)] public long Length { get; set; }
        }

        [DataContract]
        private sealed class AssetManifestItem
        {
            [DataMember(Order = 0)] public string Id { get; set; }
            [DataMember(Order = 1)] public string FileName { get; set; }
            [DataMember(Order = 2)] public string ContentType { get; set; }
            [DataMember(Order = 3)] public int EntryIndex { get; set; }
        }
    }
}
