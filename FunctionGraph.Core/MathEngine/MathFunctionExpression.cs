using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace FunctionGraph.Core.MathEngine
{
    /// <summary>
    /// Safe recursive-descent math expression parser and evaluator supporting implicit multiplication
    /// (e.g. 2x, ax^2, 2sin(x), Asin(wx+p)+k), pi/e constants, and arbitrary named parameters.
    /// </summary>
    public sealed class MathFunctionExpression
    {
        public const int MaximumLength = 512;
        private const int MaximumDepth = 48;
        private const int MaximumNodes = 1024;

        private static readonly Regex PrefixRegex = new Regex(
            @"^\s*(?:[yY]|[fFgGhH]\s*\(\s*[xX]\s*\))\s*=\s*",
            RegexOptions.Compiled);

        private readonly Node _root;
        private readonly string[] _parametersUsed;
        private readonly string[] _functionsUsed;

        private MathFunctionExpression(Node root, IEnumerable<string> parametersUsed, IEnumerable<string> functionsUsed,
            bool usesVariableX, string canonicalSource)
        {
            _root = root;
            _parametersUsed = parametersUsed.ToArray();
            _functionsUsed = functionsUsed.ToArray();
            UsesVariableX = usesVariableX;
            CanonicalSource = canonicalSource;
        }

        public string CanonicalSource { get; }
        public IReadOnlyList<string> ParametersUsed => _parametersUsed;
        public IReadOnlyList<string> FunctionsUsed => _functionsUsed;
        public bool UsesVariableX { get; }

        public static string CleanSource(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            string s = input.Trim();
            s = s.Replace('（', '(').Replace('）', ')')
                 .Replace('＋', '+').Replace('－', '-').Replace('−', '-').Replace('–', '-').Replace('—', '-')
                 .Replace('×', '*').Replace('·', '*').Replace('•', '*').Replace('÷', '/')
                 .Replace('＝', '=').Replace('．', '.')
                 .Replace("²", "^2").Replace("³", "^3")
                 .Replace("π", "pi").Replace("Π", "pi")
                 .Replace("ω", "w").Replace("Ω", "w")
                 .Replace("φ", "p").Replace("ϕ", "p").Replace("Φ", "p");
            s = PrefixRegex.Replace(s, string.Empty).Trim();
            // Convert classroom absolute-value bars |expr| into abs(expr)
            if (s.IndexOf('|') >= 0)
                s = ConvertPipeAbsoluteValue(s);
            // Handle "sin x" / "2sin 2x" / "2sin -x" / "lg x" without parentheses by wrapping simple monomial arguments
            s = Regex.Replace(s, @"(?<![A-Za-z])(sin|cos|tan|lg|ln|log)\s+([+-]?\s*(?:\d+(?:\.\d+)?|[A-Za-z])?\s*\*?\s*x(?:\^\d+)?)\b", "$1($2)", RegexOptions.IgnoreCase);
            return s;
        }

        private static string ConvertPipeAbsoluteValue(string input)
        {
            var sb = new System.Text.StringBuilder(input.Length + 8);
            int openBars = 0;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c != '|')
                {
                    sb.Append(c);
                    continue;
                }

                // Look at previous non-whitespace character to decide whether this '|' opens or closes abs(...)
                char prev = '\0';
                for (int j = sb.Length - 1; j >= 0; j--)
                {
                    if (!char.IsWhiteSpace(sb[j]))
                    {
                        prev = sb[j];
                        break;
                    }
                }

                bool opensNew = openBars == 0 ||
                                prev == '\0' || prev == '(' || prev == '+' || prev == '-' ||
                                prev == '*' || prev == '/' || prev == '^' || prev == '=';
                if (opensNew)
                {
                    sb.Append("abs(");
                    openBars++;
                }
                else
                {
                    sb.Append(')');
                    openBars--;
                }
            }
            return sb.ToString();
        }

        internal static double SafePow(double baseVal, double exp)
        {
            if (baseVal < 0 && !double.IsNaN(exp) && !double.IsInfinity(exp))
            {
                double nearestInt = Math.Round(exp);
                if (Math.Abs(exp - nearestInt) < 1e-9)
                    return Math.Pow(baseVal, nearestInt);

                // Support real odd-denominator rational powers like x^(1/3), x^(2/3), x^(1/5) on x < 0
                int[] oddDenoms = { 3, 5, 7, 9 };
                for (int i = 0; i < oddDenoms.Length; i++)
                {
                    int q = oddDenoms[i];
                    double scaled = exp * q;
                    double pRounded = Math.Round(scaled);
                    if (Math.Abs(scaled - pRounded) < 1e-6)
                    {
                        long p = (long)pRounded;
                        double mag = Math.Pow(-baseVal, exp);
                        return (p & 1L) != 0 ? -mag : mag;
                    }
                }
            }
            return Math.Pow(baseVal, exp);
        }

        public static MathFunctionExpression Parse(string source)
        {
            string cleaned = CleanSource(source);
            if (string.IsNullOrWhiteSpace(cleaned))
                throw new FormatException("请输入函数表达式，例如 y = 2x + 1、y = x^2 - 2x 或 y = 2sin(x)。");
            if (cleaned.Length > MaximumLength)
                throw new FormatException("函数表达式过长。");

            var parser = new Parser(cleaned);
            Node root = parser.ParseExpression();
            parser.SkipWhitespace();
            if (!parser.AtEnd)
                throw parser.Error("表达式中存在无法识别的内容");
            return new MathFunctionExpression(root, parser.ParametersUsed, parser.FunctionsUsed,
                parser.UsesVariableX, cleaned);
        }

        public static bool TryParse(string source, out MathFunctionExpression expression)
        {
            expression = null;
            try
            {
                expression = Parse(source);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public double Evaluate(double x, IDictionary<string, double> parameters = null)
        {
            return _root.Evaluate(x, parameters);
        }

        internal bool TryGetPolynomialCoefficients(int maximumDegree, IDictionary<string, double> parameters,
            out double[] coefficients)
        {
            return TryBuildPolynomial(_root, maximumDegree, parameters, out coefficients);
        }

        private static bool TryBuildPolynomial(Node node, int maximumDegree, IDictionary<string, double> parameters,
            out double[] coefficients)
        {
            coefficients = new double[maximumDegree + 1];
            if (node is ConstantNode || node is ParameterNode)
            {
                coefficients[0] = node.Evaluate(0, parameters);
                return IsFinite(coefficients[0]);
            }
            if (node is VariableXNode)
            {
                if (maximumDegree < 1) return false;
                coefficients[1] = 1;
                return true;
            }
            if (node is UnaryNode unary)
            {
                if (!TryBuildPolynomial(unary.Operand, maximumDegree, parameters, out coefficients)) return false;
                if (unary.Operator == '-')
                    for (int i = 0; i < coefficients.Length; i++) coefficients[i] = -coefficients[i];
                return true;
            }
            if (!(node is BinaryNode binary) ||
                !TryBuildPolynomial(binary.Left, maximumDegree, parameters, out double[] left) ||
                !TryBuildPolynomial(binary.Right, maximumDegree, parameters, out double[] right)) return false;

            switch (binary.Operator)
            {
                case '+':
                case '-':
                    for (int i = 0; i < coefficients.Length; i++)
                        coefficients[i] = left[i] + (binary.Operator == '+' ? right[i] : -right[i]);
                    break;
                case '*':
                    return TryMultiplyPolynomials(left, right, maximumDegree, out coefficients);
                case '/':
                    // A denominator containing x retains its original domain, even if samples cancel it.
                    if (PolynomialDegree(right) != 0 || right[0] == 0) return false;
                    for (int i = 0; i < coefficients.Length; i++) coefficients[i] = left[i] / right[0];
                    break;
                case '^':
                    if (PolynomialDegree(right) != 0) return false;
                    if (PolynomialDegree(left) == 0)
                    {
                        coefficients[0] = SafePow(left[0], right[0]);
                        break;
                    }
                    double exponent = right[0];
                    if (exponent < 0 || exponent > maximumDegree || exponent != Math.Truncate(exponent)) return false;
                    coefficients[0] = 1;
                    for (int power = 0; power < (int)exponent; power++)
                    {
                        if (!TryMultiplyPolynomials(coefficients, left, maximumDegree, out double[] product)) return false;
                        coefficients = product;
                    }
                    break;
                default: return false;
            }
            return coefficients.All(IsFinite);
        }

        private static bool TryMultiplyPolynomials(double[] left, double[] right, int maximumDegree, out double[] product)
        {
            product = new double[maximumDegree + 1];
            int leftDegree = PolynomialDegree(left), rightDegree = PolynomialDegree(right);
            if (leftDegree + rightDegree > maximumDegree) return false;
            for (int i = 0; i <= leftDegree; i++)
                for (int j = 0; j <= rightDegree; j++) product[i + j] += left[i] * right[j];
            return product.All(IsFinite);
        }

        private static int PolynomialDegree(double[] coefficients)
        {
            for (int i = coefficients.Length - 1; i > 0; i--)
                if (coefficients[i] != 0) return i;
            return 0;
        }

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private abstract class Node
        {
            public abstract double Evaluate(double x, IDictionary<string, double> p);
        }

        private sealed class ConstantNode : Node
        {
            private readonly double _value;
            public ConstantNode(double value) => _value = value;
            public override double Evaluate(double x, IDictionary<string, double> p) => _value;
        }

        private sealed class VariableXNode : Node
        {
            public override double Evaluate(double x, IDictionary<string, double> p) => x;
        }

        private sealed class ParameterNode : Node
        {
            private readonly string _name;
            public ParameterNode(string name) => _name = name;
            public override double Evaluate(double x, IDictionary<string, double> p)
            {
                if (p != null && p.TryGetValue(_name, out double val)) return val;
                if (_name == "a" || _name == "k" || _name == "A" || _name == "w") return 1.0;
                return 0.0;
            }
        }

        private sealed class UnaryNode : Node
        {
            private readonly char _op;
            private readonly Node _operand;
            public UnaryNode(char op, Node operand) { _op = op; _operand = operand; }
            public char Operator => _op;
            public Node Operand => _operand;
            public override double Evaluate(double x, IDictionary<string, double> p) =>
                _op == '-' ? -_operand.Evaluate(x, p) : _operand.Evaluate(x, p);
        }

        private sealed class BinaryNode : Node
        {
            private readonly char _op;
            private readonly Node _left;
            private readonly Node _right;
            public BinaryNode(char op, Node left, Node right) { _op = op; _left = left; _right = right; }
            public char Operator => _op;
            public Node Left => _left;
            public Node Right => _right;
            public override double Evaluate(double x, IDictionary<string, double> p)
            {
                double l = _left.Evaluate(x, p);
                double r = _right.Evaluate(x, p);
                switch (_op)
                {
                    case '+': return l + r;
                    case '-': return l - r;
                    case '*': return l * r;
                    case '/': return l / r;
                    case '^': return SafePow(l, r);
                    default: throw new InvalidOperationException("Unsupported operator.");
                }
            }
        }

        private sealed class FunctionNode : Node
        {
            private readonly string _name;
            private readonly Node _arg;
            public FunctionNode(string name, Node arg) { _name = name; _arg = arg; }
            public override double Evaluate(double x, IDictionary<string, double> p)
            {
                double v = _arg.Evaluate(x, p);
                switch (_name)
                {
                    case "sin": return Math.Sin(v);
                    case "cos": return Math.Cos(v);
                    case "tan": return Math.Tan(v);
                    case "asin": return Math.Asin(v);
                    case "acos": return Math.Acos(v);
                    case "atan": return Math.Atan(v);
                    case "sqrt": return Math.Sqrt(v);
                    case "abs": return Math.Abs(v);
                    case "exp": return Math.Exp(v);
                    case "ln": return Math.Log(v);
                    case "log":
                    case "lg": return Math.Log10(v);
                    case "floor": return Math.Floor(v);
                    case "ceil": return Math.Ceiling(v);
                    default: throw new InvalidOperationException("Unknown function: " + _name);
                }
            }
        }

        private sealed class Parser
        {
            private static readonly string[] KnownFunctions =
            {
                "asin", "acos", "atan", "sqrt", "floor", "ceil", "sin", "cos", "tan", "abs", "exp", "ln", "log", "lg"
            };

            private readonly string _source;
            private int _pos;
            private int _depth;
            private int _nodes;
            private readonly List<string> _paramsUsed = new List<string>();
            private readonly HashSet<string> _paramSet = new HashSet<string>(StringComparer.Ordinal);
            private readonly HashSet<string> _funcSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private bool _usesVariableX;

            public Parser(string source) => _source = source;
            public bool AtEnd => _pos >= _source.Length;
            public IEnumerable<string> ParametersUsed => _paramsUsed;
            public IEnumerable<string> FunctionsUsed => _funcSet;
            public bool UsesVariableX => _usesVariableX;

            public Node ParseExpression()
            {
                Enter();
                try
                {
                    Node value = ParseTerm();
                    while (true)
                    {
                        SkipWhitespace();
                        if (Match('+')) value = New(new BinaryNode('+', value, ParseTerm()));
                        else if (Match('-')) value = New(new BinaryNode('-', value, ParseTerm()));
                        else return value;
                    }
                }
                finally { _depth--; }
            }

            private Node ParseTerm()
            {
                Node value = ParseUnary();
                while (true)
                {
                    SkipWhitespace();
                    if (Match('*'))
                    {
                        value = New(new BinaryNode('*', value, ParseUnary()));
                    }
                    else if (Match('/'))
                    {
                        value = New(new BinaryNode('/', value, ParseUnary()));
                    }
                    else if (StartsImplicitFactor())
                    {
                        value = New(new BinaryNode('*', value, ParsePower()));
                    }
                    else
                    {
                        return value;
                    }
                }
            }

            private bool StartsImplicitFactor()
            {
                if (AtEnd) return false;
                char ch = _source[_pos];
                return ch == '(' || IsAsciiLetter(ch);
            }

            private Node ParseUnary()
            {
                SkipWhitespace();
                if (Match('+')) return New(new UnaryNode('+', ParseUnary()));
                if (Match('-')) return New(new UnaryNode('-', ParseUnary()));
                return ParsePower();
            }

            private Node ParsePower()
            {
                Node value = ParsePrimary();
                SkipWhitespace();
                if (Match('^'))
                    return New(new BinaryNode('^', value, ParseUnary()));
                return value;
            }

            private Node ParsePrimary()
            {
                SkipWhitespace();
                if (AtEnd) throw Error("表达式不完整");

                if (Match('('))
                {
                    Node inner = ParseExpression();
                    SkipWhitespace();
                    if (!Match(')')) throw Error("缺少右括号 )");
                    return inner;
                }

                char ch = _source[_pos];
                if (char.IsDigit(ch) || ch == '.')
                    return ParseNumber();

                // Check known math function names first (e.g. sin, cos, tan)
                foreach (string fn in KnownFunctions)
                {
                    if (MatchesKeyword(fn))
                    {
                        _pos += fn.Length;
                        _funcSet.Add(fn);
                        SkipWhitespace();
                        Node arg;
                        if (Match('('))
                        {
                            arg = ParseExpression();
                            SkipWhitespace();
                            if (!Match(')')) throw Error($"函数 {fn} 缺少右括号 )");
                        }
                        else
                        {
                            arg = ParsePower();
                        }
                        return New(new FunctionNode(fn, arg));
                    }
                }

                // Check pi constant
                if (MatchesKeyword("pi"))
                {
                    _pos += 2;
                    return New(new ConstantNode(Math.PI));
                }

                // Single-letter ASCII variable or parameter (allows implicit multiplication like "ax^2" or "kx" or "Asin(wx)")
                // Strictly restrict to ASCII letters so CJK ideographs are never misinterpreted as math parameters.
                if (IsAsciiLetter(ch))
                {
                    _pos++;
                    if (ch == 'x' || ch == 'X')
                    {
                        _usesVariableX = true;
                        return New(new VariableXNode());
                    }
                    if (ch == 'e')
                        return New(new ConstantNode(Math.E));
                    string paramName = ch.ToString();
                    if (_paramSet.Add(paramName))
                        _paramsUsed.Add(paramName);
                    return New(new ParameterNode(paramName));
                }

                throw Error($"无法识别字符 '{ch}'");
            }

            private static bool IsAsciiLetter(char ch) =>
                (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z');

            private bool MatchesKeyword(string keyword)
            {
                if (_pos + keyword.Length > _source.Length) return false;
                if (!string.Equals(_source.Substring(_pos, keyword.Length), keyword, StringComparison.OrdinalIgnoreCase))
                    return false;
                // Keep textbook "Asin(wx+p)+k" / "Acos(...)" / "Atan(...)" as parameter A * sin/cos/tan(...),
                // while lowercase "asin(...)" or all-caps "ASIN(...)" remain inverse trig functions.
                if ((keyword == "asin" || keyword == "acos" || keyword == "atan") &&
                    _source[_pos] == 'A' && char.IsLower(_source[_pos + 1]))
                {
                    return false;
                }
                int after = _pos + keyword.Length;
                // Allow "sinx" or "sin(x)" or "pix" -> for functions, allow '(' or space or 'x' or digit; avoid matching "a" inside "abs"
                if (keyword == "pi")
                    return after >= _source.Length || !IsAsciiLetter(_source[after]) || _source[after] == 'x' || _source[after] == 'X';
                return true;
            }

            private Node ParseNumber()
            {
                int start = _pos;
                bool hasDot = false;
                while (!AtEnd && (char.IsDigit(_source[_pos]) || (!hasDot && _source[_pos] == '.')))
                {
                    if (_source[_pos] == '.') hasDot = true;
                    _pos++;
                }

                // Only consume e/E as an exponent marker when exponent digits follow.
                // Otherwise it remains available as Euler's number in expressions like 2e.
                if (!AtEnd && (_source[_pos] == 'e' || _source[_pos] == 'E'))
                {
                    int exponentEnd = _pos + 1;
                    if (exponentEnd < _source.Length &&
                        (_source[exponentEnd] == '+' || _source[exponentEnd] == '-'))
                    {
                        exponentEnd++;
                    }

                    int exponentDigitsStart = exponentEnd;
                    while (exponentEnd < _source.Length && char.IsDigit(_source[exponentEnd]))
                        exponentEnd++;

                    if (exponentEnd > exponentDigitsStart)
                        _pos = exponentEnd;
                }

                string token = _source.Substring(start, _pos - start);
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                    double.IsNaN(value) || double.IsInfinity(value))
                    throw Error("数字格式无效");
                return New(new ConstantNode(value));
            }

            private bool Match(char expected)
            {
                if (!AtEnd && _source[_pos] == expected)
                {
                    _pos++;
                    return true;
                }
                return false;
            }

            public void SkipWhitespace()
            {
                while (!AtEnd && char.IsWhiteSpace(_source[_pos])) _pos++;
            }

            private void Enter()
            {
                if (++_depth > MaximumDepth) throw Error("表达式嵌套过深");
            }

            private Node New(Node node)
            {
                if (++_nodes > MaximumNodes) throw Error("表达式过于复杂");
                return node;
            }

            public FormatException Error(string message) =>
                new FormatException($"{message}（位置 {_pos + 1}）");
        }
    }
}
