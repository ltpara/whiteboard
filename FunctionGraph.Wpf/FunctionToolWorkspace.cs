using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using FunctionGraph.Core.MathEngine;
using FunctionGraph.Core.Models;
using FunctionGraph.Core.Recognition;

namespace FunctionGraph.Wpf
{
    /// <summary>
    /// Portable, flagship K12 Function Tool workspace supporting:
    /// 1) Offline handwriting input -> standard printed math formula conversion (linear, quadratic, trigonometric),
    /// 2) 1-click printed formula -> dynamic coordinate graph plotting,
    /// 3) Real-time touch-friendly parameter sliders (k,b / a,b,c / A,ω,φ,k) with live curve & key-point updates,
    /// 4) Zero host coupling — emits events for inserting interactive curves or 2x PNG snapshots to any whiteboard.
    /// </summary>
    public sealed class FunctionToolWorkspace : UserControl
    {
        private static readonly string[] CurvePalette =
        {
            "#2563EB", // Sapphire Blue
            "#EA580C", // Warm Amber-Orange
            "#059669", // Emerald Green
            "#9333EA", // Royal Violet
            "#DC2626"  // Crimson
        };

        private static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI");

        private readonly WindowsInkMathRecognizer _recognizer = new WindowsInkMathRecognizer();
        private readonly DispatcherTimer _autoRecognizeTimer;
        private readonly List<FunctionCurveState> _curves = new List<FunctionCurveState>();
        private readonly Dictionary<string, Slider> _paramSliders = new Dictionary<string, Slider>(StringComparer.Ordinal);
        private readonly Dictionary<string, TextBlock> _paramValueLabels = new Dictionary<string, TextBlock>(StringComparer.Ordinal);

        private InkCanvas _inkCanvas;
        private TextBlock _inkPlaceholderText;
        private TextBlock _recognitionStatusText;
        private Button _printedFormulaCardButton;
        private MathPrintedFormulaView _printedFormulaView;
        private TextBlock _printedFamilyBadgeText;
        private Border _printedFamilyBadge;
        private WrapPanel _candidateChipsPanel;
        private TextBox _manualFormulaBox;

        private FunctionPlotCanvas _plotCanvas;
        private WrapPanel _curveTabsPanel;
        private StackPanel _parameterRowsPanel;
        private MathPrintedFormulaView _liveActiveFormulaView;
        private TextBlock _mathInsightText;
        private Button _themeToggleButton;
        private Button _piTickToggleButton;
        private Button _keyPointToggleButton;
        private Button _panModeSegmentButton;
        private Button _dragModeSegmentButton;
        private TextBlock _headerStatusText;

        private FunctionRecognitionCandidate _currentCandidate;
        private FunctionCurveState _activeCurve;
        private bool _suppressSliderEvents;
        private int _colorCursor;
        private CancellationTokenSource _recognizeCts;

        public event Action<FunctionCurveState> InsertCurveToBoardRequested;
        public event Action<byte[], string> SnapshotToBoardRequested;

        public FunctionToolWorkspace()
        {
            FontFamily = UiFont;
            Background = new SolidColorBrush(Color.FromRgb(244, 247, 251));
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            _autoRecognizeTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(1450)
            };
            _autoRecognizeTimer.Tick += OnAutoRecognizeTick;
            Unloaded += OnWorkspaceUnloaded;

            Content = BuildLayout();

            // Pre-populate a clean ready-to-click printed formula & initial example so the workspace feels alive immediately
            PresentCandidate(BuildCandidateFromExpression("y = x^2 - 2x - 3"), "可直接在上方手写函数，或点击下方印刷体立即绘图");
            ClickPrintedFormulaToPlot();
        }

        public FunctionCurveState ActiveCurve => _activeCurve;
        public FunctionPlotCanvas PlotCanvas => _plotCanvas;
        public IReadOnlyList<FunctionCurveState> Curves => _curves;
        public FunctionRecognitionCandidate CurrentRecognizedCandidate => _currentCandidate;

        /// <summary>
        /// Loads an expression directly (e.g., from host whiteboard when editing an existing curve).
        /// </summary>
        public void LoadFormula(string expression, bool autoPlot = true)
        {
            FunctionRecognitionCandidate candidate = BuildCandidateFromExpression(expression);
            if (candidate == null) return;
            PresentCandidate(candidate, "已载入标准印刷体表达式，点击卡片可绘制/更新图像");
            if (autoPlot)
                ClickPrintedFormulaToPlot();
        }

        /// <summary>
        /// Loads a pre-configured curve state directly into the plot and parameter studio.
        /// </summary>
        public void LoadCurveState(FunctionCurveState curveState)
        {
            if (curveState == null) return;
            FunctionCurveState clone = curveState.Clone();
            _curves.Clear();
            _curves.Add(clone);
            _activeCurve = clone;
            _plotCanvas.SetCurves(_curves, clone.Id);
            _plotCanvas.Viewport = FunctionFamilyAnalyzer.BuildRecommendedViewport(clone);
            PresentCandidate(new FunctionRecognitionCandidate(
                clone.TemplateExpression,
                clone.TemplateExpression,
                FunctionFamilyAnalyzer.FormatPrintedFormula(clone),
                clone.Family,
                1.0,
                clone.Clone()), "已载入白板函数，可直接拖动下方滑块动态调参");
            RefreshCurveTabs();
            RebuildParameterStudio();
        }

        /// <summary>
        /// Feeds raw handwriting recognition hypotheses + optional stroke geometry through the normalizer,
        /// updating the printed formula card and candidate chips (also ideal for deterministic tests).
        /// </summary>
        public FunctionRecognitionResult RecognizeFromRawHypotheses(
            IEnumerable<string> rawHypotheses,
            IReadOnlyList<HandwritingStroke2D> strokes = null)
        {
            FunctionRecognitionResult result = MathHandwritingNormalizer.BuildCandidates(rawHypotheses, strokes);
            ApplyRecognitionResult(result);
            return result;
        }

        /// <summary>
        /// Programmatic equivalent of clicking the printed formula card to plot the recognized function.
        /// </summary>
        public FunctionCurveState ClickPrintedFormulaToPlot()
        {
            if (_currentCandidate?.CurveState == null) return null;

            FunctionCurveState next = _currentCandidate.CurveState.Clone();
            next.Id = Guid.NewGuid().ToString("N");
            next.ColorHex = CurvePalette[_colorCursor % CurvePalette.Length];
            _colorCursor++;

            // Always replace any previous curve so generating a new function shows a clean single graph
            string targetPrinted = FunctionFamilyAnalyzer.FormatPrintedFormula(next);
            _curves.Clear();
            _curves.Add(next);
            _activeCurve = next;

            _plotCanvas.IsCurveEditMode = false;
            _plotCanvas.SetCurves(_curves, _activeCurve.Id);
            _plotCanvas.Viewport = FunctionFamilyAnalyzer.BuildRecommendedViewport(_activeCurve);
            SyncToggleButtons();
            RefreshCurveTabs();
            RebuildParameterStudio();
            _headerStatusText.Text = "已生成函数图像：" + targetPrinted + " · 单击拖拽漫游，双击进入拖线改参";
            return _activeCurve;
        }

        /// <summary>
        /// Updates a parameter on the currently active curve and synchronizes sliders, plot, and printed formula.
        /// </summary>
        public void SetActiveParameter(string parameterName, double value)
        {
            if (_activeCurve == null || string.IsNullOrWhiteSpace(parameterName)) return;
            _activeCurve.SetParam(parameterName, value);
            if (_paramSliders.TryGetValue(parameterName, out Slider slider))
            {
                _suppressSliderEvents = true;
                slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, value));
                _suppressSliderEvents = false;
            }
            if (_paramValueLabels.TryGetValue(parameterName, out TextBlock lbl))
                lbl.Text = FormatParamValue(parameterName, _activeCurve.GetParam(parameterName));

            UpdateLiveCurveVisuals();
        }

        public byte[] RenderPlotSnapshotPng(double dpiScale = 2.0)
        {
            return _plotCanvas.RenderSnapshot(dpiScale);
        }

        private UIElement BuildLayout()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(58) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top bar
            UIElement header = BuildTopHeader();
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Body: Left Handwriting + Printed Formula Card | Right Dynamic Graph + Parameter Sliders
            var body = new Grid { Margin = new Thickness(14, 12, 14, 14) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(410) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            UIElement leftPanel = BuildHandwritingStudio();
            Grid.SetColumn(leftPanel, 0);
            body.Children.Add(leftPanel);

            UIElement rightPanel = BuildGraphAndParameterStudio();
            Grid.SetColumn(rightPanel, 2);
            body.Children.Add(rightPanel);

            Grid.SetRow(body, 1);
            root.Children.Add(body);
            return root;
        }

        private UIElement BuildTopHeader()
        {
            var bar = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 0, 18, 0)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Title + Engine readiness pill
            var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var iconBadge = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(0, 0, 10, 0),
                Background = new LinearGradientBrush(
                    Color.FromRgb(37, 99, 235),
                    Color.FromRgb(14, 165, 233),
                    45)
            };
            iconBadge.Child = new TextBlock
            {
                Text = "f(x)",
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Cambria Math, Georgia"),
                FontStyle = FontStyles.Italic,
                FontWeight = FontWeights.Bold,
                FontSize = 14,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleStack.Children.Add(iconBadge);

            var titleTextStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleTextStack.Children.Add(new TextBlock
            {
                Text = "函数工具 · 手写转写与动态参数实验室",
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42))
            });

            bool inkOk = WindowsInkMathRecognizer.IsInkRecognizerAvailable(out _);
            _headerStatusText = new TextBlock
            {
                Text = inkOk ? "离线手写识别就绪" : "公式识别与动态调参就绪（支持快捷公式与手动编辑）",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(inkOk ? Color.FromRgb(5, 150, 105) : Color.FromRgb(100, 116, 139))
            };
            titleTextStack.Children.Add(_headerStatusText);
            titleStack.Children.Add(titleTextStack);
            Grid.SetColumn(titleStack, 0);
            grid.Children.Add(titleStack);

            // Right host action buttons
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _themeToggleButton = CreateSecondaryButton("黑板深色背景");
            _themeToggleButton.Margin = new Thickness(0, 0, 8, 0);
            _themeToggleButton.Click += (s, e) =>
            {
                _plotCanvas.IsDarkBoard = !_plotCanvas.IsDarkBoard;
                SyncToggleButtons();
            };
            actions.Children.Add(_themeToggleButton);

            Button snapshotBtn = CreateSecondaryButton("定格贴图到白板");
            snapshotBtn.Margin = new Thickness(0, 0, 8, 0);
            snapshotBtn.Click += (s, e) =>
            {
                byte[] png = _plotCanvas.RenderSnapshot(2.0);
                string title = _activeCurve != null ? FunctionFamilyAnalyzer.FormatPrintedFormula(_activeCurve) : "函数图像";
                SnapshotToBoardRequested?.Invoke(png, title);
                _headerStatusText.Text = "已将 2× 高清函数图像定格贴图到白板";
            };
            actions.Children.Add(snapshotBtn);

            Button insertBtn = CreatePrimaryButton("插入到白板（可调参）");
            insertBtn.Click += (s, e) =>
            {
                FunctionCurveState target = _activeCurve ?? ClickPrintedFormulaToPlot();
                if (target != null)
                {
                    InsertCurveToBoardRequested?.Invoke(target.Clone());
                    _headerStatusText.Text = "已将动态函数图像插入白板（选中即可继续调参）";
                }
            };
            actions.Children.Add(insertBtn);

            Grid.SetColumn(actions, 2);
            grid.Children.Add(actions);

            bar.Child = grid;
            return bar;
        }

        private UIElement BuildHandwritingStudio()
        {
            var outer = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(14),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14),
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(15, 23, 42),
                    BlurRadius = 18,
                    ShadowDepth = 2,
                    Opacity = 0.05
                }
            };

            var stack = new Grid();
            stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Step 1 header
            stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(195) }); // Ink pad
            stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Quick presets
            stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Step 2 printed formula card
            stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Candidate chips
            stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Direct editor

            // Row 0: Step 1 Header + Undo/Clear/Recognize
            var step1Header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var step1Buttons = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(step1Buttons, Dock.Right);

            Button undoBtn = CreateTinyButton("撤销");
            undoBtn.Margin = new Thickness(0, 0, 5, 0);
            undoBtn.Click += (s, e) => UndoInkStroke();
            step1Buttons.Children.Add(undoBtn);

            Button clearBtn = CreateTinyButton("清空");
            clearBtn.Margin = new Thickness(0, 0, 5, 0);
            clearBtn.Click += (s, e) => ClearInkCanvas();
            step1Buttons.Children.Add(clearBtn);

            Button recognizeBtn = CreateAccentTinyButton("识别转写");
            recognizeBtn.Click += (s, e) => TriggerHandwritingRecognitionAsync();
            step1Buttons.Children.Add(recognizeBtn);

            step1Header.Children.Add(step1Buttons);
            step1Header.Children.Add(new TextBlock
            {
                Text = "① 手写函数公式",
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetRow(step1Header, 0);
            stack.Children.Add(step1Header);

            // Row 1: Tactile Ink Pad
            var inkFrame = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderBrush = new SolidColorBrush(Color.FromRgb(191, 219, 254)),
                BorderThickness = new Thickness(1.5),
                Background = new SolidColorBrush(Color.FromRgb(248, 251, 255)),
                ClipToBounds = true
            };
            var inkOverlayGrid = new Grid();

            // Subtle baseline guide inside handwriting pad
            var guideLine = new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 26, 16, 0),
                Background = new SolidColorBrush(Color.FromArgb(70, 59, 130, 246)),
                IsHitTestVisible = false
            };
            inkOverlayGrid.Children.Add(guideLine);

            _inkPlaceholderText = new TextBlock
            {
                Text = "在此用笔 / 鼠标书写函数\n支持：一次函数  y = 2x + 1\n         二次函数  y = x² − 2x − 3\n         三角函数  y = 2sin(x) + 1",
                FontSize = 12.5,
                LineHeight = 20,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Left,
                IsHitTestVisible = false
            };
            inkOverlayGrid.Children.Add(_inkPlaceholderText);

            _inkCanvas = new InkCanvas
            {
                Background = Brushes.Transparent,
                DefaultDrawingAttributes = new DrawingAttributes
                {
                    Color = Color.FromRgb(15, 23, 42),
                    Width = 3.2,
                    Height = 3.2,
                    FitToCurve = true,
                    IgnorePressure = false
                }
            };
            _inkCanvas.StrokeCollected += (s, e) =>
            {
                _inkPlaceholderText.Visibility = Visibility.Collapsed;
                _recognitionStatusText.Text = "正在识别手写笔迹…";
                _autoRecognizeTimer.Stop();
                _autoRecognizeTimer.Start();
            };
            inkOverlayGrid.Children.Add(_inkCanvas);

            inkFrame.Child = inkOverlayGrid;
            Grid.SetRow(inkFrame, 1);
            stack.Children.Add(inkFrame);

            // Row 2: Quick K12 Example Chips (3 required families clearly grouped)
            var presetsPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 10) };
            presetsPanel.Children.Add(new TextBlock
            {
                Text = "K12 经典函数快捷手写/转写示例（点选即转印刷体）",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                Margin = new Thickness(0, 0, 0, 6)
            });

            var presetWrap = new WrapPanel();
            (string Label, string Expr, Color Tint)[] presets =
            {
                ("一次: y = 2x + 1", "y = 2x + 1", Color.FromRgb(37, 99, 235)),
                ("一次: y = −x + 3", "y = -x + 3", Color.FromRgb(37, 99, 235)),
                ("二次: y = x² − 2x − 3", "y = x^2 - 2x - 3", Color.FromRgb(234, 88, 12)),
                ("二次: y = −0.5x² + 2x + 1", "y = -0.5x^2 + 2x + 1", Color.FromRgb(234, 88, 12)),
                ("三角: y = 2sin(x) + 1", "y = 2sin(x) + 1", Color.FromRgb(5, 150, 105)),
                ("三角: y = cos(2x)", "y = cos(2x)", Color.FromRgb(5, 150, 105)),
                ("三角: y = tan(x)", "y = tan(x)", Color.FromRgb(5, 150, 105))
            };
            foreach (var preset in presets)
            {
                Button chip = CreatePresetChip(preset.Label, preset.Tint);
                string expr = preset.Expr;
                chip.Click += (s, e) =>
                {
                    FunctionRecognitionCandidate cand = BuildCandidateFromExpression(expr);
                    PresentCandidate(cand, "已转写为标准印刷体，点击下方蓝色卡片生成函数图像 →");
                };
                presetWrap.Children.Add(chip);
            }
            presetsPanel.Children.Add(presetWrap);
            Grid.SetRow(presetsPanel, 2);
            stack.Children.Add(presetsPanel);

            // Row 3: Step 2 Clickable Printed Formula Card
            var step2Stack = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
            var step2TitleDock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            _printedFamilyBadge = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 2, 8, 2),
                Background = new SolidColorBrush(Color.FromRgb(239, 246, 255))
            };
            _printedFamilyBadgeText = new TextBlock
            {
                Text = "二次函数",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(37, 99, 235))
            };
            _printedFamilyBadge.Child = _printedFamilyBadgeText;
            DockPanel.SetDock(_printedFamilyBadge, Dock.Right);
            step2TitleDock.Children.Add(_printedFamilyBadge);

            step2TitleDock.Children.Add(new TextBlock
            {
                Text = "② 标准印刷体转写（点击直接生成图像）",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                VerticalAlignment = VerticalAlignment.Center
            });
            step2Stack.Children.Add(step2TitleDock);

            _printedFormulaView = new MathPrintedFormulaView
            {
                FormulaFontSize = 27,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(4, 2, 4, 4)
            };

            var cardContent = new StackPanel();
            cardContent.Children.Add(_printedFormulaView);

            var ctaPill = new Border
            {
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(0, 6, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = new SolidColorBrush(Color.FromRgb(37, 99, 235))
            };
            ctaPill.Child = new TextBlock
            {
                Text = "点击此处立即生成函数图像  →",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            };
            cardContent.Children.Add(ctaPill);

            _printedFormulaCardButton = new Button
            {
                Content = cardContent,
                Cursor = Cursors.Hand,
                Padding = new Thickness(14, 14, 14, 12),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = new LinearGradientBrush(
                    Color.FromRgb(248, 250, 255),
                    Color.FromRgb(239, 246, 255),
                    90),
                BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250)),
                BorderThickness = new Thickness(1.6)
            };
            _printedFormulaCardButton.Template = BuildRoundedButtonTemplate(12);
            _printedFormulaCardButton.Click += (s, e) => ClickPrintedFormulaToPlot();
            step2Stack.Children.Add(_printedFormulaCardButton);

            _recognitionStatusText = new TextBlock
            {
                Text = "提示：手写停笔后将自动转写为标准印刷体",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                Margin = new Thickness(2, 6, 2, 0),
                TextWrapping = TextWrapping.Wrap
            };
            step2Stack.Children.Add(_recognitionStatusText);

            Grid.SetRow(step2Stack, 3);
            stack.Children.Add(step2Stack);

            // Row 4: Top-N Candidate Chips
            _candidateChipsPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Grid.SetRow(_candidateChipsPanel, 4);
            stack.Children.Add(_candidateChipsPanel);

            // Row 5: Direct Manual Edit Fallback Box
            var editDock = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 4, 0, 0) };
            Button applyManualBtn = CreateAccentTinyButton("转写");
            applyManualBtn.Padding = new Thickness(12, 6, 12, 6);
            applyManualBtn.Margin = new Thickness(6, 0, 0, 0);
            applyManualBtn.Click += (s, e) => ApplyManualFormulaInput();
            DockPanel.SetDock(applyManualBtn, Dock.Right);
            editDock.Children.Add(applyManualBtn);

            _manualFormulaBox = new TextBox
            {
                Height = 32,
                Padding = new Thickness(8, 5, 8, 5),
                FontSize = 13,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _manualFormulaBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    ApplyManualFormulaInput();
                    e.Handled = true;
                }
            };
            editDock.Children.Add(_manualFormulaBox);

            var manualWrapper = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            manualWrapper.Children.Add(new TextBlock
            {
                Text = "表达式微调（支持 2x+1、x^2-2x-3、2sin(3x)+1 等）",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                Margin = new Thickness(0, 0, 0, 4)
            });
            manualWrapper.Children.Add(editDock);

            Grid.SetRow(manualWrapper, 5);
            stack.Children.Add(manualWrapper);

            outer.Child = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = stack
            };
            return outer;
        }

        private UIElement BuildGraphAndParameterStudio()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 290 });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top card: Interactive Coordinate Plane + Floating Tools + Curve Tabs
            var plotCard = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(14),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(15, 23, 42),
                    BlurRadius = 18,
                    ShadowDepth = 2,
                    Opacity = 0.05
                }
            };

            var plotLayout = new Grid();
            plotLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            plotLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Plot toolbar bar
            var toolbarBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(10, 7, 10, 7)
            };
            var toolbarDock = new DockPanel();

            var plotButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(plotButtons, Dock.Right);

            Button zoomInBtn = CreateTinyButton("放大 +");
            zoomInBtn.Margin = new Thickness(0, 0, 5, 0);
            zoomInBtn.Click += (s, e) => _plotCanvas.ZoomBy(0.8);
            plotButtons.Children.Add(zoomInBtn);

            Button zoomOutBtn = CreateTinyButton("缩小 −");
            zoomOutBtn.Margin = new Thickness(0, 0, 5, 0);
            zoomOutBtn.Click += (s, e) => _plotCanvas.ZoomBy(1.25);
            plotButtons.Children.Add(zoomOutBtn);

            Button resetViewBtn = CreateTinyButton("重置视野");
            resetViewBtn.Margin = new Thickness(0, 0, 5, 0);
            resetViewBtn.Click += (s, e) => _plotCanvas.ResetViewportForActiveCurve();
            plotButtons.Children.Add(resetViewBtn);

            _piTickToggleButton = CreateTinyButton("π 刻度");
            _piTickToggleButton.Margin = new Thickness(0, 0, 5, 0);
            _piTickToggleButton.Click += (s, e) =>
            {
                _plotCanvas.Viewport.UsePiTicks = !_plotCanvas.Viewport.UsePiTicks;
                _plotCanvas.RefreshPlot();
                SyncToggleButtons();
            };
            plotButtons.Children.Add(_piTickToggleButton);

            _keyPointToggleButton = CreateTinyButton("关键点: 开");
            _keyPointToggleButton.Margin = new Thickness(0, 0, 5, 0);
            _keyPointToggleButton.Click += (s, e) =>
            {
                _plotCanvas.ShowKeyPoints = !_plotCanvas.ShowKeyPoints;
                SyncToggleButtons();
            };
            plotButtons.Children.Add(_keyPointToggleButton);

            var modeSegmentBorder = new Border
            {
                CornerRadius = new CornerRadius(7),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                Padding = new Thickness(2),
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var modeSegmentStack = new StackPanel { Orientation = Orientation.Horizontal };
            _panModeSegmentButton = new Button
            {
                Content = "漫游",
                Padding = new Thickness(9, 3, 9, 3),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            _panModeSegmentButton.Click += (s, e) =>
            {
                _plotCanvas.IsCurveEditMode = false;
            };
            _dragModeSegmentButton = new Button
            {
                Content = "拖线改参",
                Padding = new Thickness(9, 3, 9, 3),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            _dragModeSegmentButton.Click += (s, e) =>
            {
                if (_activeCurve == null) return;
                _plotCanvas.IsCurveEditMode = true;
            };
            modeSegmentStack.Children.Add(_panModeSegmentButton);
            modeSegmentStack.Children.Add(_dragModeSegmentButton);
            modeSegmentBorder.Child = modeSegmentStack;
            plotButtons.Children.Add(modeSegmentBorder);

            Button clearCurvesBtn = CreateTinyButton("清空图像");
            clearCurvesBtn.Click += (s, e) =>
            {
                _curves.Clear();
                _activeCurve = null;
                _plotCanvas.IsCurveEditMode = false;
                _plotCanvas.SetCurves(_curves, null);
                RefreshCurveTabs();
                RebuildParameterStudio();
                SyncToggleButtons();
            };
            plotButtons.Children.Add(clearCurvesBtn);

            toolbarDock.Children.Add(plotButtons);

            _curveTabsPanel = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            toolbarDock.Children.Add(_curveTabsPanel);

            toolbarBorder.Child = toolbarDock;
            Grid.SetRow(toolbarBorder, 0);
            plotLayout.Children.Add(toolbarBorder);

            _plotCanvas = new FunctionPlotCanvas();
            _plotCanvas.ActiveCurveSelected += curveId =>
            {
                FunctionCurveState found = _curves.FirstOrDefault(c => c.Id == curveId);
                if (found != null)
                {
                    _activeCurve = found;
                    RefreshCurveTabs();
                    RebuildParameterStudio();
                }
            };
            _plotCanvas.CurveEditModeChanged += editMode =>
            {
                SyncToggleButtons();
                if (_activeCurve != null)
                {
                    string printed = FunctionFamilyAnalyzer.FormatPrintedFormula(_activeCurve);
                    _headerStatusText.Text = editMode
                        ? "拖线改参模式：" + printed + " · 直接拖动函数线条或控制点，右侧参数与左侧公式实时反推联动"
                        : "漫游模式：" + printed + " · 单击拖拽漫游坐标系，双击可切回拖线改参";
                }
            };
            _plotCanvas.CurveDragged += OnPlotCurveDragged;
            Grid.SetRow(_plotCanvas, 1);
            plotLayout.Children.Add(_plotCanvas);

            plotCard.Child = plotLayout;
            Grid.SetRow(plotCard, 0);
            grid.Children.Add(plotCard);

            // Bottom card: ③ Dynamic Parameter Studio
            var paramCard = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(14),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 12, 16, 12),
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(15, 23, 42),
                    BlurRadius = 18,
                    ShadowDepth = 2,
                    Opacity = 0.05
                }
            };

            var paramLayout = new StackPanel();
            var paramHeaderDock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };

            Button resetParamsBtn = CreateTinyButton("复位参数");
            resetParamsBtn.Click += (s, e) => ResetActiveParameters();
            DockPanel.SetDock(resetParamsBtn, Dock.Right);
            paramHeaderDock.Children.Add(resetParamsBtn);

            var paramTitleGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            paramTitleGroup.Children.Add(new TextBlock
            {
                Text = "③ 手动调节函数参数（图像实时同步）",
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            });

            _liveActiveFormulaView = new MathPrintedFormulaView
            {
                FormulaFontSize = 19,
                VerticalAlignment = VerticalAlignment.Center
            };
            paramTitleGroup.Children.Add(_liveActiveFormulaView);
            paramHeaderDock.Children.Add(paramTitleGroup);
            paramLayout.Children.Add(paramHeaderDock);

            _parameterRowsPanel = new StackPanel();
            paramLayout.Children.Add(_parameterRowsPanel);

            // Mathematical insights bar
            var insightBorder = new Border
            {
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(10, 6, 10, 6),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1)
            };
            _mathInsightText = new TextBlock
            {
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                TextWrapping = TextWrapping.Wrap
            };
            insightBorder.Child = _mathInsightText;
            paramLayout.Children.Add(insightBorder);

            paramCard.Child = paramLayout;
            Grid.SetRow(paramCard, 2);
            grid.Children.Add(paramCard);

            return grid;
        }

        private void OnWorkspaceUnloaded(object sender, RoutedEventArgs e)
        {
            _autoRecognizeTimer.Stop();
            if (_recognizeCts != null)
            {
                try { _recognizeCts.Cancel(); }
                catch { }
                _recognizeCts.Dispose();
                _recognizeCts = null;
            }
        }

        private void OnAutoRecognizeTick(object sender, EventArgs e)
        {
            _autoRecognizeTimer.Stop();
            TriggerHandwritingRecognitionAsync();
        }

        private async void TriggerHandwritingRecognitionAsync()
        {
            _autoRecognizeTimer.Stop();
            if (_recognizeCts != null)
            {
                try { _recognizeCts.Cancel(); }
                catch { }
                _recognizeCts.Dispose();
            }
            _recognizeCts = new CancellationTokenSource();
            CancellationToken token = _recognizeCts.Token;

            List<HandwritingStroke2D> strokes = ExtractHandwritingStrokes();
            if (strokes.Count == 0)
            {
                _recognitionStatusText.Text = "手写区为空，请先写下函数公式或点选快捷示例。";
                return;
            }

            _recognitionStatusText.Text = "正在进行本地离线手写识别与公式规整…";
            try
            {
                FunctionRecognitionResult result = await _recognizer.RecognizeStrokesAsync(strokes, token);
                if (token.IsCancellationRequested) return;
                ApplyRecognitionResult(result);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                _recognitionStatusText.Text = "识别过程异常：" + ex.Message;
            }
        }

        private List<HandwritingStroke2D> ExtractHandwritingStrokes()
        {
            var list = new List<HandwritingStroke2D>();
            if (_inkCanvas?.Strokes == null) return list;

            foreach (Stroke stroke in _inkCanvas.Strokes)
            {
                if (stroke?.StylusPoints == null || stroke.StylusPoints.Count == 0) continue;
                var pts = new List<HandwritingPoint2D>(stroke.StylusPoints.Count);
                foreach (StylusPoint sp in stroke.StylusPoints)
                    pts.Add(new HandwritingPoint2D(sp.X, sp.Y));
                list.Add(new HandwritingStroke2D(pts));
            }
            return list;
        }

        private void ApplyRecognitionResult(FunctionRecognitionResult result)
        {
            _candidateChipsPanel.Children.Clear();
            if (result == null || !result.Success || result.Best == null)
            {
                _recognitionStatusText.Text = result?.ErrorMessage ?? "未能识别有效函数，请重写或使用下方输入框微调。";
                return;
            }

            PresentCandidate(result.Best, "识别完成！点击上方标准印刷体卡片即可生成函数图像 →");

            if (result.Candidates.Count > 1)
            {
                _candidateChipsPanel.Children.Add(new TextBlock
                {
                    Text = "候选：",
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 4, 4)
                });
                foreach (FunctionRecognitionCandidate cand in result.Candidates.Take(4))
                {
                    Button chip = CreatePresetChip(cand.PrintedFormula, Color.FromRgb(71, 85, 105));
                    FunctionRecognitionCandidate captured = cand;
                    chip.Click += (s, e) => PresentCandidate(captured, "已切换候选印刷体，点击卡片生成图像 →");
                    _candidateChipsPanel.Children.Add(chip);
                }
            }
        }

        private void PresentCandidate(FunctionRecognitionCandidate candidate, string statusMessage)
        {
            _currentCandidate = candidate;
            if (candidate == null) return;

            _printedFormulaView.Formula = candidate.PrintedFormula;
            _manualFormulaBox.Text = candidate.PrintedFormula;
            _recognitionStatusText.Text = statusMessage;

            (string BadgeLabel, Color Bg, Color Fg) style = GetFamilyStyle(candidate.Family);
            _printedFamilyBadgeText.Text = style.BadgeLabel;
            _printedFamilyBadge.Background = new SolidColorBrush(style.Bg);
            _printedFamilyBadgeText.Foreground = new SolidColorBrush(style.Fg);
        }

        private void ApplyManualFormulaInput()
        {
            string raw = _manualFormulaBox.Text;
            if (string.IsNullOrWhiteSpace(raw)) return;
            FunctionRecognitionResult res = MathHandwritingNormalizer.BuildCandidates(new[] { raw });
            if (res.Success && res.Best != null)
            {
                PresentCandidate(res.Best, "已转换为标准印刷体，点击上方卡片即可生成函数图像 →");
            }
            else
            {
                _recognitionStatusText.Text = "无法解析表达式，请检查括号与变量（示例：y = 2x + 1、y = x^2 - 2x、y = 2sin(x)）。";
            }
        }

        private void UndoInkStroke()
        {
            if (_inkCanvas.Strokes.Count > 0)
            {
                _inkCanvas.Strokes.RemoveAt(_inkCanvas.Strokes.Count - 1);
                if (_inkCanvas.Strokes.Count == 0)
                    _inkPlaceholderText.Visibility = Visibility.Visible;
                else
                    TriggerHandwritingRecognitionAsync();
            }
        }

        private void ClearInkCanvas()
        {
            _autoRecognizeTimer.Stop();
            _inkCanvas.Strokes.Clear();
            _inkPlaceholderText.Visibility = Visibility.Visible;
            _candidateChipsPanel.Children.Clear();
            _recognitionStatusText.Text = "已清空手写板，可重新书写一次、二次或三角函数。";
        }

        private void RefreshCurveTabs()
        {
            _curveTabsPanel.Children.Clear();
            if (_curves.Count == 0)
            {
                _curveTabsPanel.Children.Add(new TextBlock
                {
                    Text = "当前尚未绘制曲线",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                    VerticalAlignment = VerticalAlignment.Center
                });
                return;
            }

            foreach (FunctionCurveState curve in _curves)
            {
                bool active = curve.Id == _activeCurve?.Id;
                Color c = ParseColor(curve.ColorHex);

                var pill = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Margin = new Thickness(0, 0, 6, 0),
                    Padding = new Thickness(8, 3, 6, 3),
                    Background = new SolidColorBrush(active
                        ? Color.FromArgb(26, c.R, c.G, c.B)
                        : Colors.White),
                    BorderBrush = new SolidColorBrush(active ? c : Color.FromRgb(203, 213, 225)),
                    BorderThickness = new Thickness(active ? 1.5 : 1),
                    Cursor = Cursors.Hand
                };

                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(c),
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                row.Children.Add(new TextBlock
                {
                    Text = FunctionFamilyAnalyzer.FormatPrintedFormula(curve),
                    FontFamily = new FontFamily("Cambria Math, Georgia, Microsoft YaHei UI"),
                    FontSize = 12.5,
                    FontWeight = active ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                    VerticalAlignment = VerticalAlignment.Center
                });

                var closeBtn = new Button
                {
                    Content = "×",
                    FontSize = 12,
                    Width = 18,
                    Height = 18,
                    Margin = new Thickness(5, 0, 0, 0),
                    Padding = new Thickness(0),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                    Cursor = Cursors.Hand
                };
                string idToRemove = curve.Id;
                closeBtn.Click += (s, e) =>
                {
                    e.Handled = true;
                    _curves.RemoveAll(item => item.Id == idToRemove);
                    if (_activeCurve?.Id == idToRemove)
                        _activeCurve = _curves.LastOrDefault();
                    _plotCanvas.SetCurves(_curves, _activeCurve?.Id);
                    RefreshCurveTabs();
                    RebuildParameterStudio();
                };
                row.Children.Add(closeBtn);

                pill.Child = row;
                FunctionCurveState targetCurve = curve;
                pill.MouseLeftButtonUp += (s, e) =>
                {
                    _activeCurve = targetCurve;
                    _plotCanvas.ActiveCurveId = targetCurve.Id;
                    RefreshCurveTabs();
                    RebuildParameterStudio();
                };
                _curveTabsPanel.Children.Add(pill);
            }
        }

        private void RebuildParameterStudio()
        {
            _parameterRowsPanel.Children.Clear();
            _paramSliders.Clear();
            _paramValueLabels.Clear();

            if (_activeCurve == null)
            {
                _liveActiveFormulaView.Formula = string.Empty;
                _mathInsightText.Text = "点击左侧标准印刷体卡片生成函数图像后，此处将显示对应的动态参数滑块。";
                return;
            }

            List<FunctionParameterSpec> specs = _activeCurve.Parameters ?? new List<FunctionParameterSpec>();
            Color curveColor = ParseColor(_activeCurve.ColorHex);
            _liveActiveFormulaView.AccentBrush = new SolidColorBrush(curveColor);

            if (specs.Count == 0)
            {
                _parameterRowsPanel.Children.Add(new TextBlock
                {
                    Text = "当前表达式为一般函数形式，可直接缩放、平移坐标系观察图像特征。",
                    FontSize = 12.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                    Margin = new Thickness(0, 6, 0, 4)
                });
            }
            else
            {
                foreach (FunctionParameterSpec spec in specs)
                {
                    _parameterRowsPanel.Children.Add(BuildParameterRow(spec, curveColor));
                }
            }

            UpdateLiveCurveVisuals();
        }

        private UIElement BuildParameterRow(FunctionParameterSpec spec, Color accentColor)
        {
            double currentVal = _activeCurve.GetParam(spec.Name, spec.DefaultValue);
            double minVal = Math.Min(spec.Minimum, currentVal - spec.Step * 4);
            double maxVal = Math.Max(spec.Maximum, currentVal + spec.Step * 4);

            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(146) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });

            // Symbol + Chinese label
            var labelStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            labelStack.Children.Add(new TextBlock
            {
                Text = spec.DisplaySymbol,
                FontFamily = new FontFamily("Cambria Math, Georgia"),
                FontStyle = FontStyles.Italic,
                FontWeight = FontWeights.Bold,
                FontSize = 16,
                Foreground = new SolidColorBrush(accentColor),
                Width = 22,
                VerticalAlignment = VerticalAlignment.Center
            });
            labelStack.Children.Add(new TextBlock
            {
                Text = spec.Description,
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(labelStack, 0);
            row.Children.Add(labelStack);

            // Minus button
            Button minusBtn = CreateStepButton("−");
            Grid.SetColumn(minusBtn, 1);
            row.Children.Add(minusBtn);

            // Slider
            var slider = new Slider
            {
                Minimum = minVal,
                Maximum = maxVal,
                Value = currentVal,
                SmallChange = spec.Step,
                LargeChange = spec.Step * 5,
                TickFrequency = spec.Step,
                IsSnapToTickEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 0),
                Height = 26
            };
            Grid.SetColumn(slider, 2);
            row.Children.Add(slider);

            // Plus button
            Button plusBtn = CreateStepButton("+");
            Grid.SetColumn(plusBtn, 3);
            row.Children.Add(plusBtn);

            // Numeric readout pill
            var valueBadge = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                Padding = new Thickness(6, 3, 6, 3),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var valueText = new TextBlock
            {
                Text = FormatParamValue(spec.Name, currentVal),
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            valueBadge.Child = valueText;
            Grid.SetColumn(valueBadge, 4);
            row.Children.Add(valueBadge);

            _paramSliders[spec.Name] = slider;
            _paramValueLabels[spec.Name] = valueText;

            string pName = spec.Name;
            double step = spec.Step;
            slider.ValueChanged += (s, e) =>
            {
                if (_suppressSliderEvents || _activeCurve == null) return;
                double v = Math.Round(e.NewValue / step) * step;
                if (Math.Abs(v) < 1e-6) v = 0;
                _activeCurve.SetParam(pName, v);
                valueText.Text = FormatParamValue(pName, v);
                UpdateLiveCurveVisuals();
            };

            minusBtn.Click += (s, e) => slider.Value = Math.Max(slider.Minimum, Math.Round((slider.Value - step) / step) * step);
            plusBtn.Click += (s, e) => slider.Value = Math.Min(slider.Maximum, Math.Round((slider.Value + step) / step) * step);

            // For trigonometric phase φ ("p"), attach 1-tap classroom phase preset pills (−π, −π/2, −π/4, 0, π/4, π/2, π)
            if (string.Equals(spec.Name, "p", StringComparison.Ordinal) && _activeCurve?.Family == FunctionFamily.Trigonometric)
            {
                var container = new StackPanel();
                container.Children.Add(row);

                var phaseBar = new WrapPanel { Margin = new Thickness(146, 2, 0, 2) };
                (string Label, double Val)[] phasePresets =
                {
                    ("−π", -Math.PI),
                    ("−π/2", -Math.PI / 2.0),
                    ("−π/4", -Math.PI / 4.0),
                    ("0", 0.0),
                    ("π/4", Math.PI / 4.0),
                    ("π/2", Math.PI / 2.0),
                    ("π", Math.PI)
                };
                foreach (var preset in phasePresets)
                {
                    Button pill = CreateTinyButton(preset.Label);
                    pill.Padding = new Thickness(7, 2, 7, 2);
                    pill.Margin = new Thickness(0, 0, 4, 2);
                    pill.FontSize = 11;
                    double targetVal = preset.Val;
                    pill.Click += (s, e) => SetActiveParameter("p", targetVal);
                    phaseBar.Children.Add(pill);
                }
                container.Children.Add(phaseBar);
                return container;
            }

            return row;
        }

        private void ResetActiveParameters()
        {
            if (_activeCurve == null) return;
            _activeCurve.ResetParameters();
            List<FunctionParameterSpec> specs = _activeCurve.Parameters ?? new List<FunctionParameterSpec>();
            foreach (FunctionParameterSpec spec in specs)
            {
                SetActiveParameter(spec.Name, spec.DefaultValue);
            }
            UpdateLiveCurveVisuals();
            _plotCanvas.ResetViewportForActiveCurve();
            SyncToggleButtons();
        }

        private void OnPlotCurveDragged(FunctionCurveState curve)
        {
            if (curve == null || _activeCurve == null || curve.Id != _activeCurve.Id)
                return;

            // 1. Reverse-sync parameter sliders and numeric badges (expanding bounds seamlessly if dragged far)
            if (curve.Parameters != null)
            {
                _suppressSliderEvents = true;
                try
                {
                    foreach (FunctionParameterSpec spec in curve.Parameters)
                    {
                        double val = spec.Value;
                        if (_paramSliders.TryGetValue(spec.Name, out Slider slider))
                        {
                            if (val < slider.Minimum)
                                slider.Minimum = Math.Floor(val - spec.Step * 10);
                            if (val > slider.Maximum)
                                slider.Maximum = Math.Ceiling(val + spec.Step * 10);
                            slider.Value = val;
                        }
                        if (_paramValueLabels.TryGetValue(spec.Name, out TextBlock lbl))
                        {
                            lbl.Text = FormatParamValue(spec.Name, val);
                        }
                    }
                }
                finally
                {
                    _suppressSliderEvents = false;
                }
            }

            // 2. Reverse-sync printed formulas across plot chip, parameter header, left printed card, and formula box
            string printed = FunctionFamilyAnalyzer.FormatPrintedFormula(curve);
            _liveActiveFormulaView.Formula = printed;
            _printedFormulaView.Formula = printed;
            _manualFormulaBox.Text = printed;
            _currentCandidate = new FunctionRecognitionCandidate(
                printed,
                curve.TemplateExpression,
                printed,
                curve.Family,
                1.0,
                curve.Clone());

            RefreshCurveTabs();
            _mathInsightText.Text = BuildMathInsightSummary(curve);
            _headerStatusText.Text = "拖线联动中：" + printed + " · 拖动线条实时反推函数表达式与参数";
        }

        private void UpdateLiveCurveVisuals()
        {
            if (_activeCurve == null) return;
            string printed = FunctionFamilyAnalyzer.FormatPrintedFormula(_activeCurve);
            _liveActiveFormulaView.Formula = printed;
            _printedFormulaView.Formula = printed;
            _manualFormulaBox.Text = printed;
            if (_currentCandidate != null)
            {
                _currentCandidate = new FunctionRecognitionCandidate(
                    printed,
                    _activeCurve.TemplateExpression,
                    printed,
                    _activeCurve.Family,
                    1.0,
                    _activeCurve.Clone());
            }
            _plotCanvas.RefreshPlot();
            RefreshCurveTabs();
            _mathInsightText.Text = BuildMathInsightSummary(_activeCurve);
        }

        private static string BuildMathInsightSummary(FunctionCurveState curve)
        {
            switch (curve.Family)
            {
                case FunctionFamily.Linear:
                {
                    double k = curve.GetParam("k", 1);
                    double b = curve.GetParam("b", 0);
                    string mono = Math.Abs(k) < 1e-6 ? "常函数（平行于 x 轴）" : (k > 0 ? "单调递增" : "单调递减");
                    string root = Math.Abs(k) > 1e-6
                        ? $"x 轴交点 ({(-b / k).ToString("0.##", CultureInfo.InvariantCulture).Replace("-", "−")}, 0)"
                        : "无 x 轴交点";
                    return $"一次函数特征：斜率 k = {FormatParamValue("k", k)}（{mono}） · y 轴截距 (0, {FormatParamValue("b", b)}) · {root}";
                }
                case FunctionFamily.Quadratic:
                {
                    double a = curve.GetParam("a", 1);
                    double b = curve.GetParam("b", 0);
                    double c = curve.GetParam("c", 0);
                    if (Math.Abs(a) < 1e-6)
                        return "当前 a = 0，图像已退化为直线 y = bx + c。";
                    double vx = -b / (2 * a);
                    double vy = a * vx * vx + b * vx + c;
                    double delta = b * b - 4 * a * c;
                    string opening = a > 0 ? "开口向上（有最小值）" : "开口向下（有最大值）";
                    string rootsInfo = delta > 1e-6 ? "与 x 轴有 2 个交点" : (Math.Abs(delta) <= 1e-6 ? "与 x 轴相切（1 个交点）" : "与 x 轴无实交点");
                    return $"二次函数特征：{opening} · 顶点 ({FormatNumber(vx)}, {FormatNumber(vy)}) · 对称轴 x = {FormatNumber(vx)} · 判别式 Δ = {FormatNumber(delta)}（{rootsInfo}）";
                }
                case FunctionFamily.Trigonometric:
                {
                    double amp = curve.GetParam("A", 1);
                    double w = curve.GetParam("w", 1);
                    double p = curve.GetParam("p", 0);
                    double k = curve.GetParam("k", 0);
                    string period = Math.Abs(w) > 1e-6
                        ? (curve.TrigKind == "tan" ? $"π/{FormatNumber(Math.Abs(w))}" : $"2π/{FormatNumber(Math.Abs(w))}")
                        : "∞";
                    if (Math.Abs(Math.Abs(w) - 1.0) < 1e-6)
                        period = curve.TrigKind == "tan" ? "π" : "2π";
                    string range = curve.TrigKind == "tan"
                        ? "值域 R（含垂直渐近线）"
                        : $"值域 [{FormatNumber(k - Math.Abs(amp))}, {FormatNumber(k + Math.Abs(amp))}]";
                    return $"三角函数特征：振幅 |A| = {FormatNumber(Math.Abs(amp))} · 最小正周期 T = {period} · 初相 φ = {FormatParamValue("p", p)} · {range}";
                }
                default:
                    if (FunctionFamilyAnalyzer.IsParameterizedCubic(curve))
                    {
                        double a = curve.GetParam("a", 1);
                        double d = curve.GetParam("d", 0);
                        return $"三次函数特征：三次项系数 a = {FormatNumber(a)} · y 轴截距 (0, {FormatNumber(d)}) · 可拖滑块或曲线两侧直接调节系数与常数";
                    }
                    return "已绘制函数图像，单击拖拽可漫游坐标系，双击或点击「拖线改参」可拖动曲线实时反推公式。";
            }
        }

        private void SyncToggleButtons()
        {
            _themeToggleButton.Content = _plotCanvas.IsDarkBoard ? "浅色白板背景" : "黑板深色背景";
            _piTickToggleButton.Content = _plotCanvas.Viewport.UsePiTicks ? "π 刻度: 开" : "π 刻度: 关";
            _keyPointToggleButton.Content = _plotCanvas.ShowKeyPoints ? "关键点: 开" : "关键点: 关";
            if (_panModeSegmentButton != null && _dragModeSegmentButton != null)
            {
                bool edit = _plotCanvas.IsCurveEditMode;
                _panModeSegmentButton.Background = new SolidColorBrush(!edit ? Color.FromRgb(37, 99, 235) : Colors.Transparent);
                _panModeSegmentButton.Foreground = new SolidColorBrush(!edit ? Colors.White : Color.FromRgb(71, 85, 105));
                _dragModeSegmentButton.Background = new SolidColorBrush(edit ? Color.FromRgb(37, 99, 235) : Colors.Transparent);
                _dragModeSegmentButton.Foreground = new SolidColorBrush(edit ? Colors.White : Color.FromRgb(71, 85, 105));
            }
        }

        private static FunctionRecognitionCandidate BuildCandidateFromExpression(string expr)
        {
            if (string.IsNullOrWhiteSpace(expr)) return null;
            FunctionRecognitionResult res = MathHandwritingNormalizer.BuildCandidates(new[] { expr });
            return res.Best;
        }

        private static (string, Color, Color) GetFamilyStyle(FunctionFamily family)
        {
            switch (family)
            {
                case FunctionFamily.Linear:
                    return ("一次函数", Color.FromRgb(239, 246, 255), Color.FromRgb(29, 78, 216));
                case FunctionFamily.Quadratic:
                    return ("二次函数", Color.FromRgb(255, 247, 237), Color.FromRgb(194, 65, 12));
                case FunctionFamily.Trigonometric:
                    return ("三角函数", Color.FromRgb(236, 253, 245), Color.FromRgb(4, 120, 87));
                default:
                    return ("通用函数", Color.FromRgb(245, 243, 255), Color.FromRgb(109, 40, 217));
            }
        }

        private static string FormatParamValue(string name, double value)
        {
            if (Math.Abs(value) < 1e-6) return "0";
            if (string.Equals(name, "p", StringComparison.Ordinal))
            {
                (double Target, string Label)[] specials =
                {
                    (-2 * Math.PI, "−2π"), (-Math.PI, "−π"), (-Math.PI / 2.0, "−π/2"),
                    (-Math.PI / 3.0, "−π/3"), (-Math.PI / 4.0, "−π/4"), (-Math.PI / 6.0, "−π/6"),
                    (Math.PI / 6.0, "π/6"), (Math.PI / 4.0, "π/4"), (Math.PI / 3.0, "π/3"),
                    (Math.PI / 2.0, "π/2"), (Math.PI, "π"), (2 * Math.PI, "2π")
                };
                foreach (var sp in specials)
                {
                    if (Math.Abs(value - sp.Target) < 0.006) return sp.Label;
                }
            }
            return value.ToString("0.##", CultureInfo.InvariantCulture).Replace("-", "−");
        }

        private static string FormatNumber(double value)
        {
            if (Math.Abs(value) < 1e-6) return "0";
            return value.ToString("0.##", CultureInfo.InvariantCulture).Replace("-", "−");
        }

        private static Color ParseColor(string hex)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(hex) && ColorConverter.ConvertFromString(hex) is Color c)
                    return c;
            }
            catch
            {
            }
            return Color.FromRgb(37, 99, 235);
        }

        private static Button CreatePrimaryButton(string text)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(14, 7, 14, 7),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btn.Template = BuildRoundedButtonTemplate(9);
            return btn;
        }

        private static Button CreateSecondaryButton(string text)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(12, 7, 12, 7),
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            btn.Template = BuildRoundedButtonTemplate(9);
            return btn;
        }

        private static Button CreateTinyButton(string text)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(9, 4, 9, 4),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            btn.Template = BuildRoundedButtonTemplate(7);
            return btn;
        }

        private static Button CreateAccentTinyButton(string text)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(10, 4, 10, 4),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btn.Template = BuildRoundedButtonTemplate(7);
            return btn;
        }

        private static Button CreateStepButton(string text)
        {
            var btn = new Button
            {
                Content = text,
                Width = 28,
                Height = 26,
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            btn.Template = BuildRoundedButtonTemplate(7);
            return btn;
        }

        private static Button CreatePresetChip(string label, Color tint)
        {
            var btn = new Button
            {
                Content = label,
                Margin = new Thickness(0, 0, 5, 5),
                Padding = new Thickness(8, 4, 8, 4),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(tint),
                Background = new SolidColorBrush(Color.FromArgb(18, tint.R, tint.G, tint.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(72, tint.R, tint.G, tint.B)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            btn.Template = BuildRoundedButtonTemplate(12);
            return btn;
        }

        private static ControlTemplate BuildRoundedButtonTemplate(double radius)
        {
            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.Name = "BtnBorder";
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            borderFactory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            borderFactory.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            borderFactory.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            borderFactory.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(presenter);

            template.VisualTree = borderFactory;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88, "BtnBorder"));
            template.Triggers.Add(hoverTrigger);

            var pressTrigger = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
            pressTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.74, "BtnBorder"));
            template.Triggers.Add(pressTrigger);

            return template;
        }
    }
}
