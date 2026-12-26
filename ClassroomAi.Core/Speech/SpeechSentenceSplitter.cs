using System;
using System.Collections.Generic;
using System.Text;

namespace ClassroomAi.Core.Speech
{
    /// <summary>
    /// Splits complete or incrementally streamed English tutor replies into natural spoken
    /// sentence chunks so TTS synthesis and playback can overlap with minimal time-to-first-audio.
    /// </summary>
    public static class SpeechSentenceSplitter
    {
        private const int MinimumChunkLength = 18;
        private const int SoftClauseSplitLength = 180;

        private static readonly HashSet<string> Abbreviations = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "mr", "mrs", "ms", "dr", "prof", "sr", "jr", "st", "vs", "eg", "ie",
            "e.g", "i.e", "no", "fig"
        };

        public static IReadOnlyList<string> SplitIntoSentences(string text)
        {
            var results = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return results;

            var buffer = new IncrementalSentenceBuffer();
            foreach (string s in buffer.Append(text))
                results.Add(s);
            string tail = buffer.Flush();
            if (!string.IsNullOrEmpty(tail))
                results.Add(tail);
            return results;
        }

        public sealed class IncrementalSentenceBuffer
        {
            private readonly StringBuilder _buffer = new StringBuilder();

            public IReadOnlyList<string> Append(string chunk)
            {
                var ready = new List<string>();
                if (string.IsNullOrEmpty(chunk)) return ready;

                _buffer.Append(chunk);
                while (TryExtractNext(ready))
                {
                }
                return ready;
            }

            public string Flush()
            {
                string remaining = NormalizeChunk(_buffer.ToString());
                _buffer.Clear();
                return remaining;
            }

            private bool TryExtractNext(List<string> ready)
            {
                string current = _buffer.ToString();
                if (current.Length == 0) return false;

                int boundary = FindSentenceBoundary(current);
                if (boundary < 0 && current.Length >= SoftClauseSplitLength)
                    boundary = FindClauseBoundary(current);

                if (boundary < 0) return false;

                string extracted = NormalizeChunk(current.Substring(0, boundary + 1));
                _buffer.Remove(0, boundary + 1);
                TrimLeadingWhitespace(_buffer);

                if (extracted.Length > 0)
                    ready.Add(extracted);
                return true;
            }

            private static int FindSentenceBoundary(string text)
            {
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (c == '\n')
                    {
                        if (CountVisibleCharacters(text, i) >= 4)
                            return i;
                        continue;
                    }

                    if (c != '.' && c != '!' && c != '?' && c != ';' && c != '。' && c != '！' && c != '？')
                        continue;

                    // Wait for a following whitespace/closing quote so we don't split inside decimals (3.5),
                    // ellipses (...), or abbreviations ("U.S.A.") while still streaming.
                    int end = i;
                    while (end + 1 < text.Length && (text[end + 1] == '.' || text[end + 1] == '!' || text[end + 1] == '?' ||
                                                     text[end + 1] == '"' || text[end + 1] == '\'' || text[end + 1] == ')' ||
                                                     text[end + 1] == '”' || text[end + 1] == '’'))
                    {
                        end++;
                    }

                    bool hasDelimiterAfter = end + 1 < text.Length && char.IsWhiteSpace(text[end + 1]);
                    if (!hasDelimiterAfter)
                    {
                        // Still at the very end of current streamed text: only split immediately on
                        // unmistakable newline or wait for next token / Flush().
                        continue;
                    }

                    if (c == '.' && IsDecimalOrAbbreviation(text, i))
                        continue;

                    int visibleLen = CountVisibleCharacters(text, end + 1);
                    if (visibleLen < MinimumChunkLength && c != '?' && c != '？')
                        continue;

                    return end;
                }

                return -1;
            }

            private static int FindClauseBoundary(string text)
            {
                int searchEnd = Math.Min(text.Length - 2, SoftClauseSplitLength + 25);
                for (int i = SoftClauseSplitLength - 25; i <= searchEnd; i++)
                {
                    if (i < MinimumChunkLength) continue;
                    char c = text[i];
                    if ((c == ',' || c == ':' || c == '—') && char.IsWhiteSpace(text[i + 1]))
                        return i;
                }
                return -1;
            }

            private static bool IsDecimalOrAbbreviation(string text, int dotIndex)
            {
                if (dotIndex > 0 && dotIndex + 1 < text.Length &&
                    char.IsDigit(text[dotIndex - 1]) && char.IsDigit(text[dotIndex + 1]))
                    return true;

                int start = dotIndex - 1;
                while (start >= 0 && (char.IsLetter(text[start]) || text[start] == '.'))
                    start--;
                start++;

                if (start >= dotIndex) return false;
                string token = text.Substring(start, dotIndex - start);
                if (token.Length == 1 && char.IsUpper(token[0]))
                    return true; // Single-letter initial like "J. Smith"
                string[] initials = token.Split('.');
                if (initials.Length > 1 && Array.TrueForAll(initials,
                    initial => initial.Length == 1 && char.IsUpper(initial[0])))
                {
                    int next = dotIndex + 1;
                    while (next < text.Length && char.IsWhiteSpace(text[next])) next++;
                    if (next < text.Length && char.IsLower(text[next])) return true;
                }
                return Abbreviations.Contains(token);
            }

            private static int CountVisibleCharacters(string text, int length)
            {
                int count = 0;
                for (int i = 0; i < length && i < text.Length; i++)
                {
                    if (!char.IsWhiteSpace(text[i])) count++;
                }
                return count;
            }

            private static void TrimLeadingWhitespace(StringBuilder sb)
            {
                int i = 0;
                while (i < sb.Length && char.IsWhiteSpace(sb[i])) i++;
                if (i > 0) sb.Remove(0, i);
            }

            private static string NormalizeChunk(string raw)
            {
                if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
                return raw.Trim();
            }
        }
    }
}
