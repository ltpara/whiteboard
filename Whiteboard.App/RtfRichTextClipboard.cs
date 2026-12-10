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
        public static MemoryStream CreateInputStream(object data)
        {
            string text = data as string;
            if (text != null)
            {
                if (Encoding.UTF8.GetByteCount(text) > RichTextClipboard.MaximumBytes) return null;
                return new MemoryStream(Encoding.UTF8.GetBytes(text), false);
            }

            byte[] bytes = data as byte[];
            if (bytes != null)
            {
                if (bytes.Length > RichTextClipboard.MaximumBytes) return null;
                return new MemoryStream(bytes, false);
            }

            Stream source = data as Stream;
            if (source == null) return null;

            long originalPosition = 0;
            bool restorePosition = false;
            MemoryStream copy = null;
            try
            {
                if (source.CanSeek)
                {
                    originalPosition = source.Position;
                    source.Position = 0;
                    restorePosition = true;
                }

                copy = new MemoryStream();
                var buffer = new byte[8192];
                while (copy.Length <= RichTextClipboard.MaximumBytes)
                {
                    int remaining = RichTextClipboard.MaximumBytes + 1 - (int)copy.Length;
                    int read = source.Read(buffer, 0, Math.Min(buffer.Length, remaining));
                    if (read == 0) break;
                    if (copy.Length + read > RichTextClipboard.MaximumBytes)
                    {
                        copy.Dispose();
                        copy = null;
                        return null;
                    }
                    copy.Write(buffer, 0, read);
                }

                copy.Position = 0;
                MemoryStream result = copy;
                copy = null;
                return result;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException ||
                exception is IOException || exception is NotSupportedException)
            {
                copy?.Dispose();
                return null;
            }
            finally
            {
                if (restorePosition)
                {
                    try { source.Position = originalPosition; }
                    catch (Exception exception) when (exception is IOException || exception is NotSupportedException ||
                        exception is ObjectDisposedException) { }
                }
            }
        }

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
