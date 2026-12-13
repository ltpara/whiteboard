using System;
using System.IO;
using System.Linq;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static void FunctionGraphExpressionsValidateAndRoundTrip()
        {
            BoardFunctionExpression expression = BoardFunctionExpression.Parse("2*x^2 + sin(pi/2) - ln(e)");
            Assert(Math.Abs(expression.Evaluate(3) - 18) < 0.000001,
                "Function evaluator returned an incorrect value for operators, constants or functions.");
            Assert(Math.Abs(BoardFunctionExpression.Parse("-x^2").Evaluate(2) + 4) < 0.000001 &&
                Math.Abs(BoardFunctionExpression.Parse("x^-2").Evaluate(2) - 0.25) < 0.000001,
                "Unary sign or exponent precedence is incorrect.");
            Assert(double.IsNaN(BoardFunctionExpression.Parse("sqrt(x)").Evaluate(-1)),
                "Invalid real-domain function values should be reported as non-finite to the plotter.");
            var quadratic = new BoardFunctionGraph { Expression = "a*x^2+b*x+c", CoefficientA = 2, CoefficientB = -3, CoefficientC = 1 };
            Assert(Math.Abs(BoardFunctionExpression.Parse(quadratic.Expression).Evaluate(2, quadratic) - 3) < 0.000001 &&
                BoardFunctionExpression.Parse(quadratic.Expression).ParametersUsed.OrderBy(name => name).SequenceEqual(new[] { "a", "b", "c" }),
                "Quadratic coefficient parameters were not evaluated or discovered in order.");

            foreach (string invalid in new[] { "", "x+", "sin x", "2**x", "unknown(x)", "(x+1", "1e+", "x;throw" })
            {
                bool rejected = false;
                try { BoardFunctionExpression.Parse(invalid); }
                catch (FormatException) { rejected = true; }
                Assert(rejected, "Invalid or executable function expression was accepted: " + invalid);
            }

            string path = NewTemporaryPath();
            try
            {
                var document = BoardDocument.CreateNew("函数图像");
                BoardElement graph = BoardElement.CreateFunctionGraph(100, 80);
                graph.FunctionGraph.Expression = "sin(x)+x/3";
                graph.FunctionGraph.XMinimum = -8;
                graph.FunctionGraph.XMaximum = 8;
                graph.FunctionGraph.YMinimum = -4;
                graph.FunctionGraph.YMaximum = 4;
                graph.FunctionGraph.XTick = 2;
                graph.FunctionGraph.YTick = 0.5;
                document.Pages[0].Elements.Add(graph);
                document.Validate();
                var store = new BoardDocumentStore();
                store.Save(path, document);
                using (BoardDocument reopened = store.Open(path))
                {
                    BoardElement loaded = reopened.Pages[0].Elements.Single();
                    Assert(loaded.Type == BoardElementType.FunctionGraph &&
                        loaded.FunctionGraph.Expression == "sin(x)+x/3" &&
                        loaded.FunctionGraph.XMinimum == -8 && loaded.FunctionGraph.YTick == 0.5 &&
                        reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion,
                        "Function expression or axis settings did not survive persistence.");
                    var copy = loaded.FunctionGraph.Clone();
                    copy.Expression = "x^2";
                    Assert(loaded.FunctionGraph.Expression == "sin(x)+x/3",
                        "Cloning function settings shares mutable model state.");
                }
            }
            finally { if (File.Exists(path)) File.Delete(path); }

            var invalidGraph = new BoardFunctionGraph { Expression = "tan(" };
            bool graphRejected = false;
            try { invalidGraph.Validate(); }
            catch (InvalidOperationException) { graphRejected = true; }
            Assert(graphRejected, "Graph configuration accepted malformed expression data.");
            invalidGraph = new BoardFunctionGraph { XMinimum = -1000, XMaximum = 1000, XTick = 0.1 };
            graphRejected = false;
            try { invalidGraph.Validate(); }
            catch (InvalidOperationException) { graphRejected = true; }
            Assert(graphRejected, "Graph configuration accepted excessive grid density.");

            foreach (int schema in new[] { 17, 18, 19 })
            {
                var prior = BoardDocument.CreateNew("legacy schema");
                prior.SchemaVersion = schema;
                BoardElement legacyGraph = BoardElement.CreateFunctionGraph(100, 80);
                legacyGraph.FunctionGraph.CoefficientA = 4;
                legacyGraph.FunctionGraph.CoefficientB = -3;
                legacyGraph.FunctionGraph.CoefficientC = 2;
                prior.Pages[0].Elements.Add(legacyGraph);
                prior.Validate();
                Assert(prior.SchemaVersion == BoardDocument.CurrentSchemaVersion,
                    "Legacy schema " + schema + " did not upgrade in memory.");
                Assert(legacyGraph.FunctionGraph.CoefficientA == 1 &&
                    legacyGraph.FunctionGraph.CoefficientB == 0 && legacyGraph.FunctionGraph.CoefficientC == 0,
                    "Legacy schema " + schema + " did not receive safe default graph parameters.");
            }
        }
    }
}