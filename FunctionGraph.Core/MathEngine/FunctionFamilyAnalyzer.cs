using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using FunctionGraph.Core.Models;

namespace FunctionGraph.Core.MathEngine
{
    /// <summary>
    /// Classifies linear, quadratic, and trigonometric functions, extracts concrete numerical parameters
    /// so any handwritten formula immediately gets interactive sliders, formats crisp printed mathematical
    /// notation, and computes classroom key points (intercepts, vertex, roots, symmetry axis).
    /// </summary>
    public static class FunctionFamilyAnalyzer
    {
        public static readonly string[] DefaultPalette =
        {
            "#FF2563EB", "#FF10B981", "#FFF97316", "#FF8B5CF6", "#FFEC4899", "#FF06B6D4"
        };

        private static readonly Regex ConcreteTrigRegex = new Regex(
            @"^(?<amp>[+-]?(?:\d+(?:\.\d+)?)?)?\s*\*?\s*(?<fn>sin|cos|tan)\s*\(\s*(?<inner>[^()]+)\s*\)\s*(?<shift>[+-]\s*\d+(?:\.\d+)?)?$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex SymbolicTrigRegex = new Regex(
            @"(?<fn>sin|cos|tan)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static string GetFamilyDisplayName(FunctionFamily family)
        {
            switch (family)
            {
                case FunctionFamily.Linear: return "一次函数";
                case FunctionFamily.Quadratic: return "二次函数";
                case FunctionFamily.Trigonometric: return "三角函数";
                default: return "通用函数";
            }
        }

        public static FunctionCurveState AnalyzeAndBuildCurve(string rawExpression, string colorHex = null)
        {
            MathFunctionExpression expr = MathFunctionExpression.Parse(rawExpression);
            string color = string.IsNullOrWhiteSpace(colorHex) ? DefaultPalette[0] : colorHex;
            string cleaned = expr.CanonicalSource;

            // 1. Check Trigonometric Family (sin / cos / tan)
            string trigFn = expr.FunctionsUsed.FirstOrDefault(f =>
                string.Equals(f, "sin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(f, "cos", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(f, "tan", StringComparison.OrdinalIgnoreCase));

            if (!string.IsNullOrEmpty(trigFn))
            {
                string fnLower = trigFn.ToLowerInvariant();
                if (TryExtractConcreteTrigParams(cleaned, out double amp, out double omega, out double phi, out double shift))
                    return BuildTrigonometricCurve(fnLower, amp, omega, phi, shift, color);

                if (expr.ParametersUsed.Count > 0 || SymbolicTrigRegex.IsMatch(cleaned))
                    return BuildTrigonometricCurve(fnLower, 1.0, 1.0, 0.0, 0.0, color);
            }

            // 2. Concrete expression (no symbolic parameters): detect exact Linear or Quadratic polynomial numerically
            if (expr.ParametersUsed.Count == 0 && expr.FunctionsUsed.Count == 0)
            {
                if (TryExtractPolynomial(expr, out double a, out double b, out double c))
                {
                    if (Math.Abs(a) > 1e-6)
                        return BuildQuadraticCurve(a, b, c, color);
                    if (Math.Abs(b) > 1e-6 || cleaned.IndexOf('x') >= 0 || cleaned.IndexOf('X') >= 0)
                        return BuildLinearCurve(b, c, color);
                }
            }

            // 3. Symbolic Quadratic (contains ^2 or a, b, c)
            if (cleaned.IndexOf("^2", StringComparison.Ordinal) >= 0 && expr.FunctionsUsed.Count == 0)
            {
                return BuildQuadraticCurve(1.0, 0.0, 0.0, color);
            }

            // 4. Symbolic Linear (e.g. kx + b, ax + b)
            if (expr.FunctionsUsed.Count == 0 &&
                (expr.ParametersUsed.Contains("k") || (expr.ParametersUsed.Contains("a") && expr.ParametersUsed.Contains("b") && cleaned.IndexOf('^') < 0)))
            {
                return BuildLinearCurve(1.0, 0.0, color);
            }

            // 5. Fallback General Function (preserve original expression and any detected parameters)
            var generalParams = new List<FunctionParameterSpec>();
            foreach (string p in expr.ParametersUsed)
            {
                double def = (p == "a" || p == "k" || p == "A" || p == "w") ? 1.0 : 0.0;
                generalParams.Add(new FunctionParameterSpec
                {
                    Name = p,
                    DisplaySymbol = p == "w" ? "ω" : (p == "p" ? "φ" : p),
                    Description = "参数 " + p,
                    Value = def,
                    DefaultValue = def,
                    Minimum = -6,
                    Maximum = 6,
                    Step = 0.1
                });
            }

            return new FunctionCurveState
            {
                Family = FunctionFamily.General,
                TemplateExpression = cleaned,
                Parameters = generalParams,
                ColorHex = color
            };
        }

        public static FunctionCurveState BuildLinearCurve(double k, double b, string colorHex = "#FF2563EB")
        {
            double rk = RoundParam(k);
            double rb = RoundParam(b);
            double kBound = Math.Max(6, Math.Ceiling(Math.Abs(rk) + 2));
            double bBound = Math.Max(6, Math.Ceiling(Math.Abs(rb) + 2));
            return new FunctionCurveState
            {
                Family = FunctionFamily.Linear,
                TemplateExpression = "k*x+b",
                ColorHex = colorHex,
                Parameters = new List<FunctionParameterSpec>
                {
                    new FunctionParameterSpec { Name = "k", DisplaySymbol = "k", Description = "斜率（倾斜程度）", Value = rk, DefaultValue = rk, Minimum = -kBound, Maximum = kBound, Step = 0.1 },
                    new FunctionParameterSpec { Name = "b", DisplaySymbol = "b", Description = "截距（上下平移）", Value = rb, DefaultValue = rb, Minimum = -bBound, Maximum = bBound, Step = 0.1 }
                }
            };
        }

        public static FunctionCurveState BuildQuadraticCurve(double a, double b, double c, string colorHex = "#FF10B981")
        {
            double ra = RoundParam(a);
            double rb = RoundParam(b);
            double rc = RoundParam(c);
            double aBound = Math.Max(5, Math.Ceiling(Math.Abs(ra) + 2));
            double bBound = Math.Max(6, Math.Ceiling(Math.Abs(rb) + 2));
            double cBound = Math.Max(6, Math.Ceiling(Math.Abs(rc) + 2));
            return new FunctionCurveState
            {
                Family = FunctionFamily.Quadratic,
                TemplateExpression = "a*x^2+b*x+c",
                ColorHex = colorHex,
                Parameters = new List<FunctionParameterSpec>
                {
                    new FunctionParameterSpec { Name = "a", DisplaySymbol = "a", Description = "开口方向与宽窄", Value = ra, DefaultValue = ra, Minimum = -aBound, Maximum = aBound, Step = 0.1 },
                    new FunctionParameterSpec { Name = "b", DisplaySymbol = "b", Description = "对称轴左右位置", Value = rb, DefaultValue = rb, Minimum = -bBound, Maximum = bBound, Step = 0.1 },
                    new FunctionParameterSpec { Name = "c", DisplaySymbol = "c", Description = "纵轴截距平移", Value = rc, DefaultValue = rc, Minimum = -cBound, Maximum = cBound, Step = 0.1 }
                }
            };
        }

        public static FunctionCurveState BuildTrigonometricCurve(
            string trigKind, double amplitude, double omega, double phi, double shift, string colorHex = "#FFF97316")
        {
            string fn = string.IsNullOrWhiteSpace(trigKind) ? "sin" : trigKind.ToLowerInvariant();
            double rA = RoundParam(amplitude);
            double rW = RoundParam(Math.Abs(omega) < 0.05 ? 1.0 : omega);
            double rP = RoundParam(phi);
            double rK = RoundParam(shift);
            double aBound = Math.Max(5, Math.Ceiling(Math.Abs(rA) + 2));
            double wBound = Math.Max(5, Math.Ceiling(Math.Abs(rW) + 2));
            double kBound = Math.Max(5, Math.Ceiling(Math.Abs(rK) + 2));
            return new FunctionCurveState
            {
                Family = FunctionFamily.Trigonometric,
                TrigKind = fn,
                TemplateExpression = $"A*{fn}(w*x+p)+k",
                ColorHex = colorHex,
                Parameters = new List<FunctionParameterSpec>
                {
                    new FunctionParameterSpec { Name = "A", DisplaySymbol = "A", Description = "振幅（波峰高度）", Value = rA, DefaultValue = rA, Minimum = -aBound, Maximum = aBound, Step = 0.1 },
                    new FunctionParameterSpec { Name = "w", DisplaySymbol = "ω", Description = "频率（周期伸缩）", Value = rW, DefaultValue = rW, Minimum = 0.2, Maximum = wBound, Step = 0.1 },
                    new FunctionParameterSpec { Name = "p", DisplaySymbol = "φ", Description = "初相（左右平移）", Value = rP, DefaultValue = rP, Minimum = -6.3, Maximum = 6.3, Step = 0.1 },
                    new FunctionParameterSpec { Name = "k", DisplaySymbol = "k", Description = "偏置（上下平移）", Value = rK, DefaultValue = rK, Minimum = -kBound, Maximum = kBound, Step = 0.1 }
                }
            };
        }

        public static FunctionViewportState BuildRecommendedViewport(FunctionCurveState curve, bool darkTheme = false)
        {
            if (curve == null) return new FunctionViewportState { DarkBoardTheme = darkTheme };
            if (curve.Family == FunctionFamily.Trigonometric)
            {
                double amp = Math.Max(1.5, Math.Abs(curve.GetParam("A", 1)) + Math.Abs(curve.GetParam("k", 0)) + 1.5);
                double yRange = Math.Min(10, Math.Ceiling(amp));
                return new FunctionViewportState
                {
                    XMin = -2 * Math.PI,
                    XMax = 2 * Math.PI,
                    YMin = -yRange,
                    YMax = yRange,
                    XTick = Math.PI / 2,
                    YTick = 1,
                    UsePiTicks = true,
                    DarkBoardTheme = darkTheme
                };
            }
            if (curve.Family == FunctionFamily.Quadratic)
            {
                double a = curve.GetParam("a", 1);
                double b = curve.GetParam("b", 0);
                double c = curve.GetParam("c", 0);
                double vx = Math.Abs(a) > 1e-6 ? -b / (2 * a) : 0;
                double vy = Math.Abs(a) > 1e-6 ? c - b * b / (4 * a) : c;
                double cx = Math.Round(vx);
                double yMin = Math.Min(-4, Math.Floor(vy) - 2);
                double yMax = Math.Max(8, Math.Ceiling(vy) + 6);
                return new FunctionViewportState
                {
                    XMin = cx - 6,
                    XMax = cx + 6,
                    YMin = yMin,
                    YMax = yMax,
                    XTick = 1,
                    YTick = (yMax - yMin) > 14 ? 2 : 1,
                    UsePiTicks = false,
                    DarkBoardTheme = darkTheme
                };
            }
            return new FunctionViewportState
            {
                XMin = -6,
                XMax = 6,
                YMin = -5,
                YMax = 5,
                XTick = 1,
                YTick = 1,
                UsePiTicks = false,
                DarkBoardTheme = darkTheme
            };
        }

        /// <summary>Formats a crisp printed mathematical equation using real minus signs and Unicode superscripts.</summary>
        public static string FormatPrintedFormula(FunctionCurveState curve)
        {
            if (curve == null) return "y = f(x)";
            if (curve.Family == FunctionFamily.Linear)
            {
                double k = curve.GetParam("k", 1);
                double b = curve.GetParam("b", 0);
                var sb = new StringBuilder("y = ");
                bool hasTerm = false;
                if (Math.Abs(k) > 1e-6)
                {
                    sb.Append(FormatCoeff(k, first: true, variable: "x"));
                    hasTerm = true;
                }
                if (Math.Abs(b) > 1e-6 || !hasTerm)
                {
                    sb.Append(FormatConstantTerm(b, first: !hasTerm));
                }
                return sb.ToString();
            }

            if (curve.Family == FunctionFamily.Quadratic)
            {
                double a = curve.GetParam("a", 1);
                double b = curve.GetParam("b", 0);
                double c = curve.GetParam("c", 0);
                var sb = new StringBuilder("y = ");
                bool hasTerm = false;
                if (Math.Abs(a) > 1e-6)
                {
                    sb.Append(FormatCoeff(a, first: true, variable: "x²"));
                    hasTerm = true;
                }
                if (Math.Abs(b) > 1e-6)
                {
                    sb.Append(FormatCoeff(b, first: !hasTerm, variable: "x"));
                    hasTerm = true;
                }
                if (Math.Abs(c) > 1e-6 || !hasTerm)
                {
                    sb.Append(FormatConstantTerm(c, first: !hasTerm));
                }
                return sb.ToString();
            }

            if (curve.Family == FunctionFamily.Trigonometric)
            {
                string fn = string.IsNullOrWhiteSpace(curve.TrigKind) ? "sin" : curve.TrigKind;
                double amp = curve.GetParam("A", 1);
                double omega = curve.GetParam("w", 1);
                double phi = curve.GetParam("p", 0);
                double shift = curve.GetParam("k", 0);

                var inner = new StringBuilder();
                inner.Append(FormatCoeff(omega, first: true, variable: "x"));
                if (Math.Abs(phi) > 1e-6)
                    inner.Append(FormatConstantTerm(phi, first: false));

                var sb = new StringBuilder("y = ");
                if (Math.Abs(amp) < 1e-6)
                {
                    sb.Append(FormatConstantTerm(shift, first: true));
                    return sb.ToString();
                }

                if (Math.Abs(amp - 1) < 1e-6) sb.Append(fn);
                else if (Math.Abs(amp + 1) < 1e-6) sb.Append("−").Append(fn);
                else sb.Append(FormatNumber(amp)).Append(fn);

                sb.Append("(").Append(inner).Append(")");
                if (Math.Abs(shift) > 1e-6)
                    sb.Append(FormatConstantTerm(shift, first: false));
                return sb.ToString();
            }

            return "y = " + (curve.TemplateExpression ?? string.Empty)
                .Replace("*", string.Empty)
                .Replace("^2", "²")
                .Replace("^3", "³")
                .Replace("-", "−");
        }

        public static List<FunctionKeyPoint> ComputeKeyPoints(FunctionCurveState curve, FunctionViewportState viewport)
        {
            var points = new List<FunctionKeyPoint>();
            if (curve == null || viewport == null) return points;

            if (curve.Family == FunctionFamily.Linear)
            {
                double k = curve.GetParam("k", 1);
                double b = curve.GetParam("b", 0);
                points.Add(new FunctionKeyPoint(0, b, $"截距 (0, {FormatNumPlain(b)})", FunctionKeyPointKind.YIntercept));
                if (Math.Abs(k) > 1e-5)
                {
                    double x0 = -b / k;
                    if (Math.Abs(x0) > 1e-5)
                        points.Add(new FunctionKeyPoint(x0, 0, $"零点 ({FormatNumPlain(x0)}, 0)", FunctionKeyPointKind.XIntercept));
                }
            }
            else if (curve.Family == FunctionFamily.Quadratic)
            {
                double a = curve.GetParam("a", 1);
                double b = curve.GetParam("b", 0);
                double c = curve.GetParam("c", 0);
                if (Math.Abs(a) > 1e-6)
                {
                    double vx = -b / (2 * a);
                    double vy = c - b * b / (4 * a);
                    points.Add(new FunctionKeyPoint(vx, vy, $"顶点 ({FormatNumPlain(vx)}, {FormatNumPlain(vy)})", FunctionKeyPointKind.Vertex));
                    points.Add(new FunctionKeyPoint(vx, 0, $"对称轴 x = {FormatNumPlain(vx)}", FunctionKeyPointKind.AxisOfSymmetry));

                    double delta = b * b - 4 * a * c;
                    if (delta > 1e-6)
                    {
                        double sqrtD = Math.Sqrt(delta);
                        double r1 = (-b - sqrtD) / (2 * a);
                        double r2 = (-b + sqrtD) / (2 * a);
                        points.Add(new FunctionKeyPoint(r1, 0, $"({FormatNumPlain(r1)}, 0)", FunctionKeyPointKind.XIntercept));
                        points.Add(new FunctionKeyPoint(r2, 0, $"({FormatNumPlain(r2)}, 0)", FunctionKeyPointKind.XIntercept));
                    }
                }
                points.Add(new FunctionKeyPoint(0, c, $"(0, {FormatNumPlain(c)})", FunctionKeyPointKind.YIntercept));
            }
            else if (curve.Family == FunctionFamily.Trigonometric)
            {
                double amp = curve.GetParam("A", 1);
                double omega = curve.GetParam("w", 1);
                double phi = curve.GetParam("p", 0);
                double shift = curve.GetParam("k", 0);
                string fn = string.IsNullOrWhiteSpace(curve.TrigKind) ? "sin" : curve.TrigKind;
                double y0 = fn == "sin" ? amp * Math.Sin(phi) + shift
                    : (fn == "cos" ? amp * Math.Cos(phi) + shift : amp * Math.Tan(phi) + shift);
                if (!double.IsNaN(y0) && !double.IsInfinity(y0))
                    points.Add(new FunctionKeyPoint(0, y0, $"(0, {FormatNumPlain(y0)})", FunctionKeyPointKind.YIntercept));

                if (fn != "tan" && Math.Abs(omega) > 1e-5 && Math.Abs(amp) > 1e-5)
                {
                    double targetAngle = fn == "sin" ? Math.PI / 2 : 0;
                    double peakX = (targetAngle - phi) / omega;
                    double period = 2 * Math.PI / Math.Abs(omega);
                    while (peakX < viewport.XMin) peakX += period;
                    while (peakX > viewport.XMax) peakX -= period;
                    if (peakX >= viewport.XMin && peakX <= viewport.XMax)
                    {
                        double peakY = shift + amp;
                        points.Add(new FunctionKeyPoint(peakX, peakY,
                            $"极值 y={FormatNumPlain(peakY)} · T={FormatNumPlain(period)}",
                            FunctionKeyPointKind.Extremum));
                    }
                }
            }

            return points;
        }

        private static bool TryExtractPolynomial(MathFunctionExpression expr, out double a, out double b, out double c)
        {
            a = b = c = 0;
            double[] xs = { -2.0, -1.0, 0.0, 1.0, 2.0, 3.0 };
            double[] ys = new double[xs.Length];
            for (int i = 0; i < xs.Length; i++)
            {
                ys[i] = expr.Evaluate(xs[i]);
                if (double.IsNaN(ys[i]) || double.IsInfinity(ys[i])) return false;
            }

            // Compute exact candidate quadratic from x = -1, 0, 1
            double candC = ys[2];
            double candA = (ys[3] + ys[1] - 2.0 * candC) * 0.5;
            double candB = (ys[3] - ys[1]) * 0.5;

            // Verify across all sample points including non-integer points
            double[] checkXs = { -2.0, 2.0, 3.0, 0.5, -1.5, 2.5 };
            foreach (double x in checkXs)
            {
                double expected = candA * x * x + candB * x + candC;
                double actual = expr.Evaluate(x);
                if (double.IsNaN(actual) || Math.Abs(expected - actual) > 1e-5)
                    return false;
            }

            a = Math.Abs(candA) < 1e-7 ? 0 : candA;
            b = Math.Abs(candB) < 1e-7 ? 0 : candB;
            c = Math.Abs(candC) < 1e-7 ? 0 : candC;
            return true;
        }

        private static bool TryExtractConcreteTrigParams(
            string cleaned, out double amp, out double omega, out double phi, out double shift)
        {
            amp = 1; omega = 1; phi = 0; shift = 0;
            string compact = cleaned.Replace(" ", string.Empty);
            Match m = ConcreteTrigRegex.Match(compact);
            if (!m.Success) return false;

            string ampStr = m.Groups["amp"].Value;
            if (string.IsNullOrEmpty(ampStr) || ampStr == "+") amp = 1.0;
            else if (ampStr == "-") amp = -1.0;
            else if (!double.TryParse(ampStr, NumberStyles.Float, CultureInfo.InvariantCulture, out amp)) return false;

            string shiftStr = m.Groups["shift"].Value;
            if (!string.IsNullOrEmpty(shiftStr))
            {
                if (!double.TryParse(shiftStr, NumberStyles.Float, CultureInfo.InvariantCulture, out shift))
                    return false;
            }

            string inner = m.Groups["inner"].Value;
            if (!MathFunctionExpression.TryParse(inner, out MathFunctionExpression innerExpr))
                return false;
            if (innerExpr.ParametersUsed.Count > 0 || innerExpr.FunctionsUsed.Count > 0)
                return false;
            if (!TryExtractPolynomial(innerExpr, out double ia, out double ib, out double ic) || Math.Abs(ia) > 1e-6)
                return false;

            omega = Math.Abs(ib) < 1e-6 ? 1.0 : ib;
            phi = ic;
            return true;
        }

        private static string FormatCoeff(double value, bool first, string variable)
        {
            double abs = Math.Abs(value);
            string sign = value < 0 ? (first ? "−" : " − ") : (first ? string.Empty : " + ");
            if (Math.Abs(abs - 1.0) < 1e-6) return sign + variable;
            return sign + FormatNumber(abs) + variable;
        }

        private static string FormatConstantTerm(double value, bool first)
        {
            if (Math.Abs(value) < 1e-6) return first ? "0" : string.Empty;
            string sign = value < 0 ? (first ? "−" : " − ") : (first ? string.Empty : " + ");
            return sign + FormatNumber(Math.Abs(value));
        }

        private static string FormatNumber(double value)
        {
            double rounded = Math.Round(value, 2);
            if (Math.Abs(rounded) < 1e-6) return "0";
            return rounded.ToString("0.##", CultureInfo.InvariantCulture).Replace("-", "−");
        }

        private static string FormatNumPlain(double value)
        {
            double rounded = Math.Round(value, 2);
            if (Math.Abs(rounded) < 1e-6) return "0";
            return rounded.ToString("0.##", CultureInfo.InvariantCulture);
        }

        public static double EvaluateCurve(FunctionCurveState curve, double x)
        {
            if (curve == null) return double.NaN;
            switch (curve.Family)
            {
                case FunctionFamily.Linear:
                    return curve.GetParam("k", 1.0) * x + curve.GetParam("b", 0.0);
                case FunctionFamily.Quadratic:
                {
                    double a = curve.GetParam("a", 1.0);
                    double b = curve.GetParam("b", 0.0);
                    double c = curve.GetParam("c", 0.0);
                    return (a * x + b) * x + c;
                }
                case FunctionFamily.Trigonometric:
                {
                    double amp = curve.GetParam("A", 1.0);
                    double w = curve.GetParam("w", 1.0);
                    double p = curve.GetParam("p", 0.0);
                    double k = curve.GetParam("k", 0.0);
                    double angle = w * x + p;
                    string fn = (curve.TrigKind ?? "sin").ToLowerInvariant();
                    double trigVal;
                    if (fn == "cos") trigVal = Math.Cos(angle);
                    else if (fn == "tan")
                    {
                        double c = Math.Cos(angle);
                        if (Math.Abs(c) < 1e-4) return double.NaN;
                        trigVal = Math.Sin(angle) / c;
                    }
                    else trigVal = Math.Sin(angle);
                    return amp * trigVal + k;
                }
                default:
                {
                    if (MathFunctionExpression.TryParse(curve.TemplateExpression, out MathFunctionExpression expr))
                        return expr.Evaluate(x, curve.BuildParameterMap());
                    return double.NaN;
                }
            }
        }

        private static double RoundParam(double value)
        {
            double r = Math.Round(value, 2);
            return Math.Abs(r) < 1e-6 ? 0.0 : r;
        }
    }
}
