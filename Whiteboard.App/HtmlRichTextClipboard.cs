using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class HtmlRichTextClipboard
    {
        internal const int MaximumBytes = 1024 * 1024;

        private static readonly HashSet<string> VoidTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr"
        };

        private sealed class TextState
        {
            public BoardTextRun Run;
            public BoardTextParagraph Paragraph;

            public TextState Clone() => new TextState { Run = Run.Clone(), Paragraph = Paragraph.Clone() };
        }

        private sealed class Frame
        {
            public string Tag;
            public TextState Previous;
            public bool Block;
            public bool PreserveEmpty;
            public bool Suppress;
            public int ParagraphCount;
        }

        public static BoardRichText Parse(string html, BoardTextRun fallbackStyle)
        {
            if (string.IsNullOrWhiteSpace(html) || Encoding.UTF8.GetByteCount(html) > MaximumBytes) return null;

            string fragment = ExtractFragment(html);
            var result = new BoardRichText();
            var frames = new List<Frame>();
            var lists = new Stack<BoardTextMarker>();
            TextState state = CreateState(fallbackStyle);
            BoardTextParagraph current = CreateParagraph(state, BoardTextMarker.None, 0);
            int suppressed = 0;

            for (int offset = 0; offset < fragment.Length;)
            {
                if (fragment[offset] != '<')
                {
                    int nextTag = fragment.IndexOf('<', offset);
                    if (nextTag < 0) nextTag = fragment.Length;
                    if (suppressed == 0) AppendText(current, state.Run, fragment.Substring(offset, nextTag - offset));
                    offset = nextTag;
                    continue;
                }

                if (fragment.IndexOf("<!--", offset, StringComparison.Ordinal) == offset)
                {
                    int commentEnd = fragment.IndexOf("-->", offset + 4, StringComparison.Ordinal);
                    offset = commentEnd < 0 ? fragment.Length : commentEnd + 3;
                    continue;
                }

                int tagEnd = FindTagEnd(fragment, offset + 1);
                if (tagEnd < 0) break;
                string rawTag = fragment.Substring(offset + 1, tagEnd - offset - 1);
                offset = tagEnd + 1;
                if (!TryReadTag(rawTag, out string name, out bool closing, out bool selfClosing, out Dictionary<string, string> attributes))
                    continue;

                if (closing)
                {
                    CloseTag(name, frames, lists, ref state, result, ref current, ref suppressed);
                    continue;
                }

                OpenTag(name, attributes, selfClosing, frames, lists, ref state, result, ref current, ref suppressed);
            }

            while (frames.Count > 0)
            {
                Frame frame = frames[frames.Count - 1];
                CloseTag(frame.Tag, frames, lists, ref state, result, ref current, ref suppressed);
            }

            if (HasContent(current) || result.Paragraphs.Count == 0)
                result.Paragraphs.Add(current);

            try { result.Validate(); }
            catch (InvalidOperationException) { return null; }
            return result;
        }

        private static string ExtractFragment(string value)
        {
            const string startMarker = "<!--StartFragment-->";
            const string endMarker = "<!--EndFragment-->";
            int start = value.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
            int end = value.IndexOf(endMarker, StringComparison.OrdinalIgnoreCase);
            if (start >= 0 && end > start)
                return value.Substring(start + startMarker.Length, end - start - startMarker.Length);

            Match startOffset = Regex.Match(value, @"(?:^|\r?\n)StartFragment:\s*(\d+)", RegexOptions.IgnoreCase);
            Match endOffset = Regex.Match(value, @"(?:^|\r?\n)EndFragment:\s*(\d+)", RegexOptions.IgnoreCase);
            if (startOffset.Success && endOffset.Success &&
                int.TryParse(startOffset.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int startByte) &&
                int.TryParse(endOffset.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int endByte))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(value);
                if (startByte >= 0 && endByte >= startByte && endByte <= bytes.Length)
                    return Encoding.UTF8.GetString(bytes, startByte, endByte - startByte);
            }

            int bodyStart = value.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
            if (bodyStart >= 0)
            {
                int contentStart = value.IndexOf('>', bodyStart);
                int bodyEnd = value.IndexOf("</body", contentStart + 1, StringComparison.OrdinalIgnoreCase);
                if (contentStart >= 0 && bodyEnd > contentStart)
                    return value.Substring(contentStart + 1, bodyEnd - contentStart - 1);
            }

            return value;
        }

        private static void OpenTag(string name, IDictionary<string, string> attributes, bool selfClosing,
            IList<Frame> frames, Stack<BoardTextMarker> lists, ref TextState state, BoardRichText result,
            ref BoardTextParagraph current, ref int suppressed)
        {
            var frame = new Frame
            {
                Tag = name,
                Previous = state.Clone(),
                ParagraphCount = result.Paragraphs.Count,
                Suppress = name == "script" || name == "style" || name == "head" || name == "noscript"
            };
            frames.Add(frame);

            if (frame.Suppress) suppressed++;
            if (suppressed > 0)
            {
                if (selfClosing) CloseTag(name, frames, lists, ref state, result, ref current, ref suppressed);
                return;
            }

            if (name == "ul" || name == "ol")
            {
                if (HasContent(current)) FinishParagraph(result, ref current, state, false, lists.Count);
                lists.Push(ReadListMarker(name, attributes));
                frame.Block = true;
                frame.PreserveEmpty = false;
            }

            ApplyTagStyle(name, attributes, state);

            if (IsBlock(name))
            {
                if (HasContent(current)) FinishParagraph(result, ref current, state, false, lists.Count);
                frame.Block = true;
                frame.PreserveEmpty = name == "p" || name == "li" || name.StartsWith("h", StringComparison.Ordinal) && name.Length == 2;
                current = CreateParagraph(state, name == "li" && lists.Count > 0 ? lists.Peek() : BoardTextMarker.None, lists.Count);
            }
            else if (name == "br")
            {
                result.Paragraphs.Add(current);
                current = CreateParagraph(state, BoardTextMarker.None, lists.Count);
            }
            else if (name == "td" || name == "th")
            {
                if (HasContent(current)) AppendText(current, state.Run, "\t", false);
                if (name == "th") state.Run.Bold = true;
            }
            else if (name == "img" && attributes.TryGetValue("alt", out string alt))
            {
                AppendText(current, state.Run, alt);
            }
            else if (name == "hr")
            {
                AppendText(current, state.Run, "──────────");
            }

            if (selfClosing || VoidTags.Contains(name))
                CloseTag(name, frames, lists, ref state, result, ref current, ref suppressed);
        }

        private static void CloseTag(string name, IList<Frame> frames, Stack<BoardTextMarker> lists,
            ref TextState state, BoardRichText result, ref BoardTextParagraph current, ref int suppressed)
        {
            int index = -1;
            for (int i = frames.Count - 1; i >= 0; i--)
                if (frames[i].Tag.Equals(name, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
            if (index < 0) return;

            for (int i = frames.Count - 1; i >= index; i--)
            {
                Frame frame = frames[i];
                if (frame.Suppress) suppressed = Math.Max(0, suppressed - 1);
                if (frame.Block && suppressed == 0 && (HasContent(current) || frame.PreserveEmpty && result.Paragraphs.Count == frame.ParagraphCount))
                    FinishParagraph(result, ref current, frame.Previous, false, lists.Count);
                if ((frame.Tag == "ul" || frame.Tag == "ol") && lists.Count > 0) lists.Pop();
                state = frame.Previous;
                frames.RemoveAt(i);
            }

            if (suppressed == 0 && current.Runs.Count == 0)
                current = CreateParagraph(state, BoardTextMarker.None, lists.Count);
        }

        private static void ApplyTagStyle(string name, IDictionary<string, string> attributes, TextState state)
        {
            switch (name)
            {
                case "b": case "strong": case "th": state.Run.Bold = true; break;
                case "i": case "em": state.Run.Italic = true; break;
                case "u": state.Run.Underline = true; break;
                case "s": case "strike": case "del": state.Run.Strikethrough = true; break;
                case "sup": state.Run.Script = BoardTextScript.Superscript; break;
                case "sub": state.Run.Script = BoardTextScript.Subscript; break;
                case "a": state.Run.Underline = true; state.Run.Color = "#FF0563C1"; break;
                case "code": case "pre": state.Run.FontFamily = "Consolas"; break;
                case "h1": state.Run.Bold = true; state.Run.FontSize = Math.Min(1000, state.Run.FontSize * 2); break;
                case "h2": state.Run.Bold = true; state.Run.FontSize = Math.Min(1000, state.Run.FontSize * 1.5); break;
                case "h3": state.Run.Bold = true; state.Run.FontSize = Math.Min(1000, state.Run.FontSize * 1.25); break;
                case "h4": case "h5": case "h6": state.Run.Bold = true; break;
            }

            if (attributes.TryGetValue("face", out string face) || attributes.TryGetValue("font", out face))
                if (BoardElement.IsValidFontFamily(face)) state.Run.FontFamily = face;
            if (attributes.TryGetValue("size", out string oldSize) && double.TryParse(oldSize, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedSize))
                state.Run.FontSize = Math.Max(1, Math.Min(1000, parsedSize));
            if (attributes.TryGetValue("color", out string oldColor) && TryColor(oldColor, out string parsedColor))
                state.Run.Color = parsedColor;
            if (!attributes.TryGetValue("style", out string style)) return;

            foreach (string declaration in style.Split(';'))
            {
                int colon = declaration.IndexOf(':');
                if (colon <= 0) continue;
                string property = declaration.Substring(0, colon).Trim().ToLowerInvariant();
                string value = declaration.Substring(colon + 1).Trim();
                switch (property)
                {
                    case "font-family":
                        string family = value.Trim('\'', '"').Split(',')[0].Trim().Trim('\'', '"');
                        if (BoardElement.IsValidFontFamily(family)) state.Run.FontFamily = family;
                        break;
                    case "font-size":
                        if (TryFontSize(value, state.Run.FontSize, out double fontSize)) state.Run.FontSize = fontSize;
                        break;
                    case "font-weight":
                        state.Run.Bold = value == "bold" || value == "bolder" || int.TryParse(value, out int weight) && weight >= 600;
                        break;
                    case "font-style": state.Run.Italic = value == "italic" || value == "oblique"; break;
                    case "color": if (TryColor(value, out string color)) state.Run.Color = color; break;
                    case "text-decoration":
                        state.Run.Underline = value.Contains("underline");
                        state.Run.Strikethrough = value.Contains("line-through");
                        break;
                    case "text-decoration-line":
                        state.Run.Underline = value.Contains("underline");
                        state.Run.Strikethrough = value.Contains("line-through");
                        break;
                    case "vertical-align":
                        if (value == "super") state.Run.Script = BoardTextScript.Superscript;
                        else if (value == "sub") state.Run.Script = BoardTextScript.Subscript;
                        else if (value == "baseline") state.Run.Script = BoardTextScript.Normal;
                        break;
                    case "text-align":
                        if (value == "center") state.Paragraph.Alignment = BoardTextAlignment.Center;
                        else if (value == "right" || value == "end") state.Paragraph.Alignment = BoardTextAlignment.Right;
                        else if (value == "justify") state.Paragraph.Alignment = BoardTextAlignment.Justify;
                        else state.Paragraph.Alignment = BoardTextAlignment.Left;
                        break;
                    case "margin-left":
                        if (TryLength(value, state.Run.FontSize, out double left)) state.Paragraph.LeftIndent = Math.Max(0, Math.Min(2000, left));
                        break;
                    case "text-indent":
                        if (TryLength(value, state.Run.FontSize, out double indent)) state.Paragraph.FirstLineIndent = Math.Max(-2000, Math.Min(2000, indent));
                        break;
                    case "line-height":
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double spacing))
                            state.Paragraph.LineSpacing = Math.Max(0.5, Math.Min(4, spacing));
                        else if (TryLength(value, state.Run.FontSize, out double lineHeight))
                            state.Paragraph.LineSpacing = Math.Max(0.5, Math.Min(4, lineHeight / (state.Run.FontSize * 1.2)));
                        break;
                }
            }
        }

        private static BoardTextMarker ReadListMarker(string tag, IDictionary<string, string> attributes)
        {
            if (tag == "ol")
            {
                if (attributes.TryGetValue("type", out string orderedType))
                {
                    if (orderedType == "A") return BoardTextMarker.UpperLatin;
                    if (orderedType == "a") return BoardTextMarker.LowerLatin;
                }
                return BoardTextMarker.Decimal;
            }
            if (attributes.TryGetValue("type", out string unorderedType))
            {
                if (unorderedType == "circle") return BoardTextMarker.Circle;
                if (unorderedType == "square") return BoardTextMarker.Square;
            }
            return BoardTextMarker.Disc;
        }

        private static bool IsBlock(string tag) => tag == "p" || tag == "div" || tag == "li" || tag == "tr" || tag == "blockquote" ||
            tag == "pre" || tag == "h1" || tag == "h2" || tag == "h3" || tag == "h4" || tag == "h5" || tag == "h6";

        private static TextState CreateState(BoardTextRun fallback)
        {
            BoardTextRun run = fallback?.Clone() ?? new BoardTextRun
            {
                Text = string.Empty, FontFamily = BoardElement.DefaultFontFamily, FontSize = 28,
                Color = "#FF202733", Script = BoardTextScript.Normal
            };
            run.Text = string.Empty;
            return new TextState { Run = run, Paragraph = new BoardTextParagraph { Runs = new List<BoardTextRun> { run.Clone() } } };
        }

        private static BoardTextParagraph CreateParagraph(TextState state, BoardTextMarker marker, int listDepth)
        {
            BoardTextParagraph paragraph = state.Paragraph.Clone();
            paragraph.Marker = marker;
            paragraph.LeftIndent = Math.Min(2000, paragraph.LeftIndent + Math.Max(0, listDepth - (marker == BoardTextMarker.None ? 0 : 1)) * 28);
            paragraph.Runs = new List<BoardTextRun> { EmptyRun(state.Run) };
            return paragraph;
        }

        private static BoardTextRun EmptyRun(BoardTextRun source)
        {
            BoardTextRun run = source.Clone();
            run.Text = string.Empty;
            return run;
        }

        private static void FinishParagraph(BoardRichText result, ref BoardTextParagraph paragraph, TextState state,
            bool preserveEmpty, int listDepth)
        {
            if (HasContent(paragraph) || preserveEmpty) result.Paragraphs.Add(paragraph);
            paragraph = CreateParagraph(state, BoardTextMarker.None, listDepth);
        }

        private static bool HasContent(BoardTextParagraph paragraph) => paragraph.Runs.Any(run => run.Text.Length > 0);

        private static void AppendText(BoardTextParagraph paragraph, BoardTextRun style, string source, bool normalizeWhitespace = true)
        {
            string decoded = WebUtility.HtmlDecode(source);
            if (decoded.Length == 0) return;
            if (normalizeWhitespace) decoded = Regex.Replace(decoded, "[\\t\\r\\n\\f ]+", " ");
            if (decoded.Length == 0) return;
            BoardTextRun last = paragraph.Runs[paragraph.Runs.Count - 1];
            if (last.Text.Length == 0 && !last.SameStyle(style)) paragraph.Runs[paragraph.Runs.Count - 1] = last = EmptyRun(style);
            if (last.SameStyle(style)) last.Text += decoded;
            else
            {
                BoardTextRun appended = style.Clone();
                appended.Text = decoded;
                paragraph.Runs.Add(appended);
            }
        }

        private static bool TryFontSize(string value, double current, out double result)
        {
            result = current;
            Match match = Regex.Match(value, @"^\s*([0-9]+(?:\.[0-9]+)?)\s*(px|pt|em|rem|%)?\s*$", RegexOptions.IgnoreCase);
            if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) return false;
            string unit = match.Groups[2].Value.ToLowerInvariant();
            result = unit == "pt" ? number * 96 / 72 : unit == "em" || unit == "rem" ? number * current :
                unit == "%" ? number * current / 100 : number;
            result = Math.Max(1, Math.Min(1000, result));
            return true;
        }

        private static bool TryLength(string value, double fontSize, out double result)
        {
            result = 0;
            Match match = Regex.Match(value, @"^\s*(-?[0-9]+(?:\.[0-9]+)?)\s*(px|pt|em|%)?\s*$", RegexOptions.IgnoreCase);
            if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) return false;
            string unit = match.Groups[2].Value.ToLowerInvariant();
            result = unit == "pt" ? number * 96 / 72 : unit == "em" ? number * fontSize : unit == "%" ? number * fontSize / 100 : number;
            return true;
        }

        private static bool TryColor(string value, out string color)
        {
            color = null;
            value = WebUtility.HtmlDecode(value.Trim());
            Match rgb = Regex.Match(value, @"^rgba?\(\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})(?:\s*,\s*([0-9.]+))?\s*\)$", RegexOptions.IgnoreCase);
            if (rgb.Success && byte.TryParse(rgb.Groups[1].Value, out byte red) && byte.TryParse(rgb.Groups[2].Value, out byte green) &&
                byte.TryParse(rgb.Groups[3].Value, out byte blue))
            {
                byte alpha = 255;
                if (rgb.Groups[4].Success && double.TryParse(rgb.Groups[4].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double opacity))
                    alpha = (byte)Math.Max(0, Math.Min(255, Math.Round(opacity * 255)));
                color = string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3:X2}", alpha, red, green, blue);
                return true;
            }
            try
            {
                var converted = System.Windows.Media.ColorConverter.ConvertFromString(value);
                if (converted is System.Windows.Media.Color parsed)
                {
                    color = parsed.ToString();
                    return true;
                }
            }
            catch (FormatException) { }
            catch (ArgumentException) { }
            return false;
        }

        private static int FindTagEnd(string value, int start)
        {
            char quote = '\0';
            for (int i = start; i < value.Length; i++)
            {
                char current = value[i];
                if (quote != '\0') { if (current == quote) quote = '\0'; }
                else if (current == '\'' || current == '"') quote = current;
                else if (current == '>') return i;
            }
            return -1;
        }

        private static bool TryReadTag(string raw, out string name, out bool closing, out bool selfClosing,
            out Dictionary<string, string> attributes)
        {
            name = null;
            closing = false;
            selfClosing = false;
            attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            raw = raw.Trim();
            if (raw.Length == 0 || raw[0] == '!' || raw[0] == '?') return false;
            if (raw[0] == '/') { closing = true; raw = raw.Substring(1).TrimStart(); }
            int nameEnd = 0;
            while (nameEnd < raw.Length && !char.IsWhiteSpace(raw[nameEnd]) && raw[nameEnd] != '/') nameEnd++;
            if (nameEnd == 0) return false;
            name = raw.Substring(0, nameEnd).ToLowerInvariant();
            if (closing) return true;
            selfClosing = raw.TrimEnd().EndsWith("/", StringComparison.Ordinal);
            ParseAttributes(raw.Substring(nameEnd), attributes);
            return true;
        }

        private static void ParseAttributes(string value, IDictionary<string, string> attributes)
        {
            int i = 0;
            while (i < value.Length)
            {
                while (i < value.Length && (char.IsWhiteSpace(value[i]) || value[i] == '/')) i++;
                int start = i;
                while (i < value.Length && !char.IsWhiteSpace(value[i]) && value[i] != '=' && value[i] != '/') i++;
                if (i == start) { i++; continue; }
                string key = value.Substring(start, i - start).ToLowerInvariant();
                while (i < value.Length && char.IsWhiteSpace(value[i])) i++;
                string result = string.Empty;
                if (i < value.Length && value[i] == '=')
                {
                    i++;
                    while (i < value.Length && char.IsWhiteSpace(value[i])) i++;
                    if (i < value.Length && (value[i] == '\'' || value[i] == '"'))
                    {
                        char quote = value[i++];
                        int valueStart = i;
                        while (i < value.Length && value[i] != quote) i++;
                        result = value.Substring(valueStart, i - valueStart);
                        if (i < value.Length) i++;
                    }
                    else
                    {
                        int valueStart = i;
                        while (i < value.Length && !char.IsWhiteSpace(value[i]) && value[i] != '/') i++;
                        result = value.Substring(valueStart, i - valueStart);
                    }
                }
                if (!attributes.ContainsKey(key)) attributes.Add(key, WebUtility.HtmlDecode(result));
            }
        }
    }
}
