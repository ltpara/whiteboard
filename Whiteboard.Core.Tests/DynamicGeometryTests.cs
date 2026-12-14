using System;
using System.IO;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static void DynamicGeometryConstraintsMeasureAndRoundTrip()
        {
            var geometry = new BoardDynamicGeometry();
            geometry.SetConstraint(DynamicGeometryConstraint.RightAngleAtA);
            Assert(Math.Abs(geometry.Measure().AngleA - 90) < 0.001,
                "The right-angle constraint did not construct a right angle at A.");
            geometry.MovePoint("B", 300, 202);
            Assert(Math.Abs(geometry.Measure().AngleA - 90) < 0.001,
                "Dragging B did not preserve the right-angle constraint.");
            geometry.MovePoint("C", 250, 250);
            Assert(Math.Abs(geometry.Measure().AngleA - 90) < 0.001,
                "Dragging C did not preserve the right-angle constraint.");
            geometry.MovePoint("B", geometry.A.X, geometry.A.Y);
            geometry.MovePoint("C", 10000, -10000);
            geometry.Validate();

            geometry.SetConstraint(DynamicGeometryConstraint.IsoscelesAtA);
            geometry.MovePoint("B", 275, 215);
            Assert(Math.Abs(geometry.Measure().AB - geometry.Measure().CA) < 0.02,
                "Dragging B did not preserve the AB = AC constraint.");
            geometry.MovePoint("C", 90, 120);
            Assert(Math.Abs(geometry.Measure().AB - geometry.Measure().CA) < 0.02,
                "Dragging C did not preserve the AB = AC constraint.");
            double sum = geometry.Measure().AngleA + geometry.Measure().AngleB + geometry.Measure().AngleC;
            Assert(Math.Abs(sum - 180) < 0.001, "Triangle angle measurements did not sum to 180 degrees.");
            geometry.Validate();

            geometry.MovePoint("A", 80, 90);
            geometry.Validate();
            var free = geometry.Clone();
            free.SetConstraint(DynamicGeometryConstraint.Free);
            var oldA = new MotionPoint { X = free.A.X, Y = free.A.Y };
            var oldB = new MotionPoint { X = free.B.X, Y = free.B.Y };
            free.MovePoint("C", 320, 250);
            Assert(free.A.X == oldA.X && free.A.Y == oldA.Y && free.B.X == oldB.X && free.B.Y == oldB.Y,
                "Moving a free vertex unexpectedly moved other vertices.");
            Assert(free.Measure().AB > 0 && free.Measure().BC > 0 && free.Measure().CA > 0,
                "Triangle side measurements are missing.");
            double priorC = free.C.Y;
            free.MovePoint("C", (free.A.X + free.B.X) / 2, (free.A.Y + free.B.Y) / 2);
            free.Validate();
            Assert(Math.Abs(free.C.Y - priorC) < 0.001,
                "Dragging a vertex onto the opposite side collapsed the free triangle.");

            var document = BoardDocument.CreateNew("动态几何测试");
            BoardElement element = BoardElement.CreateDynamicGeometry(80, 60);
            element.DynamicGeometry = geometry;
            document.Pages[0].Elements.Add(element);
            string path = NewTemporaryPath();
            try
            {
                var store = new BoardDocumentStore();
                store.Save(path, document);
                using (BoardDocument reopened = store.Open(path))
                {
                    BoardElement restored = reopened.Pages[0].Elements[0];
                    Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion && restored.Type == BoardElementType.DynamicGeometry &&
                        restored.DynamicGeometry.Constraint == DynamicGeometryConstraint.IsoscelesAtA &&
                        Math.Abs(restored.DynamicGeometry.Measure().AB - restored.DynamicGeometry.Measure().CA) < 0.02,
                        "Dynamic geometry constraints and measurements did not survive save/reopen.");
                }
            }
            finally { if (File.Exists(path)) File.Delete(path); }

            BoardDocument schema20 = BoardDocument.CreateNew("schema 20 migration");
            schema20.SchemaVersion = 20;
            BoardElement graph = BoardElement.CreateFunctionGraph(10, 10);
            graph.FunctionGraph.CoefficientA = 2.5;
            graph.FunctionGraph.CoefficientB = -1.25;
            graph.FunctionGraph.CoefficientC = 3;
            schema20.Pages[0].Elements.Add(graph);
            schema20.Validate();
            Assert(schema20.SchemaVersion == BoardDocument.CurrentSchemaVersion && graph.FunctionGraph.CoefficientA == 2.5 &&
                graph.FunctionGraph.CoefficientB == -1.25 && graph.FunctionGraph.CoefficientC == 3,
                "Schema 20 migration reset already-saved function coefficients.");

            var invalid = BoardElement.CreateDynamicGeometry(0, 0);
            invalid.DynamicGeometry.Constraint = (DynamicGeometryConstraint)99;
            var invalidDocument = BoardDocument.CreateNew();
            invalidDocument.Pages[0].Elements.Add(invalid);
            bool rejected = false;
            try { invalidDocument.Validate(); }
            catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "Invalid dynamic geometry constraints were accepted.");
        }
    }
}
