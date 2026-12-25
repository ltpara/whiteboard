using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace FunctionGraph.Wpf
{
    /// <summary>
    /// Renders mathematical formulas in standard printed textbook typography:
    /// Cambria Math italic variables (x, y, a, b, c, k, A, ω, φ), upright trig names (sin, cos, tan),
    /// crisp minus signs, and true raised superscripts (x², x³).
    /// </summary>
    public sealed class MathPrintedFormulaView : ContentControl
    {
        private static readonly FontFamily MathSerifFont = new FontFamily("Cambria Math, Cambria, Georgia, Times New Roman");
        private static readonly FontFamily MathUiFont = new FontFamily("Cambria Math, Segoe UI, Microsoft YaHei UI");

        public static readonly DependencyProperty FormulaProperty = DependencyProperty.Register(
            nameof(Formula),
            typeof(string),
            typeof(MathPrintedFormulaView),
            new PropertyMetadata(string.Empty, OnVisualPropertyChanged));

        public static readonly DependencyProperty FormulaFontSizeProperty = DependencyProperty.Register(
            nameof(FormulaFontSize),
            typeof(double),
            typeof(MathPrintedFormulaView),
            new PropertyMetadata(28.0, OnVisualPropertyChanged));

        public static readonly DependencyProperty FormulaForegroundProperty = DependencyProperty.Register(
            nameof(FormulaForeground),
            typeof(Brush),
            typeof(MathPrintedFormulaView),
            new PropertyMetadata(new SolidColorBrush(Color.FromRgb(15, 23, 42)), OnVisualPropertyChanged));

        public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
            nameof(AccentBrush),
            typeof(Brush),
            typeof(MathPrintedFormulaView),
            new PropertyMetadata(new SolidColorBrush(Color.FromRgb(37, 99, 235)), OnVisualPropertyChanged));

        private readonly TextBlock _textBlock;

        public MathPrintedFormulaView()
        {
            _textBlock = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                FontFamily = MathSerifFont,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight
            };
            TextOptions.SetTextFormattingMode(_textBlock, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(_textBlock, TextRenderingMode.ClearType);
            Content = _textBlock;
        }

        public string Formula
        {
            get => (string)GetValue(FormulaProperty);
            set => SetValue(FormulaProperty, value);
        }

        public double FormulaFontSize
        {
            get => (double)GetValue(FormulaFontSizeProperty);
            set => SetValue(FormulaFontSizeProperty, value);
        }

        public Brush FormulaForeground
        {
            get => (Brush)GetValue(FormulaForegroundProperty);
            set => SetValue(FormulaForegroundProperty, value);
        }

        public Brush AccentBrush
        {
            get => (Brush)GetValue(AccentBrushProperty);
            set => SetValue(AccentBrushProperty, value);
        }

        private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is MathPrintedFormulaView view)
                view.RebuildInlines();
        }

        private static readonly string[] UprightFunctions =
        {
            "floor", "sqrt", "asin", "acos", "atan", "ceil", "sin", "cos", "tan", "abs", "exp", "log", "ln", "lg"
        };

        private void RebuildInlines()
        {
            _textBlock.Inlines.Clear();
            string formula = Formula ?? string.Empty;
            double baseSize = Math.Max(12.0, FormulaFontSize);
            Brush fg = FormulaForeground ?? Brushes.Black;
            Brush accent = AccentBrush ?? fg;

            if (string.IsNullOrWhiteSpace(formula))
            {
                _textBlock.Inlines.Add(new Run("等待手写识别...")
                {
                    FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                    FontSize = Math.Max(13, baseSize * 0.56),
                    Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184))
                });
                return;
            }

            int i = 0;
            while (i < formula.Length)
            {
                // Upright trigonometric & standard function names
                int matchedFnLen = MatchUprightFunctionLength(formula, i);
                if (matchedFnLen > 0)
                {
                    _textBlock.Inlines.Add(new Run(formula.Substring(i, matchedFnLen))
                    {
                        FontFamily = MathSerifFont,
                        FontSize = baseSize,
                        FontStyle = FontStyles.Normal,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = accent
                    });
                    i += matchedFnLen;
                    continue;
                }

                char c = formula[i];

                // Unicode superscripts or ^expr -> crisp raised superscript run
                if (c == '²' || c == '³' || c == '⁴')
                {
                    string digit = c == '²' ? "2" : (c == '³' ? "3" : "4");
                    _textBlock.Inlines.Add(CreateSuperscriptRun(digit, baseSize, fg));
                    i++;
                    continue;
                }

                if (c == '^' && i + 1 < formula.Length)
                {
                    i++;
                    string expText;
                    if (formula[i] == '(')
                    {
                        int closeIdx = FindMatchingCloseParen(formula, i);
                        if (closeIdx > i)
                        {
                            expText = formula.Substring(i + 1, closeIdx - i - 1);
                            i = closeIdx + 1;
                        }
                        else
                        {
                            expText = formula.Substring(i, 1);
                            i++;
                        }
                    }
                    else
                    {
                        int start = i;
                        if (formula[i] == '-' || formula[i] == '−' || formula[i] == '+')
                            i++;
                        if (i < formula.Length && formula[i] == '(')
                        {
                            int closeIdx = FindMatchingCloseParen(formula, i);
                            i = closeIdx > i ? closeIdx + 1 : i + 1;
                        }
                        else
                        {
                            int functionLength = MatchUprightFunctionLength(formula, i);
                            int functionOpenParen = i + functionLength;
                            int functionCloseParen = functionLength > 0 && functionOpenParen < formula.Length &&
                                                     formula[functionOpenParen] == '('
                                ? FindMatchingCloseParen(formula, functionOpenParen)
                                : -1;
                            if (functionCloseParen > functionOpenParen)
                            {
                                i = functionCloseParen + 1;
                            }
                            else
                            {
                                int numStart = i;
                                while (i < formula.Length && (char.IsDigit(formula[i]) || formula[i] == '.'))
                                    i++;
                                if (i > numStart && i < formula.Length && (formula[i] == 'e' || formula[i] == 'E'))
                                {
                                    int expPos = i + 1;
                                    if (expPos < formula.Length && (formula[expPos] == '+' || formula[expPos] == '-' || formula[expPos] == '−'))
                                        expPos++;
                                    int expDigitsStart = expPos;
                                    while (expPos < formula.Length && char.IsDigit(formula[expPos]))
                                        expPos++;
                                    if (expPos > expDigitsStart)
                                        i = expPos;
                                }
                                if (i == numStart && i < formula.Length)
                                    i++; // Single variable/symbol exponent such as 2^x or e^-x
                            }
                        }
                        expText = formula.Substring(start, i - start);
                    }
                    _textBlock.Inlines.Add(CreateSuperscriptRun(expText, baseSize, fg));
                    continue;
                }

                // Mathematical italic variables
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == 'ω' || c == 'φ' || c == 'π')
                {
                    _textBlock.Inlines.Add(new Run(c.ToString())
                    {
                        FontFamily = MathSerifFont,
                        FontSize = baseSize,
                        FontStyle = c == 'π' ? FontStyles.Normal : FontStyles.Italic,
                        FontWeight = FontWeights.Normal,
                        Foreground = (c == 'x' || c == 'y') ? fg : accent
                    });
                    i++;
                    continue;
                }

                // Operators & digits
                _textBlock.Inlines.Add(new Run(c.ToString())
                {
                    FontFamily = MathUiFont,
                    FontSize = baseSize,
                    FontStyle = FontStyles.Normal,
                    FontWeight = FontWeights.Normal,
                    Foreground = fg
                });
                i++;
            }
        }

        private static int MatchUprightFunctionLength(string s, int index)
        {
            foreach (string kw in UprightFunctions)
            {
                if (index + kw.Length > s.Length) continue;
                if (string.Compare(s, index, kw, 0, kw.Length, StringComparison.OrdinalIgnoreCase) != 0)
                    continue;
                if ((kw == "asin" || kw == "acos" || kw == "atan") &&
                    s[index] == 'A' && char.IsLower(s[index + 1]))
                    continue;
                return kw.Length;
            }
            return 0;
        }

        private static int FindMatchingCloseParen(string s, int openIndex)
        {
            int depth = 0;
            for (int k = openIndex; k < s.Length; k++)
            {
                if (s[k] == '(') depth++;
                else if (s[k] == ')')
                {
                    depth--;
                    if (depth == 0) return k;
                }
            }
            return -1;
        }

        private static Run CreateSuperscriptRun(string text, double baseSize, Brush fg)
        {
            var run = new Run(text)
            {
                FontFamily = MathSerifFont,
                FontSize = Math.Max(10, baseSize * 0.62),
                BaselineAlignment = BaselineAlignment.Superscript,
                FontWeight = FontWeights.SemiBold,
                Foreground = fg
            };
            return run;
        }
    }
}
