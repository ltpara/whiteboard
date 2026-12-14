using System;
using System.IO;
using System.Linq;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static void PoemPracticeValidatesAndRoundTrips()
        {
            var practice = new BoardPoemPractice
            {
                Title = "静夜思",
                Author = "李白",
                Lines = BoardPoemPractice.ReadLines("床前明月光。\r\n疑是地上霜。\r\n举头望明月。\r\n低头思故乡。"),
                DictationWords = BoardPoemPractice.ReadDictationWords("明月光 / 地上霜\n故乡"),
                MaskVerses = true
            };
            practice.Validate();
            Assert(practice.Lines.Count == 4 && practice.DictationWords.SequenceEqual(
                new[] { "明月光", "地上霜", "故乡" }),
                "Poem lines or dictation words were not parsed consistently.");

            BoardPoemPractice clone = practice.Clone();
            clone.Lines[0] = "新的诗句";
            clone.DictationWords[0] = "新词";
            Assert(practice.Lines[0] == "床前明月光。" && practice.DictationWords[0] == "明月光",
                "Cloning poem practice data shared mutable lists.");

            string path = NewTemporaryPath();
            try
            {
                BoardDocument document = BoardDocument.CreateNew("古诗词");
                document.Pages[0].PoemPractice = practice;
                document.Pages[0].Elements.Add(BoardElement.CreateText(40, 50));
                var store = new BoardDocumentStore();
                store.Save(path, document);
                using (BoardDocument reopened = store.Open(path))
                {
                    BoardPoemPractice restored = reopened.Pages[0].PoemPractice;
                    Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion && restored != null &&
                        restored.MaskVerses && restored.Title == practice.Title &&
                        restored.Lines.SequenceEqual(practice.Lines) &&
                        restored.DictationWords.SequenceEqual(practice.DictationWords),
                        "Poem, masking, and dictation settings did not survive saving and reopening.");
                }
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }

            AssertThrows<InvalidOperationException>(() => new BoardPoemPractice
            {
                Title = "标题", Author = "作者", Lines = Enumerable.Repeat("诗句", 9).ToList(),
                DictationWords = new System.Collections.Generic.List<string>()
            }.Validate(), "More than eight poem lines were accepted.");
        }
    }
}
