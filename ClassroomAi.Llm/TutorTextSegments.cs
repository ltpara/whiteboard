using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("ClassroomAi.Tests")]

namespace ClassroomAi.Llm
{
    internal static class TutorTextSegments
    {
        private static readonly Regex Boundary = new Regex(@"[。！？!?；;\r\n]|\.(?=\s|$)", RegexOptions.Compiled);

        // Keep all separators so grammar ranges remain relative to the original UTF-16 input.
        internal static IEnumerable<string> Split(string text, int limit)
        {
            int start = 0;
            while (text.Length - start > limit)
            {
                int end = start + limit;
                int boundary = start;
                for (var m = Boundary.Match(text, start); m.Success && m.Index < end; m = m.NextMatch())
                    boundary = m.Index + m.Length;
                if (boundary == start)
                {
                    for (int i = end - 1; i >= start + limit / 2; i--)
                        if (char.IsWhiteSpace(text[i]) || ",，、".IndexOf(text[i]) >= 0) { boundary = i + 1; break; }
                    if (boundary == start) boundary = char.IsHighSurrogate(text[end - 1]) ? end - 1 : end;
                }
                yield return text.Substring(start, boundary - start);
                start = boundary;
            }
            if (start < text.Length) yield return text.Substring(start);
        }
    }
}
