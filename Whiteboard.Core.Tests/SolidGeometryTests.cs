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

            // Schema 26 extensions: unfold, face colors, three views, vertex labels, arbitrary cross-section, flexible sizing & legacy Schema 25 migration
            BoardDocument schema26Doc = BoardDocument.CreateNew("schema 26 solid geometry");
            BoardElement cubeEl = BoardElement.CreateSolidGeometry(40, 30);
            cubeEl.Width = 520;
            cubeEl.Height = 440;
            cubeEl.SolidGeometry.RenderMode = BoardSolidRenderMode.Translucent;
            cubeEl.SolidGeometry.FillOpacity = 0.58;
            cubeEl.SolidGeometry.BaseColorHex = "#3B82F6";
            cubeEl.SolidGeometry.FaceColors.Add(new BoardSolidFaceColor(0, "#EF4444"));
            cubeEl.SolidGeometry.FaceColors.Add(new BoardSolidFaceColor(5, "#EF4444"));
            cubeEl.SolidGeometry.UnfoldProgress = 0.0;
            cubeEl.SolidGeometry.CubeNetPattern = BoardCubeNetPattern.Stairs222;
            cubeEl.SolidGeometry.ShowThreeViews = true;
            cubeEl.SolidGeometry.ShowVertexLabels = true;
            cubeEl.SolidGeometry.SectionEnabled = true;
            cubeEl.SolidGeometry.SectionMode = BoardSolidSectionMode.Arbitrary;
            cubeEl.SolidGeometry.SectionAnchors.Add(new BoardSolidEdgeAnchor(0, 0.5));
            cubeEl.SolidGeometry.SectionAnchors.Add(new BoardSolidEdgeAnchor(1, 0.5));
            cubeEl.SolidGeometry.SectionAnchors.Add(new BoardSolidEdgeAnchor(10, 0.5));
            cubeEl.SolidGeometry.SectionNormalOffset = 0.12;
            cubeEl.SolidGeometry.SectionSplitGap = 0.35;
            schema26Doc.Pages[0].Elements.Add(cubeEl);

            string s26Path = NewTemporaryPath();
            try
            {
                var store = new BoardDocumentStore();
                store.Save(s26Path, schema26Doc);
                using (BoardDocument reopened = store.Open(s26Path))
                {
                    BoardElement restored = reopened.Pages[0].Elements[0];
                    BoardSolidGeometry g = restored.SolidGeometry;
                    Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                        restored.Width == 520 && restored.Height == 440 &&
                        g.RenderMode == BoardSolidRenderMode.Translucent &&
                        Math.Abs(g.FillOpacity - 0.58) < 1e-6 &&
                        g.BaseColorHex == "#3B82F6" &&
                        g.FaceColors.Count == 2 &&
                        g.CubeNetPattern == BoardCubeNetPattern.Stairs222 &&
                        g.ShowThreeViews && g.ShowVertexLabels &&
                        g.SectionMode == BoardSolidSectionMode.Arbitrary &&
                        g.SectionAnchors.Count == 3 &&
                        Math.Abs(g.SectionNormalOffset - 0.12) < 1e-6 &&
                        Math.Abs(g.SectionSplitGap - 0.35) < 1e-6,
                        "Schema 26 solid geometry extensions did not round-trip.");
                }
            }
            finally
            {
                if (File.Exists(s26Path)) File.Delete(s26Path);
            }

            // Schema 25 legacy solid geometry migration preserves horizontal section & switches to Solid render mode
            BoardDocument schema25Doc = BoardDocument.CreateNew("schema 25 solid migration");
            schema25Doc.SchemaVersion = 25;
            BoardElement legacySolid = BoardElement.CreateSolidGeometry(20, 20);
            legacySolid.SolidGeometry.SectionEnabled = true;
            legacySolid.SolidGeometry.SectionPosition = 0.42;
            schema25Doc.Pages[0].Elements.Add(legacySolid);
            schema25Doc.Validate();
            Assert(schema25Doc.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                legacySolid.SolidGeometry.RenderMode == BoardSolidRenderMode.Solid &&
                legacySolid.SolidGeometry.SectionMode == BoardSolidSectionMode.Horizontal &&
                Math.Abs(legacySolid.SolidGeometry.SectionPosition - 0.42) < 1e-6,
                "Schema 25 solid geometry migration did not preserve legacy settings.");

            // Reject below-minimum solid geometry dimensions
            BoardDocument tinyDoc = BoardDocument.CreateNew("tiny solid geometry");
            BoardElement tinySolid = BoardElement.CreateSolidGeometry(0, 0);
            tinySolid.Width = 120;
            tinyDoc.Pages[0].Elements.Add(tinySolid);
            AssertThrows<InvalidOperationException>(tinyDoc.Validate,
                "Undersized solid geometry element was accepted.");
        }
    }
}
