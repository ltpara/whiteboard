using System;
using System.IO;
using System.Linq;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static void EnglishPracticeValidatesAndRoundTrips()
        {
            var practice = new BoardEnglishPractice
            {
                Title = "动物与日常词汇",
                Words = new System.Collections.Generic.List<BoardEnglishWord>
                {
                    new BoardEnglishWord
                    {
                        Word = "apple", Phonetic = "ˈæp.əl", Translation = "苹果",
                        Definition = "the round fruit of a tree"
                    },
                    new BoardEnglishWord
                    {
                        Word = "teacher", Phonetic = "ˈtiː.tʃər", Translation = "教师"
                    }
                },
                GroupId = "english-practice-group"
            };
            practice.Validate();

            BoardEnglishPractice clone = practice.Clone();
            clone.Words[0].Translation = "新释义";
            clone.Words.RemoveAt(1);
            Assert(practice.Words.Count == 2 && practice.Words[0].Translation == "苹果",
                "Cloning English practice data shared mutable word entries.");

            string path = NewTemporaryPath();
            try
            {
                BoardDocument document = BoardDocument.CreateNew("英语单词课件");
                document.Pages[0].EnglishPractice = practice;
                document.Pages[0].Elements.Add(BoardElement.CreateText(30, 40));
                var store = new BoardDocumentStore();
                store.Save(path, document);
                using (BoardDocument reopened = store.Open(path))
                {
                    BoardEnglishPractice restored = reopened.Pages[0].EnglishPractice;
                    Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion && restored != null && restored.Title == practice.Title &&
                        restored.GroupId == practice.GroupId && restored.Words.Count == 2 &&
                        restored.Words[0].Word == "apple" && restored.Words[0].Phonetic == "ˈæp.əl" &&
                        restored.Words[0].Translation == "苹果" && restored.Words[0].Definition == "the round fruit of a tree" &&
                        restored.Words[1].Word == "teacher",
                        "English dictionary, phonetics, or practice words did not survive saving and reopening.");
                }
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }

            AssertThrows<InvalidOperationException>(() => new BoardEnglishPractice
            {
                Words = new System.Collections.Generic.List<BoardEnglishWord>
                {
                    new BoardEnglishWord { Word = "apple", Phonetic = "æ", Translation = "苹果" },
                    new BoardEnglishWord { Word = "APPLE", Phonetic = "ˈæp.əl", Translation = "苹果" }
                }
            }.Validate(), "Case-insensitive duplicate English words were accepted.");
            AssertThrows<InvalidOperationException>(() => new BoardEnglishPractice
            {
                Words = Enumerable.Range(0, BoardEnglishPractice.MaximumWords + 1)
                    .Select(index => new BoardEnglishWord
                    {
                        Word = "word" + (char)('a' + index), Phonetic = "wɜːrd", Translation = "单词"
                    }).ToList()
            }.Validate(), "More than 24 English practice words were accepted.");
            var maximumPractice = new BoardEnglishPractice
            {
                Words = Enumerable.Range(0, BoardEnglishPractice.MaximumWords)
                    .Select(index => new BoardEnglishWord
                    {
                        Word = "word" + (char)('a' + index), Phonetic = "wɜːrd", Translation = "单词"
                    }).ToList()
            };
            maximumPractice.Validate();

            BoardDocument older = BoardDocument.CreateNew("旧课件");
            older.SchemaVersion = 24;
            older.Validate();
            Assert(older.SchemaVersion == BoardDocument.CurrentSchemaVersion && older.Pages[0].EnglishPractice == null,
                "A schema 24 courseware page did not migrate with empty English practice settings.");
        }
    }
}
