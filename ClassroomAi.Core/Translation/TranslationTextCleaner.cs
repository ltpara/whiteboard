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
            if (safe.IndexOfAny(new[] { '\r', '\n' }) < 0) safe = safe.Trim();
            return direction == TranslationDirection.ChineseToEnglish ? CollapseCjkSpaces(safe) : safe;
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

            result = StripUnexpectedLatexFormatting(source, result);
            return result;
        }

        private static readonly System.Text.RegularExpressions.Regex LatexTextCommandRegex =
            new System.Text.RegularExpressions.Regex(
                @"\\(?:text|mathrm|operatorname|mathbf|mathit)\s*\{([^{}]*)\}",
                System.Text.RegularExpressions.RegexOptions.Compiled);

        private static readonly System.Text.RegularExpressions.Regex LatexInlineMathRegex =
            new System.Text.RegularExpressions.Regex(
                @"\$\$([^$]+?)\$\$|\$([^$\r\n]+?)\$",
                System.Text.RegularExpressions.RegexOptions.Compiled);

        private static readonly System.Text.RegularExpressions.Regex LatexSimpleScriptBraceRegex =
            new System.Text.RegularExpressions.Regex(
                @"([\^_])\{([A-Za-z0-9+\-]+)\}",
                System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>
        /// Unwraps LLM-injected LaTeX inline math ($...$, \text{...}) back into readable plain text
        /// when the original source text did not use LaTeX delimiters, while preserving real currency like "$5 and $10".
        /// </summary>
        public static string StripUnexpectedLatexFormatting(string sourceText, string translatedText)
        {
            if (string.IsNullOrEmpty(translatedText)) return string.Empty;
            string source = sourceText ?? string.Empty;
            if (source.IndexOf('$') >= 0 ||
                source.IndexOf("\\text{", StringComparison.Ordinal) >= 0 ||
                source.IndexOf("\\mathrm{", StringComparison.Ordinal) >= 0)
            {
                return translatedText;
            }

            if (translatedText.IndexOf('$') < 0 && translatedText.IndexOf('\\') < 0)
                return translatedText;

            string cleaned = LatexTextCommandRegex.Replace(translatedText, "$1");
            cleaned = LatexInlineMathRegex.Replace(cleaned, match =>
            {
                string inner = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
                if (string.IsNullOrEmpty(inner)) return match.Value;
                // Currency pairs like "$5 and $10" have trailing whitespace before the next '$'
                if (char.IsWhiteSpace(inner[0]) || char.IsWhiteSpace(inner[inner.Length - 1]))
                    return match.Value;

                bool hasMathSignal =
                    inner.IndexOf('=') >= 0 || inner.IndexOf('^') >= 0 || inner.IndexOf('_') >= 0 ||
                    inner.IndexOf('<') >= 0 || inner.IndexOf('>') >= 0 || inner.IndexOf('\\') >= 0 ||
                    inner.IndexOf('+') >= 0 || inner.IndexOf('/') >= 0 || inner.IndexOf('(') >= 0 ||
                    inner.IndexOf(' ') >= 0 && System.Text.RegularExpressions.Regex.IsMatch(inner, @"^\d+(?:\.\d+)?\s+[A-Za-z°%]+(?:/[A-Za-z0-9\^]+)?$") ||
                    (inner.Length <= 4 && char.IsLetter(inner[0]));
                if (!hasMathSignal)
                    return match.Value;

                string unwrapped = inner
                    .Replace("\\times", "×")
                    .Replace("\\cdot", "·")
                    .Replace("\\div", "÷")
                    .Replace("\\pm", "±")
                    .Replace("\\le", "≤")
                    .Replace("\\ge", "≥")
                    .Replace("\\neq", "≠")
                    .Replace("\\approx", "≈");
                unwrapped = LatexSimpleScriptBraceRegex.Replace(unwrapped, "$1$2");
                // Collapse accidental double spaces left after unwrapping \text{ kg}
                while (unwrapped.Contains("  "))
                    unwrapped = unwrapped.Replace("  ", " ");
                return unwrapped.Trim();
            });

            return cleaned;
        }

        public static bool ContainsCjkCharacters(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= '\u4E00' && c <= '\u9FFF')
                    return true;
            }
            return false;
        }

        public static string InsertSpacesBetweenAsciiAndCjk(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var sb = new StringBuilder(text.Length + 8);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (i > 0)
                {
                    char prev = text[i - 1];
                    bool prevAsciiAlnum = (prev >= 'A' && prev <= 'Z') || (prev >= 'a' && prev <= 'z') || (prev >= '0' && prev <= '9');
                    bool currAsciiAlnum = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9');
                    bool prevCjk = prev >= '\u4E00' && prev <= '\u9FFF';
                    bool currCjk = c >= '\u4E00' && c <= '\u9FFF';
                    if ((prevAsciiAlnum && currCjk) || (prevCjk && currAsciiAlnum))
                        sb.Append(' ');
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Returns true when the translation model echoed back multi-word or long nonsense/untranslatable
        /// input unchanged with zero characters of the target language script.
        /// </summary>
        public static bool IsLikelyUntranslatedEcho(
            string sourceText,
            string translatedText,
            TranslationDirection direction)
        {
            if (string.IsNullOrWhiteSpace(sourceText) || string.IsNullOrWhiteSpace(translatedText))
                return false;
            if (direction != TranslationDirection.EnglishToChinese && direction != TranslationDirection.ChineseToEnglish)
                return false;

            string normSrc = NormalizeForEchoCompare(sourceText, out int srcLetters, out int srcWords);
            string normDst = NormalizeForEchoCompare(translatedText, out _, out _);
            if (normSrc.Length == 0 || !string.Equals(normSrc, normDst, StringComparison.OrdinalIgnoreCase))
                return false;

            if (srcWords < 2 && srcLetters < 12)
                return false;

            bool hasTargetScript = false;
            foreach (char c in translatedText)
            {
                if (direction == TranslationDirection.EnglishToChinese)
                {
                    if ((c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3400' && c <= '\u4DBF'))
                    {
                        hasTargetScript = true;
                        break;
                    }
                }
                else
                {
                    if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                    {
                        hasTargetScript = true;
                        break;
                    }
                }
            }

            return !hasTargetScript;
        }

        private static string NormalizeForEchoCompare(string text, out int letterCount, out int wordCount)
        {
            letterCount = 0;
            wordCount = 0;
            var sb = new StringBuilder(text.Length);
            bool inWord = false;
            foreach (char c in text)
            {
                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(char.ToLowerInvariant(c));
                    if (char.IsLetter(c)) letterCount++;
                    if (!inWord)
                    {
                        inWord = true;
                        wordCount++;
                    }
                }
                else
                {
                    inWord = false;
                }
            }
            return sb.ToString();
        }

        public static string CollapseCjkSpaces(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return string.Empty;
            string trimmed = line;
            var builder = new StringBuilder(trimmed.Length);
            for (int i = 0; i < trimmed.Length; i++)
            {
                char current = trimmed[i];
                if (current == '\r' || current == '\n')
                {
                    builder.Append(current);
                }
                else if (char.IsWhiteSpace(current))
                {
                    int next = i + 1;
                    while (next < trimmed.Length && char.IsWhiteSpace(trimmed[next]) && trimmed[next] != '\r' && trimmed[next] != '\n')
                        next++;
                    if (i == 0 || trimmed[i - 1] == '\r' || trimmed[i - 1] == '\n' || next == trimmed.Length ||
                        trimmed[next] == '\r' || trimmed[next] == '\n')
                    {
                        builder.Append(trimmed, i, next - i);
                        i = next - 1;
                        continue;
                    }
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
            return builder.ToString();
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
