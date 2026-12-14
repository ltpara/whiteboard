using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public sealed class BoardPoemPractice
    {
        public const int MaximumLines = 8;
        public const int MaximumDictationWords = 24;

        [DataMember(Order = 0)] public string Title { get; set; }
        [DataMember(Order = 1)] public string Author { get; set; }
        [DataMember(Order = 2)] public List<string> Lines { get; set; } = new List<string>();
        [DataMember(Order = 3)] public List<string> DictationWords { get; set; } = new List<string>();
        [DataMember(Order = 4)] public bool MaskVerses { get; set; }
        [DataMember(Order = 5, EmitDefaultValue = false)] public string GroupId { get; set; }

        public BoardPoemPractice Clone() => new BoardPoemPractice
        {
            Title = Title,
            Author = Author,
            Lines = Lines?.ToList(),
            DictationWords = DictationWords?.ToList(),
            MaskVerses = MaskVerses,
            GroupId = GroupId
        };

        public void Validate()
        {
            if (!Valid(Title, 32) || !Valid(Author, 20) || Lines == null || Lines.Count == 0 ||
                Lines.Count > MaximumLines || Lines.Any(line => !Valid(line, 32)))
                throw new InvalidOperationException("请填写不超过 32 字的标题、20 字的作者和 1 至 8 行诗词，每行最多 32 字。");
            if (DictationWords == null || DictationWords.Count > MaximumDictationWords ||
                DictationWords.Any(word => !Valid(word, 20)) ||
                DictationWords.Distinct(StringComparer.CurrentCulture).Count() != DictationWords.Count)
                throw new InvalidOperationException("听写词语需填写 24 个以内的不同词语，每个最多 20 字。");
            if (GroupId != null && (string.IsNullOrWhiteSpace(GroupId) || GroupId.Length > 128 ||
                GroupId.Any(char.IsControl)))
                throw new InvalidOperationException("诗词排版组合标识无效。");
        }

        private static bool Valid(string value, int maximumLength)
        {
            return !string.IsNullOrWhiteSpace(value) && value.Trim() == value && value.Length <= maximumLength &&
                !value.Any(char.IsControl);
        }

        public static List<string> ReadLines(string value)
        {
            return (value ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n')
                .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim()).ToList();
        }

        public static List<string> ReadDictationWords(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return new List<string>();
            var words = new List<string>();
            string[] entries = value.Replace('\r', '\n').Split(new[] { '/', '\n', '，', ',' },
                StringSplitOptions.RemoveEmptyEntries);
            foreach (string entry in entries)
            {
                string word = entry.Trim();
                if (!string.IsNullOrWhiteSpace(word)) words.Add(word);
            }
            return words;
        }
    }
}
