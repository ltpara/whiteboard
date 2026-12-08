using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class RichTextClipboard
    {
        internal const string Format = "Whiteboard.RichText.v1";
        internal const int MaximumBytes = 1024 * 1024;

        public static string Serialize(BoardRichText text)
        {
            text.Validate();
            using (var stream = new MemoryStream())
            {
                Serializer().WriteObject(stream, text);
                return stream.Length <= MaximumBytes ? Encoding.UTF8.GetString(stream.ToArray()) : null;
            }
        }

        public static BoardRichText Deserialize(string value)
        {
            if (string.IsNullOrEmpty(value) || Encoding.UTF8.GetByteCount(value) > MaximumBytes) return null;
            try
            {
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(value)))
                {
                    var text = (BoardRichText)Serializer().ReadObject(stream);
                    text?.Validate();
                    return text;
                }
            }
            catch (Exception exception) when (exception is SerializationException || exception is InvalidOperationException ||
                exception is System.Xml.XmlException || exception is ArgumentException) { return null; }
        }

        private static DataContractJsonSerializer Serializer() => new DataContractJsonSerializer(typeof(BoardRichText),
            new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 200000 });

        public static BoardRichText Slice(BoardRichText source, int start, int end)
        {
            var result = new BoardRichText();
            int offset = 0;
            foreach (BoardTextParagraph paragraph in source.Paragraphs)
            {
                int length = paragraph.Runs.Sum(r => r.Text.Length);
                if (start <= offset + length && end >= offset)
                {
                    BoardTextParagraph copy = paragraph.Clone();
                    copy.Runs.Clear();
                    int runOffset = offset;
                    foreach (BoardTextRun run in paragraph.Runs)
                    {
                        int first = Math.Max(0, start - runOffset);
                        int last = Math.Min(run.Text.Length, end - runOffset);
                        if (last > first)
                        {
                            BoardTextRun part = run.Clone();
                            part.Text = run.Text.Substring(first, last - first);
                            copy.Runs.Add(part);
                        }
                        runOffset += run.Text.Length;
                    }
                    if (copy.Runs.Count == 0)
                    {
                        BoardTextRun empty = paragraph.Runs[0].Clone();
                        empty.Text = string.Empty;
                        copy.Runs.Add(empty);
                    }
                    result.Paragraphs.Add(copy);
                }
                offset += length + 1;
                if (offset > end) break;
            }
            return result;
        }

        public static BoardRichText Replace(BoardRichText source, int start, int end, BoardRichText replacement)
        {
            BoardRichText prefix = Slice(source, 0, start);
            BoardRichText suffix = Slice(source, end, source.PlainText.Length);
            BoardRichText inserted = replacement.Clone();
            BoardTextParagraph first = inserted.Paragraphs[0];
            BoardTextParagraph previous = prefix.Paragraphs.Last();
            if (previous.Runs.Any(r => r.Text.Length > 0))
            {
                previous.Runs.AddRange(first.Runs);
            }
            else prefix.Paragraphs[prefix.Paragraphs.Count - 1] = first;
            prefix.Paragraphs.AddRange(inserted.Paragraphs.Skip(1));
            prefix.Paragraphs.Last().Runs.AddRange(suffix.Paragraphs[0].Runs);
            prefix.Paragraphs.AddRange(suffix.Paragraphs.Skip(1));
            foreach (BoardTextParagraph paragraph in prefix.Paragraphs)
            {
                var merged = new List<BoardTextRun>();
                foreach (BoardTextRun run in paragraph.Runs)
                {
                    if (run.Text.Length == 0) continue;
                    if (merged.Count > 0 && merged[merged.Count - 1].SameStyle(run)) merged[merged.Count - 1].Text += run.Text;
                    else merged.Add(run);
                }
                if (merged.Count > 0) paragraph.Runs = merged;
            }
            prefix.Validate();
            return prefix;
        }
    }
}
