using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    [DataContract]
    internal sealed class EnglishDictionaryEntry
    {
        [DataMember(Order = 0)] public string Word { get; set; }
        [DataMember(Order = 1)] public string Phonetic { get; set; }
        [DataMember(Order = 2)] public string Definition { get; set; }
        [DataMember(Order = 3)] public string Translation { get; set; }

        public BoardEnglishWord ToPracticeWord() => new BoardEnglishWord
        {
            Word = Word,
            Phonetic = Phonetic,
            Definition = Definition,
            Translation = Translation
        };
    }

    internal static class EnglishDictionaryStore
    {
        private const string ResourceName = "Whiteboard.App.Data.EnglishDictionarySources.zip";
        private static readonly Lazy<List<EnglishDictionaryEntry>> Entries =
            new Lazy<List<EnglishDictionaryEntry>>(LoadEntries, true);
        private static readonly Lazy<Dictionary<string, EnglishDictionaryEntry>> ByWord =
            new Lazy<Dictionary<string, EnglishDictionaryEntry>>(() => Entries.Value.ToDictionary(
                entry => entry.Word, StringComparer.OrdinalIgnoreCase), true);

        public static int EntryCount => Entries.Value.Count;

        public static bool IsValidQuery(string value)
        {
            string text = (value ?? string.Empty).Trim();
            return text.Length > 0 && text.Length <= 48 && text.All(character =>
                character >= 'A' && character <= 'Z' || character >= 'a' && character <= 'z' ||
                character == '\'' || character == '-');
        }

        public static List<BoardEnglishWord> Search(string query, int maximumResults = 60)
        {
            string text = (query ?? string.Empty).Trim();
            if (!IsValidQuery(text) || maximumResults < 1 || maximumResults > 200)
                return new List<BoardEnglishWord>();

            if (ByWord.Value.TryGetValue(text, out EnglishDictionaryEntry exact))
                return new List<BoardEnglishWord> { exact.ToPracticeWord() };

            IEnumerable<EnglishDictionaryEntry> prefixMatches = Entries.Value.Where(entry =>
                entry.Word.StartsWith(text, StringComparison.OrdinalIgnoreCase));
            List<BoardEnglishWord> results = prefixMatches.Take(maximumResults)
                .Select(entry => entry.ToPracticeWord()).ToList();
            if (results.Count > 0) return results;

            return Entries.Value.Where(entry => entry.Word.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                .Take(maximumResults).Select(entry => entry.ToPracticeWord()).ToList();
        }

        private static List<EnglishDictionaryEntry> LoadEntries()
        {
            using (Stream resource = typeof(EnglishDictionaryStore).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (resource == null) throw new InvalidOperationException("英语离线词典资源缺失。");
                using (var archive = new ZipArchive(resource, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry dictionary = archive.GetEntry("dictionary.json");
                    if (dictionary == null) throw new InvalidOperationException("英语离线词典数据文件缺失。");
                    using (Stream stream = dictionary.Open())
                    {
                        var serializer = new DataContractJsonSerializer(typeof(List<EnglishDictionaryEntry>),
                            new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 1000000 });
                        var entries = (List<EnglishDictionaryEntry>)serializer.ReadObject(stream);
                        if (entries == null || entries.Count == 0 || entries.Any(entry =>
                            entry == null || string.IsNullOrWhiteSpace(entry.Word) ||
                            string.IsNullOrWhiteSpace(entry.Phonetic) || string.IsNullOrWhiteSpace(entry.Translation)))
                            throw new SerializationException("英语离线词典数据不完整。");
                        return entries;
                    }
                }
            }
        }

    }
}
