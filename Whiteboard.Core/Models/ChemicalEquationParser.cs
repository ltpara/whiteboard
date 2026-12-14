using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Whiteboard.Core.Models
{
    public sealed class ChemicalEquationSegment
    {
        public ChemicalEquationSegment(string text, BoardTextScript script)
        {
            Text = text;
            Script = script;
        }

        public string Text { get; }
        public BoardTextScript Script { get; }
    }

    public sealed class ChemicalEquationExpression
    {
        internal ChemicalEquationExpression(List<ChemicalEquationSegment> segments)
        {
            Segments = segments;
            Text = string.Concat(segments.Select(segment => segment.Text));
            UnicodePreview = string.Concat(segments.Select(segment =>
                segment.Script == BoardTextScript.Subscript ? ToSubscriptDigits(segment.Text) :
                segment.Script == BoardTextScript.Superscript ? ToSuperscriptCharge(segment.Text) : segment.Text));
        }

        public string Text { get; }
        public string UnicodePreview { get; }
        public IReadOnlyList<ChemicalEquationSegment> Segments { get; }

        private static string ToSubscriptDigits(string value)
        {
            const string digits = "₀₁₂₃₄₅₆₇₈₉";
            var result = new StringBuilder(value.Length);
            foreach (char character in value)
                result.Append(character >= '0' && character <= '9' ? digits[character - '0'] : character);
            return result.ToString();
        }

        private static string ToSuperscriptCharge(string value)
        {
            const string digits = "⁰¹²³⁴⁵⁶⁷⁸⁹";
            var result = new StringBuilder(value.Length);
            foreach (char character in value)
                result.Append(character >= '0' && character <= '9' ? digits[character - '0'] :
                    character == '+' ? '⁺' : character == '-' ? '⁻' : character);
            return result.ToString();
        }
    }

    public static class ChemicalEquationParser
    {
        public const int MaximumLength = 512;
        private static readonly HashSet<string> ElementSymbols = new HashSet<string>(StringComparer.Ordinal)
        {
            "H", "He", "Li", "Be", "B", "C", "N", "O", "F", "Ne", "Na", "Mg", "Al", "Si",
            "P", "S", "Cl", "Ar", "K", "Ca", "Sc", "Ti", "V", "Cr", "Mn", "Fe", "Co", "Ni",
            "Cu", "Zn", "Ga", "Ge", "As", "Se", "Br", "Kr", "Rb", "Sr", "Y", "Zr", "Nb",
            "Mo", "Tc", "Ru", "Rh", "Pd", "Ag", "Cd", "In", "Sn", "Sb", "Te", "I", "Xe",
            "Cs", "Ba", "La", "Ce", "Pr", "Nd", "Pm", "Sm", "Eu", "Gd", "Tb", "Dy", "Ho",
            "Er", "Tm", "Yb", "Lu", "Hf", "Ta", "W", "Re", "Os", "Ir", "Pt", "Au", "Hg",
            "Tl", "Pb", "Bi", "Po", "At", "Rn", "Fr", "Ra", "Ac", "Th", "Pa", "U", "Np",
            "Pu", "Am", "Cm", "Bk", "Cf", "Es", "Fm", "Md", "No", "Lr", "Rf", "Db", "Sg",
            "Bh", "Hs", "Mt", "Ds", "Rg", "Cn", "Nh", "Fl", "Mc", "Lv", "Ts", "Og"
        };

        public static ChemicalEquationExpression Parse(string value)
        {
            string text = (value ?? string.Empty).Trim();
            if (text.Length == 0) throw new FormatException("请输入化学方程式。");
            if (text.Length > MaximumLength) throw new FormatException("化学方程式不能超过 512 个字符。");
            if (text.Any(char.IsControl)) throw new FormatException("化学方程式不能包含换行或控制字符。");

            int arrowIndex;
            int arrowLength;
            string arrow;
            FindArrow(text, out arrowIndex, out arrowLength, out arrow);
            string left = text.Substring(0, arrowIndex);
            string right = text.Substring(arrowIndex + arrowLength);
            var segments = new List<ChemicalEquationSegment>();
            ParseSide(left, segments);
            Add(segments, " " + arrow + " ", BoardTextScript.Normal);
            ParseSide(right, segments);
            return new ChemicalEquationExpression(segments);
        }

        private static void FindArrow(string text, out int arrowIndex, out int arrowLength, out string arrow)
        {
            arrowIndex = -1;
            arrowLength = 0;
            arrow = null;
            for (int index = 0; index < text.Length; index++)
            {
                string candidate = null;
                int length = 1;
                if (text[index] == '<' && index + 2 < text.Length &&
                    (text.Substring(index, 3) == "<->" || text.Substring(index, 3) == "<=>"))
                {
                    candidate = "⇌";
                    length = 3;
                }
                else if (text[index] == '-' && index + 1 < text.Length && text[index + 1] == '>')
                {
                    candidate = "→";
                    length = 2;
                }
                else if (text[index] == '→' || text[index] == '⇌' || text[index] == '↔')
                {
                    candidate = text[index] == '↔' ? "⇌" : text[index].ToString();
                }
                else if (text[index] == '=')
                {
                    candidate = "→";
                }

                if (candidate == null) continue;
                if (arrowIndex >= 0) throw new FormatException("化学方程式只能包含一个反应箭头。");
                arrowIndex = index;
                arrowLength = length;
                arrow = candidate;
                index += length - 1;
            }

            if (arrowIndex < 0) throw new FormatException("请使用 →、⇌、-> 或 = 分隔反应物和生成物。");
        }

        private static void ParseSide(string side, List<ChemicalEquationSegment> segments)
        {
            var terms = new List<string>();
            int start = 0;
            for (int index = 0; index < side.Length; index++)
            {
                if (side[index] != '+' || IsChargePlus(side, index)) continue;
                terms.Add(side.Substring(start, index - start));
                start = index + 1;
            }
            terms.Add(side.Substring(start));
            if (terms.Count == 0 || terms.Any(term => string.IsNullOrWhiteSpace(term)))
                throw new FormatException("反应箭头两侧都需要填写化学式，多个物质用 + 分隔。");

            for (int index = 0; index < terms.Count; index++)
            {
                if (index > 0) Add(segments, " + ", BoardTextScript.Normal);
                ParseFormula(terms[index], segments);
            }
        }

        private static void ParseFormula(string source, List<ChemicalEquationSegment> segments)
        {
            string formula = string.Concat(source.Where(character => !char.IsWhiteSpace(character)));
            string state = null;
            foreach (string candidate in new[] { "(aq)", "(s)", "(l)", "(g)" })
            {
                if (!formula.EndsWith(candidate, StringComparison.OrdinalIgnoreCase)) continue;
                state = candidate.ToLowerInvariant();
                formula = formula.Substring(0, formula.Length - candidate.Length);
                break;
            }

            string charge = ReadCharge(ref formula);
            int position = 0;
            int coefficientStart = position;
            while (position < formula.Length && IsDigit(formula[position])) position++;
            if (position > coefficientStart)
            {
                ValidateCount(formula.Substring(coefficientStart, position - coefficientStart), "化学计量数");
                Add(segments, formula.Substring(coefficientStart, position - coefficientStart), BoardTextScript.Normal);
            }
            if (position >= formula.Length) throw new FormatException("化学计量数后需要化学式。");

            int atomCount = ParseSequence(formula, ref position, false, 0, segments);
            if (position != formula.Length || atomCount == 0)
                throw new FormatException("化学式格式无效，请检查元素符号、括号和下标。");
            if (charge != null) Add(segments, charge, BoardTextScript.Superscript);
            if (state != null) Add(segments, state, BoardTextScript.Normal);
        }

        private static string ReadCharge(ref string formula)
        {
            int marker = formula.LastIndexOf('^');
            if (marker < 0) return null;
            if (marker == 0 || formula.Substring(0, marker).IndexOf('^') >= 0)
                throw new FormatException("离子电荷需放在元素组成末尾，格式如 ^2+ 或 ^-。");
            string charge = formula.Substring(marker + 1);
            if (charge.Length == 0 || (charge[charge.Length - 1] != '+' && charge[charge.Length - 1] != '-') ||
                charge.Take(charge.Length - 1).Any(character => !IsDigit(character)))
                throw new FormatException("离子电荷格式无效，请使用 ^+、^-、^2+ 等形式。");
            if (charge.Length > 1)
                ValidateCount(charge.Substring(0, charge.Length - 1), "电荷数");
            formula = formula.Substring(0, marker);
            return charge;
        }

        private static bool IsChargePlus(string side, int index)
        {
            int cursor = index - 1;
            while (cursor >= 0 && IsDigit(side[cursor])) cursor--;
            return cursor >= 0 && side[cursor] == '^';
        }

        private static int ParseSequence(string formula, ref int position, bool grouped, int depth,
            List<ChemicalEquationSegment> segments)
        {
            if (depth > 16) throw new FormatException("化学式括号嵌套不能超过 16 层。");
            int itemCount = 0;
            while (position < formula.Length)
            {
                char current = formula[position];
                if (current == ')')
                {
                    if (!grouped) throw new FormatException("化学式包含多余的右括号。");
                    return itemCount;
                }

                if (current == '(')
                {
                    position++;
                    Add(segments, "(", BoardTextScript.Normal);
                    int groupItems = ParseSequence(formula, ref position, true, depth + 1, segments);
                    if (position >= formula.Length || formula[position] != ')' || groupItems == 0)
                        throw new FormatException("化学式括号没有配对或内容为空。");
                    position++;
                    Add(segments, ")", BoardTextScript.Normal);
                    AddCount(formula, ref position, segments);
                    itemCount++;
                    continue;
                }

                if (current < 'A' || current > 'Z')
                    throw new FormatException("化学式中“" + current + "”之后需要大写元素符号。");
                int symbolStart = position++;
                if (position < formula.Length && formula[position] >= 'a' && formula[position] <= 'z')
                    position++;
                string symbol = formula.Substring(symbolStart, position - symbolStart);
                if (!ElementSymbols.Contains(symbol))
                    throw new FormatException("元素符号“" + symbol + "”不在当前元素周期表中。");
                Add(segments, symbol, BoardTextScript.Normal);
                AddCount(formula, ref position, segments);
                itemCount++;
            }
            return itemCount;
        }

        private static void AddCount(string formula, ref int position, List<ChemicalEquationSegment> segments)
        {
            int start = position;
            while (position < formula.Length && IsDigit(formula[position])) position++;
            if (position == start) return;
            ValidateCount(formula.Substring(start, position - start), "下标");
            Add(segments, formula.Substring(start, position - start), BoardTextScript.Subscript);
        }

        private static void ValidateCount(string value, string label)
        {
            if (value.Length > 6 || value[0] == '0' || value.Any(character => !IsDigit(character)))
                throw new FormatException(label + "必须是 1 至 999999 的正整数。");
        }

        private static bool IsDigit(char character) => character >= '0' && character <= '9';

        private static void Add(List<ChemicalEquationSegment> segments, string text, BoardTextScript script)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (segments.Count > 0 && segments[segments.Count - 1].Script == script)
            {
                ChemicalEquationSegment previous = segments[segments.Count - 1];
                segments[segments.Count - 1] = new ChemicalEquationSegment(previous.Text + text, script);
                return;
            }
            segments.Add(new ChemicalEquationSegment(text, script));
        }
    }
}
