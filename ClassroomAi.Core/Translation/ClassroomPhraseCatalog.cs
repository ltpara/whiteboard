using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ClassroomAi.Core.Translation
{
    public sealed class ClassroomPhraseCatalog
    {
        private readonly Dictionary<PhraseKey, string> _phrases;

        private ClassroomPhraseCatalog(Dictionary<PhraseKey, string> phrases)
        {
            _phrases = phrases;
        }

        public static ClassroomPhraseCatalog Empty => new ClassroomPhraseCatalog(
            new Dictionary<PhraseKey, string>());

        public static ClassroomPhraseCatalog Load(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            PhraseFile phraseFile = JsonSerializer.Deserialize<PhraseFile>(stream, JsonOptions()) ?? new PhraseFile();
            if (phraseFile.SchemaVersion != 1)
                throw new InvalidDataException("The classroom phrase file uses an unsupported schema version.");

            var phrases = new Dictionary<PhraseKey, string>();
            foreach (PhraseEntry entry in phraseFile.Phrases ?? new List<PhraseEntry>())
            {
                if (entry == null || !string.Equals(entry.Approval, "approved", StringComparison.OrdinalIgnoreCase))
                    continue;

                TranslationDirection direction = ParseDirection(entry.Direction);
                string source = Normalize(entry.Source);
                string translation = (entry.Translation ?? string.Empty).Trim();
                if (source.Length == 0 || translation.Length == 0)
                    throw new InvalidDataException("Approved classroom phrases must include source and translation text.");

                var key = new PhraseKey(direction, source);
                if (phrases.ContainsKey(key))
                    throw new InvalidDataException("The classroom phrase file contains a duplicate source phrase.");
                phrases.Add(key, translation);
            }

            return new ClassroomPhraseCatalog(phrases);
        }

        public bool TryTranslate(string source, TranslationDirection direction, out string translation)
        {
            if (direction != TranslationDirection.ChineseToEnglish && direction != TranslationDirection.EnglishToChinese)
                throw new ArgumentOutOfRangeException(nameof(direction));
            if (_phrases.Count == 0)
            {
                translation = null;
                return false;
            }
            string prepared = direction == TranslationDirection.ChineseToEnglish
                ? TranslationTextCleaner.NormalizeSourceForDirection(source, direction)
                : source;
            return _phrases.TryGetValue(new PhraseKey(direction, Normalize(prepared)), out translation);
        }

        private static TranslationDirection ParseDirection(string direction)
        {
            if (string.Equals(direction, "ChineseToEnglish", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(direction, "zh-en", StringComparison.OrdinalIgnoreCase))
                return TranslationDirection.ChineseToEnglish;
            if (string.Equals(direction, "EnglishToChinese", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(direction, "en-zh", StringComparison.OrdinalIgnoreCase))
                return TranslationDirection.EnglishToChinese;
            throw new InvalidDataException("An approved classroom phrase has an unsupported direction.");
        }

        private static string Normalize(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            string safe = TranslationTextCleaner.SanitizeSurrogates(text);
            string normalized = safe.Normalize(NormalizationForm.FormKC).Trim();
            var builder = new StringBuilder(normalized.Length);
            bool pendingSpace = false;
            foreach (char character in normalized)
            {
                if (char.IsWhiteSpace(character))
                {
                    pendingSpace = builder.Length > 0;
                    continue;
                }

                if (pendingSpace) builder.Append(' ');
                pendingSpace = false;
                builder.Append(character);
            }

            while (builder.Length > 0 && (IsTerminalPunctuation(builder[builder.Length - 1]) || builder[builder.Length - 1] == ' '))
                builder.Length--;

            return builder.ToString().ToUpperInvariant();
        }

        private static bool IsTerminalPunctuation(char character)
        {
            return character == '.' || character == '?' || character == '!' ||
                character == '。' || character == '？' || character == '！';
        }

        private static JsonSerializerOptions JsonOptions()
        {
            return new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        }

        private sealed class PhraseFile
        {
            public int SchemaVersion { get; set; } = 1;
            public List<PhraseEntry> Phrases { get; set; } = new List<PhraseEntry>();
        }

        private sealed class PhraseEntry
        {
            public string Direction { get; set; }
            public string Source { get; set; }
            public string Translation { get; set; }
            public string Approval { get; set; }
        }

        private struct PhraseKey : IEquatable<PhraseKey>
        {
            private readonly TranslationDirection _direction;
            private readonly string _source;

            public PhraseKey(TranslationDirection direction, string source)
            {
                _direction = direction;
                _source = source;
            }

            public bool Equals(PhraseKey other)
            {
                return _direction == other._direction && string.Equals(_source, other._source, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                return obj is PhraseKey && Equals((PhraseKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked { return ((int)_direction * 397) ^ (_source == null ? 0 : StringComparer.Ordinal.GetHashCode(_source)); }
            }
        }
    }
}
