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
                if (MatchKeyword(formula, i, "sin") || MatchKeyword(formula, i, "cos") ||
                    MatchKeyword(formula, i, "tan") || MatchKeyword(formula, i, "abs") ||
                    MatchKeyword(formula, i, "sqrt") || MatchKeyword(formula, i, "ln") ||
                    MatchKeyword(formula, i, "log"))
                {
                    int len = MatchKeyword(formula, i, "sqrt") ? 4 :
                              MatchKeyword(formula, i, "ln") ? 2 : 3;
                    _textBlock.Inlines.Add(new Run(formula.Substring(i, len))
                    {
                        FontFamily = MathSerifFont,
                        FontSize = baseSize,
                        FontStyle = FontStyles.Normal,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = accent
                    });
                    i += len;
                    continue;
                }

                char c = formula[i];

                // Unicode superscripts or ^n -> crisp raised superscript run
                if (c == '²' || c == '³')
                {
                    string digit = c == '²' ? "2" : "3";
                    _textBlock.Inlines.Add(CreateSuperscriptRun(digit, baseSize, fg));
                    i++;
                    continue;
                }

                if (c == '^' && i + 1 < formula.Length)
                {
                    i++;
                    int start = i;
                    if (formula[i] == '-') i++;
                    while (i < formula.Length && (char.IsDigit(formula[i]) || formula[i] == '.')) i++;
                    string expText = formula.Substring(start, Math.Max(1, i - start));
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

        private static bool MatchKeyword(string s, int index, string kw)
        {
            if (index + kw.Length > s.Length) return false;
            return string.Compare(s, index, kw, 0, kw.Length, StringComparison.OrdinalIgnoreCase) == 0;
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
