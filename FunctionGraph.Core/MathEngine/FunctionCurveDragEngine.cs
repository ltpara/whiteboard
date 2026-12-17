using System;
using System.Collections.Generic;
using System.Globalization;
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
        TrigFrequency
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
        public string GeneralBaseExpression { get; set; }
        public double GeneralInitialConstant { get; set; }
    }

    /// <summary>
    /// Computes interactive control handles on plotted function curves and reverse-maps
    /// pointer drags on curves/handles back into clean updated mathematical parameters and formulas.
    /// </summary>
    public static class FunctionCurveDragEngine
    {
        private static readonly Regex TrailingConstantRegex = new Regex(
            @"^(?<base>.+?)(?<sign>[+-])(?<num>\d+(?:\.\d+)?)$",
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

                // Choose a comfortable visible x away from 0 to control slope k
                double hx = ChooseVisibleHandleX(0.0, spanX * 0.22, viewport, minOffset: 0.8);
                double hy = k * hx + b;
                if (hy < viewport.YMin + spanY * 0.08 || hy > viewport.YMax - spanY * 0.08)
                {
                    // Try opposite side or closer to intercept so the handle stays visible inside the canvas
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
                        if (Math.Abs(solvedX) >= 0.45 && solvedX >= viewport.XMin + spanX * 0.08 && solvedX <= viewport.XMax - spanX * 0.08)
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

                // Opening width handle on the arm at a visible horizontal offset from the vertex
                double idealDx = Math.Max(0.8, Math.Min(2.5, Math.Sqrt(Math.Max(0.2, spanY * 0.22 / Math.Abs(a)))));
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

                // Pick peak nearest viewport center
                double centerX = (viewport.XMin + viewport.XMax) * 0.5;
                double shiftCycles = Math.Round((centerX - basePeakX) / period);
                double peakX = basePeakX + shiftCycles * period;
                double peakY = k + amp;
                handles.Add(new CurveDragHandle(CurveDragHandleKind.TrigAmplitude, peakX, peakY, "振幅 A"));

                // Pick frequency handle one quarter-period (or half-period for tan) to the right of the peak
                double freqStep = fn == "tan" ? (Math.PI / 4.0) / Math.Abs(w) : (Math.PI / 2.0) / Math.Abs(w);
                double freqX = peakX + freqStep;
                if (freqX > viewport.XMax - spanX * 0.08)
                    freqX = peakX - freqStep;
                double freqY = FunctionFamilyAnalyzer.EvaluateCurve(curve, freqX);
                if (double.IsNaN(freqY) || double.IsInfinity(freqY))
                    freqY = k;
                handles.Add(new CurveDragHandle(CurveDragHandleKind.TrigFrequency, freqX, freqY, "周期 ω"));
            }

            return handles;
        }

        public static CurveDragSession BeginDrag(
            FunctionCurveState curve,
            CurveDragHandleKind handleKind,
            double startWorldX,
            double startWorldY)
        {
            var session = new CurveDragSession
            {
                HandleKind = handleKind,
                StartWorldX = startWorldX,
                StartWorldY = startWorldY,
                InitialSnapshot = curve.Clone()
            };

            if (curve.Family == FunctionFamily.Trigonometric && handleKind == CurveDragHandleKind.TrigFrequency)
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
                // Anchor on the nearest peak to the left (or right) of the frequency handle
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
                SplitGeneralConstant(curve.TemplateExpression, out string baseExpr, out double constant);
                session.GeneralBaseExpression = baseExpr;
                session.GeneralInitialConstant = constant;
            }

            return session;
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

            switch (curve.Family)
            {
                case FunctionFamily.Linear:
                    return ApplyLinearDrag(curve, init, session.HandleKind, curWorldX, curWorldY, dx, dy);
                case FunctionFamily.Quadratic:
                    return ApplyQuadraticDrag(curve, init, session.HandleKind, curWorldX, curWorldY, dx, dy);
                case FunctionFamily.Trigonometric:
                    return ApplyTrigDrag(curve, init, session, curWorldX, curWorldY, dx, dy);
                default:
                    return ApplyGeneralDrag(curve, session, dy);
            }
        }

        private static bool ApplyLinearDrag(
            FunctionCurveState curve,
            FunctionCurveState init,
            CurveDragHandleKind kind,
            double curX,
            double curY,
            double dx,
            double dy)
        {
            double k0 = init.GetParam("k", 1.0);
            double b0 = init.GetParam("b", 0.0);

            if (kind == CurveDragHandleKind.LinearIntercept)
            {
                double bNew = ClampAndRound(curY, -50.0, 50.0, 0.1);
                return SetIfChanged(curve, "b", bNew);
            }

            if (kind == CurveDragHandleKind.LinearSlope)
            {
                double denom = curX;
                if (Math.Abs(denom) < 0.35)
                    denom = denom >= 0 ? 0.35 : -0.35;
                double kNew = ClampAndRound((curY - b0) / denom, -20.0, 20.0, 0.1);
                return SetIfChanged(curve, "k", kNew);
            }

            // Whole-line drag: keep slope fixed, shift intercept so grabbed point follows cursor
            double bShift = ClampAndRound(b0 + dy - k0 * dx, -50.0, 50.0, 0.1);
            return SetIfChanged(curve, "b", bShift);
        }

        private static bool ApplyQuadraticDrag(
            FunctionCurveState curve,
            FunctionCurveState init,
            CurveDragHandleKind kind,
            double curX,
            double curY,
            double dx,
            double dy)
        {
            double a0 = init.GetParam("a", 1.0);
            double b0 = init.GetParam("b", 0.0);
            double c0 = init.GetParam("c", 0.0);
            if (Math.Abs(a0) < 1e-5) a0 = 0.1;

            double vx0 = -b0 / (2.0 * a0);
            double vy0 = a0 * vx0 * vx0 + b0 * vx0 + c0;

            if (kind == CurveDragHandleKind.QuadraticOpening)
            {
                double dxFromV = curX - vx0;
                if (Math.Abs(dxFromV) < 0.35)
                    dxFromV = dxFromV >= 0 ? 0.35 : -0.35;

                double rawA = (curY - vy0) / (dxFromV * dxFromV);
                double aNew = ClampAndRound(rawA, -10.0, 10.0, 0.1);
                if (Math.Abs(aNew) < 0.1)
                    aNew = curY >= vy0 ? 0.1 : -0.1;

                double bNew = RoundClean(-2.0 * aNew * vx0, 0.05);
                double cNew = RoundClean(aNew * vx0 * vx0 + vy0, 0.05);
                bool changed = SetIfChanged(curve, "a", aNew);
                changed |= SetIfChanged(curve, "b", bNew);
                changed |= SetIfChanged(curve, "c", cNew);
                return changed;
            }

            // Vertex or CurveBody drag: translate entire parabola rigidly so vertex follows pointer
            double vxNew = kind == CurveDragHandleKind.QuadraticVertex
                ? ClampAndRound(curX, -30.0, 30.0, 0.1)
                : ClampAndRound(vx0 + dx, -30.0, 30.0, 0.1);
            double vyNew = kind == CurveDragHandleKind.QuadraticVertex
                ? ClampAndRound(curY, -50.0, 50.0, 0.1)
                : ClampAndRound(vy0 + dy, -50.0, 50.0, 0.1);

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
                double aNew = ClampAndRound(curY - k0, -15.0, 15.0, 0.1);
                if (Math.Abs(aNew) < 0.1)
                    aNew = curY >= k0 ? 0.1 : -0.1;
                return SetIfChanged(curve, "A", aNew);
            }

            if (session.HandleKind == CurveDragHandleKind.TrigFrequency)
            {
                double dist = curX - session.AnchorX;
                double sign = session.ReferenceDeltaAngle >= 0 ? 1.0 : -1.0;
                if (dist * sign < 0.25)
                    dist = sign * 0.25;
                double wNew = ClampAndRound(Math.Abs(session.ReferenceDeltaAngle / dist), 0.2, 8.0, 0.1);
                double pNew = WrapPhase(session.AnchorAngle - wNew * session.AnchorX);
                pNew = SnapPhase(pNew);

                bool changed = SetIfChanged(curve, "w", wNew);
                changed |= SetIfChanged(curve, "p", pNew);
                return changed;
            }

            // Whole-wave translation: vertical shift -> k, horizontal shift -> phase φ
            double kNew = ClampAndRound(k0 + dy, -30.0, 30.0, 0.1);
            double pShift = SnapPhase(WrapPhase(p0 - w0 * dx));
            bool moved = SetIfChanged(curve, "k", kNew);
            moved |= SetIfChanged(curve, "p", pShift);
            return moved;
        }

        private static bool ApplyGeneralDrag(
            FunctionCurveState curve,
            CurveDragSession session,
            double dy)
        {
            if (string.IsNullOrWhiteSpace(session.GeneralBaseExpression))
                return false;

            double newConst = ClampAndRound(session.GeneralInitialConstant + dy, -50.0, 50.0, 0.1);
            string nextExpr;
            if (Math.Abs(newConst) < 1e-6)
            {
                nextExpr = session.GeneralBaseExpression;
            }
            else if (newConst > 0)
            {
                nextExpr = session.GeneralBaseExpression + "+" + newConst.ToString("0.##", CultureInfo.InvariantCulture);
            }
            else
            {
                nextExpr = session.GeneralBaseExpression + newConst.ToString("0.##", CultureInfo.InvariantCulture);
            }

            if (string.Equals(curve.TemplateExpression, nextExpr, StringComparison.Ordinal))
                return false;

            if (!MathFunctionExpression.TryParse(nextExpr, out _))
                return false;

            curve.TemplateExpression = nextExpr;
            return true;
        }

        private static void SplitGeneralConstant(string expression, out string baseExpr, out double constant)
        {
            string s = (expression ?? string.Empty).Replace(" ", string.Empty);
            Match m = TrailingConstantRegex.Match(s);
            if (m.Success &&
                double.TryParse(m.Groups["num"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                // Make sure the split is at parenthesis depth 0
                string candidateBase = m.Groups["base"].Value;
                int depth = 0;
                foreach (char ch in candidateBase)
                {
                    if (ch == '(') depth++;
                    else if (ch == ')') depth--;
                }
                if (depth == 0)
                {
                    baseExpr = candidateBase;
                    constant = m.Groups["sign"].Value == "-" ? -val : val;
                    return;
                }
            }

            baseExpr = s;
            constant = 0.0;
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

        private static double ClampAndRound(double value, double min, double max, double step)
        {
            double clamped = Math.Max(min, Math.Min(max, value));
            double rounded = Math.Round(clamped / step) * step;
            rounded = Math.Round(rounded, 4);
            return Math.Abs(rounded) < 1e-6 ? 0.0 : rounded;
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
            // Gently snap near clean π/4 multiples so dragged trig curves display neat textbook phases (π/2, -π/4, π...)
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
            curve.SetParam(name, value);
            return true;
        }
    }
}
