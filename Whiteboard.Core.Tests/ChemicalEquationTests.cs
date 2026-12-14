using System;
using System.Linq;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static void ChemicalEquationsParseAndFormatSubscripts()
        {
            ChemicalEquationExpression water = ChemicalEquationParser.Parse("2H2 + O2 -> 2H2O");
            Assert(water.Text == "2H2 + O2 → 2H2O" && water.UnicodePreview == "2H₂ + O₂ → 2H₂O" &&
                water.Segments.Any(segment => segment.Text == "2H" && segment.Script == BoardTextScript.Normal) &&
                water.Segments.Any(segment => segment.Text == "2" && segment.Script == BoardTextScript.Subscript),
                "Chemical equation coefficients, arrows, or editable subscript runs were formatted incorrectly.");

            ChemicalEquationExpression grouped = ChemicalEquationParser.Parse("Ca(OH)2 + 2HCl = CaCl2 + 2H2O");
            Assert(grouped.Text == "Ca(OH)2 + 2HCl → CaCl2 + 2H2O" &&
                grouped.Segments.Any(segment => segment.Text == "Ca(OH)" && segment.Script == BoardTextScript.Normal) &&
                grouped.UnicodePreview.Contains("(OH)₂"),
                "Parenthesized chemical groups or equals-arrow normalization failed. text=" + grouped.Text +
                ", preview=" + grouped.UnicodePreview + ", runs=" +
                string.Join("|", grouped.Segments.Select(segment => segment.Text + ":" + segment.Script)));

            ChemicalEquationExpression equilibrium = ChemicalEquationParser.Parse("N2 + 3H2 ⇌ 2NH3");
            Assert(equilibrium.Text.Contains("⇌") && equilibrium.UnicodePreview == "N₂ + 3H₂ ⇌ 2NH₃",
                "A reversible chemical equation lost its arrow or molecular subscripts.");

            ChemicalEquationExpression ionic = ChemicalEquationParser.Parse("H^+ + OH^- → H2O(l)");
            Assert(ionic.Text == "H+ + OH- → H2O(l)" && ionic.UnicodePreview == "H⁺ + OH⁻ → H₂O(l)" &&
                ionic.Segments.Any(segment => segment.Text == "+" && segment.Script == BoardTextScript.Superscript) &&
                ionic.Segments.Any(segment => segment.Text == "O(l)" && segment.Script == BoardTextScript.Normal),
                "Ionic charges or a phase label did not preserve their upper-script formatting. text=" + ionic.Text +
                ", preview=" + ionic.UnicodePreview + ", runs=" +
                string.Join("|", ionic.Segments.Select(segment => segment.Text + ":" + segment.Script)));

            AssertThrows<FormatException>(() => ChemicalEquationParser.Parse("Xx2 + H2 -> H2Xx"),
                "An unknown element symbol was accepted in a chemical equation.");
            AssertThrows<FormatException>(() => ChemicalEquationParser.Parse("Ca(OH2 + HCl -> CaCl2"),
                "An unmatched chemical group parenthesis was accepted.");
            AssertThrows<FormatException>(() => ChemicalEquationParser.Parse("H2 + -> H2O"),
                "An empty chemical equation term was accepted.");
            AssertThrows<FormatException>(() => ChemicalEquationParser.Parse("H2 + O2 -> H2O -> H2O2"),
                "More than one chemical equation arrow was accepted.");
            AssertThrows<FormatException>(() => ChemicalEquationParser.Parse("H2 + O2"),
                "A chemical expression without a reaction arrow was accepted.");
        }
    }
}
