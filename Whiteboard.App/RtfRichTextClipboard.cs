using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class RtfRichTextClipboard
    {
        public static string Serialize(BoardRichText text)
        {
            if (text == null) return null;
            text.Validate();

            var element = BoardElement.CreateText(0, 0);
            element.RichText = text.Clone();
            element.Content = text.PlainText;
            FlowDocument document = RichTextAdapter.CreateDocument(element);
            var range = new TextRange(document.ContentStart, document.ContentEnd);
            using (var stream = new MemoryStream())
            {
                try
                {
                    range.Save(stream, DataFormats.Rtf);
                }
                catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException ||
                    exception is IOException)
                {
                    return null;
                }

                return stream.Length <= RichTextClipboard.MaximumBytes ? Encoding.UTF8.GetString(stream.ToArray()) : null;
            }
        }
    }
}
