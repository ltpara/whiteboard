using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FunctionGraph.Core.MathEngine;
using FunctionGraph.Core.Models;

namespace FunctionGraph.Core.Recognition
{
    public sealed class StrokeSuperscriptHint
    {
        public bool HasElevatedSuperscript { get; set; }
        public int ClusterCount { get; set; }
        public double SuperscriptRelativeX { get; set; }
    }

    /// <summary>
    /// Converts raw handwriting recognizer outputs + 2D stroke bounding-box topology into
    /// clean K12 linear, quadratic, and trigonometric formulas with Top-N ranked candidates.
    /// </summary>
    public static class MathHandwritingNormalizer
    {
        private static readonly (Regex Pattern, string Replacement)[] MathCorrections =
        {
            // Common Chinese/English ink recognizer confusions for trig & operators
            (new Regex(@"(?i)(?<![a-zA-Z])(?:5in|sln|sim|s1n|sin[.,]?|s1m|51n)(?=\s*[\(xX0-9+\-]|$)", RegexOptions.Compiled), "sin"),
            (new Regex(@"(?i)(?<![a-zA-Z])(?:c0s|cas|co5|c05|cos[.,]?)(?=\s*[\(xX0-9+\-]|$)", RegexOptions.Compiled), "cos"),
            (new Regex(@"(?i)(?<![a-zA-Z])(?:ton|tam|t0n|tan[.,]?|1an)(?=\s*[\(xX0-9+\-]|$)", RegexOptions.Compiled), "tan"),
            (new Regex(@"(?i)(?:5in|sln|s1n|51n)(?=\s*[\(xX0-9+\-]|$)", RegexOptions.Compiled), "sin"),
            (new Regex(@"(?i)(?:c0s|co5|c05)(?=\s*[\(xX0-9+\-]|$)", RegexOptions.Compiled), "cos"),
            (new Regex(@"(?i)(?:ton|t0n|1an)(?=\s*[\(xX0-9+\-]|$)", RegexOptions.Compiled), "tan"),
            // Chinese handwriting characters often emitted for math symbols
            (new Regex(@"[二＝=]", RegexOptions.Compiled), "="),
            (new Regex(@"[十＋]", RegexOptions.Compiled), "+"),
            (new Regex(@"[一—–－−]", RegexOptions.Compiled), "-"),
            (new Regex(@"[×✕✖χ]", RegexOptions.Compiled), "x"),
            (new Regex(@"[πΠ兀丌]", RegexOptions.Compiled), "pi"),
            (new Regex(@"(?<=^|\s)[yY]\s*[-~]\s*", RegexOptions.Compiled), "y="),
            // Support "f(x)=" prefix in addition to "y="
            (new Regex(@"(?i)^f\s*\(\s*x\s*\)\s*=", RegexOptions.Compiled), "y="),
            // Fix "sin x", "2sinx", "cos2x", "tan3x" -> "sin(x)", "2sin(x)", "cos(2x)", "tan(3x)"
            (new Regex(@"(?i)(?<![a-zA-Z])(sin|cos|tan)\s*([+-]?\d*\.?\d*\s*x)(?![a-zA-Z])", RegexOptions.Compiled), "$1($2)"),
            // Fix "y=x2" / "ax2" / "2x2" -> "x^2" (handwritten superscript 2 read inline)
            (new Regex(@"(?<=[xX])2(?=\s*(?:$|[+\-]))", RegexOptions.Compiled), "^2"),
            (new Regex(@"(?<=[xX])3(?=\s*(?:$|[+\-]))", RegexOptions.Compiled), "^3"),
            // Clean stray punctuation
            (new Regex(@"[,，。;；!！?？""'']", RegexOptions.Compiled), string.Empty)
        };

        /// <summary>
        /// Analyzes stroke bounding boxes horizontally to detect elevated smaller superscript strokes
        /// (such as the small '2' written above the top-right shoulder of 'x' in x²).
        /// </summary>
        public static StrokeSuperscriptHint DetectSuperscriptHint(IReadOnlyList<HandwritingStroke2D> strokes)
        {
            var hint = new StrokeSuperscriptHint();
            if (strokes == null || strokes.Count < 2) return hint;

            var boxes = new List<(double MinX, double MaxX, double MinY, double MaxY)>();
            double globalMinX = double.MaxValue, globalMaxX = double.MinValue;
            foreach (HandwritingStroke2D s in strokes)
            {
                if (s?.Points == null || s.Points.Count == 0) continue;
                double minX = s.Points.Min(p => p.X);
                double maxX = s.Points.Max(p => p.X);
                double minY = s.Points.Min(p => p.Y);
                double maxY = s.Points.Max(p => p.Y);
                if (maxX - minX < 2 && maxY - minY < 2) continue;
                boxes.Add((minX, maxX, minY, maxY));
                globalMinX = Math.Min(globalMinX, minX);
                globalMaxX = Math.Max(globalMaxX, maxX);
            }

            if (boxes.Count < 2) return hint;

            // Merge horizontally overlapping strokes into character clusters (e.g. the two strokes of 'x', '+', '=')
            boxes.Sort((a, b) => a.MinX.CompareTo(b.MinX));
            var clusters = new List<(double MinX, double MaxX, double MinY, double MaxY)>();
            foreach (var b in boxes)
            {
                if (clusters.Count == 0)
                {
                    clusters.Add(b);
                    continue;
                }
                var prev = clusters[clusters.Count - 1];
                double overlap = Math.Min(prev.MaxX, b.MaxX) - Math.Max(prev.MinX, b.MinX);
                double minW = Math.Max(1.0, Math.Min(prev.MaxX - prev.MinX, b.MaxX - b.MinX));
                // Do not merge if b is clearly elevated above prev's vertical center (likely superscript!)
                double prevH = Math.Max(1.0, prev.MaxY - prev.MinY);
                double bCenterY = (b.MinY + b.MaxY) * 0.5;
                bool clearlyElevated = bCenterY < prev.MinY + prevH * 0.42 && (b.MaxY - b.MinY) <= prevH * 0.85;

                if (overlap / minW > 0.28 && !clearlyElevated)
                {
                    clusters[clusters.Count - 1] = (
                        Math.Min(prev.MinX, b.MinX),
                        Math.Max(prev.MaxX, b.MaxX),
                        Math.Min(prev.MinY, b.MinY),
                        Math.Max(prev.MaxY, b.MaxY));
                }
                else
                {
                    clusters.Add(b);
                }
            }

            hint.ClusterCount = clusters.Count;
            double totalSpanX = Math.Max(1.0, globalMaxX - globalMinX);

            for (int i = 1; i < clusters.Count; i++)
            {
                var baseC = clusters[i - 1];
                var supC = clusters[i];
                double baseH = Math.Max(8.0, baseC.MaxY - baseC.MinY);
                double supH = Math.Max(4.0, supC.MaxY - supC.MinY);
                double gapX = supC.MinX - baseC.MaxX;

                // Elevated small cluster sitting right next to top-right shoulder of preceding character
                bool closeHorizontally = gapX >= -baseH * 0.35 && gapX <= baseH * 1.1;
                bool elevated = supC.MaxY <= baseC.MinY + baseH * 0.72 && supC.MinY <= baseC.MinY + baseH * 0.25;
                bool smallerOrSimilar = supH <= baseH * 0.88;

                if (closeHorizontally && elevated && smallerOrSimilar)
                {
                    hint.HasElevatedSuperscript = true;
                    hint.SuperscriptRelativeX = (supC.MinX - globalMinX) / totalSpanX;
                    break;
                }
            }

            return hint;
        }

        /// <summary>
        /// Converts LaTeX math strings emitted by end-to-end formula OCR models (e.g. Pix2Text-MFR)
        /// into standard ASCII math expression syntax before general handwriting cleanup.
        /// </summary>
        public static string NormalizeLatexFormula(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = raw.Trim();

            // Strip outer $...$ or \(...\) math delimiters
            s = s.Trim('$');
            s = Regex.Replace(s, @"^\\\(|\\\)$|^\\\[|\\\]$", string.Empty);

            // Convert \operatorname { c o s }, \mathrm { s i n }, \text { t a n } etc. into compact tokens
            s = Regex.Replace(s, @"\\(?:operatorname\*?|mathrm|text|mathbf|mathit|mathsf)\s*\{([^{}]*)\}",
                m => Regex.Replace(m.Groups[1].Value, @"\s+", string.Empty));

            // Remove sizing & spacing commands
            s = Regex.Replace(s, @"\\(?:left|right|big|Big|bigg|Bigg|displaystyle|textstyle|scriptstyle|quad|qquad|limits|nolimits)\b", string.Empty);
            s = Regex.Replace(s, @"\\[,;:!\s]", string.Empty);

            // Convert \frac { num } { den } -> ((num)/(den)) (supports nested fractions)
            s = ReplaceLatexBinaryCommand(s, @"\frac", (num, den) => "((" + num + ")/(" + den + "))");
            s = ReplaceLatexBinaryCommand(s, @"\dfrac", (num, den) => "((" + num + ")/(" + den + "))");
            s = ReplaceLatexBinaryCommand(s, @"\tfrac", (num, den) => "((" + num + ")/(" + den + "))");

            // Convert \sqrt { expr } -> sqrt(expr)
            s = ReplaceLatexUnaryCommand(s, @"\sqrt", arg => "sqrt(" + arg + ")");

            // Standard LaTeX math commands
            s = Regex.Replace(s, @"\\(sin|cos|tan|abs|ln|log|exp)\b", "$1", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\\pi\b", "pi", RegexOptions.IgnoreCase);
            // Handwritten delimiter & Greek lookalikes frequently emitted by formula OCR models
            // e.g. hand-drawn '(' -> \langle, ')' -> \rangle, cursive 'x' -> \chi, handwritten 's' -> \varsigma
            s = Regex.Replace(s, @"\\(?:langle|lbrace|lfloor|lceil)\b", "(");
            s = Regex.Replace(s, @"\\(?:rangle|rbrace|rfloor|rceil)\b", ")");
            s = Regex.Replace(s, @"\\chi\b", "x", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\\varsigma\b", "s");
            s = Regex.Replace(s, @"\\iota\b", "i");
            s = Regex.Replace(s, @"\\eta\b", "n");
            s = Regex.Replace(s, @"\\tau\b(?=\s*a\s*n)", "t");
            // Straight-crossed handwritten 'x' is frequently emitted as \times by formula OCR models.
            // Treat \times as variable 'x' whenever it cannot be a binary multiplication operator
            // (e.g. "2 \times + 1", "\times ^ { 2 }", "\sin ( \times )", "y = 2 \times").
            s = Regex.Replace(s, @"(?<=^|[=+\-*/(^,])(\s*)\\times\b", "$1x");
            s = Regex.Replace(s, @"\\times\b(?=\s*(?:$|[+\-^)=,]))", "x");
            // Keep remaining \times between two operands (e.g. "2 \times x", "2 \times \sin(x)") as '*'
            s = Regex.Replace(s, @"\\(?:cdot|times|ast)\b", "*");
            s = Regex.Replace(s, @"\\div\b", "/");
            s = Regex.Replace(s, @"\\(?:pm|mp)\b", "+");

            // Exponents: ^ { 2 } -> ^2, ^ { - 1 } -> ^(-1)
            s = Regex.Replace(s, @"\^\s*\{\s*([0-9])\s*\}", "^$1");
            s = Regex.Replace(s, @"\^\s*\{([^{}]*)\}", m => "^(" + Regex.Replace(m.Groups[1].Value, @"\s+", string.Empty) + ")");

            // Remove remaining simple grouping braces { ... }
            s = s.Replace("{", string.Empty).Replace("}", string.Empty);

            // Strip any unrecognized leftover LaTeX control words (e.g. \quad-like tokens)
            s = Regex.Replace(s, @"\\[a-zA-Z]+", string.Empty);

            // Fix OCR confusion where standalone vertical stroke '1' is emitted as 'I' or '|' after an operator
            // e.g. "y = 2 \sin(x) + I" -> "y = 2 sin(x) + 1".
            // Preserve '|' when balanced absolute-value bars (even count >= 2) are present (e.g. "| x - 1 |").
            int pipeCount = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '|') pipeCount++;
            }
            bool preservePipes = pipeCount >= 2 && (pipeCount % 2 == 0);
            string verticalBarPattern = preservePipes
                ? @"(?<=^|[=+\-*/(,\s])I(?=$|[+\-*/),\s])"
                : @"(?<=^|[=+\-*/(,\s])(?:I|\|)(?=$|[+\-*/),\s])";
            s = Regex.Replace(s, verticalBarPattern, "1");

            return s;
        }

        private static string ReplaceLatexBinaryCommand(string input, string command, Func<string, string, string> formatter)
        {
            string s = input;
            int guard = 0;
            while (guard++ < 16)
            {
                int idx = s.IndexOf(command, StringComparison.Ordinal);
                if (idx < 0) break;
                int pos = idx + command.Length;
                if (!TryReadBraceGroup(s, ref pos, out string first) ||
                    !TryReadBraceGroup(s, ref pos, out string second))
                {
                    break;
                }
                s = s.Substring(0, idx) + formatter(first.Trim(), second.Trim()) + s.Substring(pos);
            }
            return s;
        }

        private static string ReplaceLatexUnaryCommand(string input, string command, Func<string, string> formatter)
        {
            string s = input;
            int guard = 0;
            while (guard++ < 16)
            {
                int idx = s.IndexOf(command, StringComparison.Ordinal);
                if (idx < 0) break;
                int pos = idx + command.Length;
                if (!TryReadBraceGroup(s, ref pos, out string arg))
                    break;
                s = s.Substring(0, idx) + formatter(arg.Trim()) + s.Substring(pos);
            }
            return s;
        }

        private static bool TryReadBraceGroup(string s, ref int pos, out string content)
        {
            content = null;
            while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;
            if (pos >= s.Length) return false;
            if (s[pos] != '{')
            {
                // Single-char argument like \frac 1 2
                content = s[pos].ToString();
                pos++;
                return true;
            }

            int start = pos + 1;
            int depth = 0;
            for (int i = pos; i < s.Length; i++)
            {
                if (s[i] == '{') depth++;
                else if (s[i] == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        content = s.Substring(start, i - start);
                        pos = i + 1;
                        return true;
                    }
                }
            }
            return false;
        }

        public static string NormalizeRawMathText(string raw, bool hasElevatedSuperscriptHint = false)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = NormalizeLatexFormula(raw);
            s = s.Replace(" ", string.Empty);

            foreach (var (pattern, replacement) in MathCorrections)
                s = pattern.Replace(s, replacement);

            // Normalize uppercase X to lowercase x, uppercase Y= to y=
            s = Regex.Replace(s, @"^Y=", "y=");
            s = Regex.Replace(s, @"(?<![a-zA-Z])X(?![a-zA-Z])", "x");
            // Handle common handwritten "y = 2 X + 1" where X is between digit and operator
            s = Regex.Replace(s, @"(?<=[\d\+\-\(\)\*])X", "x");
            s = Regex.Replace(s, @"X(?=[\+\-\)\^23])", "x");

            // Handle "x2" anywhere when superscript geometry was detected
            if (hasElevatedSuperscriptHint)
            {
                s = Regex.Replace(s, @"x2(?![0-9])", "x^2");
                // Also handle when "x²" was misread as "x?" or "x'" or "xz"
                s = Regex.Replace(s, @"x[zZ](?=$|[+\-])", "x^2");
            }

            // Ensure leading y= is stripped for expression validation, then keep clean form
            string rhs = MathFunctionExpression.CleanSource(s);
            return rhs;
        }

        public static FunctionRecognitionResult BuildCandidates(
            IEnumerable<string> rawHypotheses,
            IReadOnlyList<HandwritingStroke2D> strokes = null)
        {
            StrokeSuperscriptHint supHint = DetectSuperscriptHint(strokes);
            var rawList = (rawHypotheses ?? Array.Empty<string>())
                .Where(h => !string.IsNullOrWhiteSpace(h))
                .ToList();
            string rawSummary = string.Join(" / ", rawList.Take(4));

            var scored = new List<FunctionRecognitionCandidate>();
            var seenPrinted = new HashSet<string>(StringComparer.Ordinal);

            void TryAdd(string rawSrc, string exprText, double confidence)
            {
                if (string.IsNullOrWhiteSpace(exprText)) return;
                if (!MathFunctionExpression.TryParse(exprText, out _)) return;
                try
                {
                    FunctionCurveState curve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve(exprText);
                    string printed = FunctionFamilyAnalyzer.FormatPrintedFormula(curve);
                    if (!seenPrinted.Add(printed)) return;
                    scored.Add(new FunctionRecognitionCandidate(
                        rawSrc, exprText, printed, curve.Family, confidence, curve));
                }
                catch
                {
                }
            }

            for (int i = 0; i < rawList.Count; i++)
            {
                string raw = rawList[i];
                double baseScore = Math.Max(0.45, 0.96 - i * 0.10);
                string norm = NormalizeRawMathText(raw, supHint.HasElevatedSuperscript);
                TryAdd(raw, norm, baseScore);

                // Generate smart mathematical disambiguation alternatives (only for pure quadratic, not cubic/higher polynomials)
                if (norm.Contains("x^2") && !norm.Contains("^3") && !norm.Contains("^4"))
                {
                    // Alternative: linear if 2 wasn't actually superscript (skip degenerate constant cancellations like 2x - 2x)
                    string linAlt = norm.Replace("x^2", "2x");
                    if (MathFunctionExpression.TryParse(linAlt, out _))
                    {
                        var testCurve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve(linAlt);
                        if (testCurve.Family != FunctionFamily.Linear || Math.Abs(testCurve.GetParam("k")) > 1e-5)
                            TryAdd(raw, linAlt, baseScore - 0.14);
                    }
                }
                else if (Regex.IsMatch(norm, @"\b2\*?x\b") && supHint.HasElevatedSuperscript)
                {
                    // Superscript geometry strongly suggests x^2!
                    TryAdd(raw, Regex.Replace(norm, @"\b2\*?x\b", "x^2"), baseScore + 0.05);
                }

                if (norm.Contains("sin("))
                    TryAdd(raw, norm.Replace("sin(", "cos("), baseScore - 0.16);
                else if (norm.Contains("cos("))
                    TryAdd(raw, norm.Replace("cos(", "sin("), baseScore - 0.16);
            }

            scored = scored.OrderByDescending(c => c.Confidence).ToList();
            bool hasStrongK12 = scored.Any(c =>
                c.Family != FunctionFamily.General && c.Confidence >= 0.75);
            if (hasStrongK12)
            {
                // Drop noisy General fallback candidates with accidental parameter letters (e.g. "2x+i", "(0six)")
                scored = scored
                    .Where(c => c.Family != FunctionFamily.General ||
                                c.CurveState.Parameters.Count == 0 ||
                                FunctionFamilyAnalyzer.IsParameterizedCubic(c.CurveState))
                    .ToList();
            }
            scored = scored.Take(4).ToList();
            if (scored.Count == 0)
            {
                return new FunctionRecognitionResult(
                    false,
                    Array.Empty<FunctionRecognitionCandidate>(),
                    rawSummary,
                    "未能从笔迹中识别出标准函数表达式，请写清晰些（如 y = 2x + 1、y = x² - 2x、y = 2sin(x)）或点击快捷示例。");
            }

            return new FunctionRecognitionResult(true, scored, rawSummary);
        }
    }
}
