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
    /// Zero-dependency offline mathematical handwriting recognizer backed by Windows 10/11 built-in
    /// WinRT <c>Windows.UI.Input.Inking.InkRecognizerContainer</c> + <see cref="MathHandwritingNormalizer"/>.
    /// Requires no external DLLs, cloud APIs, or model downloads.
    /// </summary>
    public sealed class WindowsInkMathRecognizer
    {
        public static bool IsInkRecognizerAvailable(out string description)
        {
            description = "未检测到 Windows 内置手写识别器";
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

            try
            {
                List<string> inkHypotheses = RecognizeViaWinRtInk(strokes, cancellationToken);
                rawHypotheses.AddRange(inkHypotheses);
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

            Type containerType = Type.GetType(
                "Windows.UI.Input.Inking.InkRecognizerContainer, Windows.UI.Input.Inking, ContentType=WindowsRuntime");
            Type strokeContainerType = Type.GetType(
                "Windows.UI.Input.Inking.InkStrokeContainer, Windows.UI.Input.Inking, ContentType=WindowsRuntime");
            Type strokeBuilderType = Type.GetType(
                "Windows.UI.Input.Inking.InkStrokeBuilder, Windows.UI.Input.Inking, ContentType=WindowsRuntime");
            Type targetEnumType = Type.GetType(
                "Windows.UI.Input.Inking.InkRecognitionTarget, Windows.UI.Input.Inking, ContentType=WindowsRuntime");
            Type winRtPointType = Type.GetType(
                "Windows.Foundation.Point, Windows.Foundation, ContentType=WindowsRuntime");

            if (containerType == null || strokeContainerType == null || strokeBuilderType == null ||
                targetEnumType == null || winRtPointType == null)
            {
                return results;
            }

            object recognizerContainer = Activator.CreateInstance(containerType);
            SelectPreferredRecognizer(containerType, recognizerContainer);

            object strokeContainer = Activator.CreateInstance(strokeContainerType);
            object strokeBuilder = Activator.CreateInstance(strokeBuilderType);

            MethodInfo createStrokeMethod = strokeBuilderType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "CreateStroke" && m.GetParameters().Length == 1);
            MethodInfo addStrokeMethod = strokeContainerType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "AddStroke" && m.GetParameters().Length == 1);

            if (createStrokeMethod == null || addStrokeMethod == null)
                return results;

            Type listOfPointType = typeof(List<>).MakeGenericType(winRtPointType);
            MethodInfo listAdd = listOfPointType.GetMethod("Add");
            ConstructorInfo pointCtor = winRtPointType.GetConstructor(new[] { typeof(double), typeof(double) });

            int addedCount = 0;
            foreach (HandwritingStroke2D s in strokes)
            {
                if (s?.Points == null || s.Points.Count == 0) continue;
                object pointList = Activator.CreateInstance(listOfPointType);
                foreach (HandwritingPoint2D pt in s.Points)
                {
                    object wp = pointCtor != null
                        ? pointCtor.Invoke(new object[] { pt.X, pt.Y })
                        : CreatePointFallback(winRtPointType, pt.X, pt.Y);
                    listAdd.Invoke(pointList, new[] { wp });
                }

                // Single-point taps need a second nearby point for WinRT InkStrokeBuilder
                if (s.Points.Count == 1)
                {
                    HandwritingPoint2D pt = s.Points[0];
                    object wp = pointCtor != null
                        ? pointCtor.Invoke(new object[] { pt.X + 1.0, pt.Y + 0.5 })
                        : CreatePointFallback(winRtPointType, pt.X + 1.0, pt.Y + 0.5);
                    listAdd.Invoke(pointList, new[] { wp });
                }

                object inkStroke = createStrokeMethod.Invoke(strokeBuilder, new[] { pointList });
                if (inkStroke != null)
                {
                    addStrokeMethod.Invoke(strokeContainer, new[] { inkStroke });
                    addedCount++;
                }
            }

            if (addedCount == 0) return results;

            MethodInfo recognizeMethod = containerType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "RecognizeAsync" && m.GetParameters().Length == 2);
            if (recognizeMethod == null) return results;

            object targetAll = Enum.Parse(targetEnumType, "All");
            object asyncOp = recognizeMethod.Invoke(recognizerContainer, new[] { strokeContainer, targetAll });
            object recognitionResults = AwaitWinRtOperation(asyncOp, recognizeMethod.ReturnType, cancellationToken);

            var wordCandidateGroups = new List<List<string>>();
            if (recognitionResults is IEnumerable enumerable)
            {
                Type recResultType = Type.GetType(
                    "Windows.UI.Input.Inking.InkRecognitionResult, Windows.UI.Input.Inking, ContentType=WindowsRuntime");
                MethodInfo getCandidates = recResultType?.GetMethod("GetTextCandidates", Type.EmptyTypes);

                foreach (object item in enumerable)
                {
                    MethodInfo method = getCandidates ?? item?.GetType().GetMethod("GetTextCandidates", Type.EmptyTypes);
                    if (method == null) continue;
                    var candidates = method.Invoke(item, null) as IEnumerable;
                    var group = new List<string>();
                    if (candidates != null)
                    {
                        foreach (object cand in candidates)
                        {
                            string text = cand as string;
                            if (!string.IsNullOrWhiteSpace(text) && group.Count < 4)
                                group.Add(text.Trim());
                        }
                    }

                    if (group.Count > 0)
                        wordCandidateGroups.Add(group);
                }
            }

            if (wordCandidateGroups.Count == 0) return results;

            // Combine word groups into full-line top hypotheses (Cartesian beam capped at 12)
            var beams = new List<string> { string.Empty };
            foreach (List<string> group in wordCandidateGroups)
            {
                var nextBeams = new List<string>();
                foreach (string prefix in beams)
                {
                    int limit = Math.Min(group.Count, 3);
                    for (int i = 0; i < limit; i++)
                    {
                        string combined = string.IsNullOrEmpty(prefix) ? group[i] : prefix + " " + group[i];
                        nextBeams.Add(combined);
                        if (nextBeams.Count >= 16) break;
                    }
                    if (nextBeams.Count >= 16) break;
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

        private static void SelectPreferredRecognizer(Type containerType, object recognizerContainer)
        {
            try
            {
                MethodInfo getRecognizers = containerType.GetMethod("GetRecognizers", Type.EmptyTypes);
                MethodInfo setDefault = containerType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m => m.Name == "SetDefaultRecognizer" && m.GetParameters().Length == 1);
                if (getRecognizers == null || setDefault == null) return;

                var recognizers = getRecognizers.Invoke(recognizerContainer, null) as IEnumerable;
                if (recognizers == null) return;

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

                // Prefer English recognizer for Latin math symbols (sin, cos, tan, x, y); fall back to Chinese
                object chosen = english ?? chinese;
                if (chosen != null)
                    setDefault.Invoke(recognizerContainer, new[] { chosen });
            }
            catch
            {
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

                Thread.Sleep(15);
            }
        }
    }
}
