using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using FunctionGraph.Core.Models;
using FunctionGraph.Core.Recognition;

namespace FunctionGraph.Wpf
{
    /// <summary>
    /// Optional pluggable end-to-end offline formula recognizer (e.g. local Pix2Text-MFR ONNX model)
    /// that converts the full set of handwriting strokes directly into LaTeX / math expressions
    /// without coupling FunctionGraph.Wpf to ONNX Runtime.
    /// </summary>
    public delegate IReadOnlyList<string> MathFormulaImageRecognizerDelegate(
        IReadOnlyList<HandwritingStroke2D> strokes,
        CancellationToken cancellationToken);

    /// <summary>
    /// Offline mathematical handwriting recognizer backed by a pluggable end-to-end neural
    /// math formula recognizer (primary when registered) and Windows 10/11 built-in WinRT
    /// <c>Windows.UI.Input.Inking.InkRecognizerContainer</c> + spatial character-cluster
    /// segmentation + <see cref="MathHandwritingNormalizer"/> as fallback.
    /// </summary>
    public sealed class WindowsInkMathRecognizer
    {
        public static MathFormulaImageRecognizerDelegate CustomFormulaRecognizer { get; set; }
        private sealed class StrokeCluster
        {
            public List<HandwritingStroke2D> Strokes { get; } = new List<HandwritingStroke2D>();
            public double MinX { get; set; }
            public double MaxX { get; set; }
            public double MinY { get; set; }
            public double MaxY { get; set; }
            public bool IsSuperscript { get; set; }
            public double Width => Math.Max(1.0, MaxX - MinX);
            public double Height => Math.Max(1.0, MaxY - MinY);
            public double CenterX => (MinX + MaxX) * 0.5;
            public double CenterY => (MinY + MaxY) * 0.5;
        }

        private sealed class WinRtInkContext
        {
            public object RecognizerContainer;
            public Type StrokeContainerType;
            public object StrokeBuilder;
            public MethodInfo CreateStrokeMethod;
            public MethodInfo AddStrokeMethod;
            public MethodInfo RecognizeMethod;
            public object TargetAll;
            public Type WinRtPointType;
            public ConstructorInfo PointCtor;
            public MethodInfo GetTextCandidatesMethod;
            public bool IsEnglishRecognizer;
        }

        private static readonly Dictionary<string, string[]> SymbolLookalikeMap =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["二"] = new[] { "=" },
                ["＝"] = new[] { "=" },
                ["十"] = new[] { "+", "t" },
                ["＋"] = new[] { "+" },
                ["一"] = new[] { "-" },
                ["—"] = new[] { "-" },
                ["–"] = new[] { "-" },
                ["－"] = new[] { "-" },
                ["−"] = new[] { "-" },
                ["丨"] = new[] { "1", "i" },
                ["|"] = new[] { "1", "i" },
                ["l"] = new[] { "1", "i" },
                ["I"] = new[] { "1", "i" },
                ["L"] = new[] { "1" },
                ["×"] = new[] { "x" },
                ["✕"] = new[] { "x" },
                ["✖"] = new[] { "x" },
                ["㐅"] = new[] { "x" },
                ["乂"] = new[] { "x" },
                ["X"] = new[] { "x" },
                ["Y"] = new[] { "y" },
                ["V"] = new[] { "y" },
                ["v"] = new[] { "y" },
                ["（"] = new[] { "(" },
                ["）"] = new[] { ")" },
                ["【"] = new[] { "(" },
                ["】"] = new[] { ")" },
                ["〔"] = new[] { "(" },
                ["〕"] = new[] { ")" },
                ["C"] = new[] { "c", "(" },
                ["〇"] = new[] { "0", "o" },
                ["O"] = new[] { "o", "0" },
                ["o"] = new[] { "o", "0" },
                ["0"] = new[] { "0", "o" },
                ["S"] = new[] { "s", "5" },
                ["s"] = new[] { "s", "5" },
                ["5"] = new[] { "5", "s" },
                ["Z"] = new[] { "2" },
                ["z"] = new[] { "2" },
                ["乙"] = new[] { "2" },
                ["工"] = new[] { "2", "=" },
                ["n"] = new[] { "n" },
                ["N"] = new[] { "n" },
                ["冂"] = new[] { "n" },
                ["八"] = new[] { "n", "x" },
                ["t"] = new[] { "t", "+" },
                ["T"] = new[] { "t", "+" },
                ["f"] = new[] { "t", "+" },
                ["a"] = new[] { "a" },
                ["A"] = new[] { "a" },
                ["i"] = new[] { "i", "1" },
                ["."] = new[] { "." },
                ["。"] = new[] { "0", "o" },
                ["π"] = new[] { "pi" },
                ["Π"] = new[] { "pi" },
                ["兀"] = new[] { "pi" },
                ["元"] = new[] { "pi" },
                ["丌"] = new[] { "pi" }
            };

        public static bool IsInkRecognizerAvailable(out string description)
        {
            if (CustomFormulaRecognizer != null)
            {
                description = "离线手写识别就绪";
                return true;
            }
            description = "未检测到离线手写识别器";
            try
            {
                Type containerType = Type.GetType(
                    "Windows.UI.Input.Inking.InkRecognizerContainer, Windows.UI.Input.Inking, ContentType=WindowsRuntime");
                if (containerType == null) return false;

                object container = Activator.CreateInstance(containerType);
                MethodInfo getRecognizers = containerType.GetMethod("GetRecognizers", Type.EmptyTypes);
                var list = getRecognizers?.Invoke(container, null) as IEnumerable;
                var names = new List<string>();
                if (list != null)
                {
                    foreach (object rec in list)
                    {
                        string name = rec?.GetType().GetProperty("Name")?.GetValue(rec) as string;
                        if (!string.IsNullOrWhiteSpace(name))
                            names.Add(name);
                    }
                }

                if (names.Count == 0) return false;
                description = names[0];
                return true;
            }
            catch
            {
                return false;
            }
        }

        public Task<FunctionRecognitionResult> RecognizeStrokesAsync(
            IReadOnlyList<HandwritingStroke2D> strokes,
            CancellationToken cancellationToken = default)
        {
            if (strokes == null || strokes.Count == 0)
            {
                return Task.FromResult(new FunctionRecognitionResult(
                    false,
                    Array.Empty<FunctionRecognitionCandidate>(),
                    string.Empty,
                    "请先在左侧手写区写下函数公式（如 y = 2x + 1、y = x² − 2x、y = 2sin(x)）。"));
            }

            return Task.Run(() => RecognizeStrokesCore(strokes, cancellationToken), cancellationToken);
        }

        private static FunctionRecognitionResult RecognizeStrokesCore(
            IReadOnlyList<HandwritingStroke2D> strokes,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rawHypotheses = new List<string>();

            // 1. Primary path: Pluggable end-to-end offline neural math formula recognizer (e.g. Pix2Text-MFR ONNX)
            MathFormulaImageRecognizerDelegate formulaRecognizer = CustomFormulaRecognizer;
            if (formulaRecognizer != null)
            {
                try
                {
                    IReadOnlyList<string> neuralHypotheses = formulaRecognizer(strokes, cancellationToken);
                    if (neuralHypotheses != null)
                    {
                        foreach (string h in neuralHypotheses)
                        {
                            if (!string.IsNullOrWhiteSpace(h) && !rawHypotheses.Contains(h))
                                rawHypotheses.Add(h);
                        }
                    }

                    if (rawHypotheses.Count > 0)
                    {
                        FunctionRecognitionResult primaryResult = MathHandwritingNormalizer.BuildCandidates(rawHypotheses, strokes);
                        if (primaryResult.Success)
                            return primaryResult;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // Fall through cleanly to WinRT Ink backup
                }
            }

            // 2. Secondary backup (WinRT Ink when end-to-end model is not installed or failed to parse)
            try
            {
                List<string> inkHypotheses = RecognizeViaWinRtInk(strokes, cancellationToken);
                foreach (string h in inkHypotheses)
                {
                    if (!string.IsNullOrWhiteSpace(h) && !rawHypotheses.Contains(h))
                        rawHypotheses.Add(h);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Continue gracefully so normalizer returns clear guidance if WinRT ink is unavailable.
            }

            return MathHandwritingNormalizer.BuildCandidates(rawHypotheses, strokes);
        }

        private static List<string> RecognizeViaWinRtInk(
            IReadOnlyList<HandwritingStroke2D> strokes,
            CancellationToken cancellationToken)
        {
            var results = new List<string>();
            WinRtInkContext ctx = TryCreateContext();
            if (ctx == null) return results;

            // 1. Primary strategy (works cleanly even when ONLY Chinese Windows Ink recognizer is installed):
            // Segment strokes into per-character spatial clusters, preserve superscripts explicitly as "^2"/"^3",
            // recognize each isolated symbol, filter to valid math tokens, and beam-assemble full equations.
            List<StrokeCluster> clusters = SegmentStrokeClusters(strokes);
            if (clusters.Count > 0)
            {
                var tokenGroups = new List<List<string>>();
                foreach (StrokeCluster cluster in clusters)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    List<string> rawCands = RecognizeStrokeGroup(ctx, cluster.Strokes, cancellationToken);
                    List<string> mathTokens = ExtractMathTokensForCluster(cluster, rawCands);
                    if (mathTokens.Count > 0)
                    {
                        if (cluster.IsSuperscript)
                        {
                            // Prefix explicit exponent caret for elevated small superscript clusters
                            var supTokens = new List<string>();
                            foreach (string t in mathTokens)
                            {
                                if (t == "2" || t == "3")
                                    supTokens.Add("^" + t);
                            }
                            if (supTokens.Count == 0)
                                supTokens.Add("^2");
                            tokenGroups.Add(supTokens);
                        }
                        else
                        {
                            tokenGroups.Add(mathTokens);
                        }
                    }
                }

                if (tokenGroups.Count > 0)
                {
                    List<string> assembled = AssembleMathBeams(tokenGroups, maxBeams: 18);
                    foreach (string line in assembled)
                    {
                        if (!string.IsNullOrWhiteSpace(line) && !results.Contains(line))
                            results.Add(line);
                    }
                }
            }

            // 2. Secondary strategy: whole-line recognition (especially helpful when English recognizer is present)
            if (ctx.IsEnglishRecognizer || results.Count == 0)
            {
                List<string> wholeLine = RecognizeStrokeGroup(ctx, strokes, cancellationToken);
                foreach (string h in wholeLine)
                {
                    if (!string.IsNullOrWhiteSpace(h) && !results.Contains(h))
                        results.Add(h);
                }
            }

            return results;
        }

        private static WinRtInkContext TryCreateContext()
        {
            Type containerType = Type.GetType(
                "Windows.UI.Input.Inking.InkRecognizerContainer, Windows.UI.Input.Inking, ContentType=WindowsRuntime");
            Type strokeContainerType = Type.GetType(
                "Windows.UI.Input.Inking.InkStrokeContainer, Windows.UI.Input.Inking, ContentType=WindowsRuntime");
            Type strokeBuilderType = Type.GetType(
                "Windows.UI.Input.Inking.InkStrokeBuilder, Windows.UI.Input.Inking, ContentType=WindowsRuntime");
            Type targetEnumType = Type.GetType(
                "Windows.UI.Input.Inking.InkRecognitionTarget, Windows.UI.Input.Inking, ContentType=WindowsRuntime");

            if (containerType == null || strokeContainerType == null || strokeBuilderType == null ||
                targetEnumType == null)
            {
                return null;
            }

            object recognizerContainer = Activator.CreateInstance(containerType);
            bool isEnglish = SelectPreferredRecognizer(containerType, recognizerContainer);

            object strokeBuilder = Activator.CreateInstance(strokeBuilderType);
            MethodInfo createStrokeMethod = strokeBuilderType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "CreateStroke" && m.GetParameters().Length == 1);
            MethodInfo addStrokeMethod = strokeContainerType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "AddStroke" && m.GetParameters().Length == 1);
            MethodInfo recognizeMethod = containerType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "RecognizeAsync" && m.GetParameters().Length == 2);

            if (createStrokeMethod == null || addStrokeMethod == null || recognizeMethod == null)
                return null;

            // Resolve Windows.Foundation.Point directly from CreateStroke's parameter generic argument
            // so the WinRT Type identity matches CreateStroke(IEnumerable<Point>) identically in .NET Framework 4.8.
            Type paramEnumerableType = createStrokeMethod.GetParameters()[0].ParameterType;
            Type winRtPointType = paramEnumerableType.IsGenericType
                ? paramEnumerableType.GetGenericArguments()[0]
                : Type.GetType("Windows.Foundation.Point, Windows.Foundation, ContentType=WindowsRuntime");
            if (winRtPointType == null) return null;

            Type recResultType = Type.GetType(
                "Windows.UI.Input.Inking.InkRecognitionResult, Windows.UI.Input.Inking, ContentType=WindowsRuntime");

            return new WinRtInkContext
            {
                RecognizerContainer = recognizerContainer,
                StrokeContainerType = strokeContainerType,
                StrokeBuilder = strokeBuilder,
                CreateStrokeMethod = createStrokeMethod,
                AddStrokeMethod = addStrokeMethod,
                RecognizeMethod = recognizeMethod,
                TargetAll = Enum.Parse(targetEnumType, "All"),
                WinRtPointType = winRtPointType,
                PointCtor = winRtPointType.GetConstructor(new[] { typeof(double), typeof(double) }),
                GetTextCandidatesMethod = recResultType?.GetMethod("GetTextCandidates", Type.EmptyTypes),
                IsEnglishRecognizer = isEnglish
            };
        }

        private static List<string> RecognizeStrokeGroup(
            WinRtInkContext ctx,
            IReadOnlyList<HandwritingStroke2D> strokes,
            CancellationToken cancellationToken)
        {
            var results = new List<string>();
            if (strokes == null || strokes.Count == 0) return results;

            object strokeContainer = Activator.CreateInstance(ctx.StrokeContainerType);
            int addedCount = 0;

            foreach (HandwritingStroke2D s in strokes)
            {
                if (s?.Points == null || s.Points.Count == 0) continue;
                int count = s.Points.Count == 1 ? 2 : s.Points.Count;
                Array pointArray = Array.CreateInstance(ctx.WinRtPointType, count);
                for (int idx = 0; idx < s.Points.Count; idx++)
                {
                    HandwritingPoint2D pt = s.Points[idx];
                    object wp = ctx.PointCtor != null
                        ? ctx.PointCtor.Invoke(new object[] { pt.X, pt.Y })
                        : CreatePointFallback(ctx.WinRtPointType, pt.X, pt.Y);
                    pointArray.SetValue(wp, idx);
                }

                if (s.Points.Count == 1)
                {
                    HandwritingPoint2D pt = s.Points[0];
                    object wp = ctx.PointCtor != null
                        ? ctx.PointCtor.Invoke(new object[] { pt.X + 1.0, pt.Y + 0.5 })
                        : CreatePointFallback(ctx.WinRtPointType, pt.X + 1.0, pt.Y + 0.5);
                    pointArray.SetValue(wp, 1);
                }

                object inkStroke = ctx.CreateStrokeMethod.Invoke(ctx.StrokeBuilder, new object[] { pointArray });
                if (inkStroke != null)
                {
                    ctx.AddStrokeMethod.Invoke(strokeContainer, new[] { inkStroke });
                    addedCount++;
                }
            }

            if (addedCount == 0) return results;

            object asyncOp = ctx.RecognizeMethod.Invoke(ctx.RecognizerContainer, new[] { strokeContainer, ctx.TargetAll });
            object recognitionResults = AwaitWinRtOperation(asyncOp, ctx.RecognizeMethod.ReturnType, cancellationToken);

            var wordCandidateGroups = new List<List<string>>();
            if (recognitionResults is IEnumerable enumerable)
            {
                foreach (object item in enumerable)
                {
                    MethodInfo method = ctx.GetTextCandidatesMethod ?? item?.GetType().GetMethod("GetTextCandidates", Type.EmptyTypes);
                    if (method == null) continue;
                    var candidates = method.Invoke(item, null) as IEnumerable;
                    var group = new List<string>();
                    if (candidates != null)
                    {
                        foreach (object cand in candidates)
                        {
                            string text = cand as string;
                            if (!string.IsNullOrWhiteSpace(text) && group.Count < 8)
                                group.Add(text.Trim());
                        }
                    }

                    if (group.Count > 0)
                        wordCandidateGroups.Add(group);
                }
            }

            if (wordCandidateGroups.Count == 0) return results;

            if (wordCandidateGroups.Count == 1)
                return wordCandidateGroups[0];

            var beams = new List<string> { string.Empty };
            foreach (List<string> group in wordCandidateGroups)
            {
                var nextBeams = new List<string>();
                foreach (string prefix in beams)
                {
                    int limit = Math.Min(group.Count, 3);
                    for (int i = 0; i < limit; i++)
                    {
                        string combined = string.IsNullOrEmpty(prefix) ? group[i] : prefix + group[i];
                        nextBeams.Add(combined);
                        if (nextBeams.Count >= 12) break;
                    }
                    if (nextBeams.Count >= 12) break;
                }
                beams = nextBeams;
            }

            foreach (string h in beams)
            {
                if (!string.IsNullOrWhiteSpace(h) && !results.Contains(h))
                    results.Add(h);
            }

            return results;
        }

        /// <summary>
        /// Segments raw handwriting strokes into left-to-right character clusters, merging multi-stroke
        /// characters (y, =, x, +, t, i with dot) while keeping right-shoulder superscripts (x², x³) separate.
        /// </summary>
        private static List<StrokeCluster> SegmentStrokeClusters(IReadOnlyList<HandwritingStroke2D> strokes)
        {
            var items = new List<(HandwritingStroke2D Stroke, double MinX, double MaxX, double MinY, double MaxY)>();
            foreach (HandwritingStroke2D s in strokes)
            {
                if (s?.Points == null || s.Points.Count == 0) continue;
                double minX = s.Points.Min(p => p.X);
                double maxX = s.Points.Max(p => p.X);
                double minY = s.Points.Min(p => p.Y);
                double maxY = s.Points.Max(p => p.Y);
                items.Add((s, minX, maxX, minY, maxY));
            }

            if (items.Count == 0) return new List<StrokeCluster>();
            items.Sort((a, b) => a.MinX.CompareTo(b.MinX));

            var clusters = new List<StrokeCluster>();
            foreach (var it in items)
            {
                double w = Math.Max(1.0, it.MaxX - it.MinX);
                double h = Math.Max(1.0, it.MaxY - it.MinY);
                double cx = (it.MinX + it.MaxX) * 0.5;
                double cy = (it.MinY + it.MaxY) * 0.5;

                // Try merging into an existing overlapping cluster (handles out-of-order strokes like dot of 'i' or cross of 't'/'+'/'='/'n')
                // Pad horizontal intervals by half a pen width (4px) so perfectly vertical stems (MinX == MaxX) overlap their cross/arch strokes!
                const double penPad = 4.0;
                StrokeCluster target = null;
                foreach (StrokeCluster c in clusters)
                {
                    double overlapX = Math.Min(c.MaxX + penPad, it.MaxX + penPad) - Math.Max(c.MinX - penPad, it.MinX - penPad);
                    double minW = Math.Max(penPad * 2.0, Math.Min(c.Width + penPad * 2.0, w + penPad * 2.0));
                    double overlapRatio = overlapX / minW;

                    // Vertical compatibility: strokes of the same glyph must also be vertically near each other
                    double verticalGap = Math.Max(0.0, Math.Max(it.MinY - c.MaxY, c.MinY - it.MaxY));
                    double maxAllowedVGap = Math.Max(18.0, Math.Max(c.Height, h) * 0.65);

                    // Dot of 'i' sitting directly above a vertical stem
                    bool isDotAboveStem = w <= 14 && h <= 14 &&
                                          Math.Abs(cx - c.CenterX) <= Math.Max(14, c.Width * 1.2) &&
                                          it.MaxY <= c.MinY + 12 && it.MaxY >= c.MinY - c.Height * 0.9;

                    // Stacked horizontal bars forming '=' (two non-touching flat strokes)
                    bool isStackedEqualsPair =
                        c.Strokes.Count == 1 &&
                        c.Width >= 12 && c.Height <= c.Width * 0.45 &&
                        w >= 12 && h <= w * 0.45 &&
                        overlapRatio >= 0.40 &&
                        verticalGap <= Math.Max(22.0, Math.Max(c.Width, w) * 0.75);

                    // Top bar of 'π' resting just above two vertical legs
                    bool isPiRoofOrLeg =
                        overlapRatio >= 0.25 &&
                        verticalGap <= 14.0 &&
                        ((w >= 14 && h <= w * 0.45 && c.Height >= c.Width * 1.1) ||
                         (c.Width >= 14 && c.Height <= c.Width * 0.45 && h >= w * 1.1));

                    // Right-shoulder elevated superscript (e.g. small '2' beside 'x') must NOT merge!
                    bool isRightShoulderSuperscript =
                        cx > c.CenterX + c.Width * 0.35 &&
                        cy < c.MinY + c.Height * 0.42 &&
                        h <= c.Height * 0.85 &&
                        (w > 8 || h > 8);

                    // Prevent non-touching superscript '2' and a '+' tucked directly underneath it from merging:
                    // multi-stroke glyphs (x, y, +, t, n) actually touch or come within ~10px!
                    bool strokesActuallyTouch =
                        overlapRatio > 0.15 &&
                        verticalGap <= maxAllowedVGap &&
                        MinStrokeToClusterDistance(it.Stroke, c.Strokes) <= 10.0;

                    if (isDotAboveStem || isStackedEqualsPair || isPiRoofOrLeg || (strokesActuallyTouch && !isRightShoulderSuperscript))
                    {
                        target = c;
                        break;
                    }
                }

                if (target != null)
                {
                    target.Strokes.Add(it.Stroke);
                    target.MinX = Math.Min(target.MinX, it.MinX);
                    target.MaxX = Math.Max(target.MaxX, it.MaxX);
                    target.MinY = Math.Min(target.MinY, it.MinY);
                    target.MaxY = Math.Max(target.MaxY, it.MaxY);
                }
                else
                {
                    var nc = new StrokeCluster
                    {
                        MinX = it.MinX,
                        MaxX = it.MaxX,
                        MinY = it.MinY,
                        MaxY = it.MaxY
                    };
                    nc.Strokes.Add(it.Stroke);
                    clusters.Add(nc);
                }
            }

            // Second pass: sort left-to-right and tag elevated small superscripts
            clusters.Sort((a, b) => a.MinX.CompareTo(b.MinX));
            for (int i = 1; i < clusters.Count; i++)
            {
                StrokeCluster prev = clusters[i - 1];
                StrokeCluster cur = clusters[i];
                double baseH = Math.Max(16.0, prev.Height);
                double gapX = cur.MinX - prev.MaxX;

                bool closeRight = gapX >= -baseH * 0.35 && gapX <= baseH * 1.15 && cur.CenterX > prev.CenterX + prev.Width * 0.3;
                bool elevated = cur.MaxY <= prev.MinY + baseH * 0.72 && cur.MinY <= prev.MinY + baseH * 0.25;
                bool smaller = cur.Height <= baseH * 0.85 && (cur.Width >= 6 || cur.Height >= 8);
                if (closeRight && elevated && smaller)
                    cur.IsSuperscript = true;
            }

            return clusters;
        }

        private static double MinStrokeToClusterDistance(
            HandwritingStroke2D stroke,
            IReadOnlyList<HandwritingStroke2D> clusterStrokes)
        {
            double bestSq = double.MaxValue;
            if (stroke?.Points == null || stroke.Points.Count == 0) return bestSq;

            foreach (HandwritingStroke2D other in clusterStrokes)
            {
                if (other?.Points == null || other.Points.Count == 0) continue;
                int n1 = stroke.Points.Count;
                int n2 = other.Points.Count;

                // Check segment intersections / segment-to-segment distance for crisp contact detection
                int seg1Count = Math.Max(1, n1 - 1);
                int seg2Count = Math.Max(1, n2 - 1);
                for (int i = 0; i < seg1Count; i++)
                {
                    HandwritingPoint2D a0 = stroke.Points[i];
                    HandwritingPoint2D a1 = stroke.Points[Math.Min(i + 1, n1 - 1)];
                    for (int j = 0; j < seg2Count; j++)
                    {
                        HandwritingPoint2D b0 = other.Points[j];
                        HandwritingPoint2D b1 = other.Points[Math.Min(j + 1, n2 - 1)];
                        double dSq = SegmentToSegmentDistanceSquared(a0.X, a0.Y, a1.X, a1.Y, b0.X, b0.Y, b1.X, b1.Y);
                        if (dSq < bestSq)
                        {
                            bestSq = dSq;
                            if (bestSq <= 1.0) return Math.Sqrt(bestSq);
                        }
                    }
                }
            }

            return Math.Sqrt(bestSq);
        }

        private static double SegmentToSegmentDistanceSquared(
            double ax, double ay, double bx, double by,
            double cx, double cy, double dx, double dy)
        {
            if (SegmentsIntersect(ax, ay, bx, by, cx, cy, dx, dy))
                return 0.0;

            double d1 = PointToSegmentDistanceSquared(ax, ay, cx, cy, dx, dy);
            double d2 = PointToSegmentDistanceSquared(bx, by, cx, cy, dx, dy);
            double d3 = PointToSegmentDistanceSquared(cx, cy, ax, ay, bx, by);
            double d4 = PointToSegmentDistanceSquared(dx, dy, ax, ay, bx, by);
            return Math.Min(Math.Min(d1, d2), Math.Min(d3, d4));
        }

        private static bool SegmentsIntersect(
            double ax, double ay, double bx, double by,
            double cx, double cy, double dx, double dy)
        {
            double o1 = Cross(ax, ay, bx, by, cx, cy);
            double o2 = Cross(ax, ay, bx, by, dx, dy);
            double o3 = Cross(cx, cy, dx, dy, ax, ay);
            double o4 = Cross(cx, cy, dx, dy, bx, by);
            return ((o1 > 0 && o2 < 0) || (o1 < 0 && o2 > 0)) &&
                   ((o3 > 0 && o4 < 0) || (o3 < 0 && o4 > 0));
        }

        private static double Cross(double ax, double ay, double bx, double by, double px, double py) =>
            (bx - ax) * (py - ay) - (by - ay) * (px - ax);

        private static double PointToSegmentDistanceSquared(double px, double py, double ax, double ay, double bx, double by)
        {
            double vx = bx - ax;
            double vy = by - ay;
            double lenSq = vx * vx + vy * vy;
            if (lenSq < 1e-9)
            {
                double dx = px - ax, dy = py - ay;
                return dx * dx + dy * dy;
            }
            double t = ((px - ax) * vx + (py - ay) * vy) / lenSq;
            if (t < 0.0) t = 0.0;
            else if (t > 1.0) t = 1.0;
            double projX = ax + t * vx;
            double projY = ay + t * vy;
            double ex = px - projX;
            double ey = py - projY;
            return ex * ex + ey * ey;
        }

        private static List<string> ExtractMathTokensForCluster(StrokeCluster cluster, List<string> rawCandidates)
        {
            var tokens = new List<string>();
            void AddUnique(string t)
            {
                if (!string.IsNullOrEmpty(t) && !tokens.Contains(t) && tokens.Count < 4)
                    tokens.Add(t);
            }

            // Geometric fast-priors for unambiguous basic math operators
            if (IsGeometricEquals(cluster)) AddUnique("=");
            else if (IsGeometricMinus(cluster)) AddUnique("-");
            else if (IsGeometricPlus(cluster)) AddUnique("+");

            foreach (string raw in rawCandidates)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string trimmed = raw.Trim();
                if (SymbolLookalikeMap.TryGetValue(trimmed, out string[] mapped))
                {
                    foreach (string m in mapped) AddUnique(m);
                    continue;
                }

                if (trimmed.Length == 1)
                {
                    char c = trimmed[0];
                    if ((c >= '0' && c <= '9') || c == '+' || c == '-' || c == '=' || c == '(' || c == ')' || c == '.')
                    {
                        AddUnique(trimmed);
                    }
                    else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))
                    {
                        AddUnique(char.ToLowerInvariant(c).ToString());
                    }
                }
                else
                {
                    // Multi-char ASCII token (e.g. "sin", "cos", "tan", "2x")
                    bool allAsciiMath = trimmed.All(c =>
                        (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                        c == '+' || c == '-' || c == '=' || c == '(' || c == ')' || c == '.');
                    if (allAsciiMath)
                        AddUnique(trimmed.ToLowerInvariant());
                }
            }

            // Geometric parenthesis fallback if recognizer returned punctuation/curved Hanzi
            if (tokens.Count == 0 && cluster.Strokes.Count == 1 && cluster.Height > cluster.Width * 1.7)
            {
                HandwritingStroke2D s = cluster.Strokes[0];
                if (s.Points.Count >= 3)
                {
                    double midX = s.Points[s.Points.Count / 2].X;
                    double endAvgX = (s.Points[0].X + s.Points[s.Points.Count - 1].X) * 0.5;
                    if (midX < endAvgX - 3) AddUnique("(");
                    else if (midX > endAvgX + 3) AddUnique(")");
                    else AddUnique("1");
                }
            }

            return tokens;
        }

        private static bool IsGeometricEquals(StrokeCluster cluster)
        {
            if (cluster.Strokes.Count != 2) return false;
            bool h0 = IsHorizontalStroke(cluster.Strokes[0]);
            bool h1 = IsHorizontalStroke(cluster.Strokes[1]);
            if (!h0 || !h1) return false;
            double y0 = cluster.Strokes[0].Points.Average(p => p.Y);
            double y1 = cluster.Strokes[1].Points.Average(p => p.Y);
            return Math.Abs(y0 - y1) >= 6;
        }

        private static bool IsGeometricMinus(StrokeCluster cluster)
        {
            return cluster.Strokes.Count == 1 && IsHorizontalStroke(cluster.Strokes[0]) && cluster.Width >= 14;
        }

        private static bool IsGeometricPlus(StrokeCluster cluster)
        {
            if (cluster.Strokes.Count != 2) return false;
            bool s0H = IsHorizontalStroke(cluster.Strokes[0]);
            bool s0V = IsVerticalStroke(cluster.Strokes[0]);
            bool s1H = IsHorizontalStroke(cluster.Strokes[1]);
            bool s1V = IsVerticalStroke(cluster.Strokes[1]);
            return (s0H && s1V) || (s0V && s1H);
        }

        private static bool IsHorizontalStroke(HandwritingStroke2D s)
        {
            if (s?.Points == null || s.Points.Count < 2) return false;
            double dx = s.Points.Max(p => p.X) - s.Points.Min(p => p.X);
            double dy = s.Points.Max(p => p.Y) - s.Points.Min(p => p.Y);
            return dx >= 12 && dy <= dx * 0.35;
        }

        private static bool IsVerticalStroke(HandwritingStroke2D s)
        {
            if (s?.Points == null || s.Points.Count < 2) return false;
            double dx = s.Points.Max(p => p.X) - s.Points.Min(p => p.X);
            double dy = s.Points.Max(p => p.Y) - s.Points.Min(p => p.Y);
            return dy >= 14 && dx <= dy * 0.35;
        }

        private static List<string> AssembleMathBeams(List<List<string>> tokenGroups, int maxBeams)
        {
            var beams = new List<(string Text, double Score)> { (string.Empty, 0.0) };
            for (int g = 0; g < tokenGroups.Count; g++)
            {
                List<string> group = tokenGroups[g];
                var next = new List<(string Text, double Score)>();
                foreach (var (prefix, score) in beams)
                {
                    int limit = Math.Min(group.Count, 3);
                    for (int i = 0; i < limit; i++)
                    {
                        string tok = group[i];
                        double bonus = 0.0;
                        // Context-aware trig letter disambiguation: s + (1|i) -> "si", si + n -> "sin", c + (0|o) -> "co"
                        if (prefix.EndsWith("s", StringComparison.Ordinal) && tok == "i") bonus += 0.6;
                        if (prefix.EndsWith("si", StringComparison.Ordinal) && tok == "n") bonus += 0.8;
                        if (prefix.EndsWith("c", StringComparison.Ordinal) && tok == "o") bonus += 0.6;
                        if (prefix.EndsWith("co", StringComparison.Ordinal) && tok == "s") bonus += 0.8;
                        if (prefix.EndsWith("t", StringComparison.Ordinal) && tok == "a") bonus += 0.5;
                        if (prefix.EndsWith("ta", StringComparison.Ordinal) && tok == "n") bonus += 0.8;
                        // After '=' or operator, prefer '1' over 'i' unless followed by 'n'
                        if ((prefix.EndsWith("=", StringComparison.Ordinal) || prefix.EndsWith("+", StringComparison.Ordinal) ||
                             prefix.EndsWith("-", StringComparison.Ordinal)) && tok == "1") bonus += 0.35;

                        next.Add((prefix + tok, score - i * 0.25 + bonus));
                    }
                }
                beams = next.OrderByDescending(b => b.Score).Take(maxBeams).ToList();
            }

            return beams.Select(b => b.Text).Distinct(StringComparer.Ordinal).ToList();
        }

        private static bool SelectPreferredRecognizer(Type containerType, object recognizerContainer)
        {
            try
            {
                MethodInfo getRecognizers = containerType.GetMethod("GetRecognizers", Type.EmptyTypes);
                MethodInfo setDefault = containerType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m => m.Name == "SetDefaultRecognizer" && m.GetParameters().Length == 1);
                if (getRecognizers == null || setDefault == null) return false;

                var recognizers = getRecognizers.Invoke(recognizerContainer, null) as IEnumerable;
                if (recognizers == null) return false;

                object english = null;
                object chinese = null;
                foreach (object r in recognizers)
                {
                    string name = r?.GetType().GetProperty("Name")?.GetValue(r) as string ?? string.Empty;
                    if (english == null && (name.IndexOf("English", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                            name.IndexOf("英语", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        english = r;
                    }
                    if (chinese == null && (name.IndexOf("Chinese", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                            name.IndexOf("中文", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        chinese = r;
                    }
                }

                object chosen = english ?? chinese;
                if (chosen != null)
                    setDefault.Invoke(recognizerContainer, new[] { chosen });
                return english != null;
            }
            catch
            {
                return false;
            }
        }

        private static object CreatePointFallback(Type winRtPointType, double x, double y)
        {
            object obj = Activator.CreateInstance(winRtPointType);
            winRtPointType.GetProperty("X")?.SetValue(obj, x);
            winRtPointType.GetProperty("Y")?.SetValue(obj, y);
            return obj;
        }

        private static object AwaitWinRtOperation(object asyncOp, Type asyncOpInterfaceType, CancellationToken cancellationToken)
        {
            if (asyncOp == null) throw new InvalidOperationException("WinRT 手写识别返回为空。");

            Type asyncInfoType = Type.GetType("Windows.Foundation.IAsyncInfo, Windows.Foundation, ContentType=WindowsRuntime")
                ?? asyncOpInterfaceType
                ?? asyncOp.GetType();
            PropertyInfo statusProp = asyncInfoType.GetProperty("Status")
                ?? asyncOpInterfaceType?.GetProperty("Status")
                ?? asyncOp.GetType().GetProperty("Status");
            PropertyInfo errorCodeProp = asyncInfoType.GetProperty("ErrorCode")
                ?? asyncOpInterfaceType?.GetProperty("ErrorCode")
                ?? asyncOp.GetType().GetProperty("ErrorCode");
            MethodInfo cancelMethod = asyncInfoType.GetMethod("Cancel")
                ?? asyncOpInterfaceType?.GetMethod("Cancel")
                ?? asyncOp.GetType().GetMethod("Cancel");
            MethodInfo getResults = asyncOpInterfaceType?.GetMethod("GetResults")
                ?? asyncOp.GetType().GetMethod("GetResults");

            if (statusProp == null || getResults == null)
                throw new NotSupportedException("无法访问 WinRT 异步识别结果接口。");

            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (true)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    try { cancelMethod?.Invoke(asyncOp, null); }
                    catch { }
                    cancellationToken.ThrowIfCancellationRequested();
                }

                string status = statusProp.GetValue(asyncOp)?.ToString() ?? string.Empty;
                if (string.Equals(status, "Completed", StringComparison.Ordinal))
                    return getResults.Invoke(asyncOp, null);
                if (string.Equals(status, "Error", StringComparison.Ordinal))
                {
                    Exception ex = errorCodeProp?.GetValue(asyncOp) as Exception;
                    throw ex ?? new InvalidOperationException("Windows 离线手写识别失败。");
                }
                if (string.Equals(status, "Canceled", StringComparison.Ordinal))
                    throw new OperationCanceledException();
                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException("Windows 离线手写识别超时。");

                Thread.Sleep(10);
            }
        }
    }
}
