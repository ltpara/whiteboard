using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Whiteboard.Core.Models
{
    /// <summary>A parsed, non-executable formula expression used by the whiteboard renderer.</summary>
    public abstract class BoardFormulaNode { }

    public sealed class BoardFormulaSequence : BoardFormulaNode
    {
        public IList<BoardFormulaNode> Items { get; } = new List<BoardFormulaNode>();
    }

    public sealed class BoardFormulaText : BoardFormulaNode
    {
        public BoardFormulaText(string text) { Text = text ?? string.Empty; }
        public string Text { get; }
    }

    public sealed class BoardFormulaFraction : BoardFormulaNode
    {
        public BoardFormulaFraction(BoardFormulaNode numerator, BoardFormulaNode denominator)
        { Numerator = numerator; Denominator = denominator; }
        public BoardFormulaNode Numerator { get; }
        public BoardFormulaNode Denominator { get; }
    }

    public sealed class BoardFormulaRadical : BoardFormulaNode
    {
        public BoardFormulaRadical(BoardFormulaNode radicand) { Radicand = radicand; }
        public BoardFormulaNode Radicand { get; }
    }

    public sealed class BoardFormulaScript : BoardFormulaNode
    {
        public BoardFormulaScript(BoardFormulaNode basis, BoardFormulaNode subscript, BoardFormulaNode superscript)
        { Base = basis; Subscript = subscript; Superscript = superscript; }
        public BoardFormulaNode Base { get; }
        public BoardFormulaNode Subscript { get; }
        public BoardFormulaNode Superscript { get; }
    }

    public sealed class BoardFormulaMatrix : BoardFormulaNode
    {
        public BoardFormulaMatrix(IEnumerable<IEnumerable<BoardFormulaNode>> rows)
        {
            Rows = rows.Select(row => (IList<BoardFormulaNode>)row.ToList()).ToList();
        }

        public IList<IList<BoardFormulaNode>> Rows { get; }
    }

    /// <summary>
    /// A deliberately small LaTeX-like grammar. It supports plain Unicode text,
    /// fractions, square roots, grouped expressions and combined scripts.
    /// It never evaluates input or loads external markup.
    /// </summary>
    public static class BoardFormula
    {
        public const int MaximumMarkupLength = 4096;
        private const int MaximumNestingDepth = 32;
        private const int MaximumNodes = 2048;

        private static readonly IDictionary<string, string> Symbols = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "pi", "π" }, { "theta", "θ" }, { "alpha", "α" }, { "beta", "β" },
            { "gamma", "γ" }, { "Delta", "Δ" }, { "lambda", "λ" }, { "mu", "μ" },
            { "sigma", "σ" }, { "omega", "ω" }, { "infty", "∞" }, { "times", "×" },
            { "cdot", "·" }, { "pm", "±" }, { "le", "≤" }, { "ge", "≥" },
            { "neq", "≠" }, { "approx", "≈" }, { "rightarrow", "→" }
        };

        public static BoardFormulaNode Parse(string markup)
        {
            if (string.IsNullOrWhiteSpace(markup)) throw new FormatException("请输入公式内容。");
            if (markup.Length > MaximumMarkupLength)
                throw new FormatException("公式内容不能超过 " + MaximumMarkupLength + " 个字符。");
            foreach (char character in markup)
                if (char.IsControl(character) && character != '\t')
                    throw new FormatException("公式中不能包含换行或控制字符。");

            var parser = new Parser(markup);
            BoardFormulaSequence result = parser.ReadSequence(false, 0);
            if (!parser.AtEnd) throw parser.Error("公式包含无法识别的内容");
            if (result.Items.Count == 0) throw new FormatException("请输入公式内容。");
            return result;
        }

        private sealed class Parser
        {
            private readonly string _source;
            private int _position;
            private int _nodes;

            public Parser(string source) { _source = source; }
            public bool AtEnd => _position >= _source.Length;

            public BoardFormulaSequence ReadSequence(bool grouped, int depth, bool stopAtMatrixDelimiter = false)
            {
                CheckDepth(depth);
                var sequence = new BoardFormulaSequence();
                var text = new StringBuilder();
                while (!AtEnd)
                {
                    char current = _source[_position];
                    if (current == '}')
                    {
                        if (!grouped) throw Error("多余的右花括号");
                        break;
                    }
                    if (stopAtMatrixDelimiter && (current == '&' ||
                        current == '\\' && _position + 1 < _source.Length && _source[_position + 1] == '\\'))
                        break;
                    if (current == '^' || current == '_')
                    {
                        BoardFormulaNode basis;
                        if (text.Length > 0)
                        {
                            char lastCharacter = text[text.Length - 1];
                            text.Length--;
                            Flush(text, sequence);
                            basis = new BoardFormulaText(lastCharacter.ToString());
                        }
                        else if (sequence.Items.Count > 0)
                        {
                            int last = sequence.Items.Count - 1;
                            basis = sequence.Items[last];
                            sequence.Items.RemoveAt(last);
                        }
                        else throw Error("上标或下标前缺少基式");
                        sequence.Items.Add(ReadScripts(basis, depth + 1));
                        CountNode();
                    }
                    else if (current == '{' || current == '\\')
                    {
                        Flush(text, sequence);
                        BoardFormulaNode atom = current == '{' ? ReadGroup(depth + 1) : ReadCommand(depth + 1);
                        sequence.Items.Add(ReadScripts(atom, depth + 1));
                        CountNode();
                    }
                    else
                    {
                        text.Append(current);
                        _position++;
                    }
                }
                Flush(text, sequence);
                return sequence;
            }

            private BoardFormulaNode ReadGroup(int depth)
            {
                CheckDepth(depth);
                Expect('{');
                BoardFormulaSequence group = ReadSequence(true, depth + 1);
                Expect('}');
                if (group.Items.Count == 0) throw Error("花括号中的公式不能为空");
                return group;
            }

            private BoardFormulaNode ReadCommand(int depth)
            {
                CheckDepth(depth);
                Expect('\\');
                if (AtEnd) throw Error("公式末尾的反斜杠不完整");
                if (_source[_position] == '{' || _source[_position] == '}' ||
                    _source[_position] == '_' || _source[_position] == '^' || _source[_position] == '\\')
                {
                    string escaped = _source[_position++].ToString();
                    CountNode();
                    return new BoardFormulaText(escaped);
                }

                int start = _position;
                while (!AtEnd && char.IsLetter(_source[_position])) _position++;
                if (start == _position) throw Error("反斜杠后需要公式命令");
                string command = _source.Substring(start, _position - start);
                if (command == "frac")
                {
                    BoardFormulaNode numerator = ReadRequiredGroup(depth + 1, "分子");
                    BoardFormulaNode denominator = ReadRequiredGroup(depth + 1, "分母");
                    CountNode();
                    return new BoardFormulaFraction(numerator, denominator);
                }
                if (command == "sqrt")
                {
                    BoardFormulaNode radicand = ReadRequiredGroup(depth + 1, "根号内表达式");
                    CountNode();
                    return new BoardFormulaRadical(radicand);
                }
                if (command == "matrix")
                {
                    BoardFormulaMatrix matrix = ReadMatrix(depth + 1);
                    CountNode();
                    return matrix;
                }
                string symbol;
                if (Symbols.TryGetValue(command, out symbol))
                {
                    CountNode();
                    return new BoardFormulaText(symbol);
                }
                throw Error("不支持公式命令 \\" + command + "");
            }

            private BoardFormulaMatrix ReadMatrix(int depth)
            {
                CheckDepth(depth);
                SkipSpaces();
                Expect('{');
                var rows = new List<IEnumerable<BoardFormulaNode>>();
                var row = new List<BoardFormulaNode>();
                while (true)
                {
                    BoardFormulaSequence cell = ReadSequence(true, depth + 1, true);
                    if (cell.Items.Count == 0) throw Error("矩阵单元格不能为空");
                    row.Add(cell);
                    if (AtEnd) throw Error("矩阵缺少右花括号");
                    if (_source[_position] == '&')
                    {
                        _position++;
                        continue;
                    }
                    if (_source[_position] == '\\' && _position + 1 < _source.Length && _source[_position + 1] == '\\')
                    {
                        _position += 2;
                        rows.Add(row);
                        row = new List<BoardFormulaNode>();
                        continue;
                    }
                    if (_source[_position] == '}')
                    {
                        _position++;
                        rows.Add(row);
                        break;
                    }
                    throw Error("矩阵单元格需要用 & 分隔，矩阵行需要用双反斜杠分隔");
                }

                int columns = rows[0].Count();
                if (rows.Count > 8 || columns == 0 || columns > 8 || rows.Any(matrixRow => matrixRow.Count() != columns))
                    throw Error("矩阵需要 1 到 8 行、1 到 8 列，且每行列数一致");
                return new BoardFormulaMatrix(rows);
            }

            private BoardFormulaNode ReadRequiredGroup(int depth, string label)
            {
                SkipSpaces();
                if (AtEnd || _source[_position] != '{') throw Error(label + "需要用花括号括起");
                return ReadGroup(depth + 1);
            }

            private BoardFormulaNode ReadScripts(BoardFormulaNode basis, int depth)
            {
                BoardFormulaNode subscript = null;
                BoardFormulaNode superscript = null;
                while (!AtEnd && (_source[_position] == '_' || _source[_position] == '^'))
                {
                    char kind = _source[_position++];
                    BoardFormulaNode target = kind == '_' ? subscript : superscript;
                    if (target != null) throw Error(kind == '_' ? "同一基式不能重复添加下标" : "同一基式不能重复添加上标");
                    target = ReadScriptArgument(depth + 1);
                    if (kind == '_') subscript = target; else superscript = target;
                }
                if (subscript == null && superscript == null) return basis;
                CountNode();
                return new BoardFormulaScript(basis, subscript, superscript);
            }

            private BoardFormulaNode ReadScriptArgument(int depth)
            {
                CheckDepth(depth);
                if (AtEnd || _source[_position] == '}' || _source[_position] == '_' || _source[_position] == '^')
                    throw Error("上标或下标缺少内容");
                BoardFormulaNode value;
                if (_source[_position] == '{') value = ReadGroup(depth + 1);
                else if (_source[_position] == '\\') value = ReadCommand(depth + 1);
                else value = new BoardFormulaText(_source[_position++].ToString());
                CountNode();
                return value;
            }

            private void Flush(StringBuilder text, BoardFormulaSequence sequence)
            {
                if (text.Length == 0) return;
                sequence.Items.Add(new BoardFormulaText(text.ToString()));
                text.Clear();
                CountNode();
            }

            private void SkipSpaces()
            {
                while (!AtEnd && char.IsWhiteSpace(_source[_position])) _position++;
            }

            private void Expect(char value)
            {
                if (AtEnd || _source[_position] != value) throw Error("缺少“" + value + "”");
                _position++;
            }

            private void CheckDepth(int depth)
            {
                if (depth > MaximumNestingDepth) throw Error("公式嵌套层级过多");
            }

            private void CountNode()
            {
                if (++_nodes > MaximumNodes) throw Error("公式结构过于复杂");
            }

            public FormatException Error(string message)
            {
                return new FormatException(message + "（位置 " + (_position + 1) + "）");
            }
        }
    }
}
