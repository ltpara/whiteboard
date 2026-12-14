using System;
using System.IO;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static void SolidGeometrySettingsValidateAndRoundTrip()
        {
            var geometry = new BoardSolidGeometry();
            geometry.SetKind(SolidGeometryKind.StackedCubes);
            geometry.SetRotation(-25, 90);
            geometry.SetSectionEnabled(true);
            geometry.SetSectionPosition(0.68);
            geometry.SetStackDimensions(3, 2, 4);
            geometry.Validate();
            Assert(geometry.YawDegrees == 335 && geometry.PitchDegrees == 70 &&
                geometry.SectionEnabled && geometry.SectionPosition == 0.68 &&
                geometry.StackColumns == 3 && geometry.StackRows == 2 && geometry.StackLayers == 4,
                "Solid geometry settings were not normalized or stored correctly.");

            BoardSolidGeometry clone = geometry.Clone();
            clone.Rotate(15, -20);
            clone.SetSectionEnabled(false);
            Assert(geometry.YawDegrees == 335 && geometry.SectionEnabled,
                "Cloning solid geometry did not produce independent settings.");

            BoardDocument document = BoardDocument.CreateNew("立体几何数据往返");
            BoardElement element = BoardElement.CreateSolidGeometry(80, 60);
            element.SolidGeometry = geometry;
            document.Pages[0].Elements.Add(element);
            string path = NewTemporaryPath();
            try
            {
                var store = new BoardDocumentStore();
                store.Save(path, document);
                using (BoardDocument reopened = store.Open(path))
                {
                    BoardElement restored = reopened.Pages[0].Elements[0];
                    Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                        restored.Type == BoardElementType.SolidGeometry &&
                        restored.Width == BoardSolidGeometry.DrawingWidth &&
                        restored.Height == BoardSolidGeometry.DefaultElementHeight &&
                        restored.SolidGeometry.Kind == SolidGeometryKind.StackedCubes &&
                        restored.SolidGeometry.YawDegrees == 335 && restored.SolidGeometry.PitchDegrees == 70 &&
                        restored.SolidGeometry.SectionEnabled && restored.SolidGeometry.SectionPosition == 0.68 &&
                        restored.SolidGeometry.StackColumns == 3 && restored.SolidGeometry.StackRows == 2 &&
                        restored.SolidGeometry.StackLayers == 4,
                        "Solid geometry settings did not survive save and reopen.");
                }
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }

            BoardDocument priorSchema = BoardDocument.CreateNew("schema 21 migration");
            priorSchema.SchemaVersion = 21;
            BoardElement graph = BoardElement.CreateFunctionGraph(10, 10);
            graph.FunctionGraph.CoefficientA = 2.5;
            graph.FunctionGraph.CoefficientB = -1.25;
            priorSchema.Pages[0].Elements.Add(graph);
            priorSchema.Validate();
            Assert(priorSchema.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                graph.FunctionGraph.CoefficientA == 2.5 && graph.FunctionGraph.CoefficientB == -1.25,
                "Schema 21 migration did not preserve existing function graph parameters.");

            BoardDocument invalidDocument = BoardDocument.CreateNew("invalid solid geometry");
            BoardElement invalidElement = BoardElement.CreateSolidGeometry(0, 0);
            invalidElement.SolidGeometry.StackLayers = 6;
            invalidDocument.Pages[0].Elements.Add(invalidElement);
            AssertThrows<InvalidOperationException>(invalidDocument.Validate,
                "Out-of-range solid geometry dimensions were accepted.");

            BoardDocument mismatchedDocument = BoardDocument.CreateNew("mismatched solid geometry");
            mismatchedDocument.Pages[0].Elements.Add(BoardElement.CreateSolidGeometry(0, 0));
            mismatchedDocument.Pages[0].Elements[0].SolidGeometry = null;
            AssertThrows<InvalidOperationException>(mismatchedDocument.Validate,
                "A solid geometry object without geometry data was accepted.");
        }
    }
}
