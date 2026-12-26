using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FunctionGraph.Core.Models;

namespace FunctionGraph.Core.MathEngine
{
    public enum CurveDragHandleKind
    {
        None = 0,
        CurveBody,
        LinearIntercept,
        LinearSlope,
        QuadraticVertex,
        QuadraticOpening,
        TrigAmplitude,
        TrigFrequency,
        GeneralIntercept,
        GeneralScale,
        CubicTranslate,
        CubicQuadratic,
        CubicLinear
    }

    public sealed class CurveDragHandle
    {
        public CurveDragHandle(CurveDragHandleKind kind, double x, double y, string label)
        {
            Kind = kind;
            X = x;
            Y = y;
            Label = label ?? string.Empty;
        }

        public CurveDragHandleKind Kind { get; }
        public double X { get; }
        public double Y { get; }
        public string Label { get; }
    }

    public sealed class CurveDragSession
    {
        public CurveDragHandleKind HandleKind { get; set; }
        public double StartWorldX { get; set; }
        public double StartWorldY { get; set; }
        public FunctionCurveState InitialSnapshot { get; set; }
        public double AnchorX { get; set; }
        public double AnchorAngle { get; set; }
        public double ReferenceDeltaAngle { get; set; }

        // General / Cubic curve drag metadata
        public bool GeneralIsCubic { get; set; }
        public double CubicA { get; set; }
        public double CubicB { get; set; }
        public double CubicC { get; set; }
        public double CubicD { get; set; }
        public string GeneralBaseExpression { get; set; }
        public string GeneralCoreFactor { get; set; }
        public double GeneralInitialScale { get; set; }
        public double GeneralInitialConstant { get; set; }
        public string GeneralLinearParamName { get; set; }
    }

    /// <summary>
    /// Computes interactive control handles on plotted function curves and reverse-maps
    /// pointer drags on curves/handles back into clean updated mathematical parameters and formulas.
    /// Supports both explicit handle dragging and smart region-aware curve-body dragging
    /// (dragging near center/vertex translates; dragging curve wings/arms adjusts x-coefficients).
    /// </summary>
    public static class FunctionCurveDragEngine
    {
        private static readonly Regex TrailingConstantRegex = new Regex(
            @"^(?<base>.+?)(?<sign>[+-])(?<num>\d+(?:\.\d+)?)$",
            RegexOptions.Compiled);

        private static readonly Regex LeadingScaleRegex = new Regex(
            @"^(?<coeff>[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?)(?:\*|(?![\d.]|[eE][+-]?\d))(?<core>.+)$",
            RegexOptions.Compiled);

        public static List<CurveDragHandle> GetControlHandles(FunctionCurveState curve, FunctionViewportState viewport)
        {
            var handles = new List<CurveDragHandle>();
            if (curve == null || viewport == null) return handles;

            double spanX = Math.Max(1.0, viewport.XMax - viewport.XMin);
            double spanY = Math.Max(1.0, viewport.YMax - viewport.YMin);

            if (curve.Family == FunctionFamily.Linear)
            {
                double k = curve.GetParam("k", 1.0);
                double b = curve.GetParam("b", 0.0);
                handles.Add(new CurveDragHandle(CurveDragHandleKind.LinearIntercept, 0.0, b, "截距 b"));

                double hx = ChooseVisibleHandleX(0.0, Math.Min(2.0, spanX * 0.22), viewport, minOffset: 0.8);
                double hy = k * hx + b;
                if (hy < viewport.YMin + spanY * 0.08 || hy > viewport.YMax - spanY * 0.08)
                {
                    double altX = -hx;
                    double altY = k * altX + b;
                    if (altY >= viewport.YMin + spanY * 0.08 && altY <= viewport.YMax - spanY * 0.08)
                    {
                        hx = altX;
                        hy = altY;
                    }
                    else if (Math.Abs(k) > 1e-4)
                    {
                        double targetY = b + Math.Sign(k) * spanY * 0.22;
                        double solvedX = (targetY - b) / k;
                        if (Math.Abs(solvedX) >= 0.05 && solvedX >= viewport.XMin + spanX * 0.06 && solvedX <= viewport.XMax - spanX * 0.06)
                        {
                            hx = solvedX;
                            hy = k * hx + b;
                        }
                    }
                }
                handles.Add(new CurveDragHandle(CurveDragHandleKind.LinearSlope, hx, hy, "斜率 k"));
            }
            else if (curve.Family == FunctionFamily.Quadratic)
            {
                double a = curve.GetParam("a", 1.0);
                double b = curve.GetParam("b", 0.0);
                double c = curve.GetParam("c", 0.0);
                if (Math.Abs(a) < 1e-5) a = 0.1;

                double vx = -b / (2.0 * a);
                double vy = a * vx * vx + b * vx + c;
                handles.Add(new CurveDragHandle(CurveDragHandleKind.QuadraticVertex, vx, vy, "顶点"));

                // Keep the opening handle near a consistent vertical distance from the vertex as |a|
                // grows, while capping its outward spread so wide parabolas stay responsive to drag.
                double maxArmDx = Math.Max(0.2, Math.Min(1.5, spanX * 0.25));
                double idealDx = Math.Sqrt(Math.Max(1e-6, spanY * 0.22 / Math.Max(1e-5, Math.Abs(a))));
                idealDx = Math.Max(0.005, Math.Min(maxArmDx, idealDx));
                double armX = vx + idealDx;
                if (armX > viewport.XMax - spanX * 0.08)
                    armX = vx - idealDx;
                double armY = a * armX * armX + b * armX + c;
                handles.Add(new CurveDragHandle(CurveDragHandleKind.QuadraticOpening, armX, armY, "开口 a"));
            }
            else if (curve.Family == FunctionFamily.Trigonometric)
            {
                double amp = curve.GetParam("A", 1.0);
                double w = curve.GetParam("w", 1.0);
                double p = curve.GetParam("p", 0.0);
                double k = curve.GetParam("k", 0.0);
                if (Math.Abs(w) < 1e-4) w = 1.0;

                string fn = string.IsNullOrWhiteSpace(curve.TrigKind) ? "sin" : curve.TrigKind;
                double period = fn == "tan" ? Math.PI / Math.Abs(w) : (2.0 * Math.PI) / Math.Abs(w);
                double peakAngle = fn == "cos" ? 0.0 : (fn == "tan" ? Math.PI / 4.0 : Math.PI / 2.0);
                double basePeakX = (peakAngle - p) / w;

                double centerX = (viewport.XMin + viewport.XMax) * 0.5;
                double shiftCycles = Math.Round((centerX - basePeakX) / period);
                double peakX = basePeakX + shiftCycles * period;
                double peakY = k + amp;
                handles.Add(new CurveDragHandle(CurveDragHandleKind.TrigAmplitude, peakX, peakY, "振幅 A"));

                double freqStep = fn == "tan" ? (Math.PI / 4.0) / Math.Abs(w) : (Math.PI / 2.0) / Math.Abs(w);
                double freqX = peakX + freqStep;
                if (freqX > viewport.XMax - spanX * 0.08)
                    freqX = peakX - freqStep;
                double freqY = FunctionFamilyAnalyzer.EvaluateCurve(curve, freqX);
                if (double.IsNaN(freqY) || double.IsInfinity(freqY))
                    freqY = k;
                handles.Add(new CurveDragHandle(CurveDragHandleKind.TrigFrequency, freqX, freqY, "周期 ω"));
            }
            else if (curve.Family == FunctionFamily.General)
            {
                if (TryGetCubicCoefficients(curve, out double ca, out double cb, out double cc, out double cd))
                {
                    AddCubicControlHandles(handles, curve, viewport, spanX, spanY, ca, cb, cc, cd);
                }
                else if (curve.Parameters != null && curve.Parameters.Count > 0)
                {
                    // Expose a handle where changing the parameter changes the curve locally.
                    if (curve.Parameters.Count == 1 &&
                        MathFunctionExpression.TryParse(curve.TemplateExpression, out MathFunctionExpression genExpr))
                    {
                        FunctionParameterSpec singleParam = curve.Parameters[0];
                        string sym = string.IsNullOrWhiteSpace(singleParam.DisplaySymbol) ? singleParam.Name : singleParam.DisplaySymbol;
                        double[] candidateXs = { 1.0, -1.0, 2.0, -2.0, 0.5, -0.5, 1.5, -1.5, 3.0, -3.0, 4.0, -4.0 };
                        bool added = false;
                        foreach (double cx in candidateXs)
                        {
                            if (cx < viewport.XMin + spanX * 0.08 || cx > viewport.XMax - spanX * 0.08) continue;
                            if (!HasParameterSensitivity(genExpr, singleParam.Name, cx, singleParam.Value))
                                continue;
                            double cy = FunctionFamilyAnalyzer.EvaluateCurve(curve, cx);
                            if (double.IsNaN(cy) || double.IsInfinity(cy)) continue;
                            if (cy >= viewport.YMin + spanY * 0.1 && cy <= viewport.YMax - spanY * 0.1)
                            {
                                handles.Add(new CurveDragHandle(CurveDragHandleKind.GeneralScale, cx, cy, "参数 " + sym));
                                added = true;
                                break;
                            }
                        }

                        // Fallback scan across the visible viewport so large-parameter curves
                        // (e.g. y = 20/x) never lose their drag handle.
                        if (!added)
                        {
                            double xStart = viewport.XMin + spanX * 0.06;
                            double xEnd = viewport.XMax - spanX * 0.06;
                            double centerX = (viewport.XMin + viewport.XMax) * 0.5;
                            double centerY = (viewport.YMin + viewport.YMax) * 0.5;
                            double bestScore = double.MaxValue;
                            double bestX = double.NaN, bestY = double.NaN;
                            const int steps = 64;
                            for (int i = 0; i <= steps; i++)
                            {
                                double cx = xStart + (xEnd - xStart) * (i / (double)steps);
                                double cy = FunctionFamilyAnalyzer.EvaluateCurve(curve, cx);
                                if (!IsFinite(cy) || cy < viewport.YMin + spanY * 0.06 || cy > viewport.YMax - spanY * 0.06)
                                    continue;
                                if (!HasParameterSensitivity(genExpr, singleParam.Name, cx, singleParam.Value))
                                    continue;
                                double dxN = (cx - centerX) / spanX;
                                double dyN = (cy - centerY) / spanY;
                                double score = dxN * dxN + dyN * dyN;
                                if (score < bestScore)
                                {
                                    bestScore = score;
                                    bestX = cx;
                                    bestY = cy;
                                }
                            }
                            if (!double.IsNaN(bestX))
                                handles.Add(new CurveDragHandle(CurveDragHandleKind.GeneralScale, bestX, bestY, "参数 " + sym));
                        }
                    }
                }
                else
                {
                    SplitGeneralConstant(curve.TemplateExpression, out string baseExpr, out _);
                    SplitLeadingScale(baseExpr, out _, out string coreFactor);
                    MathFunctionExpression.TryParse(coreFactor, out MathFunctionExpression coreParsed);

                    double interceptX = double.NaN, interceptY = double.NaN;
                    double y0 = FunctionFamilyAnalyzer.EvaluateCurve(curve, 0.0);
                    if (IsFinite(y0) &&
                        0.0 >= viewport.XMin + spanX * 0.06 && 0.0 <= viewport.XMax - spanX * 0.06 &&
                        y0 >= viewport.YMin + spanY * 0.06 && y0 <= viewport.YMax - spanY * 0.06)
                    {
                        interceptX = 0.0;
                        interceptY = y0;
                    }
                    else
                    {
                        // For curves undefined at x = 0 (e.g. ln(x), x + 1/x), place the vertical-shift
                        // handle at a textbook anchor point such as (1, f(1)).
                        double[] interceptCandidates = { 1.0, -1.0, 2.0, -2.0, 0.5, -0.5 };
                        foreach (double cx in interceptCandidates)
                        {
                            if (cx < viewport.XMin + spanX * 0.06 || cx > viewport.XMax - spanX * 0.06) continue;
                            double cy = FunctionFamilyAnalyzer.EvaluateCurve(curve, cx);
                            if (IsFinite(cy) && cy >= viewport.YMin + spanY * 0.08 && cy <= viewport.YMax - spanY * 0.08)
                            {
                                interceptX = cx;
                                interceptY = cy;
                                break;
                            }
                        }
                    }
                    if (!double.IsNaN(interceptX))
                    {
                        handles.Add(new CurveDragHandle(CurveDragHandleKind.GeneralIntercept, interceptX, interceptY, "常数项"));
                    }

                    // Choose a visible x where the core factor is nonzero (avoiding zeros such as ln(1) = 0)
                    // and spaced apart from the intercept handle.
                    double[] candidateXs = { 1.0, -1.0, 2.5, -2.5, 2.0, -2.0, 1.5, -1.5, 3.0, -3.0, 0.5, -0.5, 4.0, -4.0 };
                    double bestX = double.NaN, bestY = double.NaN;
                    foreach (double cx in candidateXs)
                    {
                        if (cx < viewport.XMin + spanX * 0.06 || cx > viewport.XMax - spanX * 0.06) continue;
                        if (!double.IsNaN(interceptX) && Math.Abs(cx - interceptX) / spanX < 0.07) continue;
                        if (coreParsed != null)
                        {
                            double coreVal = coreParsed.Evaluate(cx);
                            if (!IsFinite(coreVal) || Math.Abs(coreVal) < 0.25) continue;
                        }
                        double cy = FunctionFamilyAnalyzer.EvaluateCurve(curve, cx);
                        if (!IsFinite(cy)) continue;
                        if (cy >= viewport.YMin + spanY * 0.08 && cy <= viewport.YMax - spanY * 0.08)
                        {
                            bestX = cx;
                            bestY = cy;
                            break;
                        }
                    }
                    if (!double.IsNaN(bestX))
                    {
                        handles.Add(new CurveDragHandle(CurveDragHandleKind.GeneralScale, bestX, bestY, "首项系数"));
                    }
                }
            }

            return handles;
        }

        public static CurveDragSession BeginDrag(
            FunctionCurveState curve,
            CurveDragHandleKind handleKind,
            double startWorldX,
            double startWorldY,
            FunctionViewportState viewport = null)
        {
            double spanX = viewport != null ? Math.Max(2.0, viewport.XMax - viewport.XMin) : 12.0;
            double spanY = viewport != null ? Math.Max(2.0, viewport.YMax - viewport.YMin) : 10.0;
            CurveDragHandleKind resolvedKind = ResolveSmartBodyHandle(curve, handleKind, startWorldX, startWorldY, spanX, spanY);

            var session = new CurveDragSession
            {
                HandleKind = resolvedKind,
                StartWorldX = startWorldX,
                StartWorldY = startWorldY,
                InitialSnapshot = curve.Clone()
            };

            if (curve.Family == FunctionFamily.Trigonometric && resolvedKind == CurveDragHandleKind.TrigFrequency)
            {
                double w = curve.GetParam("w", 1.0);
                double p = curve.GetParam("p", 0.0);
                if (Math.Abs(w) < 1e-4) w = 1.0;
                string fn = string.IsNullOrWhiteSpace(curve.TrigKind) ? "sin" : curve.TrigKind;
                double peakAngle = fn == "cos" ? 0.0 : (fn == "tan" ? Math.PI / 4.0 : Math.PI / 2.0);
                double curAngle = w * startWorldX + p;
                double periodRad = fn == "tan" ? Math.PI : 2.0 * Math.PI;
                double kCycle = Math.Round((curAngle - peakAngle) / periodRad);
                double nearestPeakAngle = peakAngle + kCycle * periodRad;
                double anchorX = (nearestPeakAngle - p) / w;
                double deltaAngle = curAngle - nearestPeakAngle;
                if (Math.Abs(deltaAngle) < 0.25)
                    deltaAngle = (startWorldX >= anchorX ? 1.0 : -1.0) * (Math.PI / 2.0);

                session.AnchorX = anchorX;
                session.AnchorAngle = nearestPeakAngle;
                session.ReferenceDeltaAngle = deltaAngle;
            }
            else if (curve.Family == FunctionFamily.General)
            {
                if (TryGetCubicCoefficients(curve, out double a, out double b, out double c, out double d))
                {
                    session.GeneralIsCubic = true;
                    session.CubicA = a;
                    session.CubicB = b;
                    session.CubicC = c;
                    session.CubicD = d;
                }
                else if (curve.Parameters != null && curve.Parameters.Count > 0)
                {
                    if (curve.Parameters.Count == 1)
                    {
                        session.GeneralLinearParamName = curve.Parameters[0].Name;
                    }
                }
                else
                {
                    SplitGeneralConstant(curve.TemplateExpression, out string baseExpr, out double constant);
                    SplitLeadingScale(baseExpr, out double scale, out string coreFactor);
                    session.GeneralBaseExpression = baseExpr;
                    session.GeneralInitialConstant = constant;
                    session.GeneralInitialScale = scale;
                    session.GeneralCoreFactor = coreFactor;
                }
            }

            return session;
        }

        /// <summary>
        /// When the user grabs the curve body directly (rather than a specific handle dot),
        /// map outer wings/arms to coefficient adjustment and center/vertex to translation so
        /// dragging the line naturally adjusts both coefficients and constants.
        /// </summary>
        private static CurveDragHandleKind ResolveSmartBodyHandle(
            FunctionCurveState curve,
            CurveDragHandleKind requested,
            double startWorldX,
            double startWorldY,
            double spanX,
            double spanY)
        {
            if (requested != CurveDragHandleKind.CurveBody || curve == null)
                return requested;

            if (curve.Family == FunctionFamily.Linear)
            {
                // Near y-intercept -> shift constant b; on left/right wings -> rotate slope k!
                double centerBand = Math.Max(0.65, Math.Min(1.4, spanX * 0.09));
                return Math.Abs(startWorldX) > centerBand
                    ? CurveDragHandleKind.LinearSlope
                    : CurveDragHandleKind.CurveBody;
            }

            if (curve.Family == FunctionFamily.Quadratic)
            {
                double a = curve.GetParam("a", 1.0);
                double b = curve.GetParam("b", 0.0);
                if (Math.Abs(a) < 1e-5) a = 0.1;
                double vx = -b / (2.0 * a);
                // Near vertex bowl -> translate parabola (changes b and c); on left/right arms -> adjust opening coefficient a!
                double vertexBand = Math.Max(0.75, Math.Min(1.6, spanX * 0.10));
                return Math.Abs(startWorldX - vx) > vertexBand
                    ? CurveDragHandleKind.QuadraticOpening
                    : CurveDragHandleKind.CurveBody;
            }

            if (curve.Family == FunctionFamily.Trigonometric)
            {
                double amp = curve.GetParam("A", 1.0);
                double k = curve.GetParam("k", 0.0);
                // Grabbing near a crest or trough adjusts amplitude coefficient A directly!
                if (Math.Abs(amp) >= 0.25 && Math.Abs(startWorldY - k) >= Math.Abs(amp) * 0.68)
                    return CurveDragHandleKind.TrigAmplitude;
                return CurveDragHandleKind.CurveBody;
            }

            if (curve.Family == FunctionFamily.General)
            {
                if (TryGetCubicCoefficients(curve, out double ca, out double cb, out _, out _))
                {
                    bool hasB = HasCubicParam(curve, "b");
                    bool hasC = HasCubicParam(curve, "c");
                    bool hasD = HasCubicParam(curve, "d");

                    double xInf = Math.Abs(ca) > 1e-5 ? -cb / (3.0 * ca) : 0.0;
                    double charScale = Math.Pow(Math.Max(0.5, spanY * 0.35 / Math.Max(0.1, Math.Abs(ca))), 1.0 / 3.0);
                    charScale = Math.Max(0.8, Math.Min(Math.Max(1.6, spanX * 0.35), charScale));
                    double dist = Math.Abs(startWorldX - xInf);

                    // Zone 1 (center near inflection / y-axis):
                    // Full 4-term cubic -> 2D rigid translation; otherwise adjust only existing constant/lower term!
                    if (dist <= charScale * 0.55)
                    {
                        if (hasB && hasC && hasD)
                            return CurveDragHandleKind.CubicTranslate;
                        if (hasD)
                            return CurveDragHandleKind.GeneralIntercept;
                        if (hasC)
                            return CurveDragHandleKind.CubicLinear;
                        if (hasB)
                            return CurveDragHandleKind.CubicQuadratic;
                        return CurveDragHandleKind.GeneralScale;
                    }

                    // Zone 2 (inner shoulder away from y-axis): adjust existing intermediate coefficient (b or c)
                    if (dist <= charScale * 0.95 && Math.Abs(startWorldX) >= 0.45)
                    {
                        if (hasB)
                            return CurveDragHandleKind.CubicQuadratic;
                        if (hasC)
                            return CurveDragHandleKind.CubicLinear;
                    }

                    // Zone 3 (outer wing): adjust leading x^3 coefficient a
                    return CurveDragHandleKind.GeneralScale;
                }

                if (curve.Parameters != null && curve.Parameters.Count == 1)
                    return CurveDragHandleKind.GeneralScale;

                // Near y-axis (or near a zero of the core factor such as x=1 for ln(x)) -> shift constant term;
                // on responsive wings -> adjust leading x coefficient.
                double centerBand = Math.Max(0.55, Math.Min(1.1, spanX * 0.08));
                if (Math.Abs(startWorldX) <= centerBand)
                    return CurveDragHandleKind.GeneralIntercept;
                SplitGeneralConstant(curve.TemplateExpression, out string bodyBaseExpr, out _);
                SplitLeadingScale(bodyBaseExpr, out _, out string bodyCoreFactor);
                if (MathFunctionExpression.TryParse(bodyCoreFactor, out MathFunctionExpression bodyCoreParsed))
                {
                    double coreAtStart = bodyCoreParsed.Evaluate(startWorldX);
                    if (!IsFinite(coreAtStart) || Math.Abs(coreAtStart) < 0.2)
                        return CurveDragHandleKind.GeneralIntercept;
                }
                return CurveDragHandleKind.GeneralScale;
            }

            return requested;
        }

        public static string GetActiveDragLabel(FunctionCurveState curve, CurveDragHandleKind kind)
        {
            if (curve == null) return string.Empty;
            switch (kind)
            {
                case CurveDragHandleKind.LinearSlope:
                    return $"调节斜率系数 k = {FormatPlain(curve.GetParam("k", 1))}";
                case CurveDragHandleKind.LinearIntercept:
                case CurveDragHandleKind.CurveBody when curve.Family == FunctionFamily.Linear:
                    return $"平移截距 b = {FormatPlain(curve.GetParam("b", 0))}";
                case CurveDragHandleKind.QuadraticOpening:
                    return $"调节开口系数 a = {FormatPlain(curve.GetParam("a", 1))}";
                case CurveDragHandleKind.QuadraticVertex:
                case CurveDragHandleKind.CurveBody when curve.Family == FunctionFamily.Quadratic:
                {
                    double a = curve.GetParam("a", 1);
                    double b = curve.GetParam("b", 0);
                    double c = curve.GetParam("c", 0);
                    double vx = Math.Abs(a) > 1e-5 ? -b / (2 * a) : 0;
                    double vy = a * vx * vx + b * vx + c;
                    return $"平移顶点 ({FormatPlain(vx)}, {FormatPlain(vy)}) · b={FormatPlain(b)}, c={FormatPlain(c)}";
                }
                case CurveDragHandleKind.TrigAmplitude:
                    return $"调节振幅系数 A = {FormatPlain(curve.GetParam("A", 1))}";
                case CurveDragHandleKind.TrigFrequency:
                    return $"调节频率系数 ω = {FormatPlain(curve.GetParam("w", 1))}";
                case CurveDragHandleKind.CurveBody when curve.Family == FunctionFamily.Trigonometric:
                    return $"平移波形 φ = {FormatPlain(curve.GetParam("p", 0))}, k = {FormatPlain(curve.GetParam("k", 0))}";
                case CurveDragHandleKind.CubicTranslate:
                {
                    if (TryGetCubicCoefficients(curve, out _, out double cb, out double cc, out double cd))
                        return $"平移三次曲线 · b={FormatPlain(cb)}, c={FormatPlain(cc)}, d={FormatPlain(cd)}";
                    return "平移三次曲线";
                }
                case CurveDragHandleKind.CubicQuadratic:
                {
                    if (TryGetCubicCoefficients(curve, out _, out double cb, out _, out _))
                        return $"调节二次项系数 b = {FormatPlain(cb)}";
                    return "调节二次项系数 b";
                }
                case CurveDragHandleKind.CubicLinear:
                {
                    if (TryGetCubicCoefficients(curve, out _, out _, out double cc, out _))
                        return $"调节一次项系数 c = {FormatPlain(cc)}";
                    return "调节一次项系数 c";
                }
                case CurveDragHandleKind.GeneralScale:
                    if (TryGetCubicCoefficients(curve, out double ca, out _, out _, out _))
                        return $"调节三次项系数 a = {FormatPlain(ca)}";
                    if (curve.Parameters != null && curve.Parameters.Count == 1)
                    {
                        FunctionParameterSpec sp = curve.Parameters[0];
                        string sym = string.IsNullOrWhiteSpace(sp.DisplaySymbol) ? sp.Name : sp.DisplaySymbol;
                        return $"调节参数 {sym} = {FormatPlain(sp.Value)}";
                    }
                    return "调节未知数首项系数";
                case CurveDragHandleKind.GeneralIntercept:
                    return TryGetCubicCoefficients(curve, out _, out _, out _, out double cd2)
                        ? $"平移常数项 d = {FormatPlain(cd2)}"
                        : "平移常数项";
                default:
                    return string.Empty;
            }
        }

        public static bool ApplyDrag(
            FunctionCurveState curve,
            CurveDragSession session,
            double curWorldX,
            double curWorldY)
        {
            if (curve == null || session?.InitialSnapshot == null)
                return false;

            FunctionCurveState init = session.InitialSnapshot;
            double dx = curWorldX - session.StartWorldX;
            double dy = curWorldY - session.StartWorldY;
            if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9)
                return false;

            switch (curve.Family)
            {
                case FunctionFamily.Linear:
                    return ApplyLinearDrag(curve, init, session, curWorldX, curWorldY, dx, dy);
                case FunctionFamily.Quadratic:
                    return ApplyQuadraticDrag(curve, session, curWorldX, curWorldY, dx, dy);
                case FunctionFamily.Trigonometric:
                    return ApplyTrigDrag(curve, init, session, curWorldX, curWorldY, dx, dy);
                default:
                    return ApplyGeneralDrag(curve, session, curWorldX, curWorldY, dx, dy);
            }
        }

        private static bool ApplyLinearDrag(
            FunctionCurveState curve,
            FunctionCurveState init,
            CurveDragSession session,
            double curX,
            double curY,
            double dx,
            double dy)
        {
            CurveDragHandleKind kind = session.HandleKind;
            double k0 = init.GetParam("k", 1.0);
            double b0 = init.GetParam("b", 0.0);

            if (kind == CurveDragHandleKind.LinearIntercept)
            {
                double limit = DynamicDragLimit(b0, 500.0);
                double bNew = ClampAndRound(curY, -limit, limit, 0.1);
                return SetIfChanged(curve, "b", bNew);
            }

            if (kind == CurveDragHandleKind.LinearSlope)
            {
                double startAbsX = Math.Max(0.05, Math.Abs(session.StartWorldX));
                double minDenom = Math.Max(0.05, Math.Min(0.2, startAbsX * 0.25));
                double denom = curX;
                if (Math.Abs(denom) < minDenom)
                    denom = denom >= 0 ? minDenom : -minDenom;
                double rawK = (curY - b0) / denom;
                double limit = DynamicDragLimit(k0, 100.0);
                double step = Math.Abs(rawK) < 1.0 ? 0.01 : 0.1;
                double kNew = ClampAndRound(rawK, -limit, limit, step);
                return SetIfChanged(curve, "k", kNew);
            }

            // Whole-line drag near y-intercept: keep slope fixed, shift intercept so grabbed point follows cursor
            double shiftLimit = DynamicDragLimit(b0, 500.0);
            double bShift = ClampAndRound(b0 + dy - k0 * dx, -shiftLimit, shiftLimit, 0.1);
            return SetIfChanged(curve, "b", bShift);
        }

        private static bool ApplyQuadraticDrag(
            FunctionCurveState curve,
            CurveDragSession session,
            double curX,
            double curY,
            double dx,
            double dy)
        {
            FunctionCurveState init = session.InitialSnapshot;
            CurveDragHandleKind kind = session.HandleKind;
            double a0 = init.GetParam("a", 1.0);
            double b0 = init.GetParam("b", 0.0);
            double c0 = init.GetParam("c", 0.0);
            if (Math.Abs(a0) < 1e-5) a0 = 0.1;

            double vx0 = -b0 / (2.0 * a0);
            double vy0 = a0 * vx0 * vx0 + b0 * vx0 + c0;

            if (kind == CurveDragHandleKind.QuadraticOpening)
            {
                // Start on the original curve even when the pointer grabs just outside the dot.
                // A visible handle can be closer than 0.35 units to the vertex at high zoom.
                double startDistance = Math.Max(0.005, Math.Abs(session.StartWorldX - vx0));
                double minimumDistance = Math.Max(0.005, Math.Min(0.35, startDistance * 0.25));
                double distance = Math.Max(minimumDistance, Math.Abs(curX - vx0));
                double height = a0 * startDistance * startDistance + dy;
                double rawA = height / (distance * distance);
                double limit = DynamicDragLimit(a0, 50.0);
                double boundedA = Math.Max(-limit, Math.Min(limit, rawA));
                double step = Math.Abs(boundedA) < 1.0 ? 0.01 : 0.1;
                double deltaA = RoundClean(boundedA - a0, step);
                double aNew = a0 + deltaA;
                aNew = Math.Max(-limit, Math.Min(limit, aNew));
                if (aNew != a0 && Math.Abs(aNew) < 0.01)
                    aNew = height >= 0 ? 0.01 : -0.01;

                // Apply coefficient changes relative to the original curve to preserve its vertex
                // and any fine precision entered in the original coefficients.
                double appliedDeltaA = aNew - a0;
                double bNew = b0 - 2.0 * appliedDeltaA * vx0;
                double cNew = c0 + appliedDeltaA * vx0 * vx0;
                bool changed = SetIfChanged(curve, "a", aNew);
                changed |= SetIfChanged(curve, "b", bNew);
                changed |= SetIfChanged(curve, "c", cNew);
                return changed;
            }

            // Vertex or center-bowl drag: translate entire parabola rigidly so vertex follows pointer (updates b and c)
            double xLimit = DynamicDragLimit(vx0, 300.0);
            double yLimit = DynamicDragLimit(vy0, 500.0);
            double vxNew = kind == CurveDragHandleKind.QuadraticVertex
                ? ClampAndRound(curX, -xLimit, xLimit, 0.1)
                : ClampAndRound(vx0 + dx, -xLimit, xLimit, 0.1);
            double vyNew = kind == CurveDragHandleKind.QuadraticVertex
                ? ClampAndRound(curY, -yLimit, yLimit, 0.1)
                : ClampAndRound(vy0 + dy, -yLimit, yLimit, 0.1);

            double bTrans = RoundClean(-2.0 * a0 * vxNew, 0.05);
            double cTrans = RoundClean(a0 * vxNew * vxNew + vyNew, 0.05);
            bool moved = SetIfChanged(curve, "a", a0);
            moved |= SetIfChanged(curve, "b", bTrans);
            moved |= SetIfChanged(curve, "c", cTrans);
            return moved;
        }

        private static bool ApplyTrigDrag(
            FunctionCurveState curve,
            FunctionCurveState init,
            CurveDragSession session,
            double curX,
            double curY,
            double dx,
            double dy)
        {
            double a0 = init.GetParam("A", 1.0);
            double w0 = init.GetParam("w", 1.0);
            double p0 = init.GetParam("p", 0.0);
            double k0 = init.GetParam("k", 0.0);
            if (Math.Abs(w0) < 1e-4) w0 = 1.0;

            if (session.HandleKind == CurveDragHandleKind.TrigAmplitude)
            {
                // Preserve sign relative to whether user grabbed a peak (+1) or trough (-1)
                double grabSign = session.StartWorldY >= k0 ? 1.0 : -1.0;
                double rawAmp = (curY - k0) * grabSign * (a0 >= 0 ? 1.0 : -1.0);
                double amplitudeLimit = DynamicDragLimit(a0, 100.0);
                double ampStep = Math.Abs(rawAmp) < 1.0 ? 0.05 : 0.1;
                double aNew = ClampAndRound(rawAmp, -amplitudeLimit, amplitudeLimit, ampStep);
                if (Math.Abs(aNew) < 0.05)
                    aNew = rawAmp >= 0 ? 0.05 : -0.05;
                return SetIfChanged(curve, "A", aNew);
            }

            if (session.HandleKind == CurveDragHandleKind.TrigFrequency)
            {
                double frequencyLimit = DynamicDragLimit(w0, 20.0);
                double dist = curX - session.AnchorX;
                double startOffset = session.StartWorldX - session.AnchorX;
                double sign = Math.Abs(startOffset) >= 1e-9
                    ? (startOffset >= 0 ? 1.0 : -1.0)
                    : (session.ReferenceDeltaAngle * w0 >= 0 ? 1.0 : -1.0);
                double minDist = Math.Min(0.25, Math.Abs(session.ReferenceDeltaAngle) / frequencyLimit);
                if (minDist < 1e-4) minDist = 1e-4;
                if (dist * sign < minDist)
                    dist = sign * minDist;
                double rawW = Math.Abs(session.ReferenceDeltaAngle / dist);
                double wStep = rawW < 1.0 ? 0.05 : 0.1;
                double wNew = ClampAndRound(rawW, 0.05, frequencyLimit, wStep);
                if (w0 < 0) wNew = -wNew;
                double pNew = WrapPhase(session.AnchorAngle - wNew * session.AnchorX);
                pNew = SnapPhase(pNew);

                bool changed = SetIfChanged(curve, "w", wNew);
                changed |= SetIfChanged(curve, "p", pNew);
                return changed;
            }

            // Whole-wave translation: vertical shift -> k, horizontal shift -> phase φ
            double shiftLimit = DynamicDragLimit(k0, 300.0);
            double kNew = ClampAndRound(k0 + dy, -shiftLimit, shiftLimit, 0.1);
            double pShift = SnapPhase(WrapPhase(p0 - w0 * dx));
            bool moved = SetIfChanged(curve, "k", kNew);
            moved |= SetIfChanged(curve, "p", pShift);
            return moved;
        }

        private static bool ApplyGeneralDrag(
            FunctionCurveState curve,
            CurveDragSession session,
            double curX,
            double curY,
            double dx,
            double dy)
        {
            if (session.GeneralIsCubic)
            {
                double a = session.CubicA;
                double b = session.CubicB;
                double c = session.CubicC;
                double d = session.CubicD;

                if (session.HandleKind == CurveDragHandleKind.GeneralScale)
                {
                    double startX = session.StartWorldX;
                    if (Math.Abs(startX) < 0.005)
                        startX = startX >= 0 ? 0.005 : -0.005;
                    double startAbsX = Math.Abs(startX);
                    double cubicStartY = session.CubicA * startX * startX * startX;
                    double cubicTargetY = cubicStartY + dy;

                    double effX = startX;
                    // Allow intuitive horizontal squeezing/widening on the same branch so teachers
                    // can sweep cleanly across [-20, 20] even when the cubic is steep past |a| > 2.
                    // Clamp signed x along the start side (so crossing x = 0 stays smoothly clamped
                    // at minAbsX instead of jumping back to startX), and fall back to startX only
                    // when flipping sign through y = 0 (where 0/effX^3 == 0/startX^3 is continuous).
                    if (cubicTargetY * cubicStartY > 0)
                    {
                        double startSign = startX >= 0 ? 1.0 : -1.0;
                        double signedCurX = curX * startSign;
                        double minAbsX = Math.Max(0.005, startAbsX * 0.35);
                        double maxAbsX = Math.Max(startAbsX * 3.0, 4.0);
                        double clampedAbsX = Math.Max(minAbsX, Math.Min(maxAbsX, signedCurX));
                        effX = startSign * clampedAbsX;
                    }

                    double rawA = cubicTargetY / (effX * effX * effX);
                    double limit = FunctionParameterSpec.MaximumParameterMagnitude;
                    double step = Math.Abs(rawA) < 1.0 ? 0.01 : 0.1;
                    a = ClampAndRound(rawA, -limit, limit, step);
                }
                else if (session.HandleKind == CurveDragHandleKind.CubicQuadratic)
                {
                    double x = curX;
                    if (Math.Abs(x) < 0.45)
                        x = x >= 0 ? 0.45 : -0.45;
                    double rest = a * x * x * x + c * x + d;
                    double rawB = (curY - rest) / (x * x);
                    double limit = DynamicDragLimit(session.CubicB, 100.0);
                    b = ClampAndRound(rawB, -limit, limit, 0.1);
                }
                else if (session.HandleKind == CurveDragHandleKind.CubicLinear)
                {
                    double x = curX;
                    if (Math.Abs(x) < 0.45)
                        x = x >= 0 ? 0.45 : -0.45;
                    double rest = a * x * x * x + b * x * x + d;
                    double rawC = (curY - rest) / x;
                    double limit = DynamicDragLimit(session.CubicC, 100.0);
                    c = ClampAndRound(rawC, -limit, limit, 0.1);
                }
                else if (session.HandleKind == CurveDragHandleKind.CubicTranslate)
                {
                    // Exact 2D rigid translation g(x) = f(x - h) + vShift updates b (x^2), c (x), and d together!
                    double h = ClampAndRound(dx, -100.0, 100.0, 0.05);
                    if (Math.Abs(h) < 0.05) h = 0.0;
                    double vShift = ClampAndRound(dy, -500.0, 500.0, 0.1);

                    double bNew = RoundClean(b - 3.0 * a * h, 0.05);
                    double cNew = RoundClean(c + 3.0 * a * h * h - 2.0 * b * h, 0.05);
                    double dNew = RoundClean(d - a * h * h * h + b * h * h - c * h + vShift, 0.05);

                    double bLimit = DynamicDragLimit(session.CubicB, 500.0);
                    double cLimit = DynamicDragLimit(session.CubicC, 500.0);
                    double dLimit = DynamicDragLimit(session.CubicD, 1000.0);
                    b = Math.Max(-bLimit, Math.Min(bLimit, bNew));
                    c = Math.Max(-cLimit, Math.Min(cLimit, cNew));
                    d = Math.Max(-dLimit, Math.Min(dLimit, dNew));
                }
                else
                {
                    double limit = DynamicDragLimit(session.CubicD, 500.0);
                    d = ClampAndRound(session.CubicD + dy, -limit, limit, 0.1);
                }

                if (FunctionFamilyAnalyzer.IsParameterizedCubic(curve))
                {
                    if (session.HandleKind == CurveDragHandleKind.GeneralScale)
                        return SetIfChanged(curve, "a", a);
                    if (session.HandleKind == CurveDragHandleKind.CubicQuadratic)
                        return SetIfChanged(curve, "b", b);
                    if (session.HandleKind == CurveDragHandleKind.CubicLinear)
                        return SetIfChanged(curve, "c", c);
                    if (session.HandleKind == CurveDragHandleKind.CubicTranslate)
                    {
                        bool changed = SetIfChanged(curve, "a", a);
                        changed |= SetIfChanged(curve, "b", b);
                        changed |= SetIfChanged(curve, "c", c);
                        changed |= SetIfChanged(curve, "d", d);
                        return changed;
                    }
                    return SetIfChanged(curve, "d", d);
                }

                string cubicExpr = FormatCubicTemplate(a, b, c, d);
                if (string.Equals(curve.TemplateExpression, cubicExpr, StringComparison.Ordinal))
                    return false;
                if (!MathFunctionExpression.TryParse(cubicExpr, out _))
                    return false;
                curve.TemplateExpression = cubicExpr;
                return true;
            }

            if (!string.IsNullOrWhiteSpace(session.GeneralLinearParamName))
            {
                if (!MathFunctionExpression.TryParse(curve.TemplateExpression, out MathFunctionExpression paramExpr))
                    return false;
                double evalX = curX;
                double initVal = session.InitialSnapshot.GetParam(session.GeneralLinearParamName, 1.0);
                double limit = DynamicDragLimit(initVal, 100.0);
                double rawP = double.NaN;
                if (TryCheckLinearInParam(paramExpr, session.GeneralLinearParamName, evalX, out double f0, out double slope) &&
                    Math.Abs(slope) >= 1e-8)
                    rawP = (curY - f0) / slope;
                var candidateMap = new Dictionary<string, double>(StringComparer.Ordinal)
                    { [session.GeneralLinearParamName] = rawP };
                double candidateY = IsFinite(rawP) ? paramExpr.Evaluate(evalX, candidateMap) : double.NaN;
                if ((!IsFinite(candidateY) || Math.Abs(candidateY - curY) > 1e-7 * Math.Max(1.0, Math.Abs(curY))) &&
                    !TrySolveParameter(paramExpr, session.GeneralLinearParamName, evalX, curY, initVal, limit, out rawP))
                    return false;
                if (!IsFinite(rawP)) return false;
                double pNew = ClampAndRound(rawP, -limit, limit, 0.1);
                return SetIfChanged(curve, session.GeneralLinearParamName, pNew);
            }

            if (curve.Parameters != null && curve.Parameters.Count > 0)
                return false;

            if (string.IsNullOrWhiteSpace(session.GeneralBaseExpression))
                return false;

            string nextExpr;
            if (session.HandleKind == CurveDragHandleKind.GeneralScale &&
                !string.IsNullOrWhiteSpace(session.GeneralCoreFactor))
            {
                if (!MathFunctionExpression.TryParse(session.GeneralCoreFactor, out MathFunctionExpression coreParsed))
                    return false;
                double x = Math.Abs(curX) < 0.35 ? (curX >= 0 ? 0.35 : -0.35) : curX;
                double coreVal = coreParsed.Evaluate(x);
                if (double.IsNaN(coreVal) || double.IsInfinity(coreVal) || Math.Abs(coreVal) < 0.15)
                    return false;

                double rawScale = (curY - session.GeneralInitialConstant) / coreVal;
                double scaleLimit = DynamicDragLimit(session.GeneralInitialScale, 20.0);
                double scaleStep = Math.Abs(rawScale) < 1.0 ? 0.05 : 0.1;
                double newScale = ClampAndRound(rawScale, -scaleLimit, scaleLimit, scaleStep);
                if (Math.Abs(newScale) < 0.05)
                    newScale = rawScale >= 0 ? 0.05 : -0.05;

                string scaledBase;
                if (Math.Abs(newScale - 1.0) < 1e-6) scaledBase = session.GeneralCoreFactor;
                else if (Math.Abs(newScale + 1.0) < 1e-6) scaledBase = "-" + session.GeneralCoreFactor;
                else scaledBase = newScale.ToString("0.##", CultureInfo.InvariantCulture) + "*" + session.GeneralCoreFactor;

                nextExpr = AppendConstant(scaledBase, session.GeneralInitialConstant);
            }
            else
            {
                double constantLimit = DynamicDragLimit(session.GeneralInitialConstant, 500.0);
                double newConst = ClampAndRound(session.GeneralInitialConstant + dy, -constantLimit, constantLimit, 0.1);
                nextExpr = AppendConstant(session.GeneralBaseExpression, newConst);
            }

            if (string.Equals(curve.TemplateExpression, nextExpr, StringComparison.Ordinal))
                return false;

            if (!MathFunctionExpression.TryParse(nextExpr, out _))
                return false;

            curve.TemplateExpression = nextExpr;
            return true;
        }

        private static bool TryGetCubicCoefficients(
            FunctionCurveState curve, out double a, out double b, out double c, out double d)
        {
            a = b = c = d = 0;
            if (curve == null) return false;
            if (FunctionFamilyAnalyzer.IsParameterizedCubic(curve))
            {
                a = curve.GetParam("a", 1.0);
                b = curve.GetParam("b", 0.0);
                c = curve.GetParam("c", 0.0);
                d = curve.GetParam("d", 0.0);
                return true;
            }
            return TryExtractCubic(curve, out a, out b, out c, out d);
        }

        private static bool HasCubicParam(FunctionCurveState curve, string name)
        {
            if (curve == null) return false;
            if (!FunctionFamilyAnalyzer.IsParameterizedCubic(curve))
                return true;
            if (curve.Parameters == null) return false;
            foreach (FunctionParameterSpec p in curve.Parameters)
            {
                if (p != null && string.Equals(p.Name, name, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static void AddCubicControlHandles(
            List<CurveDragHandle> handles,
            FunctionCurveState curve,
            FunctionViewportState viewport,
            double spanX,
            double spanY,
            double a,
            double b,
            double c,
            double d)
        {
            bool IsVisible(double x, double y, double padFrac = 0.06) =>
                !double.IsNaN(y) && !double.IsInfinity(y) &&
                x >= viewport.XMin + spanX * padFrac && x <= viewport.XMax - spanX * padFrac &&
                y >= viewport.YMin + spanY * padFrac && y <= viewport.YMax - spanY * padFrac;

            double MinNormDist(double x, double y)
            {
                if (handles.Count == 0) return double.MaxValue;
                double minD = double.MaxValue;
                foreach (CurveDragHandle existing in handles)
                {
                    double dxN = (x - existing.X) / spanX;
                    double dyN = (y - existing.Y) / spanY;
                    double dist = Math.Sqrt(dxN * dxN + dyN * dyN);
                    if (dist < minD) minD = dist;
                }
                return minD;
            }

            bool TryPickCubicHandle(double[] preferredXs, double minAbsX, double minSpacing, out double outX, out double outY)
            {
                outX = double.NaN;
                outY = double.NaN;

                if (preferredXs != null)
                {
                    foreach (double cx in preferredXs)
                    {
                        if (Math.Abs(cx) < minAbsX) continue;
                        double cy = ((a * cx + b) * cx + c) * cx + d;
                        if (IsVisible(cx, cy, 0.06) && MinNormDist(cx, cy) >= minSpacing)
                        {
                            outX = cx;
                            outY = cy;
                            return true;
                        }
                    }
                }

                // Fallback scan across visible x range to pick the best spaced visible point on the curve
                double xStart = viewport.XMin + spanX * 0.06;
                double xEnd = viewport.XMax - spanX * 0.06;
                double bestScore = -1.0;
                const int steps = 80;
                for (int i = 0; i <= steps; i++)
                {
                    double cx = xStart + (xEnd - xStart) * (i / (double)steps);
                    if (Math.Abs(cx) < minAbsX) continue;
                    double cy = ((a * cx + b) * cx + c) * cx + d;
                    if (!IsVisible(cx, cy, 0.06)) continue;
                    double spacing = MinNormDist(cx, cy);
                    if (spacing > bestScore)
                    {
                        bestScore = spacing;
                        outX = cx;
                        outY = cy;
                    }
                }

                return !double.IsNaN(outX) && bestScore >= 0.04;
            }

            bool hasB = HasCubicParam(curve, "b");
            bool hasC = HasCubicParam(curve, "c");
            bool hasD = HasCubicParam(curve, "d");

            double xInf = Math.Abs(a) > 1e-5 ? -b / (3.0 * a) : 0.0;
            double yInf = ((a * xInf + b) * xInf + c) * xInf + d;

            if (hasB && hasC && hasD)
            {
                if (IsVisible(xInf, yInf, 0.06))
                {
                    handles.Add(new CurveDragHandle(CurveDragHandleKind.CubicTranslate, xInf, yInf, "平移曲线"));
                }
                else if (IsVisible(0.0, d, 0.06))
                {
                    handles.Add(new CurveDragHandle(CurveDragHandleKind.CubicTranslate, 0.0, d, "平移曲线"));
                }
                else if (TryPickCubicHandle(new[] { xInf, 0.0, 0.5, -0.5 }, 0.0, 0.08, out double tx, out double ty))
                {
                    handles.Add(new CurveDragHandle(CurveDragHandleKind.CubicTranslate, tx, ty, "平移曲线"));
                }
            }
            else if (hasD && IsVisible(0.0, d, 0.06))
            {
                handles.Add(new CurveDragHandle(CurveDragHandleKind.GeneralIntercept, 0.0, d, "常数项 d"));
            }

            // Show BOTH x^2 (b) and x (c) handles independently whenever each term exists in the equation!
            if (hasB)
            {
                double[] bCandidates = { -0.9, 0.9, -1.1, 1.1, -0.75, 0.75, -1.35, 1.35, -1.6, 1.6 };
                if (TryPickCubicHandle(bCandidates, 0.5, 0.11, out double bx, out double by))
                {
                    handles.Add(new CurveDragHandle(CurveDragHandleKind.CubicQuadratic, bx, by, "二次项 b"));
                }
            }

            if (hasC)
            {
                double[] cCandidates = { 0.85, -0.85, 1.15, -1.15, 0.6, -0.6, 1.45, -1.45, 2.2, -2.2 };
                if (TryPickCubicHandle(cCandidates, 0.45, 0.11, out double cx, out double cy))
                {
                    handles.Add(new CurveDragHandle(CurveDragHandleKind.CubicLinear, cx, cy, "一次项 c"));
                }
            }

            // Keep the leading-coefficient handle on screen as |a| grows, while capping its
            // outward x-position at 1.0 (where y = a*1^3 = a) so vertical drag is 1:1 and stays
            // responsive across small |a| without ever exceeding IsVisible's 6% margin.
            double maxVisibleX = Math.Max(0.005, spanX * 0.42);
            double maxPreferredX = Math.Min(1.0, maxVisibleX);
            double adaptiveAX = Math.Abs(a) >= 1e-12
                ? Math.Pow(Math.Max(0.1, spanY * 0.22) / Math.Abs(a), 1.0 / 3.0)
                : maxPreferredX;
            adaptiveAX = Math.Max(0.005, Math.Min(maxPreferredX, adaptiveAX));
            double[] aCandidates =
            {
                adaptiveAX, -adaptiveAX,
                1.0, -1.0, 1.25, -1.25, 1.4, -1.4, 1.2, -1.2, 1.6, -1.6, 1.9, -1.9,
                2.4, -2.4, 0.85, -0.85
            };
            if (TryPickCubicHandle(aCandidates, 0.005, 0.10, out double ax, out double ay))
            {
                handles.Add(new CurveDragHandle(CurveDragHandleKind.GeneralScale, ax, ay, "三次项 a"));
            }
        }

        private static bool TryExtractCubic(FunctionCurveState curve, out double a, out double b, out double c, out double d)
        {
            a = b = c = d = 0;
            if (curve == null || (curve.Parameters != null && curve.Parameters.Count > 0))
                return false;

            double f0 = FunctionFamilyAnalyzer.EvaluateCurve(curve, 0.0);
            double f1 = FunctionFamilyAnalyzer.EvaluateCurve(curve, 1.0);
            double fm1 = FunctionFamilyAnalyzer.EvaluateCurve(curve, -1.0);
            double f2 = FunctionFamilyAnalyzer.EvaluateCurve(curve, 2.0);
            double fm2 = FunctionFamilyAnalyzer.EvaluateCurve(curve, -2.0);

            if (double.IsNaN(f0) || double.IsNaN(f1) || double.IsNaN(fm1) || double.IsNaN(f2) || double.IsNaN(fm2) ||
                double.IsInfinity(f0) || double.IsInfinity(f1) || double.IsInfinity(fm1) || double.IsInfinity(f2) || double.IsInfinity(fm2))
            {
                return false;
            }

            d = f0;
            b = (f1 + fm1 - 2.0 * d) * 0.5;
            a = ((f2 - fm2) * 0.5 - (f1 - fm1)) / 6.0;
            c = (f1 - fm1) * 0.5 - a;

            if (Math.Abs(a) < 1e-5)
                return false;

            // Verify polynomial identity on additional non-grid points
            double[] checks = { 0.5, -1.5, 2.5, -3.0 };
            foreach (double x in checks)
            {
                double actual = FunctionFamilyAnalyzer.EvaluateCurve(curve, x);
                double expected = ((a * x + b) * x + c) * x + d;
                if (double.IsNaN(actual) || Math.Abs(actual - expected) > 1e-4)
                    return false;
            }

            a = Math.Round(a, 4);
            b = Math.Round(b, 4);
            c = Math.Round(c, 4);
            d = Math.Round(d, 4);
            return true;
        }

        private static string FormatCubicTemplate(double a, double b, double c, double d)
        {
            var sb = new StringBuilder();
            bool hasTerm = false;

            void AppendTerm(double coeff, string variable)
            {
                if (Math.Abs(coeff) < 1e-6) return;
                if (hasTerm) sb.Append(coeff > 0 ? "+" : "-");
                else if (coeff < 0) sb.Append("-");

                double abs = Math.Abs(coeff);
                if (string.IsNullOrEmpty(variable))
                {
                    sb.Append(abs.ToString("0.##", CultureInfo.InvariantCulture));
                }
                else
                {
                    if (Math.Abs(abs - 1.0) >= 1e-6)
                        sb.Append(abs.ToString("0.##", CultureInfo.InvariantCulture));
                    sb.Append(variable);
                }
                hasTerm = true;
            }

            AppendTerm(a, "x^3");
            AppendTerm(b, "x^2");
            AppendTerm(c, "x");
            AppendTerm(d, string.Empty);

            return hasTerm ? sb.ToString() : "0";
        }

        private static string AppendConstant(string baseExpr, double constant)
        {
            if (Math.Abs(constant) < 1e-6)
                return baseExpr;
            if (constant > 0)
                return baseExpr + "+" + constant.ToString("0.##", CultureInfo.InvariantCulture);
            return baseExpr + constant.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static bool HasParameterSensitivity(MathFunctionExpression expr, string name, double x, double value)
        {
            var map = new Dictionary<string, double>(StringComparer.Ordinal) { [name] = value };
            double center = expr.Evaluate(x, map);
            double step = Math.Max(0.1, Math.Abs(value) * 0.001);
            map[name] = value + step;
            double plus = expr.Evaluate(x, map);
            map[name] = value - step;
            double minus = expr.Evaluate(x, map);
            return IsFinite(center) &&
                ((IsFinite(plus) && Math.Abs(plus - center) > 1e-8) ||
                 (IsFinite(minus) && Math.Abs(minus - center) > 1e-8));
        }

        private static bool TrySolveParameter(MathFunctionExpression expr, string name, double x, double target,
            double initial, double limit, out double value)
        {
            value = initial;
            if (!IsFinite(x) || !IsFinite(target)) return false;
            var map = new Dictionary<string, double>(StringComparer.Ordinal);
            double Evaluate(double p)
            {
                map[name] = p;
                return expr.Evaluate(x, map);
            }

            double tolerance = 1e-7 * Math.Max(1.0, Math.Abs(target));
            for (int iteration = 0; iteration < 48; iteration++)
            {
                double y = Evaluate(value);
                if (!IsFinite(y)) return false;
                double error = y - target;
                if (Math.Abs(error) <= tolerance) return true;
                double h = Math.Max(1e-4, Math.Abs(value) * 1e-5);
                double plus = Evaluate(value + h);
                double minus = Evaluate(value - h);
                double derivative = (plus - minus) / (2.0 * h);
                if (!IsFinite(derivative) || Math.Abs(derivative) < 1e-10)
                {
                    // At a stationary point, prefer the branch nearest the initial parameter.
                    double direction = initial < 0 ? -1.0 : 1.0;
                    double probe = Math.Max(-limit, Math.Min(limit, value + direction * 0.1));
                    double probeY = Evaluate(probe);
                    if (!IsFinite(probeY) || Math.Abs(probeY - target) >= Math.Abs(error)) return false;
                    value = probe;
                    continue;
                }

                double delta = Math.Max(-limit, Math.Min(limit, error / derivative));
                bool improved = false;
                for (int attempt = 0; attempt < 24; attempt++, delta *= 0.5)
                {
                    double candidate = Math.Max(-limit, Math.Min(limit, value - delta));
                    double candidateY = Evaluate(candidate);
                    if (IsFinite(candidateY) && Math.Abs(candidateY - target) < Math.Abs(error))
                    {
                        value = candidate;
                        improved = true;
                        break;
                    }
                }
                if (!improved) return false;
            }
            return Math.Abs(Evaluate(value) - target) <= tolerance;
        }

        private static bool TryCheckLinearInParam(
            MathFunctionExpression expr,
            string paramName,
            double x,
            out double f0,
            out double slope)
        {
            f0 = 0;
            slope = 0;
            if (expr == null || string.IsNullOrWhiteSpace(paramName)) return false;
            var map = new Dictionary<string, double>(StringComparer.Ordinal);
            map[paramName] = 0.0;
            double y0 = expr.Evaluate(x, map);
            map[paramName] = 1.0;
            double y1 = expr.Evaluate(x, map);
            map[paramName] = 2.0;
            double y2 = expr.Evaluate(x, map);
            if (double.IsNaN(y0) || double.IsInfinity(y0) ||
                double.IsNaN(y1) || double.IsInfinity(y1) ||
                double.IsNaN(y2) || double.IsInfinity(y2))
                return false;
            double d1 = y1 - y0;
            double d2 = y2 - y1;
            if (Math.Abs(d2 - d1) > 1e-5 * Math.Max(1.0, Math.Abs(d1)))
                return false;
            f0 = y0;
            slope = d1;
            return true;
        }

        private static void SplitGeneralConstant(string expression, out string baseExpr, out double constant)
        {
            string s = (expression ?? string.Empty).Replace(" ", string.Empty);
            Match m = TrailingConstantRegex.Match(s);
            if (m.Success &&
                double.TryParse(m.Groups["num"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                string candidateBase = m.Groups["base"].Value;
                char prevChar = candidateBase.Length > 0 ? candidateBase[candidateBase.Length - 1] : '\0';
                bool isUnaryAfterOperator = prevChar == '^' || prevChar == '*' || prevChar == '/' || prevChar == '(';
                bool isScientificNotation = (prevChar == 'e' || prevChar == 'E') &&
                    candidateBase.Length >= 2 && char.IsDigit(candidateBase[candidateBase.Length - 2]);
                int depth = 0;
                foreach (char ch in candidateBase)
                {
                    if (ch == '(') depth++;
                    else if (ch == ')') depth--;
                }
                if (depth == 0 && !isUnaryAfterOperator && !isScientificNotation)
                {
                    baseExpr = candidateBase;
                    constant = m.Groups["sign"].Value == "-" ? -val : val;
                    return;
                }
            }

            baseExpr = s;
            constant = 0.0;
        }

        private static void SplitLeadingScale(string baseExpr, out double scale, out string coreFactor)
        {
            string s = (baseExpr ?? string.Empty).Trim();
            if (s.StartsWith("-", StringComparison.Ordinal) && s.Length > 1 && !char.IsDigit(s[1]) &&
                !HasTopLevelAddSub(s.Substring(1)))
            {
                scale = -1.0;
                coreFactor = WrapIfComposite(s.Substring(1));
                return;
            }
            Match m = LeadingScaleRegex.Match(s);
            if (m.Success &&
                double.TryParse(m.Groups["coeff"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double c))
            {
                string rest = m.Groups["core"].Value;
                // Never strip the base of an exponential (e.g. "2^x") or numerator of a fraction (e.g. "1/x") as a leading multiplier.
                if (!string.IsNullOrEmpty(rest) && rest[0] != '^' && rest[0] != '/' && !HasTopLevelAddSub(rest))
                {
                    scale = c;
                    coreFactor = rest;
                    return;
                }
            }

            if (s.StartsWith("-", StringComparison.Ordinal) && s.Length > 1 && !HasTopLevelAddSub(s.Substring(1)))
            {
                scale = -1.0;
                coreFactor = WrapIfComposite(s.Substring(1));
                return;
            }

            scale = 1.0;
            coreFactor = WrapIfComposite(s);
        }

        private static string WrapIfComposite(string expr)
        {
            return HasTopLevelAddSub(expr) ? "(" + expr + ")" : expr;
        }

        private static bool HasTopLevelAddSub(string s)
        {
            int depth = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '(') depth++;
                else if (ch == ')') depth--;
                else if (depth == 0 && i > 0 && (ch == '+' || ch == '-'))
                    return true;
            }
            return false;
        }

        private static double ChooseVisibleHandleX(double anchorX, double desiredOffset, FunctionViewportState vp, double minOffset)
        {
            double spanX = Math.Max(1.0, vp.XMax - vp.XMin);
            double offset = Math.Max(minOffset, desiredOffset);
            double x = anchorX + offset;
            if (x > vp.XMax - spanX * 0.1)
                x = anchorX - offset;
            if (x < vp.XMin + spanX * 0.1)
                x = Math.Max(vp.XMin + spanX * 0.15, Math.Min(vp.XMax - spanX * 0.15, anchorX + minOffset));
            if (Math.Abs(x - anchorX) < 0.4)
                x = anchorX + minOffset;
            return x;
        }

        private static double DynamicDragLimit(double initialValue, double minimumLimit)
        {
            return Math.Min(FunctionParameterSpec.MaximumParameterMagnitude,
                Math.Max(minimumLimit, Math.Abs(initialValue) * 1.5));
        }

        private static double ClampAndRound(double value, double min, double max, double step)
        {
            double clamped = Math.Max(min, Math.Min(max, value));
            double rounded = Math.Round(clamped / step) * step;
            rounded = Math.Round(rounded, 4);
            rounded = Math.Max(min, Math.Min(max, rounded));
            return min <= 0.0 && max >= 0.0 && Math.Abs(rounded) < 1e-6 ? 0.0 : rounded;
        }

        private static double RoundClean(double value, double step)
        {
            double rounded = Math.Round(value / step) * step;
            rounded = Math.Round(rounded, 4);
            return Math.Abs(rounded) < 1e-6 ? 0.0 : rounded;
        }

        private static double WrapPhase(double phi)
        {
            double twoPi = 2.0 * Math.PI;
            while (phi > Math.PI) phi -= twoPi;
            while (phi < -Math.PI) phi += twoPi;
            return phi;
        }

        private static double SnapPhase(double phi)
        {
            double quarterPi = Math.PI / 4.0;
            double nearestQuarter = Math.Round(phi / quarterPi) * quarterPi;
            if (Math.Abs(phi - nearestQuarter) <= 0.085)
                return Math.Abs(nearestQuarter) < 1e-6 ? 0.0 : Math.Round(nearestQuarter, 6);
            double rounded = Math.Round(phi * 10.0) / 10.0;
            return Math.Abs(rounded) < 1e-6 ? 0.0 : rounded;
        }

        private static bool SetIfChanged(FunctionCurveState curve, string name, double value)
        {
            double prev = curve.GetParam(name, double.NaN);
            if (!double.IsNaN(prev) && Math.Abs(prev - value) < 1e-6)
                return false;
            curve.SetParamExpanding(name, value);
            return true;
        }

        private static string FormatPlain(double value)
        {
            if (Math.Abs(value) < 1e-6) return "0";
            return Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture).Replace("-", "−");
        }
    }
}
