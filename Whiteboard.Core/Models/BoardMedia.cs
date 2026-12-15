using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public sealed class MediaSettings
    {
        [DataMember(Order = 0)] public int StartMs { get; set; }
        [DataMember(Order = 1)] public int EndMs { get; set; }
        [DataMember(Order = 2)] public bool Loop { get; set; }
        [DataMember(Order = 3)] public bool AutoPlay { get; set; }
        [DataMember(Order = 4)] public bool AcrossPages { get; set; }

        [DataMember(Order = 5, EmitDefaultValue = false)] public string CoverAssetId { get; set; }
        [DataMember(Order = 6)] public double Speed { get; set; } = 1;
        [DataMember(Order = 7, EmitDefaultValue = false)] public bool KeepVideoInk { get; set; }

        [OnDeserializing]
        private void SetDefaults(StreamingContext context) => Speed = 1;

        public MediaSettings Clone() => (MediaSettings)MemberwiseClone();
        public void Validate()
        {
            if (Speed != .5 && Speed != .75 && Speed != 1 && Speed != 1.25 && Speed != 1.5 && Speed != 2)
                throw new InvalidOperationException("请选择有效的播放倍速。");
            if (StartMs < 0 || EndMs < 0 || EndMs > 0 && EndMs <= StartMs)
                throw new InvalidOperationException("起点不能小于零，终点须晚于起点。留空可播放至结尾。");
        }
    }

    // Only metadata lives in the manifest. Imports and open packages own their backing streams.
    public sealed class BoardMedia
    {
        public string Id { get; }
        public string FileName { get; }
        public string ContentType { get; }
        public long Length { get; }
        private readonly Action<Stream> _copy;

        internal BoardMedia(string id, string name, string type, long length, Action<Stream> copy)
        {
            if (id == null || id.Length != 64 || id.Any(c => !(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) ||
                string.IsNullOrWhiteSpace(name) || name.Length > 255 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                length < 1 || length > DocumentCapacity.MaximumMediaFileBytes || type != TypeFor(name))
                throw new InvalidDataException("课件中的媒体信息无效。");
            Id = id;
            FileName = name;
            ContentType = type;
            Length = length;
            _copy = copy;
        }

        internal static string TypeFor(string name)
        {
            switch (Path.GetExtension(name).ToLowerInvariant())
            {
                case ".mp3": return "audio/mpeg";
                case ".wav": return "audio/wav";
                case ".mp4": return "video/mp4";
                case ".wmv": return "video/x-ms-wmv";
                case ".txt": return "text/plain";
                case ".pdf": return "application/pdf";
                case ".docx": return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
                case ".xlsx": return "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                case ".pptx": return "application/vnd.openxmlformats-officedocument.presentationml.presentation";
                default: throw new InvalidDataException("不支持此媒体或附件类型。");
            }
        }

        public static bool IsAttachmentName(string name)
        {
            switch (Path.GetExtension(name)?.ToLowerInvariant())
            {
                case ".txt": case ".pdf": case ".docx": case ".xlsx": case ".pptx": return true;
                default: return false;
            }
        }

        public void CopyTo(Stream destination)
        {
            if (destination == null || !destination.CanWrite) throw new ArgumentException("需要可写的媒体目标。");
            _copy(destination);
        }

        internal static string Transfer(Stream input, Stream output, long length, string expectedId = null)
        {
            using (var sha = SHA256.Create())
            {
                var buffer = new byte[81920];
                long written = 0;
                int count;
                while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                {
                    written += count;
                    if (written > length) throw new InvalidDataException("媒体数据超过声明大小。");
                    sha.TransformBlock(buffer, 0, count, buffer, 0);
                    output.Write(buffer, 0, count);
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                string id = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                if (written != length || expectedId != null && id != expectedId)
                    throw new InvalidDataException("媒体内容损坏或不完整。");
                return id;
            }
        }
    }

    public sealed class MediaLibrary : IDisposable
    {
        private readonly Dictionary<string, BoardMedia> _items = new Dictionary<string, BoardMedia>();
        private readonly List<IDisposable> _sources = new List<IDisposable>();
        private bool _disposed;
        public IReadOnlyCollection<BoardMedia> Items => _items.Values;
        public long TotalBytes => _items.Values.Sum(m => m.Length);
        public BoardMedia Find(string id) => id != null && _items.TryGetValue(id, out var item) ? item : null;

        public BoardMedia Import(string path)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(MediaLibrary));
            string name = Path.GetFileName(path);
            string type = BoardMedia.TypeFor(name);
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                return Import(name, input, input.Length);
            }
        }

        internal BoardMedia Import(string name, Stream input, long length)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(MediaLibrary));
            if (input == null || !input.CanRead) throw new ArgumentException("需要可读的媒体源。", nameof(input));
            name = Path.GetFileName(name);
            string type = BoardMedia.TypeFor(name);
            if (length < 1 || length > DocumentCapacity.MaximumMediaFileBytes)
                throw new InvalidDataException("媒体文件不能为空，单个文件最多 512 MiB。");

            string temporary = Path.Combine(Path.GetTempPath(), "Whiteboard-Import-" + Guid.NewGuid().ToString("N") + ".tmp");
            var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920,
                FileOptions.DeleteOnClose | FileOptions.SequentialScan);
            try
            {
                string id = BoardMedia.Transfer(input, file, length);
                if (_items.TryGetValue(id, out BoardMedia existing))
                {
                    if (existing.ContentType != type) throw new InvalidDataException("相同媒体内容的扩展名不一致。");
                    return existing;
                }
                var backing = file;
                var item = new BoardMedia(id, name, type, length, output =>
                {
                    lock (backing)
                    {
                        backing.Position = 0;
                        BoardMedia.Transfer(backing, output, length, id);
                    }
                });
                Add(item);
                Own(backing);
                file = null;
                return item;
            }
            finally { file?.Dispose(); }
        }

        internal void Own(IDisposable source) => _sources.Add(source);

        internal void Add(BoardMedia item)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(MediaLibrary));
            if (Items.Count >= DocumentCapacity.MaximumMediaFiles || TotalBytes + item.Length > DocumentCapacity.MaximumMediaBytes)
                throw new InvalidDataException("课件媒体最多 128 个，总大小最多 1 GiB。");
            if (_items.ContainsKey(item.Id)) throw new InvalidDataException("课件中存在重复的媒体标识。");
            _items.Add(item.Id, item);
        }

        // History can detach an item while keeping its backing source for redo.
        public bool Remove(string id) => _items.Remove(id);
        public void Restore(BoardMedia item) => Add(item);

        // The editor waits for background saves before closing the owning document.
        public MediaLibrary Snapshot()
        {
            var snapshot = new MediaLibrary();
            foreach (var item in Items) snapshot.Add(item);
            return snapshot;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var source in _sources) source.Dispose();
            _sources.Clear();
        }
    }
}
