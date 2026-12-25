using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public sealed class BoardFunctionGraph
    {
        [DataMember(Order = 0)] public string Expression { get; set; } = "a*x^2+b*x+c";
        [DataMember(Order = 1)] public double XMinimum { get; set; } = -5;
        [DataMember(Order = 2)] public double XMaximum { get; set; } = 5;
        [DataMember(Order = 3)] public double YMinimum { get; set; } = -2;
        [DataMember(Order = 4)] public double YMaximum { get; set; } = 10;
        [DataMember(Order = 5)] public double XTick { get; set; } = 1;
        [DataMember(Order = 6)] public double YTick { get; set; } = 1;
        [DataMember(Order = 7)] public double CoefficientA { get; set; } = 1;
        [DataMember(Order = 8)] public double CoefficientB { get; set; }
        [DataMember(Order = 9)] public double CoefficientC { get; set; }
        [DataMember(Order = 10, EmitDefaultValue = false)] public string CurveStateJson { get; set; }
        [DataMember(Order = 11)] public bool ShowGrid { get; set; } = true;
        [DataMember(Order = 12)] public bool ShowAxisTicks { get; set; } = true;
        [DataMember(Order = 13, EmitDefaultValue = false)] public bool? UsePiTicks { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ShowGrid = true;
            ShowAxisTicks = true;
        }

        public const double MaximumCoefficientMagnitude = 100000.0;

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Expression) || Expression.Length > BoardFunctionExpression.MaximumLength ||
                !Finite(CoefficientA) || !Finite(CoefficientB) || !Finite(CoefficientC) ||
                Math.Abs(CoefficientA) > MaximumCoefficientMagnitude ||
                Math.Abs(CoefficientB) > MaximumCoefficientMagnitude ||
                Math.Abs(CoefficientC) > MaximumCoefficientMagnitude ||
                !Finite(XMinimum) || !Finite(XMaximum) || !Finite(YMinimum) || !Finite(YMaximum) ||
                !Finite(XTick) || !Finite(YTick) || XMinimum < -1000000 || XMaximum > 1000000 ||
                YMinimum < -1000000 || YMaximum > 1000000 || XMaximum <= XMinimum || YMaximum <= YMinimum ||
                XTick <= 0 || YTick <= 0 || (XMaximum - XMinimum) / XTick > 200 ||
                (YMaximum - YMinimum) / YTick > 200)
                throw new InvalidOperationException("函数图像的范围或刻度无效。");
            try { BoardFunctionExpression.Parse(Expression); }
            catch (FormatException exception) { throw new InvalidOperationException("函数表达式无效：" + exception.Message, exception); }
        }

        public BoardFunctionGraph Clone() => new BoardFunctionGraph
        {
            Expression = Expression,
            XMinimum = XMinimum,
            XMaximum = XMaximum,
            YMinimum = YMinimum,
            YMaximum = YMaximum,
            XTick = XTick,
            YTick = YTick,
            CoefficientA = CoefficientA,
            CoefficientB = CoefficientB,
            CoefficientC = CoefficientC,
            CurveStateJson = CurveStateJson,
            ShowGrid = ShowGrid,
            ShowAxisTicks = ShowAxisTicks,
            UsePiTicks = UsePiTicks
        };

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }

    /// <summary>Safe expression tree for a single real-valued function f(x); no dynamic code execution.</summary>
    public sealed class BoardFunctionExpression
    {
        public const int MaximumLength = 512;
        private const int MaximumDepth = 48;
        private const int MaximumNodes = 1024;
        private readonly Node _root;
        private readonly string[] _parametersUsed;

        private BoardFunctionExpression(Node root, IEnumerable<string> parametersUsed)
        { _root = root; _parametersUsed = parametersUsed.ToArray(); }

        public IReadOnlyList<string> ParametersUsed => _parametersUsed;

        public static BoardFunctionExpression Parse(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) throw new FormatException("请输入函数表达式，例如 x^2 或 sin(x)。");
            if (source.Length > MaximumLength) throw new FormatException("函数表达式过长。");
            var parser = new Parser(source);
            Node root = parser.ParseExpression();
            parser.SkipWhitespace();
            if (!parser.AtEnd) throw parser.Error("表达式中存在多余内容");
            return new BoardFunctionExpression(root, parser.ParametersUsed);
        }

        public double Evaluate(double x) => _root.Evaluate(x, 1, 0, 0);
        public double Evaluate(double x, BoardFunctionGraph graph) => _root.Evaluate(x,
            graph?.CoefficientA ?? 1, graph?.CoefficientB ?? 0, graph?.CoefficientC ?? 0);

        private abstract class Node { public abstract double Evaluate(double x, double a, double b, double c); }
        private sealed class ConstantNode : Node
        {
            private readonly double _value;
            public ConstantNode(double value) { _value = value; }
            public override double Evaluate(double x, double a, double b, double c) => _value;
        }
        private sealed class VariableNode : Node { public override double Evaluate(double x, double a, double b, double c) => x; }
        private sealed class ParameterNode : Node
        {
            private readonly char _name;
            public ParameterNode(char name) { _name = name; }
            public override double Evaluate(double x, double a, double b, double c) =>
                _name == 'a' ? a : _name == 'b' ? b : c;
        }
        private sealed class UnaryNode : Node
        {
            private readonly char _operator; private readonly Node _operand;
            public UnaryNode(char op, Node operand) { _operator = op; _operand = operand; }
            public override double Evaluate(double x, double a, double b, double c) =>
                _operator == '-' ? -_operand.Evaluate(x, a, b, c) : _operand.Evaluate(x, a, b, c);
        }
        private sealed class BinaryNode : Node
        {
            private readonly char _operator; private readonly Node _left, _right;
            public BinaryNode(char op, Node left, Node right) { _operator = op; _left = left; _right = right; }
            public override double Evaluate(double x, double a, double b, double c)
            {
                double left = _left.Evaluate(x, a, b, c), right = _right.Evaluate(x, a, b, c);
                switch (_operator)
                {
                    case '+': return left + right;
                    case '-': return left - right;
                    case '*': return left * right;
                    case '/': return left / right;
                    case '^': return SafePow(left, right);
                    default: throw new InvalidOperationException("Unknown function operator.");
                }
            }

            private static double SafePow(double baseVal, double exp)
            {
                if (baseVal < 0 && !double.IsNaN(exp) && !double.IsInfinity(exp))
                {
                    double nearestInt = Math.Round(exp);
                    if (Math.Abs(exp - nearestInt) < 1e-9)
                        return Math.Pow(baseVal, nearestInt);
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
        }
        private sealed class FunctionNode : Node
        {
            private readonly string _name; private readonly Node _argument;
            public FunctionNode(string name, Node argument) { _name = name; _argument = argument; }
            public override double Evaluate(double x, double a, double b, double c)
            {
                double value = _argument.Evaluate(x, a, b, c);
                switch (_name)
                {
                    case "sin": return Math.Sin(value);
                    case "cos": return Math.Cos(value);
                    case "tan": return Math.Tan(value);
                    case "asin": return Math.Asin(value);
                    case "acos": return Math.Acos(value);
                    case "atan": return Math.Atan(value);
                    case "sqrt": return Math.Sqrt(value);
                    case "abs": return Math.Abs(value);
                    case "exp": return Math.Exp(value);
                    case "ln": return Math.Log(value);
                    case "log":
                    case "lg": return Math.Log10(value);
                    case "floor": return Math.Floor(value);
                    case "ceil": return Math.Ceiling(value);
                    default: throw new InvalidOperationException("Unknown function.");
                }
            }
        }

        private sealed class Parser
        {
            private static readonly string[] Functions = { "asin", "acos", "atan", "sqrt", "floor", "ceil", "sin", "cos", "tan", "abs", "exp", "ln", "log", "lg" };
            private readonly string _source;
            private int _position, _depth, _nodes;
            private readonly HashSet<string> _parametersUsed = new HashSet<string>(StringComparer.Ordinal);
            public Parser(string source) { _source = source; }
            public bool AtEnd => _position >= _source.Length;
            public IEnumerable<string> ParametersUsed => _parametersUsed;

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
                    if (Match('*')) value = New(new BinaryNode('*', value, ParseUnary()));
                    else if (Match('/')) value = New(new BinaryNode('/', value, ParseUnary()));
                    else return value;
                }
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
                return Match('^') ? New(new BinaryNode('^', value, ParseUnary())) : value;
            }

            private Node ParsePrimary()
            {
                SkipWhitespace();
                if (AtEnd) throw Error("缺少数值或变量");
                if (Match('('))
                {
                    Node value = ParseExpression();
                    SkipWhitespace();
                    if (!Match(')')) throw Error("缺少右括号“)”");
                    return value;
                }
                if (char.IsDigit(_source[_position]) || _source[_position] == '.') return ParseNumber();
                if (char.IsLetter(_source[_position]))
                {
                    string identifier = ReadIdentifier().ToLowerInvariant();
                    if (identifier == "x") return New(new VariableNode());
                    if (identifier == "pi") return New(new ConstantNode(Math.PI));
                    if (identifier == "e") return New(new ConstantNode(Math.E));
                    if (identifier == "a" || identifier == "b" || identifier == "c")
                    {
                        _parametersUsed.Add(identifier);
                        return New(new ParameterNode(identifier[0]));
                    }
                    if (Array.IndexOf(Functions, identifier) < 0) throw Error("不支持变量或函数“" + identifier + "”");
                    SkipWhitespace();
                    if (!Match('(')) throw Error("函数“" + identifier + "”需要括号参数");
                    Node argument = ParseExpression();
                    SkipWhitespace();
                    if (!Match(')')) throw Error("函数“" + identifier + "”缺少右括号");
                    return New(new FunctionNode(identifier, argument));
                }
                throw Error("表达式中有无法识别的字符");
            }

            private Node ParseNumber()
            {
                int start = _position;
                bool digits = false;
                while (!AtEnd && char.IsDigit(_source[_position])) { _position++; digits = true; }
                if (!AtEnd && _source[_position] == '.')
                {
                    _position++;
                    while (!AtEnd && char.IsDigit(_source[_position])) { _position++; digits = true; }
                }
                if (!digits) throw Error("小数点后缺少数字");
                if (!AtEnd && (_source[_position] == 'e' || _source[_position] == 'E'))
                {
                    _position++;
                    if (!AtEnd && (_source[_position] == '+' || _source[_position] == '-')) _position++;
                    int exponentStart = _position;
                    while (!AtEnd && char.IsDigit(_source[_position])) _position++;
                    if (_position == exponentStart) throw Error("科学计数法指数缺少数字");
                }
                double value;
                if (!double.TryParse(_source.Substring(start, _position - start), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value) || double.IsNaN(value) || double.IsInfinity(value))
                    throw Error("数值无效或超出范围");
                return New(new ConstantNode(value));
            }

            private string ReadIdentifier()
            {
                int start = _position;
                while (!AtEnd && char.IsLetter(_source[_position])) _position++;
                return _source.Substring(start, _position - start);
            }

            private T New<T>(T node) where T : Node
            {
                if (++_nodes > MaximumNodes) throw Error("函数表达式结构过于复杂");
                return node;
            }

            private void Enter()
            {
                if (++_depth > MaximumDepth) throw Error("函数表达式嵌套过深");
            }

            public void SkipWhitespace() { while (!AtEnd && char.IsWhiteSpace(_source[_position])) _position++; }
            private bool Match(char value) { if (AtEnd || _source[_position] != value) return false; _position++; return true; }
            public FormatException Error(string message) => new FormatException(message + "（位置 " + (_position + 1) + "）");
        }
    }
}
