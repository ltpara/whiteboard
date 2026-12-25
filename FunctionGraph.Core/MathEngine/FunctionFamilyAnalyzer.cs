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

        private static readonly Regex TrigNameCallRegex = new Regex(
            @"(?<fn>sin|cos|tan)\s*\(",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ScientificLiteralRegex = new Regex(
            @"(?<![\d.])(?:\d+(?:\.\d*)?|\.\d+)[eE][+\-]?\d+",
            RegexOptions.Compiled);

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
                if (TryExtractConcreteTrigParams(cleaned, out string extractedFn, out double amp, out double omega, out double phi, out double shift))
                    return BuildTrigonometricCurve(extractedFn, amp, omega, phi, shift, color);

                if (TryExtractSymbolicTrigParams(cleaned, expr, out string symFn, out double sAmp, out double sOmega, out double sPhi, out double sShift))
                    return BuildTrigonometricCurve(symFn, sAmp, sOmega, sPhi, sShift, color);
            }

            // 2. Concrete expression (no symbolic parameters): detect exact Linear, Quadratic, or Cubic polynomial numerically
            if (expr.ParametersUsed.Count == 0 && expr.FunctionsUsed.Count == 0)
            {
                if (TryExtractPolynomial(expr, out double a, out double b, out double c))
                {
                    if (Math.Abs(a) > 1e-6)
                        return BuildQuadraticCurve(a, b, c, color);
                    if (Math.Abs(a) == 0 &&
                        (Math.Abs(b) > 1e-6 || (Math.Abs(b) == 0 && (cleaned.IndexOf('x') >= 0 || cleaned.IndexOf('X') >= 0))))
                        return BuildLinearCurve(b, c, color);
                }

                if (TryExtractCubicPolynomial(expr, out double ca, out double cb, out double cc, out double cd))
                {
                    return BuildCubicCurve(ca, cb, cc, cd, color);
                }
            }

            // 3. Symbolic Quadratic (only when expression is an exact polynomial in {a, b, c}, preserving concrete terms)
            if (TryExtractSymbolicQuadratic(expr, out double qa, out double qb, out double qc))
            {
                return BuildQuadraticCurve(qa, qb, qc, color);
            }

            // 4. Symbolic Linear (only when expression is an exact linear function in {k, b} or {a, b}; never captures k/x or k*x^3)
            if (TryExtractSymbolicLinear(expr, out double lk, out double lb))
            {
                return BuildLinearCurve(lk, lb, color);
            }

            // 5. Fallback General Function (preserve original expression and any detected parameters)
            var generalParams = new List<FunctionParameterSpec>();
            foreach (string p in expr.ParametersUsed)
            {
                double def = (p == "a" || p == "k" || p == "A" || p == "w") ? 1.0 : 0.0;
                double bound = ComputeDefaultParameterBound(def);
                generalParams.Add(new FunctionParameterSpec
                {
                    Name = p,
                    DisplaySymbol = p == "w" ? "ω" : (p == "p" ? "φ" : p),
                    Description = "参数 " + p,
                    Value = def,
                    DefaultValue = def,
                    Minimum = -bound,
                    Maximum = bound,
                    Step = 0.1
                });
            }

            return new FunctionCurveState
            {
                Family = FunctionFamily.General,
                TemplateExpression = cleaned,
                InitialTemplateExpression = cleaned,
                Parameters = generalParams,
                ColorHex = color
            };
        }

        public static bool IsParameterizedCubic(FunctionCurveState curve)
        {
            if (curve == null ||
                curve.Family != FunctionFamily.General ||
                curve.Parameters == null ||
                curve.Parameters.Count == 0 ||
                string.IsNullOrWhiteSpace(curve.TemplateExpression))
            {
                return false;
            }

            if (!curve.TemplateExpression.StartsWith("a*x^3", StringComparison.Ordinal))
                return false;

            foreach (FunctionParameterSpec p in curve.Parameters)
            {
                if (p == null || (p.Name != "a" && p.Name != "b" && p.Name != "c" && p.Name != "d"))
                    return false;
            }
            return true;
        }

        public static double ComputeDefaultParameterBound(double initialValue, double defaultBound = FunctionParameterSpec.DefaultBound)
        {
            return FunctionParameterSpec.ComputeDefaultBound(initialValue, defaultBound);
        }

        public static bool IsCurveStateUsable(FunctionCurveState curve)
        {
            if (curve == null || !Enum.IsDefined(typeof(FunctionFamily), curve.Family) ||
                string.IsNullOrWhiteSpace(curve.TemplateExpression))
                return false;
            if (!MathFunctionExpression.TryParse(curve.TemplateExpression, out MathFunctionExpression expression))
                return false;
            Dictionary<string, double> values = curve.BuildParameterMap();
            foreach (string parameter in expression.ParametersUsed)
            {
                if (!values.ContainsKey(parameter)) return false;
            }
            return curve.Parameters == null || curve.Parameters.All(parameter =>
                parameter != null && !string.IsNullOrWhiteSpace(parameter.Name) &&
                !double.IsNaN(parameter.Value) && !double.IsInfinity(parameter.Value));
        }

        public static bool TryParseParameterValue(string rawText, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(rawText)) return false;

            string normalized = rawText.Trim()
                .Replace('−', '-')
                .Replace('–', '-')
                .Replace('—', '-')
                .Replace('－', '-')
                .Replace('＋', '+')
                .Replace('，', '.')
                .Replace(" ", string.Empty);

            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double direct))
            {
                if (double.IsNaN(direct) || double.IsInfinity(direct)) return false;
                if (Math.Abs(direct) > FunctionParameterSpec.MaximumParameterMagnitude) return false;
                value = Math.Abs(direct) < 1e-9 ? 0.0 : direct;
                return true;
            }

            try
            {
                MathFunctionExpression expr = MathFunctionExpression.Parse(normalized);
                if (expr.ParametersUsed.Count > 0) return false;
                // Ensure the expression is constant (does not depend on variable x)
                double v0 = expr.Evaluate(0.0);
                double v1 = expr.Evaluate(1.234567);
                if (double.IsNaN(v0) || double.IsInfinity(v0) || double.IsNaN(v1) || double.IsInfinity(v1))
                    return false;
                if (Math.Abs(v0 - v1) > 1e-7)
                    return false;
                if (Math.Abs(v0) > FunctionParameterSpec.MaximumParameterMagnitude)
                    return false;
                value = Math.Abs(v0) < 1e-9 ? 0.0 : v0;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static FunctionCurveState BuildCubicCurve(double a, double b, double c, double d, string colorHex = "#FF2563EB")
        {
            double ra = RoundParam(a);
            double rb = RoundParam(b);
            double rc = RoundParam(c);
            double rd = RoundParam(d);

            var parameters = new List<FunctionParameterSpec>();
            var exprTerms = new List<string>();

            double aBound = ComputeDefaultParameterBound(ra);
            parameters.Add(new FunctionParameterSpec { Name = "a", DisplaySymbol = "a", Description = "三次项系数", Value = ra, DefaultValue = ra, Minimum = -aBound, Maximum = aBound, Step = 0.1 });
            exprTerms.Add("a*x^3");

            if (Math.Abs(rb) > 1e-6)
            {
                double bBound = ComputeDefaultParameterBound(rb);
                parameters.Add(new FunctionParameterSpec { Name = "b", DisplaySymbol = "b", Description = "二次项系数", Value = rb, DefaultValue = rb, Minimum = -bBound, Maximum = bBound, Step = 0.1 });
                exprTerms.Add("b*x^2");
            }

            if (Math.Abs(rc) > 1e-6)
            {
                double cBound = ComputeDefaultParameterBound(rc);
                parameters.Add(new FunctionParameterSpec { Name = "c", DisplaySymbol = "c", Description = "一次项系数", Value = rc, DefaultValue = rc, Minimum = -cBound, Maximum = cBound, Step = 0.1 });
                exprTerms.Add("c*x");
            }

            if (Math.Abs(rd) > 1e-6)
            {
                double dBound = ComputeDefaultParameterBound(rd);
                parameters.Add(new FunctionParameterSpec { Name = "d", DisplaySymbol = "d", Description = "常数项（上下平移）", Value = rd, DefaultValue = rd, Minimum = -dBound, Maximum = dBound, Step = 0.1 });
                exprTerms.Add("d");
            }

            string template = string.Join("+", exprTerms);
            return new FunctionCurveState
            {
                Family = FunctionFamily.General,
                TemplateExpression = template,
                InitialTemplateExpression = template,
                ColorHex = colorHex,
                Parameters = parameters
            };
        }

        public static FunctionCurveState BuildLinearCurve(double k, double b, string colorHex = "#FF2563EB")
        {
            double rk = RoundParam(k);
            double rb = RoundParam(b);
            double kBound = ComputeDefaultParameterBound(rk);
            double bBound = ComputeDefaultParameterBound(rb);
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
            double aBound = ComputeDefaultParameterBound(ra);
            double bBound = ComputeDefaultParameterBound(rb);
            double cBound = ComputeDefaultParameterBound(rc);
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
            double rW = RoundParam(Math.Abs(omega) < 1e-6 ? 1.0 : omega);
            double rP = RoundParam(phi);
            double rK = RoundParam(shift);
            double aBound = ComputeDefaultParameterBound(rA);
            double wBound = ComputeDefaultParameterBound(rW);
            double wMin = rW >= 0.1
                ? 0.1
                : (rW > 0 ? Math.Min(0.001, rW) : Math.Min(-wBound, Math.Floor(rW - 2.0)));
            double pBound = Math.Min(FunctionParameterSpec.MaximumParameterMagnitude,
                Math.Max(6.3, Math.Ceiling(Math.Abs(rP) + Math.PI)));
            double kBound = ComputeDefaultParameterBound(rK);
            return new FunctionCurveState
            {
                Family = FunctionFamily.Trigonometric,
                TrigKind = fn,
                TemplateExpression = $"A*{fn}(w*x+p)+k",
                ColorHex = colorHex,
                Parameters = new List<FunctionParameterSpec>
                {
                    new FunctionParameterSpec { Name = "A", DisplaySymbol = "A", Description = "振幅（波峰高度）", Value = rA, DefaultValue = rA, Minimum = -aBound, Maximum = aBound, Step = 0.1 },
                    new FunctionParameterSpec { Name = "w", DisplaySymbol = "ω", Description = "频率（周期伸缩）", Value = rW, DefaultValue = rW, Minimum = wMin, Maximum = wBound, Step = 0.1 },
                    new FunctionParameterSpec { Name = "p", DisplaySymbol = "φ", Description = "初相（左右平移）", Value = rP, DefaultValue = rP, Minimum = -pBound, Maximum = pBound, Step = 0.1 },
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
                double yRange = Math.Min(50000, Math.Ceiling(amp));
                return new FunctionViewportState
                {
                    XMin = -2 * Math.PI,
                    XMax = 2 * Math.PI,
                    YMin = -yRange,
                    YMax = yRange,
                    XTick = Math.PI / 2,
                    YTick = ChooseSafeTick(yRange * 2.0, 10),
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
                double cx = Math.Max(-50000, Math.Min(50000, Math.Round(vx)));
                double clampedVy = Math.Max(-50000, Math.Min(50000, vy));
                double yMin = Math.Min(-4, Math.Floor(clampedVy) - 2);
                double yMax = Math.Max(8, Math.Ceiling(clampedVy) + 6);
                double ySpan = Math.Max(1.0, yMax - yMin);
                return new FunctionViewportState
                {
                    XMin = cx - 6,
                    XMax = cx + 6,
                    YMin = yMin,
                    YMax = yMax,
                    XTick = 1,
                    YTick = ChooseSafeTick(ySpan, 12),
                    UsePiTicks = false,
                    DarkBoardTheme = darkTheme
                };
            }
            double yIntercept = curve.Family == FunctionFamily.Linear
                ? curve.GetParam("b", 0)
                : (IsParameterizedCubic(curve) ? curve.GetParam("d", 0) : 0);
            double clampedY = Math.Max(-50000, Math.Min(50000, yIntercept));
            double defaultYMin = Math.Min(-5, Math.Floor(clampedY) - 4);
            double defaultYMax = Math.Max(5, Math.Ceiling(clampedY) + 4);
            double defaultYSpan = Math.Max(1.0, defaultYMax - defaultYMin);
            return new FunctionViewportState
            {
                XMin = -6,
                XMax = 6,
                YMin = defaultYMin,
                YMax = defaultYMax,
                XTick = 1,
                YTick = ChooseSafeTick(defaultYSpan, 10),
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
                    inner.Append(FormatPhaseTerm(phi));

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

            if (IsParameterizedCubic(curve))
            {
                double a = curve.GetParam("a", 1);
                double b = curve.GetParam("b", 0);
                double c = curve.GetParam("c", 0);
                double d = curve.GetParam("d", 0);
                var sb = new StringBuilder("y = ");
                bool hasTerm = false;
                if (Math.Abs(a) > 1e-6) { sb.Append(FormatCoeff(a, first: true, variable: "x³")); hasTerm = true; }
                if (Math.Abs(b) > 1e-6) { sb.Append(FormatCoeff(b, first: !hasTerm, variable: "x²")); hasTerm = true; }
                if (Math.Abs(c) > 1e-6) { sb.Append(FormatCoeff(c, first: !hasTerm, variable: "x")); hasTerm = true; }
                if (Math.Abs(d) > 1e-6 || !hasTerm) { sb.Append(FormatConstantTerm(d, first: !hasTerm)); }
                return sb.ToString();
            }

            string originalTemplateText = curve.TemplateExpression ?? string.Empty;
            string templateText = ExpandScientificLiteralsForDisplay(originalTemplateText);
            Dictionary<string, double> parameterValues = curve.BuildParameterMap();
            if (parameterValues.Count > 0)
            {
                templateText = SubstituteGeneralParametersForDisplay(templateText, parameterValues);
            }

            var preservedScientificLiterals = new List<string>();
            string pretty = ScientificLiteralRegex.Replace(templateText, match =>
            {
                string marker = "\uE000" + preservedScientificLiterals.Count.ToString(CultureInfo.InvariantCulture) + "\uE001";
                preservedScientificLiterals.Add(match.Value);
                return marker;
            });

            pretty = Regex.Replace(pretty, @"\*(?=[A-Za-z(π])", string.Empty);
            pretty = pretty.Replace("*", "·");
            pretty = Regex.Replace(pretty, @"\^2(?![\d.eE(])", "²");
            pretty = Regex.Replace(pretty, @"\^3(?![\d.eE(])", "³");
            pretty = Regex.Replace(pretty, @"\^4(?![\d.eE(])", "⁴");
            pretty = pretty.Replace("pi", "π");
            pretty = Regex.Replace(pretty, @"(?<=[^\s(+\-^/·])\s*\+\s*", " + ");
            pretty = Regex.Replace(pretty, @"(?<=[^\s(+\-^/·])\s*-\s*", " − ");
            pretty = pretty.Replace("-", "−");

            pretty = Regex.Replace(pretty, "\\uE000(\\d+)\\uE001", match =>
                preservedScientificLiterals[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)]);

            if (pretty.Length > MathFunctionExpression.MaximumLength)
            {
                string fallbackText = parameterValues.Count > 0
                    ? SubstituteGeneralParametersForDisplay(originalTemplateText, parameterValues)
                    : originalTemplateText;
                pretty = fallbackText;
            }

            return "y = " + pretty;
        }

        private static string ExpandScientificLiteralsForDisplay(string expression)
        {
            if (string.IsNullOrEmpty(expression)) return expression ?? string.Empty;

            string expanded = ScientificLiteralRegex.Replace(expression,
                match =>
                {
                    if (!double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                        double.IsNaN(value) || double.IsInfinity(value))
                        return match.Value;

                    string roundTrip = value.ToString("R", CultureInfo.InvariantCulture);
                    int exponentMarker = roundTrip.IndexOfAny(new[] { 'e', 'E' });
                    if (exponentMarker < 0) return roundTrip;

                    string mantissa = roundTrip.Substring(0, exponentMarker);
                    int exponent = int.Parse(roundTrip.Substring(exponentMarker + 1), NumberStyles.Integer,
                        CultureInfo.InvariantCulture);
                    int decimalPosition = mantissa.IndexOf('.');
                    if (decimalPosition < 0) decimalPosition = mantissa.Length;
                    string digits = mantissa.Replace(".", string.Empty);
                    int expandedDecimalPosition = decimalPosition + exponent;

                    if (expandedDecimalPosition <= 0)
                        return "0." + new string('0', -expandedDecimalPosition) + digits;
                    if (expandedDecimalPosition >= digits.Length)
                        return digits + new string('0', expandedDecimalPosition - digits.Length);
                    return digits.Substring(0, expandedDecimalPosition) + "." +
                        digits.Substring(expandedDecimalPosition);
                });

            return expanded.Length <= MathFunctionExpression.MaximumLength ? expanded : expression;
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
                if (Math.Abs(a) <= 1e-6 || Math.Abs(-b / (2 * a)) >= 1e-4)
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
                    if (period > 1e-9 && !double.IsNaN(peakX) && !double.IsInfinity(peakX))
                    {
                        double kShift = Math.Ceiling((viewport.XMin - peakX) / period);
                        peakX += kShift * period;
                    }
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

        private static readonly string[] DisplayReservedIdentifiers =
        {
            "floor", "round", "asin", "acos", "atan", "sinh", "cosh", "tanh",
            "sqrt", "ceil", "sign", "sin", "cos", "tan", "abs", "exp", "log", "ln", "lg", "pi"
        };

        private static bool IsAsciiLetter(char ch) =>
            (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z');

        private static int MatchDisplayReservedIdentifierLength(string s, int index)
        {
            foreach (string kw in DisplayReservedIdentifiers)
            {
                if (index + kw.Length > s.Length) continue;
                if (string.Compare(s, index, kw, 0, kw.Length, StringComparison.OrdinalIgnoreCase) != 0)
                    continue;
                if ((kw == "asin" || kw == "acos" || kw == "atan") &&
                    s[index] == 'A' && char.IsLower(s[index + 1]))
                    continue;
                int after = index + kw.Length;
                if (kw == "pi" && after < s.Length && IsAsciiLetter(s[after]) && s[after] != 'x' && s[after] != 'X')
                    continue;
                return kw.Length;
            }
            return 0;
        }

        private static string SubstituteGeneralParametersForDisplay(string template, Dictionary<string, double> values)
        {
            if (string.IsNullOrWhiteSpace(template) || values == null || values.Count == 0)
                return template ?? string.Empty;

            var maskedScientificLiterals = new List<string>();
            var sb = new StringBuilder(template.Length + 16);
            int i = 0;

            while (i < template.Length)
            {
                char ch = template[i];

                // Scan numeric literals (including scientific notation like 1e-300, 2.5E+4) verbatim
                // and mask scientific literals so cleanup regexes cannot strip '1' or alter 'e'.
                if (char.IsDigit(ch) || (ch == '.' && i + 1 < template.Length && char.IsDigit(template[i + 1])))
                {
                    int start = i;
                    bool hasDot = false;
                    while (i < template.Length && (char.IsDigit(template[i]) || (!hasDot && template[i] == '.')))
                    {
                        if (template[i] == '.') hasDot = true;
                        i++;
                    }

                    bool isScientific = false;
                    if (i < template.Length && (template[i] == 'e' || template[i] == 'E'))
                    {
                        int expPos = i + 1;
                        if (expPos < template.Length && (template[expPos] == '+' || template[expPos] == '-'))
                            expPos++;
                        int expDigitsStart = expPos;
                        while (expPos < template.Length && char.IsDigit(template[expPos]))
                            expPos++;
                        if (expPos > expDigitsStart)
                        {
                            i = expPos;
                            isScientific = true;
                        }
                    }

                    string numLiteral = template.Substring(start, i - start);
                    if (isScientific)
                    {
                        string marker = "\uE002" + maskedScientificLiterals.Count.ToString(CultureInfo.InvariantCulture) + "\uE003";
                        maskedScientificLiterals.Add(numLiteral);
                        sb.Append(marker);
                    }
                    else
                    {
                        sb.Append(numLiteral);
                    }
                    continue;
                }

                if (IsAsciiLetter(ch))
                {
                    int reservedLen = MatchDisplayReservedIdentifierLength(template, i);
                    if (reservedLen > 0)
                    {
                        sb.Append(template, i, reservedLen);
                        i += reservedLen;
                        continue;
                    }

                    if (ch == 'x' || ch == 'X' || ch == 'e')
                    {
                        sb.Append(ch);
                        i++;
                        continue;
                    }

                    string name = ch.ToString();
                    if (!values.TryGetValue(name, out double val))
                    {
                        sb.Append(ch);
                        i++;
                        continue;
                    }

                    string numText = FormatNumPlain(val);

                    char prev = '\0';
                    for (int j = sb.Length - 1; j >= 0; j--)
                    {
                        if (!char.IsWhiteSpace(sb[j])) { prev = sb[j]; break; }
                    }
                    char next = '\0';
                    for (int j = i + 1; j < template.Length; j++)
                    {
                        if (!char.IsWhiteSpace(template[j])) { next = template[j]; break; }
                    }

                    bool insertedMultiply = false;
                    if (char.IsDigit(prev) || prev == ')' || prev == '\uE003')
                    {
                        sb.Append('*');
                        prev = '*';
                        insertedMultiply = true;
                    }

                    // Clean unit multiplication prefix (e.g. 1*x -> x, -1*x -> -x, ax^4 -> x^4, sin(bx) -> sin(-x))
                    if (!insertedMultiply &&
                        (next == '*' || next == 'x' || next == 'X' || next == '(' || IsAsciiLetter(next)) &&
                        (prev == '\0' || prev == '+' || prev == '-' || prev == '('))
                    {
                        if (Math.Abs(val - 1.0) < 1e-6 && next != '*')
                        {
                            i++;
                            continue;
                        }
                        if (Math.Abs(val + 1.0) < 1e-6 && next != '*' && (prev == '\0' || prev == '('))
                        {
                            sb.Append('-');
                            i++;
                            continue;
                        }
                    }

                    bool needsParens = val < 0 &&
                        (prev == '^' || prev == '*' || prev == '/' || prev == '+' || prev == '-' || next == '^');
                    sb.Append(needsParens ? "(" + numText + ")" : numText);

                    if (char.IsDigit(next) || next == '.')
                        sb.Append('*');

                    i++;
                    continue;
                }

                sb.Append(ch);
                i++;
            }

            string substituted = sb.ToString();

            // Clean up "+ (-n)" -> "- n", "- (-n)" -> "+ n", "1*x" -> "x"
            // Preserve parentheses when the negative number is the base of an exponent such as (-2)^2.
            substituted = Regex.Replace(substituted, @"\+\s*\(-(\d+(?:\.\d+)?)\)(?!\s*\^)", "- $1");
            substituted = Regex.Replace(substituted, @"(?<=[A-Za-z0-9)\uE003])\s*-\s*\(-(\d+(?:\.\d+)?)\)(?!\s*\^)", " + $1");
            substituted = Regex.Replace(substituted, @"(?<=^|[(])\s*-\s*\(-(\d+(?:\.\d+)?)\)(?!\s*\^)", "$1");
            substituted = Regex.Replace(substituted, @"(?<=^|[+\-(])(\s*)1\s*(?:\*\s*)?(?=[A-Za-z(])", "$1");
            substituted = Regex.Replace(substituted, @"(?<=^|[(])\s*-1\s*\*\s*(?=[A-Za-z(])", "-");

            if (maskedScientificLiterals.Count > 0)
            {
                substituted = Regex.Replace(substituted, "\\uE002(\\d+)\\uE003", match =>
                    maskedScientificLiterals[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)]);
            }

            return substituted;
        }

        private static bool TryExtractPolynomial(MathFunctionExpression expr, out double a, out double b, out double c)
        {
            return TryExtractPolynomial(x => expr.Evaluate(x), out a, out b, out c);
        }

        private static bool TryExtractPolynomial(Func<double, double> evaluate, out double a, out double b, out double c)
        {
            a = b = c = 0;
            double[] xs = { -2.0, -1.0, 0.0, 1.0, 2.0, 3.0 };
            double[] ys = new double[xs.Length];
            double maxSampleAbs = 0.0;
            for (int i = 0; i < xs.Length; i++)
            {
                ys[i] = evaluate(xs[i]);
                if (double.IsNaN(ys[i]) || double.IsInfinity(ys[i])) return false;
                double absY = Math.Abs(ys[i]);
                if (absY > maxSampleAbs) maxSampleAbs = absY;
            }

            // Compute exact candidate quadratic from x = -1, 0, 1
            double candC = ys[2];
            double candA = (ys[3] + ys[1] - 2.0 * candC) * 0.5;
            double candB = (ys[3] - ys[1]) * 0.5;

            // Verify across all sample points including non-integer points using relative + absolute tolerance
            double[] checkXs = { -2.0, 2.0, 3.0, 0.5, -1.5, 2.5 };
            foreach (double x in checkXs)
            {
                double expected = candA * x * x + candB * x + candC;
                double actual = evaluate(x);
                if (double.IsNaN(actual) || double.IsInfinity(actual))
                    return false;
                double absActual = Math.Abs(actual);
                if (absActual > maxSampleAbs) maxSampleAbs = absActual;
                double scale = Math.Max(maxSampleAbs, Math.Abs(expected));
                double tol = Math.Min(1e-5, scale * 1e-5);
                if (Math.Abs(expected - actual) > tol)
                    return false;
            }

            a = Math.Abs(candA) < 1e-7 ? 0 : candA;
            b = Math.Abs(candB) < 1e-7 ? 0 : candB;
            c = Math.Abs(candC) < 1e-7 ? 0 : candC;
            if (a == 0 && b == 0 && c == 0 && maxSampleAbs > 0)
                return false;
            return true;
        }

        private static bool TryExtractLinearWithParams(
            MathFunctionExpression expr,
            string slopeParam,
            string interceptParam,
            double defaultSlope,
            double defaultIntercept,
            out double slope,
            out double intercept)
        {
            slope = defaultSlope;
            intercept = defaultIntercept;
            if (expr == null || expr.FunctionsUsed.Count > 0) return false;
            foreach (string p in expr.ParametersUsed)
            {
                if (!string.Equals(p, slopeParam, StringComparison.Ordinal) &&
                    !string.Equals(p, interceptParam, StringComparison.Ordinal))
                    return false;
            }

            bool hasSlope = expr.ParametersUsed.Contains(slopeParam);
            bool hasIntercept = expr.ParametersUsed.Contains(interceptParam);

            var map1 = new Dictionary<string, double>(StringComparer.Ordinal)
            {
                [slopeParam] = 2.3,
                [interceptParam] = -1.7
            };
            var map2 = new Dictionary<string, double>(StringComparer.Ordinal)
            {
                [slopeParam] = -1.1,
                [interceptParam] = 3.5
            };

            if (!TryExtractPolynomial(x => expr.Evaluate(x, map1), out double a1, out double k1, out double b1) ||
                !TryExtractPolynomial(x => expr.Evaluate(x, map2), out double a2, out double k2, out double b2))
                return false;

            if (Math.Abs(a1) > 1e-6 || Math.Abs(a2) > 1e-6)
                return false;

            if (hasSlope)
            {
                if (Math.Abs(k1 - map1[slopeParam]) > 1e-5 || Math.Abs(k2 - map2[slopeParam]) > 1e-5)
                    return false;
                slope = defaultSlope;
            }
            else
            {
                if (Math.Abs(k1 - k2) > 1e-5 || Math.Abs(k1) < 1e-6)
                    return false;
                slope = k1;
            }

            if (hasIntercept)
            {
                if (Math.Abs(b1 - map1[interceptParam]) > 1e-5 || Math.Abs(b2 - map2[interceptParam]) > 1e-5)
                    return false;
                intercept = defaultIntercept;
            }
            else
            {
                if (Math.Abs(b1 - b2) > 1e-5)
                    return false;
                intercept = b1;
            }

            return true;
        }

        private static bool TryExtractSymbolicLinear(MathFunctionExpression expr, out double k, out double b)
        {
            k = 1.0;
            b = 0.0;
            if (expr == null || expr.FunctionsUsed.Count > 0 || expr.ParametersUsed.Count == 0)
                return false;

            if (TryExtractLinearWithParams(expr, "k", "b", 1.0, 0.0, out k, out b))
                return true;

            if (expr.ParametersUsed.Contains("a") && expr.ParametersUsed.Contains("b") &&
                TryExtractLinearWithParams(expr, "a", "b", 1.0, 0.0, out k, out b))
                return true;

            return false;
        }

        private static bool TryExtractSymbolicQuadratic(MathFunctionExpression expr, out double a, out double b, out double c)
        {
            a = 1.0; b = 0.0; c = 0.0;
            if (expr == null || expr.FunctionsUsed.Count > 0 || expr.ParametersUsed.Count == 0)
                return false;

            foreach (string p in expr.ParametersUsed)
            {
                if (p != "a" && p != "b" && p != "c")
                    return false;
            }

            var map1 = new Dictionary<string, double>(StringComparer.Ordinal) { ["a"] = 1.7, ["b"] = -2.3, ["c"] = 0.9 };
            var map2 = new Dictionary<string, double>(StringComparer.Ordinal) { ["a"] = -0.8, ["b"] = 1.4, ["c"] = -3.1 };

            if (!TryExtractPolynomial(x => expr.Evaluate(x, map1), out double a1, out double b1, out double c1) ||
                !TryExtractPolynomial(x => expr.Evaluate(x, map2), out double a2, out double b2, out double c2))
                return false;

            bool hasA = expr.ParametersUsed.Contains("a");
            bool hasB = expr.ParametersUsed.Contains("b");
            bool hasC = expr.ParametersUsed.Contains("c");

            if (hasA)
            {
                if (Math.Abs(a1 - map1["a"]) > 1e-5 || Math.Abs(a2 - map2["a"]) > 1e-5)
                    return false;
                a = 1.0;
            }
            else
            {
                if (Math.Abs(a1 - a2) > 1e-5 || Math.Abs(a1) < 1e-6)
                    return false;
                a = a1;
            }

            if (hasB)
            {
                if (Math.Abs(b1 - map1["b"]) > 1e-5 || Math.Abs(b2 - map2["b"]) > 1e-5)
                    return false;
                b = 0.0;
            }
            else
            {
                if (Math.Abs(b1 - b2) > 1e-5)
                    return false;
                b = b1;
            }

            if (hasC)
            {
                if (Math.Abs(c1 - map1["c"]) > 1e-5 || Math.Abs(c2 - map2["c"]) > 1e-5)
                    return false;
                c = 0.0;
            }
            else
            {
                if (Math.Abs(c1 - c2) > 1e-5)
                    return false;
                c = c1;
            }

            return true;
        }

        private static bool TryExtractSymbolicTrigParams(
            string cleaned,
            MathFunctionExpression expr,
            out string trigFn,
            out double amp,
            out double omega,
            out double phi,
            out double shift)
        {
            trigFn = "sin"; amp = 1; omega = 1; phi = 0; shift = 0;
            if (string.IsNullOrWhiteSpace(cleaned) || expr == null ||
                expr.ParametersUsed.Count == 0 || expr.FunctionsUsed.Count != 1)
                return false;

            MatchCollection matches = TrigNameCallRegex.Matches(cleaned);
            if (matches.Count != 1) return false;

            Match m = matches[0];
            trigFn = m.Groups["fn"].Value.ToLowerInvariant();
            int openParen = m.Index + m.Length - 1;
            int closeParen = FindMatchingCloseParen(cleaned, openParen);
            if (closeParen < 0) return false;

            string inner = cleaned.Substring(openParen + 1, closeParen - openParen - 1);
            if (!MathFunctionExpression.TryParse(inner, out MathFunctionExpression innerExpr))
                return false;
            if (!TryExtractLinearWithParams(innerExpr, "w", "p", 1.0, 0.0, out omega, out phi))
                return false;

            string prefix = cleaned.Substring(0, m.Index);
            string suffix = cleaned.Substring(closeParen + 1);
            if (ContainsVariableX(prefix) || ContainsVariableX(suffix))
                return false;

            string outerSource = prefix + "(x)" + suffix;
            if (!MathFunctionExpression.TryParse(outerSource, out MathFunctionExpression outerExpr))
                return false;
            if (!TryExtractLinearWithParams(outerExpr, "A", "k", 1.0, 0.0, out amp, out shift))
                return false;

            return true;
        }

        private static bool TryExtractConcreteTrigParams(
            string cleaned, out string trigFn, out double amp, out double omega, out double phi, out double shift)
        {
            trigFn = "sin"; amp = 1; omega = 1; phi = 0; shift = 0;
            if (string.IsNullOrWhiteSpace(cleaned)) return false;

            MatchCollection matches = TrigNameCallRegex.Matches(cleaned);
            if (matches.Count != 1) return false;

            Match m = matches[0];
            trigFn = m.Groups["fn"].Value.ToLowerInvariant();
            int openParen = m.Index + m.Length - 1;
            int closeParen = FindMatchingCloseParen(cleaned, openParen);
            if (closeParen < 0) return false;

            string inner = cleaned.Substring(openParen + 1, closeParen - openParen - 1);
            if (!MathFunctionExpression.TryParse(inner, out MathFunctionExpression innerExpr))
                return false;
            if (innerExpr.ParametersUsed.Count > 0 || innerExpr.FunctionsUsed.Count > 0)
                return false;
            if (!TryExtractPolynomial(innerExpr, out double ia, out double ib, out double ic) ||
                Math.Abs(ia) > 1e-6 || Math.Abs(ib) < 1e-6)
                return false;

            string prefix = cleaned.Substring(0, m.Index);
            string suffix = cleaned.Substring(closeParen + 1);
            // Reject mixed variable expressions like x*sin(x) or sin(x)+x
            if (ContainsVariableX(prefix) || ContainsVariableX(suffix))
                return false;

            // Replace the single trig(...) call with a linear dummy variable x to extract A*u + k
            // Supports 2sin(2(x-1))+1, 1+2sin(x), (1/2)sin(x)-3, 3-0.5cos(2x), etc.
            string outerSource = prefix + "(x)" + suffix;
            if (!MathFunctionExpression.TryParse(outerSource, out MathFunctionExpression outerExpr))
                return false;
            if (outerExpr.ParametersUsed.Count > 0 || outerExpr.FunctionsUsed.Count > 0)
                return false;
            if (!TryExtractPolynomial(outerExpr, out double oa, out double ob, out double oc) ||
                Math.Abs(oa) > 1e-6 || Math.Abs(ob) < 1e-6)
                return false;

            amp = ob;
            shift = oc;
            omega = ib;
            phi = ic;
            return true;
        }

        private static int FindMatchingCloseParen(string s, int openIndex)
        {
            int depth = 0;
            for (int i = openIndex; i < s.Length; i++)
            {
                if (s[i] == '(') depth++;
                else if (s[i] == ')')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }

        private static bool ContainsVariableX(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == 'x' || s[i] == 'X')
                {
                    bool prevLetter = i > 0 && char.IsLetter(s[i - 1]);
                    bool nextLetter = i + 1 < s.Length && char.IsLetter(s[i + 1]);
                    if (!prevLetter && !nextLetter) return true;
                }
            }
            return false;
        }

        private static double ChooseSafeTick(double span, int targetTicks)
        {
            double raw = Math.Max(1e-6, span) / Math.Max(4, targetTicks);
            double exp = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double frac = raw / exp;
            if (frac <= 1.2) return 1 * exp;
            if (frac <= 2.5) return 2 * exp;
            if (frac <= 5.5) return 5 * exp;
            return 10 * exp;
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

        private static string FormatPhaseTerm(double phi)
        {
            string sign = phi < 0 ? " − " : " + ";
            double abs = Math.Abs(phi);
            (double Target, string Label)[] specials =
            {
                (Math.PI / 6.0, "π/6"), (Math.PI / 4.0, "π/4"), (Math.PI / 3.0, "π/3"),
                (Math.PI / 2.0, "π/2"), (Math.PI, "π"), (2 * Math.PI, "2π")
            };
            foreach (var sp in specials)
            {
                if (Math.Abs(abs - sp.Target) < 0.006)
                    return sign + sp.Label;
            }
            return sign + FormatNumber(abs);
        }

        private static string FormatNumber(double value)
        {
            if (Math.Abs(value) < 1e-9) return "0";
            double abs = Math.Abs(value);
            int digits = abs >= 0.05 ? 3 : (abs >= 0.001 ? 4 : 6);
            double rounded = Math.Round(value, digits);
            if (Math.Abs(rounded) < 1e-9) return "0";
            string fmt = digits == 3 ? "0.###" : (digits == 4 ? "0.####" : "0.######");
            return rounded.ToString(fmt, CultureInfo.InvariantCulture).Replace("-", "−");
        }

        private static string FormatNumPlain(double value)
        {
            if (Math.Abs(value) < 1e-9) return "0";
            double abs = Math.Abs(value);
            int digits = abs >= 0.05 ? 3 : (abs >= 0.001 ? 4 : 6);
            double rounded = Math.Round(value, digits);
            if (Math.Abs(rounded) < 1e-9) return "0";
            string fmt = digits == 3 ? "0.###" : (digits == 4 ? "0.####" : "0.######");
            return rounded.ToString(fmt, CultureInfo.InvariantCulture);
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, MathFunctionExpression> ExpressionCache =
            new System.Collections.Concurrent.ConcurrentDictionary<string, MathFunctionExpression>(StringComparer.Ordinal);

        private static MathFunctionExpression GetCachedExpression(string template)
        {
            if (string.IsNullOrWhiteSpace(template)) return null;
            if (ExpressionCache.TryGetValue(template, out MathFunctionExpression cached))
                return cached;
            if (!MathFunctionExpression.TryParse(template, out MathFunctionExpression parsed))
                return null;
            if (ExpressionCache.Count > 256)
                ExpressionCache.Clear();
            ExpressionCache.TryAdd(template, parsed);
            return parsed;
        }

        /// <summary>
        /// Builds a fast allocation-free per-point evaluator for plotting loops so expressions
        /// and parameter dictionaries are resolved once per render instead of per sample point.
        /// </summary>
        public static Func<double, double> CompileCurveEvaluator(FunctionCurveState curve)
        {
            if (curve == null) return _ => double.NaN;
            switch (curve.Family)
            {
                case FunctionFamily.Linear:
                {
                    double k = curve.GetParam("k", 1.0);
                    double b = curve.GetParam("b", 0.0);
                    return x => k * x + b;
                }
                case FunctionFamily.Quadratic:
                {
                    double a = curve.GetParam("a", 1.0);
                    double b = curve.GetParam("b", 0.0);
                    double c = curve.GetParam("c", 0.0);
                    return x => (a * x + b) * x + c;
                }
                case FunctionFamily.Trigonometric:
                {
                    double amp = curve.GetParam("A", 1.0);
                    double w = curve.GetParam("w", 1.0);
                    double p = curve.GetParam("p", 0.0);
                    double k = curve.GetParam("k", 0.0);
                    string fn = (curve.TrigKind ?? "sin").ToLowerInvariant();
                    if (fn == "cos") return x => amp * Math.Cos(w * x + p) + k;
                    if (fn == "tan")
                    {
                        return x =>
                        {
                            double angle = w * x + p;
                            double c = Math.Cos(angle);
                            if (Math.Abs(c) < 1e-4) return double.NaN;
                            return amp * (Math.Sin(angle) / c) + k;
                        };
                    }
                    return x => amp * Math.Sin(w * x + p) + k;
                }
                default:
                {
                    MathFunctionExpression expr = GetCachedExpression(curve.TemplateExpression);
                    if (expr == null) return _ => double.NaN;
                    Dictionary<string, double> paramMap = curve.BuildParameterMap();
                    return x => expr.Evaluate(x, paramMap);
                }
            }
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
                    MathFunctionExpression expr = GetCachedExpression(curve.TemplateExpression);
                    if (expr != null)
                        return expr.Evaluate(x, curve.BuildParameterMap());
                    return double.NaN;
                }
            }
        }

        private static double RoundParam(double value)
        {
            double r = Math.Round(value, 6);
            return Math.Abs(r) < 1e-9 ? 0.0 : r;
        }

        private static bool TryExtractCubicPolynomial(MathFunctionExpression expr, out double a, out double b, out double c, out double d)
        {
            a = b = c = d = 0;
            try
            {
                double f0 = expr.Evaluate(0);
                double f1 = expr.Evaluate(1);
                double fm1 = expr.Evaluate(-1);
                double f2 = expr.Evaluate(2);
                double fm2 = expr.Evaluate(-2);
                if (double.IsNaN(f0) || double.IsNaN(f1) || double.IsNaN(fm1) || double.IsNaN(f2) || double.IsNaN(fm2) ||
                    double.IsInfinity(f0) || double.IsInfinity(f1) || double.IsInfinity(fm1) || double.IsInfinity(f2) || double.IsInfinity(fm2))
                {
                    return false;
                }

                d = f0;
                b = (f1 + fm1 - 2.0 * d) * 0.5;
                a = ((f2 - fm2) * 0.5 - (f1 - fm1)) / 6.0;
                c = (f1 - fm1) * 0.5 - a;
                if (Math.Abs(a) < 1e-5) return false;

                foreach (double x in new[] { 0.5, -1.5, 2.5, -3.0 })
                {
                    double actual = expr.Evaluate(x);
                    double expected = ((a * x + b) * x + c) * x + d;
                    if (double.IsNaN(actual) || Math.Abs(actual - expected) > 1e-4)
                        return false;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
