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

        public static string NormalizeRawMathText(string raw, bool hasElevatedSuperscriptHint = false)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = raw.Trim();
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

                // Generate smart mathematical disambiguation alternatives
                if (norm.Contains("x^2"))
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
                    .Where(c => c.Family != FunctionFamily.General || c.CurveState.Parameters.Count == 0)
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
