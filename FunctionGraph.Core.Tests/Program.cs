using System;
using System.Collections.Generic;
using System.Linq;
using FunctionGraph.Core.MathEngine;
using FunctionGraph.Core.Models;
using FunctionGraph.Core.Recognition;

namespace FunctionGraph.Core.Tests
{
    internal static class Program
    {
        private static int Main()
        {
            Console.WriteLine("1. ExpressionParserAndImplicitMultiplication...");
            ExpressionParserAndImplicitMultiplication();

            Console.WriteLine("1a. ScientificNotationAndGeneralExponentFormatting...");
            ScientificNotationAndGeneralExponentFormatting();

            Console.WriteLine("2. LinearQuadraticTrigonometricParameterization...");
            LinearQuadraticTrigonometricParameterization();

            Console.WriteLine("3. VertexAndFactoredQuadraticAutoExtraction...");
            VertexAndFactoredQuadraticAutoExtraction();

            Console.WriteLine("4. SuperscriptSpatialTopologyDetection...");
            SuperscriptSpatialTopologyDetection();

            Console.WriteLine("5. HandwritingConfusionCorrectionAndCandidates...");
            HandwritingConfusionCorrectionAndCandidates();

            Console.WriteLine("6. KeyPointsAndJsonRoundTrip...");
            KeyPointsAndJsonRoundTrip();

            Console.WriteLine("7. NestedTrigVariantsCompoundFallbackAndLargeViewportSafety...");
            NestedTrigVariantsCompoundFallbackAndLargeViewportSafety();

            Console.WriteLine("8. ParameterRangeExpansionAndReset...");
            ParameterRangeExpansionAndReset();
            Console.WriteLine("9. AllSupportedFunctionOperatorsCompileAndSample...");
            AllSupportedFunctionOperatorsCompileAndSample();
            Console.WriteLine("10. OpeningDragAtHighZoomPreservesContinuity...");
            OpeningDragAtHighZoomPreservesContinuity();
            Console.WriteLine("11. FrequencyAndLargeCoefficientDragsStayInRange...");
            FrequencyAndLargeCoefficientDragsStayInRange();
            Console.WriteLine("12. SymbolicClassificationAsinLgPrecisionAndGeneralDrag...");
            SymbolicClassificationAsinLgPrecisionAndGeneralDrag();
            Console.WriteLine("13. CodeReviewRegressionFixes...");
            CodeReviewRegressionFixes();

            Console.WriteLine("14. PolynomialDomainsAndSmallCoefficientsStayFaithful...");
            PolynomialDomainsAndSmallCoefficientsStayFaithful();

            Console.WriteLine("15. QuadraticOpeningPreservesVertexPrecision...");
            QuadraticOpeningPreservesVertexPrecision();
            Console.WriteLine("16. QuadraticRootsRemainStableAcrossScales...");
            QuadraticRootsRemainStableAcrossScales();

            Console.WriteLine("All FunctionGraph.Core standalone verification checks passed.");
            return 0;
        }

        private static void ExpressionParserAndImplicitMultiplication()
        {
            var e1 = MathFunctionExpression.Parse("y = 2x + 1");
            AssertNear(e1.Evaluate(3), 7.0, "2x+1 at x=3");

            var e2 = MathFunctionExpression.Parse("y = 2sin(x) + 1");
            AssertNear(e2.Evaluate(Math.PI / 2), 3.0, "2sin(pi/2)+1");

            var e3 = MathFunctionExpression.Parse("f(x) = ax² + bx + c");
            var map = new Dictionary<string, double> { ["a"] = 2, ["b"] = -3, ["c"] = 1 };
            AssertNear(e3.Evaluate(2, map), 3.0, "2(4)-6+1=3");

            var e4 = MathFunctionExpression.Parse("y = A*sin(ωx + φ) + k");
            var tmap = new Dictionary<string, double> { ["A"] = 3, ["w"] = 2, ["p"] = 0, ["k"] = -1 };
            AssertNear(e4.Evaluate(Math.PI / 4, tmap), 2.0, "3*sin(pi/2)-1=2");
        }

        private static void ScientificNotationAndGeneralExponentFormatting()
        {
            AssertNear(MathFunctionExpression.Parse("1e3").Evaluate(0), 1000.0,
                "Scientific notation with a positive exponent");
            AssertNear(MathFunctionExpression.Parse("1.5E+2").Evaluate(0), 150.0,
                "Scientific notation with an explicit positive exponent sign");
            AssertNear(MathFunctionExpression.Parse("1e-3*x").Evaluate(1000), 1.0,
                "Scientific notation with a negative exponent");
            AssertNear(MathFunctionExpression.Parse("2e*x").Evaluate(3), 6.0 * Math.E,
                "Euler's number remains available through implicit multiplication");

            FunctionCurveState scientificCoefficient = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 1e-3*x+a");
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(scientificCoefficient) == "y = 0.001x + 1",
                "A scientific-notation coefficient was displayed as Euler's number and subtraction: " +
                FunctionFamilyAnalyzer.FormatPrintedFormula(scientificCoefficient));

            FunctionCurveState scientificTrig = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = sin(1.5E+2*x)+a");
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(scientificTrig) == "y = sin(150x) + 1",
                "Scientific notation inside a function call was not expanded for display: " +
                FunctionFamilyAnalyzer.FormatPrintedFormula(scientificTrig));

            FunctionCurveState scientificExponent = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^(1e-3)");
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(scientificExponent) == "y = x^(0.001)",
                "Scientific notation used as an exponent was not displayed with its parsed value: " +
                FunctionFamilyAnalyzer.FormatPrintedFormula(scientificExponent));

            FunctionCurveState smallScientificCoefficient = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = sin(1e-20*x)+a");
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(smallScientificCoefficient) ==
                   "y = sin(0.00000000000000000001x) + 1",
                "A small scientific-notation literal did not round-trip in a general formula: " +
                FunctionFamilyAnalyzer.FormatPrintedFormula(smallScientificCoefficient));

            const string tinyScientificTrigSource = "sin(1e-300*x)+cos(1e-300*x)";
            FunctionCurveState tinyScientificTrig = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve(tinyScientificTrigSource);
            string tinyScientificTrigPrinted = FunctionFamilyAnalyzer.FormatPrintedFormula(tinyScientificTrig);
            Assert(MathFunctionExpression.TryParse(tinyScientificTrigPrinted, out MathFunctionExpression tinyScientificTrigParsed),
                "Formatting a short scientific-notation formula produced text the parser rejected (length " +
                tinyScientificTrigPrinted.Length + "): " + tinyScientificTrigPrinted);
            AssertNear(tinyScientificTrigParsed.Evaluate(1.25, tinyScientificTrig.BuildParameterMap()),
                FunctionFamilyAnalyzer.EvaluateCurve(tinyScientificTrig, 1.25),
                "A scientific-notation formula changed its value when formatted for display");

            FunctionCurveState generalPower = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^2.5 + x^20 + x^2 + x^2e3");
            Assert(generalPower.Family == FunctionFamily.General,
                "Mixed fractional and large powers should remain General.");
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(generalPower) == "y = x^2.5 + x^20 + x² + x^2000",
                "Only standalone single-digit powers should use a single superscript digit.");
        }

        private static void LinearQuadraticTrigonometricParameterization()
        {
            FunctionCurveState lin = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2x + 1");
            Assert(lin.Family == FunctionFamily.Linear, "Expected Linear family.");
            AssertNear(lin.GetParam("k"), 2.0, "Linear k");
            AssertNear(lin.GetParam("b"), 1.0, "Linear b");
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(lin) == "y = 2x + 1", "Linear printed formula.");
            lin.SetParam("k", -1.5);
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(lin) == "y = −1.5x + 1", "Updated linear printed formula.");

            FunctionCurveState quad = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^2 - 2x - 3");
            Assert(quad.Family == FunctionFamily.Quadratic, "Expected Quadratic family.");
            AssertNear(quad.GetParam("a"), 1.0, "Quad a");
            AssertNear(quad.GetParam("b"), -2.0, "Quad b");
            AssertNear(quad.GetParam("c"), -3.0, "Quad c");
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(quad) == "y = x² − 2x − 3", "Quad printed formula.");

            FunctionCurveState trig = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2sin(3x - 1) + 0.5");
            Assert(trig.Family == FunctionFamily.Trigonometric && trig.TrigKind == "sin", "Expected sin trig family.");
            AssertNear(trig.GetParam("A"), 2.0, "Trig A");
            AssertNear(trig.GetParam("w"), 3.0, "Trig w");
            AssertNear(trig.GetParam("p"), -1.0, "Trig p");
            AssertNear(trig.GetParam("k"), 0.5, "Trig k");
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(trig) == "y = 2sin(3x − 1) + 0.5", "Trig printed formula.");

            FunctionCurveState cosCurve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = cos(2x)");
            Assert(cosCurve.Family == FunctionFamily.Trigonometric && cosCurve.TrigKind == "cos", "Expected cos family.");
            AssertNear(cosCurve.GetParam("w"), 2.0, "cos w");
        }

        private static void VertexAndFactoredQuadraticAutoExtraction()
        {
            // Vertex form: 2(x - 1)^2 + 3 = 2x^2 - 4x + 5
            FunctionCurveState q = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2(x - 1)^2 + 3");
            Assert(q.Family == FunctionFamily.Quadratic, "Vertex form should be recognized as Quadratic.");
            AssertNear(q.GetParam("a"), 2.0, "Vertex a");
            AssertNear(q.GetParam("b"), -4.0, "Vertex b");
            AssertNear(q.GetParam("c"), 5.0, "Vertex c");
        }

        private static void SuperscriptSpatialTopologyDetection()
        {
            // Simulate 'x' at (100..150, 100..160) followed by elevated small '2' at (158..184, 72..106)
            var strokeX1 = new HandwritingStroke2D(new[] { new HandwritingPoint2D(100, 100), new HandwritingPoint2D(150, 160) });
            var strokeX2 = new HandwritingStroke2D(new[] { new HandwritingPoint2D(150, 100), new HandwritingPoint2D(100, 160) });
            var strokeSup2 = new HandwritingStroke2D(new[] { new HandwritingPoint2D(158, 76), new HandwritingPoint2D(184, 76), new HandwritingPoint2D(160, 106), new HandwritingPoint2D(184, 106) });
            var hint = MathHandwritingNormalizer.DetectSuperscriptHint(new[] { strokeX1, strokeX2, strokeSup2 });
            Assert(hint.HasElevatedSuperscript, "Should detect elevated small superscript '2' next to 'x'.");

            var res = MathHandwritingNormalizer.BuildCandidates(new[] { "y = x2 - 2x + 1" }, new[] { strokeX1, strokeX2, strokeSup2 });
            Assert(res.Success && res.Best.Family == FunctionFamily.Quadratic && res.Best.PrintedFormula == "y = x² − 2x + 1",
                "Expected superscript x^2 candidate at top, got: " + res.Best?.PrintedFormula);
        }

        private static void HandwritingConfusionCorrectionAndCandidates()
        {
            // Noisy Chinese handwriting recognition output for y = 2sin(x) + 1
            var resTrig = MathHandwritingNormalizer.BuildCandidates(new[] { "y二2 5in x 十 1" });
            Assert(resTrig.Success && resTrig.Best.Family == FunctionFamily.Trigonometric &&
                   resTrig.Best.PrintedFormula == "y = 2sin(x) + 1",
                "Failed to normalize noisy trig handwriting: " + resTrig.Best?.PrintedFormula);

            // Noisy linear: y = -2x + 3
            var resLin = MathHandwritingNormalizer.BuildCandidates(new[] { "y 二 一2× 十 3" });
            Assert(resLin.Success && resLin.Best.Family == FunctionFamily.Linear &&
                   resLin.Best.PrintedFormula == "y = −2x + 3",
                "Failed to normalize noisy linear handwriting: " + resLin.Best?.PrintedFormula);
        }

        private static void KeyPointsAndJsonRoundTrip()
        {
            FunctionCurveState quad = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^2 - 2x - 3");
            FunctionViewportState vp = FunctionFamilyAnalyzer.BuildRecommendedViewport(quad);
            List<FunctionKeyPoint> pts = FunctionFamilyAnalyzer.ComputeKeyPoints(quad, vp);
            FunctionKeyPoint vertex = pts.FirstOrDefault(p => p.Kind == FunctionKeyPointKind.Vertex);
            Assert(vertex != null && Math.Abs(vertex.X - 1.0) < 1e-6 && Math.Abs(vertex.Y + 4.0) < 1e-6,
                "Quadratic vertex should be (1, -4).");

            string json = quad.ToJson();
            FunctionCurveState restored = FunctionCurveState.FromJson(json);
            Assert(restored != null && restored.Family == FunctionFamily.Quadratic &&
                   Math.Abs(restored.GetParam("b") + 2.0) < 1e-6,
                "FunctionCurveState JSON round-trip failed.");
        }

        private static void NestedTrigVariantsCompoundFallbackAndLargeViewportSafety()
        {
            // Nested parens: y = 2sin(2(x - 1)) + 1 -> A=2, w=2, p=-2, k=1
            FunctionCurveState nested = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2sin(2(x - 1)) + 1");
            Assert(nested.Family == FunctionFamily.Trigonometric && nested.TrigKind == "sin", "Nested trig should be Trigonometric.");
            AssertNear(nested.GetParam("A"), 2.0, "Nested trig A");
            AssertNear(nested.GetParam("w"), 2.0, "Nested trig w");
            AssertNear(nested.GetParam("p"), -2.0, "Nested trig p");
            AssertNear(nested.GetParam("k"), 1.0, "Nested trig k");

            // Leading shift: y = 1 + 2sin(x) -> A=2, w=1, p=0, k=1
            FunctionCurveState leading = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 1 + 2sin(x)");
            Assert(leading.Family == FunctionFamily.Trigonometric, "Leading shift trig should be Trigonometric.");
            AssertNear(leading.GetParam("A"), 2.0, "Leading shift A");
            AssertNear(leading.GetParam("k"), 1.0, "Leading shift k");

            // Fractional amplitude: y = (1/2)cos(2x) - 3 -> A=0.5, w=2, k=-3
            FunctionCurveState frac = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = (1/2)cos(2x) - 3");
            Assert(frac.Family == FunctionFamily.Trigonometric && frac.TrigKind == "cos", "Fractional cos should be Trigonometric.");
            AssertNear(frac.GetParam("A"), 0.5, "Fractional cos A");
            AssertNear(frac.GetParam("w"), 2.0, "Fractional cos w");
            AssertNear(frac.GetParam("k"), -3.0, "Fractional cos k");

            // Compound trig (sin(x)+cos(x) and x*sin(x)) must NOT silently degrade to plain sin(x)
            FunctionCurveState sumTrig = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = sin(x) + cos(x)");
            Assert(sumTrig.Family == FunctionFamily.General, "sin(x)+cos(x) should remain General.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(sumTrig, 0.0), 1.0, "sin(0)+cos(0)=1");

            FunctionCurveState prodTrig = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x*sin(x)");
            Assert(prodTrig.Family == FunctionFamily.General, "x*sin(x) should remain General.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(prodTrig, Math.PI / 2), Math.PI / 2, "x*sin(x) at pi/2");

            // Large-coefficient quadratic viewport must keep (YMax - YMin) / YTick safely <= 40
            FunctionCurveState hugeQuad = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^2 - 40x");
            FunctionViewportState vp = FunctionFamilyAnalyzer.BuildRecommendedViewport(hugeQuad);
            Assert((vp.YMax - vp.YMin) / vp.YTick <= 40.0, "Large quadratic viewport tick density exceeded safe limit.");

            // CJK characters must NEVER be accepted as mathematical variables or parameters
            Assert(!MathFunctionExpression.TryParse("y = 灶艹", out _), "CJK ideographs must be rejected by math parser.");
            Assert(!MathFunctionExpression.TryParse("y = 2x艹", out _), "Mixed CJK ideographs must be rejected by math parser.");

            // Far-shifted viewport extremum must resolve in O(1)
            var farVp = new FunctionViewportState { XMin = 100000, XMax = 100020, YMin = -5, YMax = 5 };
            List<FunctionKeyPoint> farPts = FunctionFamilyAnalyzer.ComputeKeyPoints(leading, farVp);
            Assert(farPts.Any(p => p.Kind == FunctionKeyPointKind.Extremum && p.X >= 100000 && p.X <= 100020),
                "Far-shifted trig extremum was not located inside viewport.");

            // Classroom pipe absolute value |...| and real odd-denominator rational powers on x < 0
            FunctionCurveState absCurve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2|x - 1| + 3");
            var absEval = FunctionFamilyAnalyzer.CompileCurveEvaluator(absCurve);
            AssertNear(absEval(-2.0), 9.0, "2|-2 - 1| + 3");
            AssertNear(absEval(1.0), 3.0, "2|1 - 1| + 3");
            AssertNear(absEval(4.0), 9.0, "2|4 - 1| + 3");

            FunctionCurveState cbrtCurve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^(1/3)");
            var cbrtEval = FunctionFamilyAnalyzer.CompileCurveEvaluator(cbrtCurve);
            AssertNear(cbrtEval(-8.0), -2.0, "(-8)^(1/3) = -2");
            AssertNear(cbrtEval(8.0), 2.0, "8^(1/3) = 2");

            FunctionCurveState twoThirdsCurve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^(2/3)");
            var twoThirdsEval = FunctionFamilyAnalyzer.CompileCurveEvaluator(twoThirdsCurve);
            AssertNear(twoThirdsEval(-8.0), 4.0, "(-8)^(2/3) = 4");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(twoThirdsCurve, -8.0), 4.0, "EvaluateCurve (-8)^(2/3)");
        }

        private static void ParameterRangeExpansionAndReset()
        {
            FunctionCurveState cubic = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^3 + x^2 + x + 1");
            Assert(cubic.Parameters.Count == 4, "Cubic should have a, b, c, d parameters.");
            foreach (FunctionParameterSpec p in cubic.Parameters)
            {
                AssertNear(p.Minimum, -20.0, $"Default min for {p.Name}");
                AssertNear(p.Maximum, 20.0, $"Default max for {p.Name}");
            }

            cubic.SetAllParameterRanges(-100, 100);
            cubic.SetParamExpanding("a", 10000);
            FunctionParameterSpec aSpec = cubic.Parameters.First(p => p.Name == "a");
            AssertNear(aSpec.Value, 10000.0, "Expanded a value");
            Assert(aSpec.Maximum >= 10000.0, "Expanded a maximum should include 10000.");

            cubic.ResetParameters();
            foreach (FunctionParameterSpec p in cubic.Parameters)
            {
                AssertNear(p.Value, 1.0, $"Reset value for {p.Name}");
                AssertNear(p.Minimum, -20.0, $"Reset min for {p.Name}");
                AssertNear(p.Maximum, 20.0, $"Reset max for {p.Name}");
            }

            FunctionCurveState trig = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = sin(x)");
            trig.SetAllParameterRanges(-50, 50);
            trig.SetParamExpanding("A", 80);
            trig.ResetParameters();
            FunctionParameterSpec amp = trig.Parameters.First(p => p.Name == "A");
            FunctionParameterSpec omega = trig.Parameters.First(p => p.Name == "w");
            FunctionParameterSpec phi = trig.Parameters.First(p => p.Name == "p");
            AssertNear(amp.Minimum, -20.0, "Reset trig A min");
            AssertNear(amp.Maximum, 20.0, "Reset trig A max");
            AssertNear(omega.Minimum, 0.1, "Reset trig w min");
            AssertNear(omega.Maximum, 20.0, "Reset trig w max");
            AssertNear(phi.Minimum, -6.3, "Reset trig p min");
            AssertNear(phi.Maximum, 6.3, "Reset trig p max");
        }

        private static void AllSupportedFunctionOperatorsCompileAndSample()
        {
            var samples = new[]
            {
                new { Expression = "y = sin(x)", X = new[] { -1.0, 0.0, 1.0 } },
                new { Expression = "y = cos(x)", X = new[] { -1.0, 0.0, 1.0 } },
                new { Expression = "y = tan(x)", X = new[] { -1.0, 0.0, 1.0 } },
                new { Expression = "y = asin(x/2)", X = new[] { -1.0, 0.0, 1.0 } },
                new { Expression = "y = acos(x/2)", X = new[] { -1.0, 0.0, 1.0 } },
                new { Expression = "y = atan(x)", X = new[] { -1.0, 0.0, 1.0 } },
                new { Expression = "y = sqrt(abs(x))", X = new[] { -1.0, 0.0, 4.0 } },
                new { Expression = "y = abs(x - 1)", X = new[] { -1.0, 1.0, 3.0 } },
                new { Expression = "y = exp(x/4)", X = new[] { -4.0, 0.0, 4.0 } },
                new { Expression = "y = ln(abs(x) + 1)", X = new[] { -2.0, 0.0, 2.0 } },
                new { Expression = "y = log(abs(x) + 1)", X = new[] { -2.0, 0.0, 2.0 } },
                new { Expression = "y = floor(x)", X = new[] { -1.5, 0.25, 2.9 } },
                new { Expression = "y = ceil(x)", X = new[] { -1.5, 0.25, 2.1 } },
                new { Expression = "y = x^3 + x^2 - x + 1", X = new[] { -2.0, 0.0, 2.0 } },
                new { Expression = "y = 1/x", X = new[] { -2.0, -0.5, 0.5, 2.0 } },
                new { Expression = "y = sin(x) + cos(x)", X = new[] { -1.0, 0.0, 1.0 } },
                new { Expression = "y = x*sin(x)", X = new[] { -1.0, 0.0, 1.0 } },
                new { Expression = "y = x^(1/3)", X = new[] { -8.0, 0.0, 8.0 } },
                new { Expression = "y = x^(2/3)", X = new[] { -8.0, 0.0, 8.0 } }
            };

            foreach (var sample in samples)
            {
                FunctionCurveState curve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve(sample.Expression);
                Assert(FunctionFamilyAnalyzer.IsCurveStateUsable(curve),
                    "Curve state was unusable for " + sample.Expression);
                Func<double, double> evaluator = FunctionFamilyAnalyzer.CompileCurveEvaluator(curve);
                foreach (double x in sample.X)
                {
                    double value = evaluator(x);
                    Assert(!double.IsNaN(value) && !double.IsInfinity(value),
                        $"Curve evaluator returned {value} for {sample.Expression} at x={x}.");
                }

                FunctionViewportState viewport = FunctionFamilyAnalyzer.BuildRecommendedViewport(curve);
                Assert(viewport.XMax > viewport.XMin && viewport.YMax > viewport.YMin &&
                    viewport.XTick > 0 && viewport.YTick > 0,
                    "Invalid recommended viewport for " + sample.Expression);
                Assert((viewport.XMax - viewport.XMin) / viewport.XTick <= 45 &&
                    (viewport.YMax - viewport.YMin) / viewport.YTick <= 45,
                    "Recommended viewport was too dense for " + sample.Expression);
            }

            var expectedFamilies = new Dictionary<string, FunctionFamily>
            {
                ["y = 2x + 1"] = FunctionFamily.Linear,
                ["y = x^2 - 2x - 3"] = FunctionFamily.Quadratic,
                ["y = 2sin(3x - 1) + 0.5"] = FunctionFamily.Trigonometric,
                ["y = x^3 + x^2 + x + 1"] = FunctionFamily.General,
                ["y = x^4 + 1"] = FunctionFamily.General
            };
            foreach (var pair in expectedFamilies)
            {
                FunctionCurveState curve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve(pair.Key);
                Assert(curve.Family == pair.Value,
                    $"Expected {pair.Value} for {pair.Key}, got {curve.Family}.");
            }
        }

        private static void OpeningDragAtHighZoomPreservesContinuity()
        {
            var viewport = new FunctionViewportState { XMin = -2, XMax = 2, YMin = -1, YMax = 1 };
            foreach (double a in new[] { 50.0, -50.0, 100.0 })
            {
                var curve = FunctionFamilyAnalyzer.BuildQuadraticCurve(a, 0, 0);
                CurveDragHandle handle = FunctionCurveDragEngine.GetControlHandles(curve, viewport)
                    .Single(h => h.Kind == CurveDragHandleKind.QuadraticOpening);
                Assert(Math.Abs(handle.X) < 0.35 && Math.Abs(handle.Y) < 1, "Expected a visible handle near the vertex.");

                // Start slightly outside the dot, as can happen with the pointer hit area.
                double grabY = handle.Y + 0.01;
                CurveDragSession drag = FunctionCurveDragEngine.BeginDrag(curve, handle.Kind, handle.X, grabY, viewport);
                Assert(!FunctionCurveDragEngine.ApplyDrag(curve, drag, handle.X, grabY),
                    "Grabbing the handle changed the opening without movement.");
                double targetA = a - Math.Sign(a) * 0.1;
                double endY = grabY + (targetA - a) * handle.X * handle.X;
                Assert(FunctionCurveDragEngine.ApplyDrag(curve, drag, handle.X, endY), "Small opening drag had no effect.");
                AssertNear(curve.GetParam("a"), targetA, "Small opening drag at high zoom");

                double steeperA = a + Math.Sign(a) * 5.0;
                double steeperY = grabY + (steeperA - a) * handle.X * handle.X;
                Assert(FunctionCurveDragEngine.ApplyDrag(curve, drag, handle.X, steeperY), "Steepening opening drag above |a0| had no effect.");
                AssertNear(curve.GetParam("a"), steeperA, "Opening drag above |a0| should expand dynamically");
            }
        }

        private static void QuadraticOpeningPreservesVertexPrecision()
        {
            var viewport = new FunctionViewportState();
            foreach (double[] coefficients in new[]
            {
                new[] { 1.0, -2.0, 1.000001 },
                new[] { 1.000001, -2.000002, 1.000002 },
                new[] { -1.0, 2.0, -0.999999 },
                new[] { 1.0, -2.0 / 3.0, 1.0 / 9.0 + 1e-6 },
                new[] { 1.0, 0.0, 1e-12 }
            })
            {
                var curve = FunctionFamilyAnalyzer.BuildQuadraticCurve(
                    coefficients[0], coefficients[1], coefficients[2]);
                double vertexX = -coefficients[1] / (2.0 * coefficients[0]);
                double vertexY = FunctionFamilyAnalyzer.EvaluateCurve(curve, vertexX);
                CurveDragHandle handle = FunctionCurveDragEngine.GetControlHandles(curve, viewport)
                    .Single(h => h.Kind == CurveDragHandleKind.QuadraticOpening);
                CurveDragSession drag = FunctionCurveDragEngine.BeginDrag(
                    curve, handle.Kind, handle.X, handle.Y, viewport);
                double deltaA = Math.Sign(coefficients[0]) * 0.1;
                double targetY = handle.Y + deltaA * Math.Pow(handle.X - vertexX, 2);

                Assert(FunctionCurveDragEngine.ApplyDrag(curve, drag, handle.X, targetY),
                    "The quadratic opening gesture did not change the coefficient.");
                Assert(Math.Abs(curve.GetParam("a") - coefficients[0] - deltaA) < 1e-12,
                    "The quadratic opening gesture discarded precision in the original leading coefficient.");
                Assert(Math.Abs(2.0 * curve.GetParam("a") * vertexX + curve.GetParam("b")) < 1e-12 &&
                       Math.Abs(FunctionFamilyAnalyzer.EvaluateCurve(curve, vertexX) - vertexY) < 1e-13,
                    "The quadratic opening gesture moved the original vertex.");
            }
        }

        private static void QuadraticRootsRemainStableAcrossScales()
        {
            var viewport = new FunctionViewportState();
            foreach (double scale in new[] { 1.0, 1e-7, 1e-200 })
            {
                foreach (double root in new[] { 0.0, -5.0, -10.0, -13.0 })
                {
                    var curve = FunctionFamilyAnalyzer.BuildQuadraticCurve(
                        scale, -2.0 * root * scale, root * root * scale);
                    FunctionKeyPoint[] roots = FunctionFamilyAnalyzer.ComputeKeyPoints(curve, viewport)
                        .Where(p => p.Kind == FunctionKeyPointKind.XIntercept).ToArray();
                    Assert(roots.Length == 1 && Math.Abs(roots[0].X - root) < 1e-12,
                        $"A repeated root was split or omitted at scale {scale} and x={root}.");
                }

                var distinctCurve = FunctionFamilyAnalyzer.BuildQuadraticCurve(scale, 0.0, -1e-20 * scale);
                FunctionKeyPoint[] distinctRoots = FunctionFamilyAnalyzer.ComputeKeyPoints(distinctCurve, viewport)
                    .Where(p => p.Kind == FunctionKeyPointKind.XIntercept).OrderBy(p => p.X).ToArray();
                Assert(distinctRoots.Length == 2 && Math.Abs(distinctRoots[0].X + 1e-10) < 1e-22 &&
                       Math.Abs(distinctRoots[1].X - 1e-10) < 1e-22,
                    "A small positive discriminant was incorrectly treated as a repeated root.");

                var noRootCurve = FunctionFamilyAnalyzer.BuildQuadraticCurve(scale, 0.0, 1e-20 * scale);
                Assert(!FunctionFamilyAnalyzer.ComputeKeyPoints(noRootCurve, viewport)
                        .Any(p => p.Kind == FunctionKeyPointKind.XIntercept),
                    "A small negative discriminant produced a real root.");
            }

            foreach (double constant in new[] { 25.0 - 1e-10, 25.0 + 1e-10 })
            {
                var curve = FunctionFamilyAnalyzer.BuildQuadraticCurve(1.0, 10.0, constant);
                int rootCount = FunctionFamilyAnalyzer.ComputeKeyPoints(curve, viewport)
                    .Count(p => p.Kind == FunctionKeyPointKind.XIntercept);
                Assert(rootCount == (constant < 25.0 ? 2 : 0),
                    "The discriminant error bound swallowed a resolvable difference from a repeated root.");
            }

            var tinyCurve = FunctionFamilyAnalyzer.BuildQuadraticCurve(1e-200, 2e-200, 0.0);
            FunctionKeyPoint tinyVertex = FunctionFamilyAnalyzer.ComputeKeyPoints(tinyCurve, viewport)
                .Single(p => p.Kind == FunctionKeyPointKind.Vertex);
            Assert(tinyVertex.X == -1.0 && Math.Abs(tinyVertex.Y + 1e-200) < 1e-212,
                "The vertex of a tiny-coefficient quadratic underflowed to the y-intercept.");
        }

        private static void FrequencyAndLargeCoefficientDragsStayInRange()
        {
            FunctionCurveState trig = FunctionFamilyAnalyzer.BuildTrigonometricCurve("sin", 1, 0.05, 0, 0);
            var viewport = new FunctionViewportState { XMin = -100, XMax = 100, YMin = -5, YMax = 5 };
            CurveDragHandle frequencyHandle = FunctionCurveDragEngine.GetControlHandles(trig, viewport)
                .Single(handle => handle.Kind == CurveDragHandleKind.TrigFrequency);
            CurveDragSession frequencyDrag = FunctionCurveDragEngine.BeginDrag(
                trig, frequencyHandle.Kind, frequencyHandle.X, frequencyHandle.Y, viewport);
            double farX = frequencyDrag.AnchorX + frequencyDrag.ReferenceDeltaAngle / 0.01;
            FunctionCurveDragEngine.ApplyDrag(trig, frequencyDrag, farX, frequencyHandle.Y);
            AssertNear(trig.GetParam("w"), 0.05, "Positive minimum frequency after rounding");

            // Negative frequency handle must preserve sign and drag smoothly without snapping to -6.3.
            FunctionCurveState negTrig = FunctionFamilyAnalyzer.BuildTrigonometricCurve("sin", 1, -2.0, 0, 0);
            var trigViewport = new FunctionViewportState { XMin = -6, XMax = 6, YMin = -3, YMax = 3 };
            CurveDragHandle negHandle = FunctionCurveDragEngine.GetControlHandles(negTrig, trigViewport)
                .Single(handle => handle.Kind == CurveDragHandleKind.TrigFrequency);
            CurveDragSession negDrag = FunctionCurveDragEngine.BeginDrag(
                negTrig, negHandle.Kind, negHandle.X, negHandle.Y, trigViewport);
            double negSide = negHandle.X >= negDrag.AnchorX ? 1.0 : -1.0;
            FunctionCurveDragEngine.ApplyDrag(negTrig, negDrag, negHandle.X + negSide * 0.05, negHandle.Y);
            Assert(negTrig.GetParam("w") < 0 && Math.Abs(negTrig.GetParam("w") - (-2.0)) < 0.5,
                $"Negative trig frequency jumped unexpectedly: {negTrig.GetParam("w")}");

            // High-frequency trig handle (|w0| > 6.3) must not collapse to 6.3 on small drags.
            FunctionCurveState highTrig = FunctionFamilyAnalyzer.BuildTrigonometricCurve("sin", 1, 10.0, 0, 0);
            CurveDragHandle highHandle = FunctionCurveDragEngine.GetControlHandles(highTrig, trigViewport)
                .Single(handle => handle.Kind == CurveDragHandleKind.TrigFrequency);
            CurveDragSession highDrag = FunctionCurveDragEngine.BeginDrag(
                highTrig, highHandle.Kind, highHandle.X, highHandle.Y, trigViewport);
            double highSide = highHandle.X >= highDrag.AnchorX ? 1.0 : -1.0;
            FunctionCurveDragEngine.ApplyDrag(highTrig, highDrag, highHandle.X + highSide * 0.002, highHandle.Y);
            Assert(Math.Abs(highTrig.GetParam("w") - 10.0) <= 0.3,
                $"High-frequency trig collapsed unexpectedly: {highTrig.GetParam("w")}");

            // The cubic leading-term handle must remain visible as a grows, and dragging it
            // must use the same range as the parameter controls instead of stopping at 50.
            FunctionCurveState largeCubic = FunctionFamilyAnalyzer.BuildCubicCurve(100, 0, 0, 0);
            var standardCubicViewport = new FunctionViewportState
                { XMin = -6, XMax = 6, YMin = -4, YMax = 6 };
            CurveDragHandle largeCubicHandle = FunctionCurveDragEngine.GetControlHandles(
                    largeCubic, standardCubicViewport)
                .Single(handle => handle.Kind == CurveDragHandleKind.GeneralScale);
            Assert(Math.Abs(largeCubicHandle.X) < 0.5,
                "The cubic leading-term handle did not move inward to remain visible for a=100.");
            CurveDragSession largeCubicDrag = FunctionCurveDragEngine.BeginDrag(
                largeCubic, largeCubicHandle.Kind, largeCubicHandle.X, largeCubicHandle.Y, standardCubicViewport);
            double largerCubicA = 250;
            double largerCubicY = largeCubicHandle.Y +
                (largerCubicA - 100) * Math.Pow(largeCubicHandle.X, 3);
            Assert(FunctionCurveDragEngine.ApplyDrag(
                    largeCubic, largeCubicDrag, largeCubicHandle.X, largerCubicY),
                "Dragging the visible cubic coefficient handle did not increase a beyond 100.");
            AssertNear(largeCubic.GetParam("a"), largerCubicA,
                "Cubic coefficient handle drag beyond the old limit");

            FunctionCurveState smallCubic = FunctionFamilyAnalyzer.BuildCubicCurve(-0.1, 0, 0, 0);
            CurveDragHandle smallCubicHandle = FunctionCurveDragEngine.GetControlHandles(
                    smallCubic, standardCubicViewport)
                .Single(handle => handle.Kind == CurveDragHandleKind.GeneralScale);
            CurveDragSession smallCubicDrag = FunctionCurveDragEngine.BeginDrag(
                smallCubic, smallCubicHandle.Kind, smallCubicHandle.X, smallCubicHandle.Y, standardCubicViewport);
            double smallCubicTarget = -0.04;
            double smallCubicTargetY = smallCubicHandle.Y +
                (smallCubicTarget + 0.1) * Math.Pow(smallCubicHandle.X, 3);
            Assert(FunctionCurveDragEngine.ApplyDrag(
                    smallCubic, smallCubicDrag, smallCubicHandle.X, smallCubicTargetY),
                "Dragging a small cubic coefficient was ignored.");
            AssertNear(smallCubic.GetParam("a"), smallCubicTarget,
                "Cubic curve drag near zero must retain a small nonzero coefficient");

            FunctionCurveState zeroCrossingCubic = FunctionFamilyAnalyzer.BuildCubicCurve(0.1, 0, 0, 0);
            CurveDragHandle zeroCrossingHandle = FunctionCurveDragEngine.GetControlHandles(
                    zeroCrossingCubic, standardCubicViewport)
                .Single(handle => handle.Kind == CurveDragHandleKind.GeneralScale);
            CurveDragSession zeroCrossingDrag = FunctionCurveDragEngine.BeginDrag(
                zeroCrossingCubic, zeroCrossingHandle.Kind, zeroCrossingHandle.X,
                zeroCrossingHandle.Y, standardCubicViewport);
            Assert(FunctionCurveDragEngine.ApplyDrag(zeroCrossingCubic, zeroCrossingDrag,
                    zeroCrossingHandle.X, 0.0) && Math.Abs(zeroCrossingCubic.GetParam("a")) < 1e-8,
                "Dragging the cubic coefficient through zero snapped back to ±0.1.");
            Assert(FunctionGraph.Core.MathEngine.FunctionCurveDragEngine.GetControlHandles(
                    zeroCrossingCubic, standardCubicViewport)
                    .Any(handle => handle.Kind == CurveDragHandleKind.GeneralScale),
                "The cubic coefficient handle disappeared when a reached zero.");
            Assert(FunctionCurveDragEngine.ApplyDrag(zeroCrossingCubic, zeroCrossingDrag,
                    zeroCrossingHandle.X, -0.1 * Math.Pow(zeroCrossingHandle.X, 3)) &&
                   Math.Abs(zeroCrossingCubic.GetParam("a") + 0.1) < 1e-8,
                "Dragging the cubic coefficient through zero did not continue to negative values.");

            FunctionCurveState nearAxisCubic = FunctionFamilyAnalyzer.BuildCubicCurve(0.1, 0, 0, 0);
            CurveDragHandle nearAxisHandle = FunctionCurveDragEngine.GetControlHandles(
                    nearAxisCubic, standardCubicViewport)
                .Single(handle => handle.Kind == CurveDragHandleKind.GeneralScale);
            CurveDragSession nearAxisDrag = FunctionCurveDragEngine.BeginDrag(
                nearAxisCubic, nearAxisHandle.Kind, nearAxisHandle.X, nearAxisHandle.Y, standardCubicViewport);
            Assert(FunctionCurveDragEngine.ApplyDrag(nearAxisCubic, nearAxisDrag, 0.005, -nearAxisHandle.Y),
                "Dragging the cubic scale handle across the y-axis was ignored.");
            AssertNear(nearAxisCubic.GetParam("a"), -0.1,
                "Cubic drag across the y-axis unexpectedly amplified the coefficient");

            FunctionCurveState cubic = FunctionFamilyAnalyzer.BuildCubicCurve(500, 0, 0, 0);
            var cubicViewport = new FunctionViewportState { XMin = -5, XMax = 5, YMin = -10000, YMax = 10000 };
            CurveDragHandle scaleHandle = FunctionCurveDragEngine.GetControlHandles(cubic, cubicViewport)
                .Single(handle => handle.Kind == CurveDragHandleKind.GeneralScale);
            CurveDragSession scaleDrag = FunctionCurveDragEngine.BeginDrag(
                cubic, scaleHandle.Kind, scaleHandle.X, scaleHandle.Y, cubicViewport);
            Assert(!FunctionCurveDragEngine.ApplyDrag(cubic, scaleDrag, scaleHandle.X, scaleHandle.Y),
                "Grabbing a high-coefficient cubic scale handle changed its coefficient.");
            AssertNear(cubic.GetParam("a"), 500, "Cubic coefficient preserved when starting drag");
            double targetA = 500.1;
            double targetY = scaleHandle.Y + (targetA - 500.0) * scaleHandle.X * scaleHandle.X * scaleHandle.X;
            Assert(FunctionCurveDragEngine.ApplyDrag(cubic, scaleDrag, scaleHandle.X, targetY),
                "A small cubic scale adjustment did not move the coefficient.");
            AssertNear(cubic.GetParam("a"), targetA, "Small adjustment to a high cubic coefficient");

            // Small cubic coefficients must keep a bounded handle x (no outward drift to x=4.8)
            // so dragging does not decelerate drastically as |a| shrinks or switch mode at a=0.
            foreach (double smallA in new[] { 1.0, 0.1, 0.02, 0.0, -0.04 })
            {
                FunctionCurveState smallCurve = FunctionFamilyAnalyzer.BuildCubicCurve(smallA, 0, 0, 0);
                CurveDragHandle handle = FunctionCurveDragEngine.GetControlHandles(smallCurve, standardCubicViewport)
                    .Single(h => h.Kind == CurveDragHandleKind.GeneralScale);
                Assert(Math.Abs(handle.X) <= 1.2501,
                    $"Small cubic handle drifted too far outward at a={smallA}: x={handle.X}");
                CurveDragSession drag = FunctionCurveDragEngine.BeginDrag(
                    smallCurve, handle.Kind, handle.X, handle.Y, standardCubicViewport);
                Assert(drag.GeneralIsCubic, $"Cubic drag lost cubic session mode at a={smallA}.");
                Assert(FunctionCurveDragEngine.ApplyDrag(smallCurve, drag, handle.X, handle.Y + 4.0),
                    $"Vertical drag at a={smallA} had no effect.");
                double deltaA = Math.Abs(smallCurve.GetParam("a") - smallA);
                Assert(deltaA >= 1.5,
                    $"Vertical drag at a={smallA} was too slow (deltaA={deltaA}, handleX={handle.X}).");
            }

            // Large quadratic opening drag and slider normalization must not leak IEEE-754 trailing 9s.
            FunctionCurveState largeQuad = FunctionFamilyAnalyzer.BuildQuadraticCurve(100.3, 0, 0);
            CurveDragHandle largeQuadHandle = FunctionCurveDragEngine.GetControlHandles(largeQuad, standardCubicViewport)
                .Single(h => h.Kind == CurveDragHandleKind.QuadraticOpening);
            CurveDragSession largeQuadDrag = FunctionCurveDragEngine.BeginDrag(
                largeQuad, largeQuadHandle.Kind, largeQuadHandle.X, largeQuadHandle.Y, standardCubicViewport);
            double quadTargetY = largeQuadHandle.Y - 0.1 * largeQuadHandle.X * largeQuadHandle.X;
            Assert(FunctionCurveDragEngine.ApplyDrag(largeQuad, largeQuadDrag, largeQuadHandle.X, quadTargetY),
                "Large quadratic opening drag failed.");
            string largeQuadPrinted = FunctionFamilyAnalyzer.FormatPrintedFormula(largeQuad);
            Assert(!largeQuadPrinted.Contains("9999") && !largeQuadPrinted.Contains("00000"),
                "Large quadratic drag leaked floating-point noise: " + largeQuadPrinted);

            AssertNear(FunctionFamilyAnalyzer.NormalizeSliderValue(100.19999999999999, -20, 500, 0.1), 100.2,
                "Slider normalization cleans trailing 9s");
            AssertNear(FunctionFamilyAnalyzer.NormalizeSliderValue(1010.9999999999999, -20, 2000, 0.1), 1011.0,
                "Slider normalization cleans integer trailing 9s");
            AssertNear(FunctionFamilyAnalyzer.NormalizeSliderValue(-0.04, -20, 20, 0.1), -0.04,
                "Slider normalization preserves small hundredth coefficients");
            AssertNear(FunctionFamilyAnalyzer.NormalizeSliderValue(0.005, -0.1, 0.1, 0.1), 0.005,
                "Slider normalization increases precision on narrow ranges");

            FunctionCurveState noisyCubic = FunctionFamilyAnalyzer.BuildCubicCurve(100.19999999999999, 0, 0, 0);
            string noisyCubicPrinted = FunctionFamilyAnalyzer.FormatPrintedFormula(noisyCubic);
            Assert(noisyCubicPrinted == "y = 100.2x³",
                "Printed formula leaked IEEE-754 trailing 9s: " + noisyCubicPrinted);

            // Classroom drag coverage across ALL families:
            // 1. Cubic horizontal squeezing/widening smoothly covers [-20, 20] in one gesture past ±2.
            FunctionCurveState steepPosCubic = FunctionFamilyAnalyzer.BuildCubicCurve(2.0, 0, 0, 0);
            CurveDragHandle steepPosHandle = FunctionCurveDragEngine.GetControlHandles(steepPosCubic, standardCubicViewport)
                .Single(h => h.Kind == CurveDragHandleKind.GeneralScale);
            AssertNear(steepPosHandle.X, 1.0, "Cubic handle stays at x=1 for a=2");
            CurveDragSession steepPosDrag = FunctionCurveDragEngine.BeginDrag(
                steepPosCubic, steepPosHandle.Kind, steepPosHandle.X, steepPosHandle.Y, standardCubicViewport);
            Assert(FunctionCurveDragEngine.ApplyDrag(steepPosCubic, steepPosDrag, 0.46, steepPosHandle.Y),
                "Horizontal inward drag on cubic past a=2 had no effect.");
            Assert(steepPosCubic.GetParam("a") >= 20.0,
                $"Horizontal inward drag on cubic past a=2 did not reach 20: got {steepPosCubic.GetParam("a")}");

            FunctionCurveState steepNegCubic = FunctionFamilyAnalyzer.BuildCubicCurve(-2.0, 0, 0, 0);
            CurveDragHandle steepNegHandle = FunctionCurveDragEngine.GetControlHandles(steepNegCubic, standardCubicViewport)
                .Single(h => h.Kind == CurveDragHandleKind.GeneralScale);
            CurveDragSession steepNegDrag = FunctionCurveDragEngine.BeginDrag(
                steepNegCubic, steepNegHandle.Kind, steepNegHandle.X, steepNegHandle.Y, standardCubicViewport);
            Assert(FunctionCurveDragEngine.ApplyDrag(steepNegCubic, steepNegDrag, 0.46, steepNegHandle.Y),
                "Horizontal inward drag on negative cubic past a=-2 had no effect.");
            Assert(steepNegCubic.GetParam("a") <= -20.0,
                $"Horizontal inward drag on negative cubic past a=-2 did not reach -20: got {steepNegCubic.GetParam("a")}");
            // Continuing horizontally across x = 0 must remain clamped smoothly without jumping back to -2.
            FunctionCurveDragEngine.ApplyDrag(steepNegCubic, steepNegDrag, 0.1, steepNegHandle.Y);
            double aBeforeAxis = steepNegCubic.GetParam("a");
            FunctionCurveDragEngine.ApplyDrag(steepNegCubic, steepNegDrag, -0.05, steepNegHandle.Y);
            double aAfterAxis = steepNegCubic.GetParam("a");
            AssertNear(aAfterAxis, aBeforeAxis,
                "Crossing x = 0 during cubic horizontal squeeze must not jump back to startX");

            FunctionCurveState flattenCubic = FunctionFamilyAnalyzer.BuildCubicCurve(1.0, 0, 0, 0);
            CurveDragHandle flattenHandle = FunctionCurveDragEngine.GetControlHandles(flattenCubic, standardCubicViewport)
                .Single(h => h.Kind == CurveDragHandleKind.GeneralScale);
            CurveDragSession flattenDrag = FunctionCurveDragEngine.BeginDrag(
                flattenCubic, flattenHandle.Kind, flattenHandle.X, flattenHandle.Y, standardCubicViewport);
            Assert(FunctionCurveDragEngine.ApplyDrag(flattenCubic, flattenDrag, 2.0, flattenHandle.Y),
                "Horizontal outward drag on cubic did not flatten a.");
            Assert(flattenCubic.GetParam("a") > 0.05 && flattenCubic.GetParam("a") < 0.2,
                $"Horizontal outward drag on cubic flattened to unexpected value: {flattenCubic.GetParam("a")}");

            // 2. Linear steep slope handle stays visible at k=20 and single drag reaches k>=20.
            var defaultVp = new FunctionViewportState { XMin = -6, XMax = 6, YMin = -5, YMax = 5 };
            FunctionCurveState steepLine = FunctionFamilyAnalyzer.BuildLinearCurve(20.0, 0.0);
            CurveDragHandle steepLineHandle = FunctionCurveDragEngine.GetControlHandles(steepLine, defaultVp)
                .Single(h => h.Kind == CurveDragHandleKind.LinearSlope);
            Assert(steepLineHandle.Y >= defaultVp.YMin && steepLineHandle.Y <= defaultVp.YMax &&
                   steepLineHandle.X >= defaultVp.XMin && steepLineHandle.X <= defaultVp.XMax,
                $"Steep linear slope handle disappeared off screen for k=20: ({steepLineHandle.X}, {steepLineHandle.Y})");
            FunctionCurveState unitLine = FunctionFamilyAnalyzer.BuildLinearCurve(1.0, 0.0);
            CurveDragHandle unitLineHandle = FunctionCurveDragEngine.GetControlHandles(unitLine, defaultVp)
                .Single(h => h.Kind == CurveDragHandleKind.LinearSlope);
            CurveDragSession unitLineDrag = FunctionCurveDragEngine.BeginDrag(
                unitLine, unitLineHandle.Kind, unitLineHandle.X, unitLineHandle.Y, defaultVp);
            Assert(FunctionCurveDragEngine.ApplyDrag(unitLine, unitLineDrag, 0.2, 4.5),
                "Inward linear slope drag did not update k.");
            Assert(unitLine.GetParam("k") >= 20.0,
                $"Single linear slope drag could not reach k=20: got {unitLine.GetParam("k")}");

            // 3. Quadratic wide parabola keeps handle compact and retains fine opening coefficients < 0.1.
            FunctionCurveState wideQuad = FunctionFamilyAnalyzer.BuildQuadraticCurve(0.1, 0, 0);
            CurveDragHandle wideQuadHandle = FunctionCurveDragEngine.GetControlHandles(wideQuad, defaultVp)
                .Single(h => h.Kind == CurveDragHandleKind.QuadraticOpening);
            Assert(Math.Abs(wideQuadHandle.X) <= 1.5001,
                $"Wide quadratic opening handle drifted too far outward: x={wideQuadHandle.X}");
            CurveDragSession wideQuadDrag = FunctionCurveDragEngine.BeginDrag(
                wideQuad, wideQuadHandle.Kind, wideQuadHandle.X, wideQuadHandle.Y, defaultVp);
            double targetWideY = wideQuadHandle.Y + (0.05 - 0.1) * wideQuadHandle.X * wideQuadHandle.X;
            Assert(FunctionCurveDragEngine.ApplyDrag(wideQuad, wideQuadDrag, wideQuadHandle.X, targetWideY),
                "Fine quadratic opening drag to 0.05 had no effect.");
            AssertNear(wideQuad.GetParam("a"), 0.05, "Fine quadratic opening coefficient preserved");

            // 4. Logarithmic ln(x) exposes both working intercept and working scale handles (never dead at x=1).
            FunctionCurveState lnCurve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = ln(x)");
            List<CurveDragHandle> lnHandles = FunctionCurveDragEngine.GetControlHandles(lnCurve, defaultVp);
            CurveDragHandle lnIntercept = lnHandles.SingleOrDefault(h => h.Kind == CurveDragHandleKind.GeneralIntercept);
            CurveDragHandle lnScale = lnHandles.SingleOrDefault(h => h.Kind == CurveDragHandleKind.GeneralScale);
            Assert(lnIntercept != null && lnScale != null,
                "y = ln(x) must expose both intercept and scale drag handles.");
            Assert(Math.Abs(Math.Log(lnScale.X)) >= 0.25,
                $"y = ln(x) placed its scale handle at a near-zero point x={lnScale.X}.");
            CurveDragSession lnScaleDrag = FunctionCurveDragEngine.BeginDrag(
                lnCurve, lnScale.Kind, lnScale.X, lnScale.Y, defaultVp);
            Assert(FunctionCurveDragEngine.ApplyDrag(lnCurve, lnScaleDrag, lnScale.X, lnScale.Y * 2.0),
                "Dragging y = ln(x) scale handle failed.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(lnCurve, lnScale.X), lnScale.Y * 2.0,
                "Scaled y = ln(x) passes through dragged point");

            // 5. Large-k inverse proportional y = 20/x keeps a visible parameter handle.
            FunctionCurveState largeInv = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = k/x");
            largeInv.SetParamExpanding("k", 20.0);
            List<CurveDragHandle> largeInvHandles = FunctionCurveDragEngine.GetControlHandles(largeInv, defaultVp);
            Assert(largeInvHandles.Any(h => h.Kind == CurveDragHandleKind.GeneralScale &&
                                            h.X >= defaultVp.XMin && h.X <= defaultVp.XMax &&
                                            h.Y >= defaultVp.YMin && h.Y <= defaultVp.YMax),
                "Large-k inverse proportional y = 20/x lost its visible drag handle.");
        }

        private static void SymbolicClassificationAsinLgPrecisionAndGeneralDrag()
        {
            // 1. Symbolic inverse proportional y = k/x, rational y = a/(x^2+1), and compound trig y = a*sin(x)+x must NOT be overwritten
            FunctionCurveState inv = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = k/x");
            Assert(inv.Family == FunctionFamily.General && inv.TemplateExpression == "k/x" && inv.Parameters.Count == 1 && inv.Parameters[0].Name == "k",
                "y = k/x should remain General with parameter k.");
            inv.SetParam("k", 3.0);
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(inv, 2.0), 1.5, "k/x at x=2 with k=3");
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(inv) == "y = 3/x",
                "General curve printed formula should reflect parameter k=3, got: " + FunctionFamilyAnalyzer.FormatPrintedFormula(inv));

            // Dragging y = k/x directly adjusts parameter k instead of corrupting TemplateExpression
            var invVp = new FunctionViewportState { XMin = -6, XMax = 6, YMin = -6, YMax = 6 };
            CurveDragHandle invHandle = FunctionCurveDragEngine.GetControlHandles(inv, invVp)
                .Single(h => h.Kind == CurveDragHandleKind.GeneralScale);
            CurveDragSession invDrag = FunctionCurveDragEngine.BeginDrag(inv, invHandle.Kind, invHandle.X, invHandle.Y, invVp);
            Assert(FunctionCurveDragEngine.ApplyDrag(inv, invDrag, 1.0, 4.0), "Dragging k/x did not update k.");
            AssertNear(inv.GetParam("k"), 4.0, "Dragging k/x to (1,4) should set k=4");
            Assert(inv.TemplateExpression == "k/x", "Dragging k/x should preserve TemplateExpression.");
            CurveDragSession invNearAxis = FunctionCurveDragEngine.BeginDrag(inv, CurveDragHandleKind.CurveBody, 0.3, 13.3, invVp);
            Assert(invNearAxis.HandleKind == CurveDragHandleKind.GeneralScale &&
                   FunctionCurveDragEngine.GetActiveDragLabel(inv, invNearAxis.HandleKind).Contains("参数 k"),
                "Single-parameter general curve body drag near y-axis should report parameter k.");

            foreach (double initial in new[] { 1.0, -1.0, 0.0 })
            {
                FunctionCurveState nonlinear = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = a^2*x");
                nonlinear.SetParam("a", initial);
                Assert(FunctionCurveDragEngine.GetControlHandles(nonlinear, invVp).Count > 0,
                    "A nonlinear parameter must expose a visible drag handle.");
                double startY = FunctionFamilyAnalyzer.EvaluateCurve(nonlinear, 1.0);
                CurveDragSession drag = FunctionCurveDragEngine.BeginDrag(nonlinear, CurveDragHandleKind.CurveBody, 1.0, startY, invVp);
                Assert(FunctionCurveDragEngine.ApplyDrag(nonlinear, drag, 1.0, 2.25), "Nonlinear parameter drag failed.");
                AssertNear(nonlinear.GetParam("a"), initial < 0 ? -1.5 : 1.5, "Nearest nonlinear parameter branch");
                Assert(nonlinear.TemplateExpression == "a^2*x", "Nonlinear drag changed the expression.");
                Assert(!FunctionCurveDragEngine.ApplyDrag(nonlinear, drag, 1.0, -1.0), "An unreachable target must preserve the parameter.");
            }
            FunctionCurveState nested = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = sin(a*x)+x");
            CurveDragSession nestedDrag = FunctionCurveDragEngine.BeginDrag(nested, CurveDragHandleKind.CurveBody,
                1.0, FunctionFamilyAnalyzer.EvaluateCurve(nested, 1.0), invVp);
            Assert(FunctionCurveDragEngine.ApplyDrag(nested, nestedDrag, 1.0, Math.Sin(1.2) + 1.0), "Nested nonlinear parameter drag failed.");
            AssertNear(nested.GetParam("a"), 1.2, "Nested nonlinear parameter");
            FunctionCurveState sampledLinear = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = a*(a-1)*(a-2)+a*x");
            sampledLinear.SetParam("a", 2.0);
            CurveDragSession sampledDrag = FunctionCurveDragEngine.BeginDrag(sampledLinear, CurveDragHandleKind.CurveBody, 1.0, 2.0, invVp);
            Assert(FunctionCurveDragEngine.ApplyDrag(sampledLinear, sampledDrag, 1.0, 3.197), "Nonlinear function matching linear sample points failed to drag.");
            AssertNear(sampledLinear.GetParam("a"), 2.3, "Nonlinear sample alias");

            FunctionCurveState spacedGen = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^4 + a");
            spacedGen.SetParam("a", -2.0);
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(spacedGen) == "y = x⁴ − 2",
                "Spaced general curve with negative param formatted unexpectedly: " + FunctionFamilyAnalyzer.FormatPrintedFormula(spacedGen));

            FunctionCurveState minusNegGen = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^4 - a*x");
            minusNegGen.SetParam("a", -1.0);
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(minusNegGen) == "y = x⁴ + x",
                "Subtracting negative unit coefficient formatted unexpectedly: " + FunctionFamilyAnalyzer.FormatPrintedFormula(minusNegGen));
            minusNegGen.SetParam("a", -3.0);
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(minusNegGen) == "y = x⁴ + 3x",
                "Subtracting negative coefficient formatted unexpectedly: " + FunctionFamilyAnalyzer.FormatPrintedFormula(minusNegGen));

            FunctionCurveState rat = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = a/(x^2 + 1)");
            Assert(rat.Family == FunctionFamily.General && rat.Parameters.Count == 1 && rat.Parameters[0].Name == "a",
                "y = a/(x^2+1) must not be misclassified as Quadratic.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(rat, 1.0), 0.5, "a/(x^2+1) at x=1 with a=1");

            FunctionCurveState compTrig = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = a*sin(x) + x");
            Assert(compTrig.Family == FunctionFamily.General && compTrig.Parameters.Count == 1 && compTrig.Parameters[0].Name == "a",
                "y = a*sin(x)+x must not be misclassified as pure Trigonometric.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(compTrig, Math.PI / 2), 1.0 + Math.PI / 2, "a*sin(x)+x at pi/2");

            // Concrete terms in partially symbolic linear/quadratic/trig must be preserved
            FunctionCurveState partialQuad = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2*x^2 + b*x + 1");
            Assert(partialQuad.Family == FunctionFamily.Quadratic, "2x^2+bx+1 should be Quadratic.");
            AssertNear(partialQuad.GetParam("a"), 2.0, "Partial quad a=2");
            AssertNear(partialQuad.GetParam("c"), 1.0, "Partial quad c=1");

            FunctionCurveState partialLin = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = k*x + 3");
            Assert(partialLin.Family == FunctionFamily.Linear, "kx+3 should be Linear.");
            AssertNear(partialLin.GetParam("k"), 1.0, "Partial linear k=1");
            AssertNear(partialLin.GetParam("b"), 3.0, "Partial linear b=3");

            // 2. Textbook Asin(wx+p)+k must parse as A * sin(w*x+p) + k, NOT arcsin(...)
            FunctionCurveState symTrig = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = Asin(wx+p)+k");
            Assert(symTrig.Family == FunctionFamily.Trigonometric && symTrig.TrigKind == "sin",
                "Asin(wx+p)+k must be parsed as Trigonometric sin, got " + symTrig.Family);
            MathFunctionExpression asinExpr = MathFunctionExpression.Parse("asin(x)");
            AssertNear(asinExpr.Evaluate(0.5), Math.Asin(0.5), "Lowercase asin(x) remains arcsin");

            // 3. Common log lg(x) = log10(x)
            FunctionCurveState lgCurve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = lg(x)");
            Assert(lgCurve.Family == FunctionFamily.General && lgCurve.Parameters.Count == 0,
                "lg(x) must parse as built-in log10 without stray l/g parameters.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(lgCurve, 100.0), 2.0, "lg(100) = 2");

            // 4. Small coefficients must not be rounded away to 0
            FunctionCurveState tinyQuad = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 0.004x^2");
            Assert(tinyQuad.Family == FunctionFamily.Quadratic, "0.004x^2 should remain Quadratic.");
            AssertNear(tinyQuad.GetParam("a"), 0.004, "0.004x^2 coefficient preserved");
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(tinyQuad) == "y = 0.004x²",
                "0.004x^2 printed formula: " + FunctionFamilyAnalyzer.FormatPrintedFormula(tinyQuad));

            // 5. General drag on 2^x (exponential) and x^-2 (negative power) must not split base/exponent
            FunctionCurveState expCurve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2^x");
            var expDrag = FunctionCurveDragEngine.BeginDrag(expCurve, CurveDragHandleKind.GeneralScale, 1.0, 2.0);
            Assert(FunctionCurveDragEngine.ApplyDrag(expCurve, expDrag, 1.0, 4.0), "Dragging 2^x wings should scale cleanly.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(expCurve, 1.0), 4.0, "Scaled 2^x at x=1");
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(expCurve) == "y = 2·2^x",
                "Scaled 2^x printed formula should keep multiplication dot, got: " + FunctionFamilyAnalyzer.FormatPrintedFormula(expCurve));

            FunctionCurveState negPow = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^-2");
            var negPowDrag = FunctionCurveDragEngine.BeginDrag(negPow, CurveDragHandleKind.GeneralIntercept, 0.0, 0.0);
            Assert(FunctionCurveDragEngine.ApplyDrag(negPow, negPowDrag, 0.0, 2.0), "Dragging x^-2 vertically should add constant.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(negPow, 1.0), 3.0, "x^-2 + 2 at x=1");
            Assert(negPow.TemplateExpression == "x^-2+2", "x^-2 vertical drag corrupted exponent: " + negPow.TemplateExpression);
        }

        private static void CodeReviewRegressionFixes()
        {
            // [H2] Unexpanded scientific literal must never be corrupted by general parameter substitution (normal & fallback)
            FunctionCurveState sciWithParam = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = sin(1e-300*x)+cos(1e-300*x)+a");
            sciWithParam.SetParam("a", 2.0);
            string sciWithParamPrinted = FunctionFamilyAnalyzer.FormatPrintedFormula(sciWithParam);
            Assert(sciWithParamPrinted.Contains("1e-300") && !sciWithParamPrinted.Contains("(e-300"),
                "Scientific literal was corrupted during parameter substitution: " + sciWithParamPrinted);
            Assert(MathFunctionExpression.TryParse(sciWithParamPrinted, out MathFunctionExpression sciWithParamParsed),
                "Formatted scientific+param formula failed to parse: " + sciWithParamPrinted);
            AssertNear(sciWithParamParsed.Evaluate(1.5), FunctionFamilyAnalyzer.EvaluateCurve(sciWithParam, 1.5),
                "Scientific+param formatted formula evaluation mismatch");

            // Fallback path when pretty.Length exceeds MaximumLength (512): expanded 1e-240*2 + 6*a is 511 chars, spacing '+' pushes > 512
            FunctionCurveState sciFallback = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = sin(1e-240*x)+cos(1e-240*x)+a+a+a+a+a+a");
            sciFallback.SetParam("a", 3.0);
            string sciFallbackPrinted = FunctionFamilyAnalyzer.FormatPrintedFormula(sciFallback);
            Assert(sciFallbackPrinted.Contains("1e-240") && !sciFallbackPrinted.Contains("(e-240"),
                "Scientific literal was corrupted in MaximumLength fallback path: " + sciFallbackPrinted);
            Assert(MathFunctionExpression.TryParse(sciFallbackPrinted, out MathFunctionExpression sciFallbackParsed),
                "Fallback scientific formula failed to parse: " + sciFallbackPrinted);
            AssertNear(sciFallbackParsed.Evaluate(1.5), FunctionFamilyAnalyzer.EvaluateCurve(sciFallback, 1.5),
                "Fallback scientific formula evaluation mismatch");

            // [H13] Nonzero small frequencies stay intact; the factory keeps its zero-frequency default.
            FunctionCurveState smallFreq1 = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = sin(0.01x)");
            Assert(smallFreq1.Family == FunctionFamily.Trigonometric, "sin(0.01x) should be Trigonometric.");
            AssertNear(smallFreq1.GetParam("w"), 0.01, "sin(0.01x) frequency preserved");
            FunctionParameterSpec wSpec1 = smallFreq1.Parameters.First(p => p.Name == "w");
            Assert(wSpec1.Minimum > 0 && wSpec1.Minimum <= 0.01 && wSpec1.Maximum >= 0.01,
                $"sin(0.01x) w range invalid: [{wSpec1.Minimum}, {wSpec1.Maximum}]");

            FunctionCurveState smallFreq2 = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = sin(1e-3*x)");
            Assert(smallFreq2.Family == FunctionFamily.Trigonometric, "sin(1e-3*x) should be Trigonometric.");
            AssertNear(smallFreq2.GetParam("w"), 0.001, "sin(1e-3*x) frequency preserved");
            FunctionParameterSpec wSpec2 = smallFreq2.Parameters.First(p => p.Name == "w");
            Assert(wSpec2.Minimum > 0 && wSpec2.Minimum <= 0.001 && wSpec2.Maximum >= 0.001,
                $"sin(1e-3*x) w range invalid: [{wSpec2.Minimum}, {wSpec2.Maximum}]");

            FunctionCurveState zeroFreq = FunctionFamilyAnalyzer.BuildTrigonometricCurve("sin", 1.0, 0.0, 0.0, 0.0);
            AssertNear(zeroFreq.GetParam("w"), 1.0, "Zero frequency falls back to 1.0");

            // [H14] Implicit-multiplication general parameters substitute cleanly without corrupting functions/digits
            FunctionCurveState impPow = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = ax^4");
            impPow.SetParam("a", 2.0);
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(impPow) == "y = 2x⁴",
                "ax^4 with a=2 formatted as: " + FunctionFamilyAnalyzer.FormatPrintedFormula(impPow));
            impPow.SetParam("a", 1.0);
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(impPow) == "y = x⁴",
                "ax^4 with a=1 formatted as: " + FunctionFamilyAnalyzer.FormatPrintedFormula(impPow));
            impPow.SetParam("a", -1.0);
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(impPow) == "y = −x⁴",
                "ax^4 with a=-1 formatted as: " + FunctionFamilyAnalyzer.FormatPrintedFormula(impPow));

            FunctionCurveState impLn = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2a*ln(x)");
            impLn.SetParam("a", 5.0);
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(impLn) == "y = 2·5ln(x)",
                "2a*ln(x) with a=5 formatted as: " + FunctionFamilyAnalyzer.FormatPrintedFormula(impLn));

            FunctionCurveState impSin = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = sin(bx)");
            impSin.SetParam("b", 3.0);
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(impSin) == "y = sin(3x)",
                "sin(bx) with b=3 formatted as: " + FunctionFamilyAnalyzer.FormatPrintedFormula(impSin));

            FunctionCurveState impAdd = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2m + ln(x)");
            impAdd.SetParam("m", 5.0);
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(impAdd) == "y = 2·5 + ln(x)",
                "2m + ln(x) with m=5 formatted as: " + FunctionFamilyAnalyzer.FormatPrintedFormula(impAdd));

            FunctionCurveState impDiv = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 3k/x");
            impDiv.SetParam("k", 2.0);
            Assert(FunctionFamilyAnalyzer.FormatPrintedFormula(impDiv) == "y = 3·2/x",
                "3k/x with k=2 formatted as: " + FunctionFamilyAnalyzer.FormatPrintedFormula(impDiv));

            // [M10] Small-coefficient polynomials must not collapse to y = 0
            FunctionCurveState tinyCubic = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 1e-7*x^3");
            Assert(tinyCubic.Family == FunctionFamily.General, "1e-7*x^3 should remain General, not collapse to Linear.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(tinyCubic, 100.0), 0.1, "1e-7*x^3 at x=100");

            FunctionCurveState tinyQuadEdge = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 1e-6*x^2");
            Assert(tinyQuadEdge.Family == FunctionFamily.Quadratic, "1e-6*x^2 should retain its quadratic coefficient.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(tinyQuadEdge, 1000.0), 1.0, "1e-6*x^2 at x=1000");

            FunctionCurveState ultraTinyQuad = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 1e-8*x^2");
            Assert(ultraTinyQuad.Family == FunctionFamily.Quadratic, "1e-8*x^2 should retain its quadratic coefficient.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(ultraTinyQuad, 10000.0), 1.0, "1e-8*x^2 at x=10000");

            // [M15] SplitLeadingScale handles scientific coefficients (2e3*ln(x)) and negative exponentials (-2^x)
            FunctionCurveState sciLn = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2e3*ln(x)");
            CurveDragSession sciLnDrag = FunctionCurveDragEngine.BeginDrag(sciLn, CurveDragHandleKind.GeneralScale, Math.E, 2000.0);
            Assert(FunctionCurveDragEngine.ApplyDrag(sciLn, sciLnDrag, Math.E, 2500.0),
                "Dragging 2e3*ln(x) scale failed.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(sciLn, Math.E), 2500.0, "Scaled 2e3*ln(x) at x=e");

            FunctionCurveState negExp = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = -2^x");
            CurveDragSession negExpDrag = FunctionCurveDragEngine.BeginDrag(negExp, CurveDragHandleKind.GeneralScale, 1.0, -2.0);
            Assert(FunctionCurveDragEngine.ApplyDrag(negExp, negExpDrag, 1.0, -6.0),
                "Dragging -2^x scale failed.");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(negExp, 1.0), -6.0, "Scaled -2^x at x=1");
            AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(negExp, 2.0), -12.0, "Scaled -2^x at x=2");

            // [M16] "2sin 2x" / "2sin -x" parsing and balanced "| x - 1 |" normalization
            MathFunctionExpression twoSin2x = MathFunctionExpression.Parse("y = 2sin 2x");
            AssertNear(twoSin2x.Evaluate(0.7), 2.0 * Math.Sin(1.4), "2sin 2x at x=0.7");
            MathFunctionExpression twoSinNegX = MathFunctionExpression.Parse("y = 2sin -x");
            AssertNear(twoSinNegX.Evaluate(0.7), 2.0 * Math.Sin(-0.7), "2sin -x at x=0.7");

            string absNorm = MathHandwritingNormalizer.NormalizeRawMathText("y = | x - 1 |");
            MathFunctionExpression absParsed = MathFunctionExpression.Parse(absNorm);
            AssertNear(absParsed.Evaluate(-2.0), 3.0, "| x - 1 | at x=-2");
            AssertNear(absParsed.Evaluate(1.0), 0.0, "| x - 1 | at x=1");
            string singlePipeNorm = MathHandwritingNormalizer.NormalizeRawMathText("y = 2x + |");
            MathFunctionExpression singlePipeParsed = MathFunctionExpression.Parse(singlePipeNorm);
            AssertNear(singlePipeParsed.Evaluate(3.0), 7.0, "Unbalanced trailing '|' normalized to 1");

            // [L5] SetParam ignores NaN and Infinity
            FunctionCurveState nanTest = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2x + 1");
            nanTest.SetParam("k", double.NaN);
            nanTest.SetParam("k", double.PositiveInfinity);
            nanTest.SetParam("k", double.NegativeInfinity);
            AssertNear(nanTest.GetParam("k"), 2.0, "SetParam ignored non-finite values");
        }

        private static void PolynomialDomainsAndSmallCoefficientsStayFaithful()
        {
            foreach (string source in new[] { "(x^2-16)/(x-4)", "(x^3-64)/(x-4)", "k*(x^2-16)/(x-4)" })
            {
                FunctionCurveState curve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve(source);
                Assert(curve.Family == FunctionFamily.General, "A rational function lost its domain: " + source);
                Assert(double.IsNaN(FunctionFamilyAnalyzer.EvaluateCurve(curve, 4)) &&
                    double.IsNaN(FunctionFamilyAnalyzer.CompileCurveEvaluator(curve)(4)),
                    "A denominator zero became a defined point: " + source);
                AssertNear(FunctionFamilyAnalyzer.EvaluateCurve(curve, 5),
                    MathFunctionExpression.Parse(source).Evaluate(5, curve.BuildParameterMap()), "Rational value stays intact");
            }
            foreach (string source in new[] { "1e-7*x+2", "1e-8*x^2", "x^3+1e-7*x", "sin(w*x+1e-7)",
                "1e-7*sin(x)+1e-8", "sin(1e-7*x)", "1.234567891*x+0.123456789" })
            {
                FunctionCurveState curve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve(source);
                MathFunctionExpression original = MathFunctionExpression.Parse(source);
                string printed = FunctionFamilyAnalyzer.FormatPrintedFormula(curve);
                Assert(MathFunctionExpression.TryParse(printed, out MathFunctionExpression displayed), "Small terms cannot be parsed: " + printed);
                foreach (double x in new[] { 0.0, 0.5, 4.0, 50000.0 })
                {
                    double expected = original.Evaluate(x, curve.BuildParameterMap());
                    double actual = FunctionFamilyAnalyzer.EvaluateCurve(curve, x);
                    double fromDisplay = displayed.Evaluate(x);
                    double tolerance = Math.Max(1e-14, Math.Abs(expected) * 1e-14);
                    Assert(Math.Abs(actual - expected) <= tolerance, "Model changed a small term: " + source);
                    Assert(Math.Abs(fromDisplay - expected) <= tolerance, "Printed formula discarded a small term: " + printed);
                }
            }
            Assert(FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("(x-1)*(x+1)/2").Family == FunctionFamily.Quadratic,
                "Constant division stopped being recognized as a polynomial.");
            Assert(FunctionFamilyAnalyzer.TryParseParameterValue("1e-12", out double tinyParameter) && tinyParameter == 1e-12,
                "Manual parameter input discarded a nonzero small value.");
            Assert(!FunctionFamilyAnalyzer.TryParseParameterValue("1+1e-8*x", out _) &&
                   !FunctionFamilyAnalyzer.TryParseParameterValue("1e-8*x", out _) &&
                   !FunctionFamilyAnalyzer.TryParseParameterValue("x*(x-1.234567)", out _),
                "A nonconstant expression was accepted as a function parameter value.");
            FunctionCurveState parameterizedTiny = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("a*x");
            parameterizedTiny.SetParam("a", 1e-8);
            string parameterizedTinyPrinted = FunctionFamilyAnalyzer.FormatPrintedFormula(parameterizedTiny);
            Assert(MathFunctionExpression.TryParse(parameterizedTinyPrinted, out MathFunctionExpression parameterizedTinyDisplay) &&
                   Math.Abs(parameterizedTinyDisplay.Evaluate(100) - 1e-6) < 1e-15,
                "Substituting a small parameter corrupted the printed formula: " + parameterizedTinyPrinted);

            FunctionViewportState keyPointViewport = new FunctionViewportState();
            FunctionCurveState tinyLinear = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("1e-7*x-1e-7");
            List<FunctionKeyPoint> tinyLinearPoints = FunctionFamilyAnalyzer.ComputeKeyPoints(tinyLinear, keyPointViewport);
            Assert(tinyLinearPoints.Any(point => point.Kind == FunctionKeyPointKind.XIntercept && Math.Abs(point.X - 1.0) < 1e-9),
                "A small-coefficient linear function lost its x-intercept.");
            FunctionCurveState tinyQuadratic = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("1e-7*x^2-1e-7");
            List<FunctionKeyPoint> tinyQuadraticPoints = FunctionFamilyAnalyzer.ComputeKeyPoints(tinyQuadratic, keyPointViewport);
            Assert(tinyQuadraticPoints.Any(point => point.Kind == FunctionKeyPointKind.Vertex) &&
                   tinyQuadraticPoints.Count(point => point.Kind == FunctionKeyPointKind.XIntercept) == 2 &&
                   tinyQuadraticPoints.All(point => !double.IsNaN(point.X) && !double.IsInfinity(point.X) &&
                                                    !double.IsNaN(point.Y) && !double.IsInfinity(point.Y)),
                "A small-coefficient quadratic function lost its vertex or real roots.");
            FunctionCurveState underflowQuadratic = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("1e-200*x^2-1e-200");
            List<FunctionKeyPoint> underflowQuadraticPoints = FunctionFamilyAnalyzer.ComputeKeyPoints(underflowQuadratic, keyPointViewport);
            Assert(underflowQuadraticPoints.Count(point => point.Kind == FunctionKeyPointKind.XIntercept) == 2 &&
                   underflowQuadraticPoints.Where(point => point.Kind == FunctionKeyPointKind.XIntercept)
                       .OrderBy(point => point.X).Select(point => point.X).SequenceEqual(new[] { -1.0, 1.0 }),
                "Scaling small quadratic coefficients underflowed the discriminant and removed real roots.");
            Assert(FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("1e308*x").Family == FunctionFamily.General,
                "A coefficient beyond the parameter controls' range was converted into an editable model.");
            foreach (string source in new[] { "k*x+1e-7*x^2", "k*x+b+1e-8*b*x", "a*x^2+b*x+c+1e-8*b*x^2",
                "sin(w*x+1e-8*w*x)", "sin(1e-7*x+p)" })
            {
                MathFunctionExpression original = MathFunctionExpression.Parse(source);
                FunctionCurveState curve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve(source);
                foreach (string parameter in original.ParametersUsed) curve.SetParamExpanding(parameter, 2);
                foreach (double x in new[] { 0.0, 0.5, 4.0 })
                {
                    double expected = original.Evaluate(x, curve.BuildParameterMap());
                    double actual = FunctionFamilyAnalyzer.EvaluateCurve(curve, x);
                    Assert(Math.Abs(actual - expected) <= Math.Max(1e-14, Math.Abs(expected) * 1e-14),
                        "Symbolic classification discarded a small coefficient or parameter coupling: " + source);
                }
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void AssertNear(double actual, double expected, string label)
        {
            if (Math.Abs(actual - expected) > 1e-5)
                throw new InvalidOperationException($"{label}: expected {expected}, got {actual}");
        }
    }
}
