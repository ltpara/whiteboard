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
