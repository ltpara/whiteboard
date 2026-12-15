using System;
using System.IO;
using System.Linq;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static void FormulaStructuresValidateAndRoundTrip()
        {
            const string markup = @"\frac{x_{i}^{2}}{\sqrt{y+1}} + \pi";
            BoardFormulaSequence root = (BoardFormulaSequence)BoardFormula.Parse(markup);
            BoardFormulaFraction fraction = root.Items[0] as BoardFormulaFraction;
            Assert(fraction != null, "Fraction command was not parsed as a structure.");
            var numerator = fraction.Numerator as BoardFormulaSequence;
            var combined = numerator?.Items.SingleOrDefault() as BoardFormulaScript;
            Assert(combined?.Base is BoardFormulaText && ((BoardFormulaText)combined.Base).Text == "x" &&
                combined.Subscript is BoardFormulaSequence && combined.Superscript is BoardFormulaSequence,
                "Combined subscript and superscript were not preserved as one scripted base.");
            var denominator = fraction.Denominator as BoardFormulaSequence;
            Assert(denominator?.Items[0] is BoardFormulaRadical,
                "Square root was not parsed as a structural node.");
            Assert(root.Items.OfType<BoardFormulaText>().Any(item => item.Text.Contains("π")),
                "Supported Greek symbol was not parsed.");

            const string matrixMarkup = @"\matrix{a&b\\c&d}";
            BoardFormulaMatrix matrix = ((BoardFormulaSequence)BoardFormula.Parse(matrixMarkup)).Items[0] as BoardFormulaMatrix;
            Assert(matrix != null && matrix.Rows.Count == 2 && matrix.Rows.All(row => row.Count == 2) &&
                ((BoardFormulaSequence)matrix.Rows[1][1]).Items.OfType<BoardFormulaText>().Single().Text == "d",
                "Formula matrix rows and cells were not parsed structurally.");

            string path = NewTemporaryPath();
            try
            {
                var document = BoardDocument.CreateNew("公式结构");
                BoardElement formula = BoardElement.CreateFormula(markup, 42, 65, 32);
                formula.Width = 310;
                formula.Height = 98;
                document.Pages[0].Elements.Add(formula);
                document.Pages[0].Elements.Add(BoardElement.CreateFormula(matrixMarkup, 380, 65, 32));
                document.Validate();
                var store = new BoardDocumentStore();
                store.Save(path, document);
                BoardDocument reopened = store.Open(path);
                BoardElement persisted = reopened.Pages[0].Elements.Single(element => element.Content == markup);
                BoardElement persistedMatrix = reopened.Pages[0].Elements.Single(element => element.Content == matrixMarkup);
                Assert(persisted.Type == BoardElementType.Formula && persisted.Content == markup &&
                    persisted.FontSize == 32 && persisted.Width == 310 && persisted.Height == 98 &&
                    ((BoardFormulaSequence)BoardFormula.Parse(persistedMatrix.Content)).Items[0] is BoardFormulaMatrix,
                    "Formula markup, matrix structure or object geometry did not survive save and reopen.");
                reopened.Dispose();
            }
            finally { if (File.Exists(path)) File.Delete(path); }

            foreach (string invalid in new[] { @"\frac{a}", @"\frac{a}{b", "x_", "x^", "_i", "x_{i}_{j}", @"\unknown{x}", "{x", "x}",
                @"\matrix{a&b\\c}", @"\matrix{a&&b}" })
            {
                bool rejected = false;
                try { BoardFormula.Parse(invalid); }
                catch (FormatException) { rejected = true; }
                Assert(rejected, "Invalid formula syntax was accepted: " + invalid);
            }

            var priorSchema = BoardDocument.CreateNew("schema 17");
            priorSchema.SchemaVersion = 17;
            priorSchema.Validate();
            Assert(priorSchema.SchemaVersion == BoardDocument.CurrentSchemaVersion,
                "A schema 17 document did not upgrade to the current schema.");

            var invalidDocument = BoardDocument.CreateNew();
            invalidDocument.Pages[0].Elements.Add(new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"), Type = BoardElementType.Formula,
                Content = @"\frac{a}", Left = 0, Top = 0, Width = 100, Height = 50,
                TextColor = "#FF202733", FillColor = "#00FFFFFF", Opacity = 1
            });
            bool documentRejected = false;
            try { invalidDocument.Validate(); }
            catch (InvalidOperationException) { documentRejected = true; }
            Assert(documentRejected, "Document validation accepted malformed persisted formula data.");
        }
    }
}
