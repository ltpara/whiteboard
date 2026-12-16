using System;
using System.Text;

namespace ClassroomAi.Core.Translation
{
    public static class TranslationTextCleaner
    {
        public static string SanitizeSurrogates(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            bool hasUnpaired = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                        i++;
                    else
                    {
                        hasUnpaired = true;
                        break;
                    }
                }
                else if (char.IsLowSurrogate(c))
                {
                    hasUnpaired = true;
                    break;
                }
            }
            if (!hasUnpaired) return text;

            var builder = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    {
                        builder.Append(c);
                        builder.Append(text[++i]);
                    }
                    else
                    {
                        builder.Append('\uFFFD');
                    }
                }
                else if (char.IsLowSurrogate(c))
                {
                    builder.Append('\uFFFD');
                }
                else
                {
                    builder.Append(c);
                }
            }
            return builder.ToString();
        }

        /// <summary>
        /// Cleans source text before machine translation: sanitizes lone surrogates and collapses
        /// artificial spaces between CJK characters (e.g. from Chinese ASR outputs) when translating ZH->EN.
        /// </summary>
        public static string NormalizeSourceForDirection(string text, TranslationDirection direction)
        {
            string safe = SanitizeSurrogates(text ?? string.Empty);
            if (direction != TranslationDirection.ChineseToEnglish) return safe.Trim();

            string[] lines = safe.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int l = 0; l < lines.Length; l++)
                lines[l] = CollapseCjkSpaces(lines[l]);
            return string.Join("\n", lines).Trim();
        }

        /// <summary>
        /// Cleans common model translation artifacts: PUA mojibake glyphs (U+E000..U+F8FF from OPUS-MT),
        /// stray OpenSubtitles dialogue prefixes ("- "), and unnecessary wrapping quotes from LLMs.
        /// </summary>
        public static string CleanModelOutput(string sourceText, string translatedText, TranslationDirection direction)
        {
            if (string.IsNullOrWhiteSpace(translatedText)) return string.Empty;
            string source = (sourceText ?? string.Empty).Trim();

            var builder = new StringBuilder(translatedText.Length);
            foreach (char c in translatedText)
            {
                // Strip Private Use Area mojibake glyphs (e.g. Big5/GBK decode errors in OPUS-MT).
                if (c >= '\uE000' && c <= '\uF8FF') continue;
                builder.Append(c);
            }

            string result = builder.ToString().Trim();

            // Strip any echoed <text>...</text> isolation tags.
            if (result.StartsWith("<text>", StringComparison.OrdinalIgnoreCase))
                result = result.Substring(6).TrimStart();
            if (result.EndsWith("</text>", StringComparison.OrdinalIgnoreCase))
                result = result.Substring(0, result.Length - 7).TrimEnd();

            // Strip stray OpenSubtitles dialogue dash if the source did not start with a dash.
            if (result.StartsWith("- ", StringComparison.Ordinal) &&
                !source.StartsWith("-", StringComparison.Ordinal))
            {
                result = result.Substring(2).TrimStart();
            }

            // Strip unnecessary wrapping quotes if the source was not quoted.
            if (result.Length >= 2)
            {
                bool sourceQuoted = (source.StartsWith("\"") && source.EndsWith("\"")) ||
                                    (source.StartsWith("“") && source.EndsWith("”"));
                if (!sourceQuoted &&
                    ((result[0] == '"' && result[result.Length - 1] == '"') ||
                     (result[0] == '“' && result[result.Length - 1] == '”')))
                {
                    result = result.Substring(1, result.Length - 2).Trim();
                }
            }

            if (direction == TranslationDirection.EnglishToChinese)
                result = CollapseCjkSpaces(result);

            return result;
        }

        public static string CollapseCjkSpaces(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return string.Empty;
            string trimmed = line.Trim();
            var builder = new StringBuilder(trimmed.Length);
            for (int i = 0; i < trimmed.Length; i++)
            {
                char current = trimmed[i];
                if (char.IsWhiteSpace(current))
                {
                    int next = i + 1;
                    while (next < trimmed.Length && char.IsWhiteSpace(trimmed[next]))
                        next++;
                    if (builder.Length > 0 && next < trimmed.Length)
                    {
                        char prev = builder[builder.Length - 1];
                        char after = trimmed[next];
                        if (IsCjk(prev) && IsCjk(after))
                        {
                            i = next - 1;
                            continue;
                        }
                    }
                    builder.Append(' ');
                    i = next - 1;
                }
                else
                {
                    builder.Append(current);
                }
            }
            return builder.ToString().Trim();
        }

        private static bool IsCjk(char c)
        {
            return (c >= 0x3400 && c <= 0x9FFF) ||
                   (c >= 0xF900 && c <= 0xFAFF) ||
                   (c >= 0x3000 && c <= 0x303F) ||
                   (c >= 0xFF00 && c <= 0xFFEF);
        }
    }
}
