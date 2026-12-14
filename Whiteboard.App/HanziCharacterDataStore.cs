using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Whiteboard.App
{
    [DataContract]
    internal sealed class HanziCharacterData
    {
        [DataMember(Name = "character")] public string Character { get; set; }
        [DataMember(Name = "pinyin")] public List<string> Pinyin { get; set; }
        [DataMember(Name = "radical")] public string Radical { get; set; }
        [DataMember(Name = "strokes")] public List<string> Strokes { get; set; }
        [DataMember(Name = "medians")] public List<List<double[]>> Medians { get; set; }
    }

    internal static class HanziCharacterDataStore
    {
        private const string ArchiveResourceName = "Whiteboard.App.Data.HanziCharacterSources.zip";
        private static readonly Lazy<Dictionary<string, HanziCharacterData>> CharacterData =
            new Lazy<Dictionary<string, HanziCharacterData>>(LoadCharacterData, true);

        public static int CharacterCount => CharacterData.Value.Values.Count(record => record.Strokes?.Count > 0);

        public static HanziCharacterData Find(string character)
        {
            if (string.IsNullOrWhiteSpace(character)) return null;
            HanziCharacterData data;
            return CharacterData.Value.TryGetValue(character, out data) ? data : null;
        }

        private static Dictionary<string, HanziCharacterData> LoadCharacterData()
        {
            var characters = new Dictionary<string, HanziCharacterData>(StringComparer.Ordinal);
            using (Stream resource = typeof(HanziCharacterDataStore).Assembly
                .GetManifestResourceStream(ArchiveResourceName))
            {
                if (resource == null)
                    throw new InvalidOperationException("离线汉字数据包未随应用安装。");

                using (var archive = new ZipArchive(resource, ZipArchiveMode.Read, false))
                {
                    ReadRecords(archive.GetEntry("dictionary.txt"), record =>
                    {
                        if (string.IsNullOrWhiteSpace(record.Character)) return;
                        characters[record.Character] = record;
                    });
                    ReadRecords(archive.GetEntry("graphics.txt"), graphic =>
                    {
                        HanziCharacterData record;
                        if (string.IsNullOrWhiteSpace(graphic.Character) ||
                            !characters.TryGetValue(graphic.Character, out record)) return;
                        record.Strokes = graphic.Strokes;
                        record.Medians = graphic.Medians;
                    });
                }
            }

            return characters;
        }

        private static void ReadRecords(ZipArchiveEntry entry, Action<HanziCharacterData> receive)
        {
            if (entry == null) throw new InvalidOperationException("离线汉字数据包缺少必要文件。");
            var serializer = new DataContractJsonSerializer(typeof(HanziCharacterData));
            using (Stream stream = entry.Open())
            using (var reader = new StreamReader(stream, new UTF8Encoding(false), true, 65536))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    using (var json = new MemoryStream(Encoding.UTF8.GetBytes(line)))
                        receive((HanziCharacterData)serializer.ReadObject(json));
                }
            }
        }
    }
}
