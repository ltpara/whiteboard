using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public sealed class BoardEnglishPractice
    {
        public const int MaximumWords = 24;

        [DataMember(Order = 0)] public string Title { get; set; } = "英语单词练习";
        [DataMember(Order = 1)] public List<BoardEnglishWord> Words { get; set; } = new List<BoardEnglishWord>();
        [DataMember(Order = 2, EmitDefaultValue = false)] public string GroupId { get; set; }

        public BoardEnglishPractice Clone() => new BoardEnglishPractice
        {
            Title = Title,
            Words = Words?.Select(word => word?.Clone()).ToList(),
            GroupId = GroupId
        };

        public void Validate()
        {
            if (!ValidText(Title, 32) || Words == null || Words.Count == 0 || Words.Count > MaximumWords ||
                Words.Any(word => word == null))
                throw new InvalidOperationException("请填写标题和 1 至 24 个英语单词。");

            foreach (BoardEnglishWord word in Words)
                word.Validate();
            if (Words.Select(word => word.Word).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Words.Count)
                throw new InvalidOperationException("练习中不能重复添加同一个英语单词。");
            if (GroupId != null && (string.IsNullOrWhiteSpace(GroupId) || GroupId.Length > 128 ||
                GroupId.Any(char.IsControl)))
                throw new InvalidOperationException("英语词卡组合标识无效。");
        }

        internal static bool ValidText(string value, int maximumLength)
        {
            return !string.IsNullOrWhiteSpace(value) && value.Trim() == value && value.Length <= maximumLength &&
                !value.Any(char.IsControl);
        }
    }

    [DataContract]
    public sealed class BoardEnglishWord
    {
        [DataMember(Order = 0)] public string Word { get; set; }
        [DataMember(Order = 1)] public string Phonetic { get; set; }
        [DataMember(Order = 2)] public string Translation { get; set; }
        [DataMember(Order = 3, EmitDefaultValue = false)] public string Definition { get; set; }

        public BoardEnglishWord Clone() => new BoardEnglishWord
        {
            Word = Word,
            Phonetic = Phonetic,
            Translation = Translation,
            Definition = Definition
        };

        public void Validate()
        {
            if (!BoardEnglishPractice.ValidText(Word, 48) ||
                Word.Any(character => !IsWordCharacter(character)) ||
                !Word.Any(char.IsLetter) ||
                !BoardEnglishPractice.ValidText(Phonetic, 100) ||
                !BoardEnglishPractice.ValidText(Translation, 600) ||
                (Definition != null && (Definition.Length > 600 || Definition.Any(char.IsControl))))
                throw new InvalidOperationException("英语词条需包含有效单词、国际音标和不超过 600 字的中文释义。");
        }

        private static bool IsWordCharacter(char character) =>
            character >= 'A' && character <= 'Z' || character >= 'a' && character <= 'z' ||
            character == '\'' || character == '-' || character == ' ';
    }
}
