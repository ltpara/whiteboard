using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Wpf;

namespace TeachingBoard.Host
{
    /// <summary>
    /// Self-contained offline English dictionary provider for TeachingBoard.Host.
    /// Reads the embedded EnglishDictionarySources.zip with zero Whiteboard.* dependency.
    /// </summary>
    internal sealed class StandaloneDictionaryProvider : ITutorDictionaryProvider
    {
        private const string ResourceName = "TeachingBoard.Host.Data.EnglishDictionarySources.zip";

        [DataContract]
        private sealed class RawEntry
        {
            [DataMember(Order = 0)] public string Word { get; set; }
            [DataMember(Order = 1)] public string Phonetic { get; set; }
            [DataMember(Order = 2)] public string Definition { get; set; }
            [DataMember(Order = 3)] public string Translation { get; set; }
        }

        private static readonly Lazy<Dictionary<string, RawEntry>> ByWord =
            new Lazy<Dictionary<string, RawEntry>>(LoadByWord, true);

        public TutorDictionaryEntry LookupWord(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return null;
            string key = word.Trim();
            if (!ByWord.Value.TryGetValue(key, out RawEntry entry))
            {
                // Simple stem fallback (plural / past / -ing)
                string lower = key.ToLowerInvariant();
                if (lower.EndsWith("s") && lower.Length > 2 && ByWord.Value.TryGetValue(lower.Substring(0, lower.Length - 1), out entry))
                { }
                else if (lower.EndsWith("es") && lower.Length > 3 && ByWord.Value.TryGetValue(lower.Substring(0, lower.Length - 2), out entry))
                { }
                else if (lower.EndsWith("ed") && lower.Length > 3 && ByWord.Value.TryGetValue(lower.Substring(0, lower.Length - 2), out entry))
                { }
                else if (lower.EndsWith("ing") && lower.Length > 4 && ByWord.Value.TryGetValue(lower.Substring(0, lower.Length - 3), out entry))
                { }
                else
                {
                    return null;
                }
            }

            return new TutorDictionaryEntry
            {
                Word = entry.Word,
                Phonetic = entry.Phonetic,
                Definition = entry.Definition,
                Translation = entry.Translation
            };
        }

        public void AppendOfflineSpellingCorrections(string sourceText, List<GrammarCorrection> targetCorrections)
        {
            // Local tutor & grammar service already provide full grammar/spelling feedback.
        }

        public static string TryGetNormalizedIpa(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return null;
            return ByWord.Value.TryGetValue(word.Trim(), out RawEntry entry) ? entry.Phonetic : null;
        }

        private static Dictionary<string, RawEntry> LoadByWord()
        {
            var dict = new Dictionary<string, RawEntry>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (Stream res = typeof(StandaloneDictionaryProvider).Assembly.GetManifestResourceStream(ResourceName))
                {
                    if (res == null) return dict;
                    using (var archive = new ZipArchive(res, ZipArchiveMode.Read))
                    {
                        ZipArchiveEntry entry = archive.GetEntry("dictionary.json");
                        if (entry == null) return dict;
                        using (Stream stream = entry.Open())
                        {
                            var serializer = new DataContractJsonSerializer(
                                typeof(List<RawEntry>),
                                new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 1000000 });
                            var list = serializer.ReadObject(stream) as List<RawEntry>;
                            if (list == null) return dict;
                            foreach (RawEntry item in list)
                            {
                                if (item == null || string.IsNullOrWhiteSpace(item.Word)) continue;
                                item.Phonetic = NormalizePhoneticToIpa(item.Phonetic);
                                if (!dict.ContainsKey(item.Word))
                                    dict[item.Word] = item;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return dict;
        }

        private static string NormalizePhoneticToIpa(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = raw.Trim().Trim('/', '[', ']');
            if (s.Length == 0) return string.Empty;
            return s
                .Replace('\u04D9', 'ə')
                .Replace('\u0454', 'ɛ')
                .Replace('\u03B5', 'ɛ')
                .Replace('\u02CA', 'ˈ')
                .Replace('\'', 'ˈ')
                .Replace(',', 'ˌ')
                .Replace(':', 'ː')
                .Replace('（', '(')
                .Replace('）', ')')
                .Replace('g', 'ɡ')
                .Replace("əu", "əʊ")
                .Replace("ei", "eɪ")
                .Replace("ai", "aɪ")
                .Replace("au", "aʊ")
                .Replace("ɔi", "ɔɪ")
                .Replace("ɒː", "ɔː")
                .Trim();
        }
    }
}
