using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static byte[] ReadMedia(BoardMedia item)
        {
            using (var output = new MemoryStream())
            {
                item.CopyTo(output);
                return output.ToArray();
            }
        }

        private static void EmbeddedMediaSurvivesSaveAndRecovery()
        {
            string folder = NewTemporaryPath() + "-media";
            Directory.CreateDirectory(folder);
            string original = Path.Combine(folder, "课件.wboard");
            string sound = Path.Combine(folder, "听力.wav");
            string duplicate = Path.Combine(folder, "重命名.WAV");
            string video = Path.Combine(folder, "实验.mp4");
            string legacyVideo = Path.Combine(folder, "老格式.wmv");
            string mp3 = Path.Combine(folder, "单词.mp3");
            string saved = Path.Combine(folder, "另存.wboard");
            byte[] sample = new byte[180000];
            new Random(10).NextBytes(sample);
            var store = new BoardDocumentStore();
            try
            {
                File.WriteAllBytes(sound, sample);
                File.Copy(sound, duplicate);
                File.WriteAllBytes(video, new byte[] { 2, 3, 4 });
                File.WriteAllBytes(legacyVideo, new byte[] { 5, 6, 7 });
                File.WriteAllBytes(mp3, new byte[] { 10, 40 });
                string id;
                using (var doc = BoardDocument.CreateNew())
                {
                    var wav = doc.Media.Import(sound);
                    id = wav.Id;
                    Assert(doc.Media.Import(duplicate) == wav, "Renamed media was imported twice.");
                    Assert(doc.Media.Import(video).ContentType == "video/mp4" && doc.Media.Import(legacyVideo).ContentType == "video/x-ms-wmv" &&
                        doc.Media.Import(mp3).ContentType == "audio/mpeg" && doc.Media.Items.Count == 4 &&
                        doc.Media.TotalBytes == sample.Length + 8, "Media accounting or content types failed.");
                    File.Delete(sound);
                    File.Delete(duplicate);
                    File.Delete(mp3);
                    File.Delete(video);
                    File.Delete(legacyVideo);
                    doc.Media.Remove(id);
                    doc.Media.Restore(wav);
                    Assert(ReadMedia(wav).SequenceEqual(sample), "Moving original media invalidated an import.");
                    store.Save(original, doc);
                }
                using (var file = File.OpenRead(original))
                using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
                {
                    Assert(zip.Entries.Count(e => e.FullName.StartsWith("media/")) == 4, "Package did not deduplicate media.");
                    using (var reader = new StreamReader(zip.GetEntry("manifest.json").Open()))
                        Assert(!reader.ReadToEnd().Contains(Path.GetFileName(folder)), "Package retained a local media path.");
                }
                using (var opened = store.Open(original))
                {
                    Assert(opened.Media.Find(id).FileName == "听力.wav" && opened.Media.Find(id).Length == sample.Length &&
                        opened.Media.Find(id).ContentType == "audio/wav", "Media metadata did not survive reopening.");
                    store.SaveFromEditor(original, opened);
                    store.SaveFromEditor(original, opened);
                    File.Move(original, Path.Combine(folder, "移动后.wboard"));
                    using (var snapshot = opened.Media.Snapshot())
                    {
                        Parallel.Invoke(() => store.SaveFromEditor(saved, opened),
                            () => Assert(ReadMedia(snapshot.Find(id)).SequenceEqual(sample), "Snapshot read raced with save."));
                    }
                    using (var recovery = new RecoveryStore(folder))
                    {
                        recovery.Save(opened);
                        using (var draft = recovery.Open())
                        {
                            recovery.Save(draft);
                            recovery.Delete();
                            Assert(ReadMedia(draft.Media.Find(id)).SequenceEqual(sample), "Recovery replacement lost the open media.");
                        }
                    }
                }
                var files = new CoursewareFileManager();
                string copy = files.Rename(files.Duplicate(saved), "课堂副本");
                using (var reopened = store.Open(copy))
                    Assert(ReadMedia(reopened.Media.Find(id)).SequenceEqual(sample), "Rename or duplication lost media.");
            }
            finally { Directory.Delete(folder, true); }
        }

        private static void MediaLimitsAndLazyIntegrityChecks()
        {
            string path = NewTemporaryPath(), media = path + ".mp3", destination = NewTemporaryPath();
            var store = new BoardDocumentStore();
            try
            {
                using (var doc = BoardDocument.CreateNew())
                {
                    using (var huge = File.Create(media)) huge.SetLength(DocumentCapacity.MaximumMediaFileBytes + 1);
                    AssertThrows<InvalidDataException>(() => doc.Media.Import(media), "Oversized file accepted.");
                    File.WriteAllBytes(media, Array.Empty<byte>());
                    AssertThrows<InvalidDataException>(() => doc.Media.Import(media), "Empty file accepted.");
                    AssertThrows<InvalidDataException>(() => doc.Media.Import(path), "Unsupported extension accepted.");
                    File.WriteAllBytes(media, Encoding.ASCII.GetBytes("source"));
                    doc.Media.Import(media);
                    store.Save(path, doc);
                    store.Save(destination, BoardDocument.CreateNew("不得覆盖"));
                }
                byte[] original = File.ReadAllBytes(destination);
                using (var file = File.Open(path, FileMode.Open, FileAccess.ReadWrite))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Update))
                {
                    var entry = archive.Entries.Single(e => e.FullName.StartsWith("media/"));
                    string name = entry.FullName;
                    entry.Delete();
                    WriteEntry(archive, name, "broken");
                }
                Assert(store.ReadPreview(path).PageCount == 1, "Damaged media broke thumbnail reads.");
                using (var doc = store.Open(path))
                {
                    Assert(doc.Pages.Count == 1 && DocumentCapacity.GetError(doc) == null, "Opening or editing read media eagerly.");
                    AssertThrows<InvalidDataException>(() => ReadMedia(doc.Media.Items.Single()), "Failed to detect damaged media.");
                    AssertThrows<InvalidDataException>(() => store.Save(destination, doc), "Copied corrupt media.");
                    Assert(original.SequenceEqual(File.ReadAllBytes(destination)) && !File.Exists(destination + ".tmp"),
                        "Failed media copy damaged the previous save.");
                }
                using (var file = File.Create(path))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    string entries = string.Join(",", Enumerable.Range(0, 3).Select(index =>
                        "{\"Id\":\"" + index.ToString("x64") + "\",\"FileName\":\"test.mp4\",\"ContentType\":\"video/mp4\",\"Length\":536870912}"));
                    WriteEntry(archive, "manifest.json", "{\"SchemaVersion\":14,\"DocumentId\":\"test\",\"Title\":\"test\",\"CanvasWidth\":960," +
                        "\"CanvasHeight\":540,\"PageCount\":1,\"Media\":[" + entries + "]}");
                    WriteEntry(archive, "pages/page-0001.json", "{\"Id\":\"page1\",\"Title\":\"page\",\"Elements\":[]}");
                }
                AssertThrows<InvalidDataException>(() => store.Open(path), "Aggregate media budget was not checked.");
            }
            finally { DeleteIfExists(path); DeleteIfExists(media); DeleteIfExists(destination); }
        }
    }
}
