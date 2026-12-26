using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using FunctionGraph.Core.MathEngine;
using FunctionGraph.Core.Models;
using FunctionGraph.Core.Recognition;

namespace FunctionGraph.Wpf
{
    /// <summary>
    /// Streamlined single-window Seewo-inspired K12 Function Tool ("fx 数学函数"):
    /// - Upper row (~54% height): Left crisp coordinate plane (with recognized standard printed formula
    ///   overlay at bottom-left, Ticks/Grid/Reset/Zoom pills at bottom-right, and double-click drag-to-edit)
    ///   + Right 2-column horizontal quick-function gallery & History.
    /// - Lower row (~46% height): Two spacious side-by-side cards:
    ///   (1) Extra-wide handwriting canvas (auto-recognizes after 1.8s and immediately plots!),
    ///   (2) Dynamic parameter sliders + single primary [插入] button.
    /// </summary>
    public sealed class FunctionToolWorkspace : UserControl
    {
        private static readonly string[] CurvePalette =
        {
            "#EF4444", // Crisp Coral Red
            "#2563EB", // Sapphire Blue
            "#059669", // Emerald Green
            "#EA580C", // Warm Amber-Orange
            "#9333EA"  // Royal Violet
        };

        private static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI");

        private readonly WindowsInkMathRecognizer _recognizer = new WindowsInkMathRecognizer();
        private readonly DispatcherTimer _autoRecognizeTimer;
        private readonly List<FunctionCurveState> _curves = new List<FunctionCurveState>();
        private readonly List<FunctionCurveState> _formulaHistory = new List<FunctionCurveState>();
        private readonly List<(Button Tile, string Expr)> _galleryTiles = new List<(Button, string)>();
        private readonly Dictionary<string, Slider> _paramSliders = new Dictionary<string, Slider>(StringComparer.Ordinal);
        private readonly Dictionary<string, TextBox> _paramValueBoxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        private readonly HashSet<TextBox> _editedParameterValueBoxes = new HashSet<TextBox>();
        private readonly HashSet<TextBox> _programmaticParameterValueBoxUpdates = new HashSet<TextBox>();

        private InkCanvas _inkCanvas;
        private TextBlock _inkPlaceholderText;
        private TextBlock _recognitionStatusText;
        private Button _printedFormulaOverlayButton;
        private MathPrintedFormulaView _printedFormulaView;
        private TextBlock _printedFamilyBadgeText;
        private Border _printedFamilyBadge;
        private Ellipse _plotFormulaColorDot;
        private WrapPanel _candidateChipsPanel;
        private DockPanel _manualEditRow;
        private TextBox _manualFormulaBox;

        private FunctionPlotCanvas _plotCanvas;
        private Button _plotTicksButton;
        private Button _plotGridButton;
        private Path _plotTicksIcon;
        private Path _plotGridIcon;
        private StackPanel _parameterRowsPanel;
        private TextBlock _mathInsightText;
        private Button _insertButton;
        private Button _themeToggleButton;
        private Button _piTickToggleButton;
        private Button _keyPointToggleButton;
        private Button _panModeSegmentButton;
        private Button _dragModeSegmentButton;
        private TextBlock _headerStatusText;
        private Popup _historyPopup;
        private StackPanel _historyListPanel;
        private Button _paramRangeButton;
        private Popup _paramRangePopup;
        private TextBox _rangeMinBox;
        private TextBox _rangeMaxBox;

        private FunctionRecognitionCandidate _currentCandidate;
        private FunctionCurveState _activeCurve;
        private string _selectedGalleryExpr;
        private bool _suppressSliderEvents;
        private int _colorCursor;
        private CancellationTokenSource _recognizeCts;

        public event Action<FunctionCurveState> InsertCurveToBoardRequested;
        public event Action<byte[], string> SnapshotToBoardRequested;
        public event Action CloseRequested;
        public event Action TitleBarDragRequested;

        public FunctionToolWorkspace()
        {
            FontFamily = UiFont;
            Background = new SolidColorBrush(Color.FromRgb(245, 247, 251));
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            // Comfortable automatic recognition ~1.8s after user finishes writing, then immediately plots
            _autoRecognizeTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(1800)
            };
            _autoRecognizeTimer.Tick += OnAutoRecognizeTick;
            Unloaded += OnWorkspaceUnloaded;

            Content = BuildLayout();

            _selectedGalleryExpr = "y = x^2 - 2x - 3";
            PresentCandidate(BuildCandidateFromExpression("y = x^2 - 2x - 3"), "写完停笔自动转写并直接绘图");
            ClickPrintedFormulaToPlot();
            UpdateGallerySelectionVisuals();
        }

        public FunctionCurveState ActiveCurve => _activeCurve;
        public FunctionPlotCanvas PlotCanvas => _plotCanvas;
        public IReadOnlyList<FunctionCurveState> Curves => _curves;
        public FunctionRecognitionCandidate CurrentRecognizedCandidate => _currentCandidate;

        public void LoadFormula(string expression, bool autoPlot = true)
        {
            CancelPendingRecognition();
            FunctionRecognitionCandidate candidate = BuildCandidateFromExpression(expression);
            if (candidate == null) return;
            PresentCandidate(candidate, "已转写标准印刷体");
            if (autoPlot)
                ClickPrintedFormulaToPlot();
        }

        public void LoadCurveState(FunctionCurveState curveState, FunctionViewportState viewportOverride = null)
        {
            if (curveState == null) return;
            CancelPendingRecognition();
            _selectedGalleryExpr = null;
            UpdateGallerySelectionVisuals();
            _plotCanvas.IsCurveEditMode = false;
            FunctionCurveState clone = curveState.Clone();
            _curves.Clear();
            _curves.Add(clone);
            _activeCurve = clone;
            _plotCanvas.ShowKeyPoints = clone.ShowKeyPoints;
            _plotCanvas.SetCurves(_curves, clone.Id);
            FunctionViewportState vp;
            if (viewportOverride != null &&
                viewportOverride.XMax > viewportOverride.XMin &&
                viewportOverride.YMax > viewportOverride.YMin)
            {
                vp = viewportOverride.Clone();
            }
            else
            {
                vp = FunctionFamilyAnalyzer.BuildRecommendedViewport(clone, _plotCanvas.IsDarkBoard);
                vp.ShowGrid = _plotCanvas.Viewport?.ShowGrid ?? true;
                vp.ShowAxisTicks = _plotCanvas.Viewport?.ShowAxisTicks ?? true;
            }
            _plotCanvas.Viewport = vp;
            PresentCandidate(new FunctionRecognitionCandidate(
                clone.TemplateExpression,
                clone.TemplateExpression,
                FunctionFamilyAnalyzer.FormatPrintedFormula(clone),
                clone.Family,
                1.0,
                clone.Clone()), "已载入白板函数，可拖动滑块或曲线实时调参");
            RecordHistory(clone);
            RebuildParameterStudio();
            SyncToggleButtons();
        }

        public FunctionRecognitionResult RecognizeFromRawHypotheses(
            IEnumerable<string> rawHypotheses,
            IReadOnlyList<HandwritingStroke2D> strokes = null)
        {
            FunctionRecognitionResult result = MathHandwritingNormalizer.BuildCandidates(rawHypotheses, strokes);
            ApplyRecognitionResult(result);
            return result;
        }

        public FunctionCurveState ClickPrintedFormulaToPlot()
        {
            if (_currentCandidate?.CurveState == null) return null;

            FunctionCurveState next = _currentCandidate.CurveState.Clone();
            next.Id = Guid.NewGuid().ToString("N");
            next.ColorHex = CurvePalette[_colorCursor % CurvePalette.Length];
            next.ShowKeyPoints = _plotCanvas.ShowKeyPoints;
            _colorCursor++;

            string targetPrinted = FunctionFamilyAnalyzer.FormatPrintedFormula(next);
            _curves.Clear();
            _curves.Add(next);
            _activeCurve = next;

            bool keepGrid = _plotCanvas.Viewport?.ShowGrid ?? true;
            bool keepTicks = _plotCanvas.Viewport?.ShowAxisTicks ?? true;
            FunctionViewportState vp = FunctionFamilyAnalyzer.BuildRecommendedViewport(_activeCurve, _plotCanvas.IsDarkBoard);
            vp.ShowGrid = keepGrid;
            vp.ShowAxisTicks = keepTicks;

            _plotCanvas.IsCurveEditMode = false;
            _plotCanvas.SetCurves(_curves, _activeCurve.Id);
            _plotCanvas.Viewport = vp;
            RecordHistory(next);
            SyncToggleButtons();
            RebuildParameterStudio();
            _headerStatusText.Text = "已绘制 " + targetPrinted + " · 单击漫游，双击拖线改参";
            return _activeCurve;
        }

        public void SetActiveParameter(string parameterName, double value)
        {
            if (_activeCurve == null || string.IsNullOrWhiteSpace(parameterName)) return;
            if (double.IsNaN(value) || double.IsInfinity(value)) return;
            _activeCurve.SetParamExpanding(parameterName, value);
            FunctionParameterSpec spec = _activeCurve.Parameters?.FirstOrDefault(
                p => string.Equals(p.Name, parameterName, StringComparison.Ordinal));
            double actual = spec != null ? spec.Value : _activeCurve.GetParam(parameterName);
            if (_paramSliders.TryGetValue(parameterName, out Slider slider))
            {
                _suppressSliderEvents = true;
                try
                {
                    if (spec != null)
                    {
                        if (spec.Minimum < slider.Minimum) slider.Minimum = spec.Minimum;
                        if (spec.Maximum > slider.Maximum) slider.Maximum = spec.Maximum;
                        double step = spec.Step > 0 ? spec.Step : 0.1;
                        slider.LargeChange = Math.Max(step * 5, (slider.Maximum - slider.Minimum) / 20.0);
                        slider.ToolTip = $"拖动调节（当前范围：{FormatNumber(slider.Minimum)} ~ {FormatNumber(slider.Maximum)}）";
                    }
                    else
                    {
                        if (actual < slider.Minimum) slider.Minimum = Math.Floor(actual - 5);
                        if (actual > slider.Maximum) slider.Maximum = Math.Ceiling(actual + 5);
                    }
                    slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, actual));
                }
                finally
                {
                    _suppressSliderEvents = false;
                }
            }
            if (_paramValueBoxes.TryGetValue(parameterName, out TextBox box))
                SetParameterValueBoxText(box, FormatParamValue(parameterName, actual));

            UpdateParameterRangeButtonLabel();
            UpdateLiveCurveVisuals();
        }

        public void SetActiveParameterRange(double minimum, double maximum)
        {
            if (_activeCurve == null || double.IsNaN(minimum) || double.IsInfinity(minimum) ||
                double.IsNaN(maximum) || double.IsInfinity(maximum) || maximum <= minimum)
                return;
            _activeCurve.SetAllParameterRanges(minimum, maximum, preservePositiveFrequency: true);
            RebuildParameterStudio();
        }

        public byte[] RenderPlotSnapshotPng(double dpiScale = 2.0)
        {
            return _plotCanvas.RenderSnapshot(dpiScale);
        }

        public void RequestSnapshotToBoard(double dpiScale = 2.0)
        {
            byte[] png = _plotCanvas.RenderSnapshot(dpiScale);
            string title = _activeCurve != null ? FunctionFamilyAnalyzer.FormatPrintedFormula(_activeCurve) : "函数图像";
            SnapshotToBoardRequested?.Invoke(png, title);
        }

        private UIElement BuildLayout()
        {
            var root = new Grid { Background = new SolidColorBrush(Color.FromRgb(245, 247, 251)) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) }); // Top Seewo header
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(54, GridUnitType.Star), MinHeight = 290 }); // Upper: Plot + Quick Gallery
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46, GridUnitType.Star), MinHeight = 260 }); // Lower: Huge Handwriting + Sliders

            UIElement header = BuildTopHeader();
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            UIElement upperSection = BuildUpperGraphAndGalleryRow();
            Grid.SetRow(upperSection, 1);
            root.Children.Add(upperSection);

            UIElement lowerSection = BuildLowerWorkflowRow();
            Grid.SetRow(lowerSection, 2);
            root.Children.Add(lowerSection);

            return root;
        }

        private UIElement BuildTopHeader()
        {
            var bar = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(236, 243, 251)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(219, 231, 245)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 0, 10, 0)
            };
            bar.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed && e.ClickCount == 1)
                    TitleBarDragRequested?.Invoke();
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock
            {
                Text = "fx",
                FontFamily = new FontFamily("Cambria Math, Georgia"),
                FontStyle = FontStyles.Italic,
                FontWeight = FontWeights.Bold,
                FontSize = 18,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                Margin = new Thickness(0, 0, 7, 1),
                VerticalAlignment = VerticalAlignment.Center
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = "数学函数",
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                VerticalAlignment = VerticalAlignment.Center
            });

            bool inkOk = WindowsInkMathRecognizer.IsInkRecognizerAvailable(out _);
            _headerStatusText = new TextBlock
            {
                Text = inkOk ? "离线手写自动识别绘图就绪" : "公式识别与动态调参就绪",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                Margin = new Thickness(14, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleStack.Children.Add(_headerStatusText);
            Grid.SetColumn(titleStack, 0);
            grid.Children.Add(titleStack);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var modeSegmentBorder = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Background = Brushes.White,
                Padding = new Thickness(2),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var modeSegmentStack = new StackPanel { Orientation = Orientation.Horizontal };
            _panModeSegmentButton = new Button
            {
                Content = "漫游",
                Padding = new Thickness(9, 2, 9, 2),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            _panModeSegmentButton.Template = BuildRoundedButtonTemplate(4);
            _panModeSegmentButton.Click += (s, e) => _plotCanvas.IsCurveEditMode = false;

            _dragModeSegmentButton = new Button
            {
                Content = "拖线改参",
                Padding = new Thickness(9, 2, 9, 2),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            _dragModeSegmentButton.Template = BuildRoundedButtonTemplate(4);
            _dragModeSegmentButton.Click += (s, e) =>
            {
                if (_activeCurve != null) _plotCanvas.IsCurveEditMode = true;
            };
            modeSegmentStack.Children.Add(_panModeSegmentButton);
            modeSegmentStack.Children.Add(_dragModeSegmentButton);
            modeSegmentBorder.Child = modeSegmentStack;
            actions.Children.Add(modeSegmentBorder);

            _piTickToggleButton = CreateTinyButton("π 刻度");
            _piTickToggleButton.Margin = new Thickness(0, 0, 5, 0);
            _piTickToggleButton.Click += (s, e) =>
            {
                _plotCanvas.Viewport.UsePiTicks = !_plotCanvas.Viewport.UsePiTicks;
                _plotCanvas.RefreshPlot();
                SyncToggleButtons();
            };
            actions.Children.Add(_piTickToggleButton);

            _keyPointToggleButton = CreateTinyButton("关键点");
            _keyPointToggleButton.Margin = new Thickness(0, 0, 5, 0);
            _keyPointToggleButton.Click += (s, e) =>
            {
                _plotCanvas.ShowKeyPoints = !_plotCanvas.ShowKeyPoints;
                if (_activeCurve != null) _activeCurve.ShowKeyPoints = _plotCanvas.ShowKeyPoints;
                UpdateLiveCurveVisuals();
                SyncToggleButtons();
            };
            actions.Children.Add(_keyPointToggleButton);

            _themeToggleButton = CreateTinyButton("深色黑板");
            _themeToggleButton.Margin = new Thickness(0, 0, 8, 0);
            _themeToggleButton.Click += (s, e) =>
            {
                _plotCanvas.IsDarkBoard = !_plotCanvas.IsDarkBoard;
                SyncToggleButtons();
            };
            actions.Children.Add(_themeToggleButton);

            var closeBtn = new Button
            {
                Content = "✕",
                Width = 30,
                Height = 30,
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "关闭"
            };
            closeBtn.Template = BuildRoundedButtonTemplate(6);
            closeBtn.Click += (s, e) => CloseRequested?.Invoke();
            actions.Children.Add(closeBtn);

            Grid.SetColumn(actions, 2);
            grid.Children.Add(actions);

            bar.Child = grid;
            return bar;
        }

        private UIElement BuildUpperGraphAndGalleryRow()
        {
            var outer = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Single-row icon-only quick function strip
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Full-width coordinate plane

            // Top compact icon-only function strip (no Chinese text labels; tooltips on hover)
            var stripBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(250, 251, 253)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 5, 12, 5)
            };
            var stripDock = new DockPanel();

            var historyBtn = new Button
            {
                Content = CreateVectorIcon("M8,3.2 A4.8,4.8 0 1,1 3.2,8 A4.8,4.8 0 0,1 8,3.2 M8,5.2 L8,8.2 L10.2,9.5"),
                Width = 34,
                Height = 32,
                Padding = new Thickness(0),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = "历史记录"
            };
            historyBtn.Template = BuildRoundedButtonTemplate(6);

            _historyListPanel = new StackPanel { MinWidth = 220 };
            var historyPopupCard = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8),
                Child = _historyListPanel
            };
            _historyPopup = new Popup
            {
                PlacementTarget = historyBtn,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = historyPopupCard
            };
            historyBtn.Click += (s, e) =>
            {
                RebuildHistoryPopup();
                _historyPopup.IsOpen = !_historyPopup.IsOpen;
            };
            DockPanel.SetDock(historyBtn, Dock.Right);
            stripDock.Children.Add(historyBtn);

            var iconRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            (string TooltipTitle, string Expr, string IconCurvePath)[] galleryItems =
            {
                ("一次函数  y = x", "y = x", "M4,24 L26,4"),
                ("二次函数  y = x² − 2x − 3", "y = x^2 - 2x - 3", "M4,5 Q15,31 26,5"),
                ("三次函数  y = x³ + x² + 1", "y = x^3 + x^2 + 1", "M4,25 C10,9 20,21 26,4"),
                ("幂函数  y = √x", "y = x^0.5", "M15,15 Q18,8 27,6"),
                ("对数函数  y = ln(x)", "y = ln(x)", "M17,26 Q18,12 27,8"),
                ("指数函数  y = 2ˣ", "y = 2^x", "M3,14 Q17,14 23,4"),
                ("对勾函数  y = x + 1/x", "y = x + 1/x", "M3,25 Q10,18 12,26 M17,3 Q19,12 27,4"),
                ("正弦函数  y = sin(x)", "y = sin(x)", "M2,15 C6,5 11,5 15,15 C19,25 24,25 28,15"),
                ("余弦函数  y = cos(x)", "y = cos(x)", "M2,8 C7,8 11,22 15,22 C19,22 23,8 28,8"),
                ("正切函数  y = tan(x)", "y = tan(x)", "M8,26 C13,18 17,12 22,3")
            };

            _galleryTiles.Clear();
            foreach (var item in galleryItems)
            {
                string expr = item.Expr;
                Button tile = BuildIconOnlyGalleryTile(item.TooltipTitle, item.IconCurvePath);
                tile.Click += (s, e) =>
                {
                    CancelPendingRecognition();
                    _selectedGalleryExpr = expr;
                    UpdateGallerySelectionVisuals();
                    FunctionRecognitionCandidate cand = BuildCandidateFromExpression(expr);
                    if (cand != null)
                    {
                        PresentCandidate(cand, "已选中模板函数并自动绘图");
                        ClickPrintedFormulaToPlot();
                    }
                };
                _galleryTiles.Add((tile, expr));
                iconRow.Children.Add(tile);
            }

            var stripScroller = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = iconRow
            };
            stripDock.Children.Add(stripScroller);
            stripBorder.Child = stripDock;
            Grid.SetRow(stripBorder, 0);
            grid.Children.Add(stripBorder);

            // Full-width Crisp Coordinate Plane + Bottom-Left Printed Formula + Bottom-Right Seewo Pills
            var plotHost = new Grid { ClipToBounds = true, Background = Brushes.White };
            _plotCanvas = new FunctionPlotCanvas { ShowFormulaBadge = false };
            _plotCanvas.ActiveCurveSelected += curveId =>
            {
                FunctionCurveState found = _curves.FirstOrDefault(c => c.Id == curveId);
                if (found != null)
                {
                    _activeCurve = found;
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
                        ? "拖线改参模式：" + printed + " · 拖动线条或控制点实时反推系数"
                        : "漫游模式：" + printed + " · 单击拖拽漫游，双击进入拖线改参";
                }
            };
            _plotCanvas.CurveDragged += OnPlotCurveDragged;
            plotHost.Children.Add(_plotCanvas);

            // Bottom-Left of Coordinate Plane: Recognized Standard Printed Formula Pill (clickable)
            var formulaOverlayRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _plotFormulaColorDot = new Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = new SolidColorBrush(Color.FromRgb(239, 68, 68)),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            formulaOverlayRow.Children.Add(_plotFormulaColorDot);

            _printedFamilyBadge = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromRgb(255, 247, 237))
            };
            _printedFamilyBadgeText = new TextBlock
            {
                Text = "二次函数",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(194, 65, 12))
            };
            _printedFamilyBadge.Child = _printedFamilyBadgeText;
            formulaOverlayRow.Children.Add(_printedFamilyBadge);

            _printedFormulaView = new MathPrintedFormulaView
            {
                FormulaFontSize = 20,
                VerticalAlignment = VerticalAlignment.Center
            };
            formulaOverlayRow.Children.Add(_printedFormulaView);

            _printedFormulaOverlayButton = new Button
            {
                Content = formulaOverlayRow,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(12, 0, 0, 10),
                Padding = new Thickness(12, 6, 14, 6),
                Background = new SolidColorBrush(Color.FromArgb(245, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = "当前识别的标准印刷体（点击可重新绘图）"
            };
            _printedFormulaOverlayButton.Template = BuildRoundedButtonTemplate(8);
            _printedFormulaOverlayButton.Click += (s, e) => ClickPrintedFormulaToPlot();
            plotHost.Children.Add(_printedFormulaOverlayButton);

            // Bottom-Right of Coordinate Plane: Seewo Ticks/Grid + Reset/Zoom pills
            var floatingControls = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 12, 10)
            };

            var togglePill = new Border
            {
                CornerRadius = new CornerRadius(5),
                BorderBrush = new SolidColorBrush(Color.FromRgb(186, 206, 232)),
                BorderThickness = new Thickness(1),
                Background = Brushes.White,
                Margin = new Thickness(0, 0, 8, 0),
                SnapsToDevicePixels = true
            };
            var toggleRow = new StackPanel { Orientation = Orientation.Horizontal };
            _plotTicksIcon = CreateVectorIcon("M3,3 L13,3 L13,7 L8,7 L8,13 L3,13 Z M5,5 L5,6.5 M7.5,5 L7.5,6.5 M10,5 L10,6.5 M5,9 L6.5,9 M5,11 L6.5,11");
            _plotTicksButton = CreatePlotOverlayButton(_plotTicksIcon, "显示/隐藏坐标刻度", () =>
            {
                _plotCanvas.Viewport.ShowAxisTicks = !_plotCanvas.Viewport.ShowAxisTicks;
                _plotCanvas.RefreshPlot();
                SyncToggleButtons();
            });
            _plotGridIcon = CreateVectorIcon("M5,2.5 L5,13.5 M11,2.5 L11,13.5 M2.5,5 L13.5,5 M2.5,11 L13.5,11");
            _plotGridButton = CreatePlotOverlayButton(_plotGridIcon, "显示/隐藏网格线", () =>
            {
                _plotCanvas.Viewport.ShowGrid = !_plotCanvas.Viewport.ShowGrid;
                _plotCanvas.RefreshPlot();
                SyncToggleButtons();
            });
            toggleRow.Children.Add(_plotTicksButton);
            toggleRow.Children.Add(CreatePillDivider());
            toggleRow.Children.Add(_plotGridButton);
            togglePill.Child = toggleRow;
            floatingControls.Children.Add(togglePill);

            var zoomPill = new Border
            {
                CornerRadius = new CornerRadius(5),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Background = Brushes.White,
                SnapsToDevicePixels = true
            };
            var zoomRow = new StackPanel { Orientation = Orientation.Horizontal };
            zoomRow.Children.Add(CreatePlotOverlayButton(
                CreateVectorIcon("M12.5,8 A4.5,4.5 0 1,1 11.2,4.8 M11.5,2.5 L11.5,5.3 L8.7,5.3"),
                "复位坐标系", () => _plotCanvas.ResetViewportForActiveCurve()));
            zoomRow.Children.Add(CreatePillDivider());
            zoomRow.Children.Add(CreatePlotOverlayButton(
                CreateVectorIcon("M3.5,8 L12.5,8"),
                "缩小图像", () => _plotCanvas.ZoomBy(1.25)));
            zoomRow.Children.Add(CreatePillDivider());
            zoomRow.Children.Add(CreatePlotOverlayButton(
                CreateVectorIcon("M3.5,8 L12.5,8 M8,3.5 L8,12.5"),
                "放大图像", () => _plotCanvas.ZoomBy(0.8)));
            zoomPill.Child = zoomRow;
            floatingControls.Children.Add(zoomPill);

            plotHost.Children.Add(floatingControls);
            Grid.SetRow(plotHost, 1);
            grid.Children.Add(plotHost);

            outer.Child = grid;
            return outer;
        }

        /// <summary>
        /// Lower full-width 2-card layout:
        /// (1) EXTRA-WIDE auto-recognizing & auto-plotting handwriting board (~68% width),
        /// (2) Compact dynamic parameter sliders + single royal-blue [插入] CTA (~32% width).
        /// </summary>
        private UIElement BuildLowerWorkflowRow()
        {
            var grid = new Grid { Margin = new Thickness(12, 10, 12, 12) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68, GridUnitType.Star), MinWidth = 540 });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32, GridUnitType.Star), MinWidth = 285 });

            UIElement card1 = BuildHandwritingCard();
            Grid.SetColumn(card1, 0);
            grid.Children.Add(card1);

            UIElement card2 = BuildParameterControlCard();
            Grid.SetColumn(card2, 2);
            grid.Children.Add(card2);

            return grid;
        }

        private UIElement BuildHandwritingCard()
        {
            var card = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(219, 227, 238)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 10)
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header: ① 手写函数公式 (auto-recognize & plot) + ✎ 键入 / 撤销 / 清空
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(btns, Dock.Right);

            Button keyboardToggleBtn = CreateTinyButton("✎ 键入");
            keyboardToggleBtn.Margin = new Thickness(0, 0, 5, 0);
            keyboardToggleBtn.ToolTip = "键盘输入或微调公式";
            keyboardToggleBtn.Click += (s, e) =>
            {
                if (_manualEditRow == null) return;
                bool show = _manualEditRow.Visibility != Visibility.Visible;
                _manualEditRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (show)
                {
                    _manualFormulaBox.Focus();
                    _manualFormulaBox.SelectAll();
                }
            };
            btns.Children.Add(keyboardToggleBtn);

            Button undoBtn = CreateTinyButton("撤销");
            undoBtn.Margin = new Thickness(0, 0, 5, 0);
            undoBtn.Click += (s, e) => UndoInkStroke();
            btns.Children.Add(undoBtn);

            Button clearBtn = CreateTinyButton("清空");
            clearBtn.Click += (s, e) => ClearInkCanvas();
            btns.Children.Add(clearBtn);

            header.Children.Add(btns);

            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(new TextBlock
            {
                Text = "① 手写函数公式",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                VerticalAlignment = VerticalAlignment.Center
            });
            titleRow.Children.Add(new TextBlock
            {
                Text = "（停笔自动识别并直接绘图）",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                Margin = new Thickness(5, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            header.Children.Add(titleRow);
            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            // Extra-wide spacious ruled handwriting canvas
            var inkBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderBrush = new SolidColorBrush(Color.FromRgb(186, 214, 247)),
                BorderThickness = new Thickness(1.3),
                Background = new SolidColorBrush(Color.FromRgb(252, 253, 255)),
                ClipToBounds = true
            };
            var inkOverlay = new Grid();

            var guideGrid = new Grid { IsHitTestVisible = false, Margin = new Thickness(20, 0, 20, 0) };
            guideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            guideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            guideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var line1 = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Color.FromArgb(45, 148, 163, 184)) };
            Grid.SetRow(line1, 0);
            guideGrid.Children.Add(line1);
            var line2 = new Border { Height = 1.2, VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Color.FromArgb(80, 96, 165, 250)) };
            Grid.SetRow(line2, 1);
            guideGrid.Children.Add(line2);
            inkOverlay.Children.Add(guideGrid);

            _inkPlaceholderText = new TextBlock
            {
                Text = "在此宽大区域舒适手写公式，写完停笔后自动转写并直接绘图\n支持：一次 y = 2x + 1 · 二次 y = x² − 2x − 3 · 三角 y = 2sin(x) + 1",
                FontSize = 13.5,
                LineHeight = 22,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                IsHitTestVisible = false
            };
            inkOverlay.Children.Add(_inkPlaceholderText);

            _inkCanvas = new InkCanvas
            {
                Background = Brushes.Transparent,
                DefaultDrawingAttributes = new DrawingAttributes
                {
                    Color = Color.FromRgb(15, 23, 42),
                    Width = 3.6,
                    Height = 3.6,
                    FitToCurve = true,
                    IgnorePressure = false
                }
            };
            _inkCanvas.StrokeCollected += (s, e) =>
            {
                _inkPlaceholderText.Visibility = Visibility.Collapsed;
                _recognitionStatusText.Text = "正在等待书写完成并自动识别…";
                CancelPendingRecognition();
                _autoRecognizeTimer.Start();
            };
            inkOverlay.Children.Add(_inkCanvas);
            inkBorder.Child = inkOverlay;
            Grid.SetRow(inkBorder, 1);
            grid.Children.Add(inkBorder);

            // Bottom strip inside handwriting card: status + candidate chips + collapsed-by-default keyboard input
            var footerStack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            var statusDock = new DockPanel();
            _candidateChipsPanel = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(_candidateChipsPanel, Dock.Right);
            statusDock.Children.Add(_candidateChipsPanel);

            _recognitionStatusText = new TextBlock
            {
                Text = "写完停笔自动转写并直接绘图",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            statusDock.Children.Add(_recognitionStatusText);
            footerStack.Children.Add(statusDock);

            _manualEditRow = new DockPanel
            {
                Margin = new Thickness(0, 6, 0, 0),
                Visibility = Visibility.Collapsed
            };
            Button applyManualBtn = CreatePrimaryButton("绘制");
            applyManualBtn.Padding = new Thickness(12, 3, 12, 3);
            applyManualBtn.Margin = new Thickness(6, 0, 0, 0);
            applyManualBtn.Click += (s, e) =>
            {
                if (ApplyManualFormulaInput())
                {
                    ClickPrintedFormulaToPlot();
                    _manualEditRow.Visibility = Visibility.Collapsed;
                }
            };
            DockPanel.SetDock(applyManualBtn, Dock.Right);
            _manualEditRow.Children.Add(applyManualBtn);

            _manualFormulaBox = new TextBox
            {
                Height = 28,
                Padding = new Thickness(8, 3, 8, 3),
                FontSize = 12.5,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _manualFormulaBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    if (ApplyManualFormulaInput())
                    {
                        ClickPrintedFormulaToPlot();
                        _manualEditRow.Visibility = Visibility.Collapsed;
                    }
                    e.Handled = true;
                }
            };
            _manualEditRow.Children.Add(_manualFormulaBox);
            footerStack.Children.Add(_manualEditRow);

            Grid.SetRow(footerStack, 2);
            grid.Children.Add(footerStack);

            card.Child = grid;
            return card;
        }

        private UIElement BuildParameterControlCard()
        {
            var card = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(219, 227, 238)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 9, 14, 10)
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Title + Reset
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Parameter sliders
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Insight + Single Insert CTA

            // Row 0: ② 动态参数调节 + 范围切换 + 复位
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var headerActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _paramRangeButton = CreateTinyButton("范围 ±20 ▾");
            _paramRangeButton.Margin = new Thickness(0, 0, 6, 0);
            _paramRangeButton.ToolTip = "调整参数滑块范围（也可在右侧数值框直接输入任意数值自动扩界）";
            _paramRangePopup = BuildParameterRangePopup(_paramRangeButton);
            _paramRangeButton.Click += (s, e) =>
            {
                SyncRangePopupInputs();
                _paramRangePopup.IsOpen = !_paramRangePopup.IsOpen;
            };
            headerActions.Children.Add(_paramRangeButton);

            Button resetParamsBtn = CreateTinyButton("复位");
            resetParamsBtn.Click += (s, e) => ResetActiveParameters();
            headerActions.Children.Add(resetParamsBtn);

            DockPanel.SetDock(headerActions, Dock.Right);
            header.Children.Add(headerActions);

            header.Children.Add(new TextBlock
            {
                Text = "② 动态参数调节",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            // Row 1: Scrollable spacious parameter sliders
            _parameterRowsPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var paramScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalContentAlignment = VerticalAlignment.Center,
                Content = _parameterRowsPanel
            };
            Grid.SetRow(paramScroll, 1);
            grid.Children.Add(paramScroll);

            // Row 2: Insight summary + single primary royal-blue "插入" CTA
            var footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };

            _insertButton = CreatePrimaryButton("插入");
            _insertButton.MinWidth = 92;
            _insertButton.Height = 36;
            _insertButton.FontSize = 13.5;
            _insertButton.Margin = new Thickness(10, 0, 0, 0);
            _insertButton.Click += (s, e) =>
            {
                FunctionCurveState target = _activeCurve ?? ClickPrintedFormulaToPlot();
                if (target != null)
                {
                    InsertCurveToBoardRequested?.Invoke(target.Clone());
                    _headerStatusText.Text = "已插入可交互函数图像到白板";
                }
            };
            DockPanel.SetDock(_insertButton, Dock.Right);
            footer.Children.Add(_insertButton);

            _mathInsightText = new TextBlock
            {
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            footer.Children.Add(_mathInsightText);

            Grid.SetRow(footer, 2);
            grid.Children.Add(footer);

            card.Child = grid;
            return card;
        }

        private static Button BuildIconOnlyGalleryTile(string tooltipTitle, string curvePathData)
        {
            var iconCanvas = new Canvas
            {
                Width = 30,
                Height = 28,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Brush axisBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184));
            iconCanvas.Children.Add(new Line { X1 = 1, Y1 = 15, X2 = 29, Y2 = 15, Stroke = axisBrush, StrokeThickness = 1.0 });
            iconCanvas.Children.Add(new Line { X1 = 15, Y1 = 2, X2 = 15, Y2 = 27, Stroke = axisBrush, StrokeThickness = 1.0 });
            iconCanvas.Children.Add(new Path
            {
                Data = Geometry.Parse(curvePathData),
                Stroke = new SolidColorBrush(Color.FromRgb(59, 130, 246)),
                StrokeThickness = 1.75,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            });

            var btn = new Button
            {
                Content = iconCanvas,
                ToolTip = tooltipTitle,
                Width = 42,
                Height = 34,
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 6, 0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            btn.Template = BuildRoundedButtonTemplate(7);
            return btn;
        }

        private void UpdateGallerySelectionVisuals()
        {
            Brush selectedBg = new SolidColorBrush(Color.FromRgb(235, 244, 255));
            Brush selectedBorder = new SolidColorBrush(Color.FromRgb(96, 165, 250));
            Brush normalBg = Brushes.White;
            Brush normalBorder = new SolidColorBrush(Color.FromRgb(226, 232, 240));

            foreach (var entry in _galleryTiles)
            {
                bool isSel = string.Equals(entry.Expr, _selectedGalleryExpr, StringComparison.Ordinal);
                entry.Tile.Background = isSel ? selectedBg : normalBg;
                entry.Tile.BorderBrush = isSel ? selectedBorder : normalBorder;
                entry.Tile.BorderThickness = new Thickness(isSel ? 1.4 : 1.0);
            }
        }

        private void RecordHistory(FunctionCurveState curve)
        {
            if (curve == null) return;
            string printedFormula = FunctionFamilyAnalyzer.FormatPrintedFormula(curve);
            if (string.IsNullOrWhiteSpace(printedFormula)) return;
            _formulaHistory.RemoveAll(existing => string.Equals(
                FunctionFamilyAnalyzer.FormatPrintedFormula(existing), printedFormula, StringComparison.Ordinal));
            _formulaHistory.Insert(0, curve.Clone());
            if (_formulaHistory.Count > 10)
                _formulaHistory.RemoveAt(_formulaHistory.Count - 1);
        }

        private void RebuildHistoryPopup()
        {
            _historyListPanel.Children.Clear();
            _historyListPanel.Children.Add(new TextBlock
            {
                Text = "最近使用函数",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                Margin = new Thickness(4, 0, 4, 6)
            });

            if (_formulaHistory.Count == 0)
            {
                _historyListPanel.Children.Add(new TextBlock
                {
                    Text = "暂无历史记录",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                    Margin = new Thickness(4, 2, 4, 2)
                });
                return;
            }

            foreach (FunctionCurveState item in _formulaHistory)
            {
                FunctionCurveState captured = item.Clone();
                Button rowBtn = CreateTinyButton(FunctionFamilyAnalyzer.FormatPrintedFormula(captured));
                rowBtn.HorizontalContentAlignment = HorizontalAlignment.Left;
                rowBtn.FontFamily = new FontFamily("Cambria Math, Georgia, Microsoft YaHei UI");
                rowBtn.FontSize = 13;
                rowBtn.Margin = new Thickness(0, 0, 0, 4);
                rowBtn.Click += (s, e) =>
                {
                    _historyPopup.IsOpen = false;
                    LoadCurveState(captured);
                };
                _historyListPanel.Children.Add(rowBtn);
            }
        }

        private void CancelPendingRecognition()
        {
            _autoRecognizeTimer.Stop();
            CancellationTokenSource existing = _recognizeCts;
            _recognizeCts = null;
            if (existing != null)
            {
                try { existing.Cancel(); }
                catch { }
            }
        }

        private void OnWorkspaceUnloaded(object sender, RoutedEventArgs e)
        {
            CancelPendingRecognition();
        }

        private void OnAutoRecognizeTick(object sender, EventArgs e)
        {
            _autoRecognizeTimer.Stop();
            TriggerHandwritingRecognitionAsync();
        }

        private async void TriggerHandwritingRecognitionAsync()
        {
            CancelPendingRecognition();

            List<HandwritingStroke2D> strokes = ExtractHandwritingStrokes();
            if (strokes.Count == 0)
            {
                _recognitionStatusText.Text = "写完停笔自动转写并直接绘图";
                return;
            }

            var cts = new CancellationTokenSource();
            _recognizeCts = cts;
            CancellationToken token = cts.Token;

            _recognitionStatusText.Text = "正在离线识别并绘制图像…";
            try
            {
                FunctionRecognitionResult result = await _recognizer.RecognizeStrokesAsync(strokes, token);
                if (token.IsCancellationRequested || !ReferenceEquals(_recognizeCts, cts)) return;
                ApplyRecognitionResult(result);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested && ReferenceEquals(_recognizeCts, cts))
                    _recognitionStatusText.Text = "识别过程异常：" + ex.Message;
            }
            finally
            {
                if (ReferenceEquals(_recognizeCts, cts))
                    _recognizeCts = null;
                cts.Dispose();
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
                _recognitionStatusText.Text = result?.ErrorMessage ?? "未能识别有效函数，请继续书写或点击「✎ 键入」。";
                return;
            }

            _selectedGalleryExpr = null;
            UpdateGallerySelectionVisuals();
            PresentCandidate(result.Best, "已自动识别并绘制：" + result.Best.PrintedFormula);

            // Auto-plot immediately without waiting for an extra user click!
            ClickPrintedFormulaToPlot();

            if (result.Candidates.Count > 1)
            {
                _candidateChipsPanel.Children.Add(new TextBlock
                {
                    Text = "其他候选：",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 4, 0)
                });
                foreach (FunctionRecognitionCandidate cand in result.Candidates.Skip(1).Take(3))
                {
                    Button chip = CreatePresetChip(cand.PrintedFormula, Color.FromRgb(71, 85, 105));
                    FunctionRecognitionCandidate captured = cand;
                    chip.Click += (s, e) =>
                    {
                        PresentCandidate(captured, "已切换候选并绘制：" + captured.PrintedFormula);
                        ClickPrintedFormulaToPlot();
                    };
                    _candidateChipsPanel.Children.Add(chip);
                }
            }
        }

        private void PresentCandidate(FunctionRecognitionCandidate candidate, string statusMessage)
        {
            _currentCandidate = candidate;
            if (candidate == null) return;

            _printedFormulaView.Formula = candidate.PrintedFormula;
            if (_manualFormulaBox != null)
                _manualFormulaBox.Text = candidate.PrintedFormula;
            _recognitionStatusText.Text = statusMessage;

            (string BadgeLabel, Color Bg, Color Fg) style = GetFamilyStyle(candidate.Family);
            _printedFamilyBadgeText.Text = style.BadgeLabel;
            _printedFamilyBadge.Background = new SolidColorBrush(style.Bg);
            _printedFamilyBadgeText.Foreground = new SolidColorBrush(style.Fg);
        }

        private bool ApplyManualFormulaInput()
        {
            string raw = _manualFormulaBox.Text;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            FunctionRecognitionCandidate direct = BuildCandidateFromExpression(raw);
            if (direct != null)
            {
                CancelPendingRecognition();
                _selectedGalleryExpr = null;
                UpdateGallerySelectionVisuals();
                PresentCandidate(direct, "已应用表达式并绘图");
                return true;
            }
            else
            {
                _recognitionStatusText.Text = "无法解析表达式，请检查括号与变量。";
                return false;
            }
        }

        private void UndoInkStroke()
        {
            if (_inkCanvas.Strokes.Count > 0)
            {
                _inkCanvas.Strokes.RemoveAt(_inkCanvas.Strokes.Count - 1);
                CancelPendingRecognition();
                if (_inkCanvas.Strokes.Count == 0)
                {
                    _inkPlaceholderText.Visibility = Visibility.Visible;
                    _recognitionStatusText.Text = "写完停笔自动转写并直接绘图";
                }
                else
                {
                    _autoRecognizeTimer.Start();
                }
            }
        }

        private void ClearInkCanvas()
        {
            CancelPendingRecognition();
            _inkCanvas.Strokes.Clear();
            _inkPlaceholderText.Visibility = Visibility.Visible;
            _candidateChipsPanel.Children.Clear();
            _recognitionStatusText.Text = "已清空手写区，书写完成后自动识别并绘图";
        }

        private Popup BuildParameterRangePopup(UIElement placementTarget)
        {
            var card = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 9, 10, 10),
                Width = 250,
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Color.FromRgb(15, 23, 42),
                    BlurRadius = 14,
                    ShadowDepth = 3,
                    Opacity = 0.14
                }
            };

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = "快速切换滑块范围",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                Margin = new Thickness(0, 0, 0, 6)
            });

            var presetRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            double[] presetBounds = { 5, 10, 20, 50, 100 };
            foreach (double b in presetBounds)
            {
                double boundVal = b;
                Button chip = CreateTinyButton("±" + boundVal.ToString("0", CultureInfo.InvariantCulture));
                chip.Margin = new Thickness(0, 0, 4, 4);
                chip.Padding = new Thickness(7, 2, 7, 2);
                chip.Click += (s, e) =>
                {
                    SetActiveParameterRange(-boundVal, boundVal);
                    if (_paramRangePopup != null) _paramRangePopup.IsOpen = false;
                };
                presetRow.Children.Add(chip);
            }
            stack.Children.Add(presetRow);

            stack.Children.Add(new TextBlock
            {
                Text = "自定义范围（最小 ~ 最大）",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                Margin = new Thickness(0, 0, 0, 4)
            });

            var customRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            customRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            customRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            customRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            customRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _rangeMinBox = new TextBox
            {
                Height = 26,
                Padding = new Thickness(5, 2, 5, 2),
                FontSize = 12,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                VerticalContentAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1)
            };
            Grid.SetColumn(_rangeMinBox, 0);
            customRow.Children.Add(_rangeMinBox);

            var tilde = new TextBlock
            {
                Text = "~",
                Margin = new Thickness(5, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139))
            };
            Grid.SetColumn(tilde, 1);
            customRow.Children.Add(tilde);

            _rangeMaxBox = new TextBox
            {
                Height = 26,
                Padding = new Thickness(5, 2, 5, 2),
                FontSize = 12,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                VerticalContentAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1)
            };
            Grid.SetColumn(_rangeMaxBox, 2);
            customRow.Children.Add(_rangeMaxBox);

            Button applyBtn = CreatePrimaryButton("应用");
            applyBtn.Height = 26;
            applyBtn.Padding = new Thickness(9, 2, 9, 2);
            applyBtn.FontSize = 11.5;
            applyBtn.Margin = new Thickness(6, 0, 0, 0);
            Action applyCustomRange = () =>
            {
                if (FunctionFamilyAnalyzer.TryParseParameterValue(_rangeMinBox.Text, out double minV) &&
                    FunctionFamilyAnalyzer.TryParseParameterValue(_rangeMaxBox.Text, out double maxV) &&
                    maxV > minV)
                {
                    SetActiveParameterRange(minV, maxV);
                    if (_paramRangePopup != null) _paramRangePopup.IsOpen = false;
                }
            };
            applyBtn.Click += (s, e) => applyCustomRange();
            KeyEventHandler onRangeKey = (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    applyCustomRange();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape && _paramRangePopup != null)
                {
                    _paramRangePopup.IsOpen = false;
                    e.Handled = true;
                }
            };
            _rangeMinBox.KeyDown += onRangeKey;
            _rangeMaxBox.KeyDown += onRangeKey;

            Grid.SetColumn(applyBtn, 3);
            customRow.Children.Add(applyBtn);
            stack.Children.Add(customRow);

            stack.Children.Add(new TextBlock
            {
                Text = "提示：也可在右侧数值框直接输入任意数值，超范围时自动扩界。",
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                TextWrapping = TextWrapping.Wrap
            });

            card.Child = stack;
            return new Popup
            {
                PlacementTarget = placementTarget,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = card
            };
        }

        private void SyncRangePopupInputs()
        {
            if (_rangeMinBox == null || _rangeMaxBox == null) return;
            var (minV, maxV) = GetRepresentativeParameterRange();
            _rangeMinBox.Text = minV.ToString("0.##", CultureInfo.InvariantCulture);
            _rangeMaxBox.Text = maxV.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private (double Min, double Max) GetRepresentativeParameterRange()
        {
            List<FunctionParameterSpec> specs = _activeCurve?.Parameters;
            if (specs == null || specs.Count == 0)
                return (-FunctionParameterSpec.DefaultBound, FunctionParameterSpec.DefaultBound);
            List<FunctionParameterSpec> candidates = specs
                .Where(p => p != null && p.Name != "w" && p.Name != "p" && p.Maximum > p.Minimum)
                .ToList();
            if (candidates.Count == 0)
                candidates = specs.Where(p => p != null && p.Maximum > p.Minimum).ToList();
            if (candidates.Count == 0)
                return (-FunctionParameterSpec.DefaultBound, FunctionParameterSpec.DefaultBound);
            return (candidates.Min(p => p.Minimum), candidates.Max(p => p.Maximum));
        }

        private void UpdateParameterRangeButtonLabel()
        {
            if (_paramRangeButton == null) return;
            List<FunctionParameterSpec> specs = _activeCurve?.Parameters;
            bool hasParams = specs != null && specs.Count > 0;
            _paramRangeButton.Visibility = hasParams ? Visibility.Visible : Visibility.Collapsed;
            if (!hasParams) return;

            var (minV, maxV) = GetRepresentativeParameterRange();
            if (Math.Abs(minV + maxV) < 1e-6 && maxV > 0)
                _paramRangeButton.Content = $"范围 ±{FormatNumber(maxV)} ▾";
            else
                _paramRangeButton.Content = $"范围 {FormatNumber(minV)}~{FormatNumber(maxV)} ▾";
        }

        private void RebuildParameterStudio()
        {
            _parameterRowsPanel.Children.Clear();
            _paramSliders.Clear();
            _paramValueBoxes.Clear();
            _editedParameterValueBoxes.Clear();
            _programmaticParameterValueBoxUpdates.Clear();

            if (_activeCurve == null)
            {
                _mathInsightText.Text = "手写函数或选择右侧模板后，将自动绘图并在此调参。";
                if (_insertButton != null) _insertButton.IsEnabled = false;
                UpdateParameterRangeButtonLabel();
                return;
            }

            if (_insertButton != null) _insertButton.IsEnabled = true;

            List<FunctionParameterSpec> specs = _activeCurve.Parameters ?? new List<FunctionParameterSpec>();
            Color curveColor = ParseColor(_activeCurve.ColorHex);
            if (_plotFormulaColorDot != null)
                _plotFormulaColorDot.Fill = new SolidColorBrush(curveColor);

            if (specs.Count == 0)
            {
                _parameterRowsPanel.Children.Add(new TextBlock
                {
                    Text = "当前为一般函数，支持坐标系缩放漫游与双击拖线改参。",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                    Margin = new Thickness(0, 4, 0, 4),
                    TextWrapping = TextWrapping.Wrap
                });
            }
            else
            {
                foreach (FunctionParameterSpec spec in specs)
                {
                    _parameterRowsPanel.Children.Add(BuildParameterRow(spec, curveColor));
                }
            }

            UpdateParameterRangeButtonLabel();
            UpdateLiveCurveVisuals();
        }

        private UIElement BuildParameterRow(FunctionParameterSpec spec, Color accentColor)
        {
            double step = spec.Step > 0 ? spec.Step : 0.1;
            double currentVal = _activeCurve.GetParam(spec.Name, spec.DefaultValue);
            double minVal = spec.Minimum;
            double maxVal = spec.Maximum;
            if (maxVal <= minVal)
            {
                double fallbackBound = FunctionParameterSpec.ComputeDefaultBound(currentVal);
                minVal = -fallbackBound;
                maxVal = fallbackBound;
            }
            if (currentVal < minVal)
                minVal = Math.Floor(currentVal - Math.Max(5.0, step * 10));
            if (currentVal > maxVal)
                maxVal = Math.Ceiling(currentVal + Math.Max(5.0, step * 10));
            spec.Minimum = minVal;
            spec.Maximum = maxVal;

            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });

            var labelStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            labelStack.Children.Add(new TextBlock
            {
                Text = spec.DisplaySymbol,
                FontFamily = new FontFamily("Cambria Math, Georgia"),
                FontStyle = FontStyles.Italic,
                FontWeight = FontWeights.Bold,
                FontSize = 15,
                Foreground = new SolidColorBrush(accentColor),
                Width = 18,
                VerticalAlignment = VerticalAlignment.Center
            });
            string shortDesc = ShortenDescription(spec.Description);
            labelStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(shortDesc) ? string.Empty : "(" + shortDesc + ")",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(labelStack, 0);
            row.Children.Add(labelStack);

            Button minusBtn = CreateStepButton("−");
            Grid.SetColumn(minusBtn, 1);
            row.Children.Add(minusBtn);

            var slider = new Slider
            {
                Minimum = minVal,
                Maximum = maxVal,
                Value = currentVal,
                SmallChange = step,
                LargeChange = Math.Max(step * 5, (maxVal - minVal) / 20.0),
                TickFrequency = step,
                IsSnapToTickEnabled = false,
                IsMoveToPointEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 5, 0),
                Height = 26,
                ToolTip = $"拖动调节（当前范围：{FormatNumber(minVal)} ~ {FormatNumber(maxVal)}）"
            };
            Grid.SetColumn(slider, 2);
            row.Children.Add(slider);

            Button plusBtn = CreateStepButton("+");
            Grid.SetColumn(plusBtn, 3);
            row.Children.Add(plusBtn);

            var valueBox = new TextBox
            {
                Text = FormatParamValue(spec.Name, currentVal),
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4, 1, 4, 1),
                Height = 24,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 0, 0),
                ToolTip = "点击输入任意数值（支持分数或 π，超出当前范围时自动扩界）"
            };
            Grid.SetColumn(valueBox, 4);
            row.Children.Add(valueBox);

            _paramSliders[spec.Name] = slider;
            _paramValueBoxes[spec.Name] = valueBox;
            valueBox.TextChanged += (s, e) =>
            {
                if (!_programmaticParameterValueBoxUpdates.Contains(valueBox))
                    _editedParameterValueBoxes.Add(valueBox);
            };

            string pName = spec.Name;
            slider.ValueChanged += (s, e) =>
            {
                if (_suppressSliderEvents || _activeCurve == null) return;
                // Keep fine precision for small coefficients (e.g. -0.04) while stripping
                // continuous-slider IEEE-754 ULP drift (such as .9999999999999).
                double v = FunctionFamilyAnalyzer.NormalizeSliderValue(e.NewValue, spec.Minimum, spec.Maximum, step);
                _activeCurve.SetParam(pName, v);
                SetParameterValueBoxText(valueBox, FormatParamValue(pName, v));
                UpdateLiveCurveVisuals();
            };

            Action commitBoxValue = () =>
            {
                if (!_editedParameterValueBoxes.Remove(valueBox)) return;
                if (_activeCurve == null) return;
                if (FunctionFamilyAnalyzer.TryParseParameterValue(valueBox.Text, out double parsed))
                {
                    string displayedCurrent = FormatParamValue(pName, _activeCurve.GetParam(pName, spec.DefaultValue));
                    if (string.Equals(valueBox.Text.Trim(), displayedCurrent, StringComparison.Ordinal)) return;
                    SetActiveParameter(pName, parsed);
                }
                else
                {
                    SetParameterValueBoxText(valueBox, FormatParamValue(pName, _activeCurve.GetParam(pName, spec.DefaultValue)));
                }
            };

            valueBox.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (!valueBox.IsKeyboardFocusWithin)
                {
                    e.Handled = true;
                    valueBox.Focus();
                    valueBox.SelectAll();
                }
            };
            valueBox.GotKeyboardFocus += (s, e) => valueBox.SelectAll();
            valueBox.LostFocus += (s, e) => commitBoxValue();
            valueBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    commitBoxValue();
                    Keyboard.ClearFocus();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    if (_activeCurve != null)
                        SetParameterValueBoxText(valueBox, FormatParamValue(pName, _activeCurve.GetParam(pName, spec.DefaultValue)));
                    Keyboard.ClearFocus();
                    e.Handled = true;
                }
            };

            minusBtn.Click += (s, e) =>
            {
                if (_activeCurve == null) return;
                double cur = _activeCurve.GetParam(pName, spec.DefaultValue);
                double next = Math.Round(Math.Round((cur - step) / step) * step, 4);
                if (Math.Abs(next) < 1e-6) next = 0;
                SetActiveParameter(pName, next);
            };
            plusBtn.Click += (s, e) =>
            {
                if (_activeCurve == null) return;
                double cur = _activeCurve.GetParam(pName, spec.DefaultValue);
                double next = Math.Round(Math.Round((cur + step) / step) * step, 4);
                if (Math.Abs(next) < 1e-6) next = 0;
                SetActiveParameter(pName, next);
            };

            if (string.Equals(spec.Name, "p", StringComparison.Ordinal) && _activeCurve?.Family == FunctionFamily.Trigonometric)
            {
                var container = new StackPanel();
                container.Children.Add(row);

                var phaseBar = new WrapPanel { Margin = new Thickness(18, 2, 0, 3) };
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
                    pill.Padding = new Thickness(6, 1, 6, 1);
                    pill.Margin = new Thickness(0, 0, 4, 2);
                    pill.FontSize = 10.5;
                    double targetVal = preset.Val;
                    pill.Click += (s, e) => SetActiveParameter("p", targetVal);
                    phaseBar.Children.Add(pill);
                }
                container.Children.Add(phaseBar);
                return container;
            }

            return row;
        }

        private static string ShortenDescription(string desc)
        {
            if (string.IsNullOrWhiteSpace(desc)) return string.Empty;
            int idx = desc.IndexOf('（');
            string core = idx > 0 ? desc.Substring(0, idx) : desc;
            if (core.Contains("开口")) return "开口";
            if (core.Contains("对称轴")) return "对称轴";
            if (core.Contains("截距")) return "截距";
            if (core.Contains("三次项")) return "三次项";
            if (core.Contains("二次项")) return "二次项";
            if (core.Contains("一次项")) return "一次项";
            if (core.Contains("常数项")) return "常数项";
            return core.Length > 3 ? core.Substring(0, 3) : core;
        }

        private void ResetActiveParameters()
        {
            if (_activeCurve == null) return;
            if (_paramRangePopup != null) _paramRangePopup.IsOpen = false;
            _activeCurve.ResetParameters();
            RebuildParameterStudio();
            SyncRangePopupInputs();
            _plotCanvas.ResetViewportForActiveCurve();
            SyncToggleButtons();
        }

        private void OnPlotCurveDragged(FunctionCurveState curve)
        {
            if (curve == null || _activeCurve == null || curve.Id != _activeCurve.Id)
                return;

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
                            if (spec.Minimum < slider.Minimum) slider.Minimum = spec.Minimum;
                            if (spec.Maximum > slider.Maximum) slider.Maximum = spec.Maximum;
                            if (val < slider.Minimum)
                                slider.Minimum = Math.Floor(val - Math.Max(5.0, spec.Step * 10));
                            if (val > slider.Maximum)
                                slider.Maximum = Math.Ceiling(val + Math.Max(5.0, spec.Step * 10));
                            slider.ToolTip = $"拖动调节（当前范围：{FormatNumber(slider.Minimum)} ~ {FormatNumber(slider.Maximum)}）";
                            slider.Value = val;
                        }
                        if (_paramValueBoxes.TryGetValue(spec.Name, out TextBox box))
                        {
                            SetParameterValueBoxText(box, FormatParamValue(spec.Name, val));
                        }
                    }
                }
                finally
                {
                    _suppressSliderEvents = false;
                }
            }

            UpdateParameterRangeButtonLabel();
            string printed = FunctionFamilyAnalyzer.FormatPrintedFormula(curve);
            _printedFormulaView.Formula = printed;
            if (_manualFormulaBox != null)
                _manualFormulaBox.Text = printed;
            _currentCandidate = new FunctionRecognitionCandidate(
                printed,
                curve.TemplateExpression,
                printed,
                curve.Family,
                1.0,
                curve.Clone());

            _mathInsightText.Text = BuildMathInsightSummary(curve);
            _headerStatusText.Text = "拖线联动中：" + printed;
        }

        private void SetParameterValueBoxText(TextBox box, string text)
        {
            _programmaticParameterValueBoxUpdates.Add(box);
            try { box.Text = text; }
            finally
            {
                _programmaticParameterValueBoxUpdates.Remove(box);
                _editedParameterValueBoxes.Remove(box);
            }
        }

        private void UpdateLiveCurveVisuals()
        {
            if (_activeCurve == null) return;
            string printed = FunctionFamilyAnalyzer.FormatPrintedFormula(_activeCurve);
            _printedFormulaView.Formula = printed;
            if (_manualFormulaBox != null)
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
                    string mono = Math.Abs(k) < 1e-6 ? "常函数" : (k > 0 ? "递增" : "递减");
                    return $"斜率 k={FormatParamValue("k", k)}（{mono}） · 截距 (0, {FormatParamValue("b", b)})";
                }
                case FunctionFamily.Quadratic:
                {
                    double a = curve.GetParam("a", 1);
                    double b = curve.GetParam("b", 0);
                    double c = curve.GetParam("c", 0);
                    if (Math.Abs(a) < 1e-6)
                        return "a = 0，已退化为直线";
                    double vx = -b / (2 * a);
                    double vy = a * vx * vx + b * vx + c;
                    return $"顶点 ({FormatNumber(vx)}, {FormatNumber(vy)}) · 对称轴 x={FormatNumber(vx)}";
                }
                case FunctionFamily.Trigonometric:
                {
                    double amp = curve.GetParam("A", 1);
                    double w = curve.GetParam("w", 1);
                    double p = curve.GetParam("p", 0);
                    string period = Math.Abs(w) > 1e-6
                        ? (curve.TrigKind == "tan" ? $"π/{FormatNumber(Math.Abs(w))}" : $"2π/{FormatNumber(Math.Abs(w))}")
                        : "∞";
                    if (Math.Abs(Math.Abs(w) - 1.0) < 1e-6)
                        period = curve.TrigKind == "tan" ? "π" : "2π";
                    return $"|A|={FormatNumber(Math.Abs(amp))} · T={period} · 初相 φ = {FormatParamValue("p", p)}";
                }
                default:
                    if (FunctionFamilyAnalyzer.IsParameterizedCubic(curve))
                    {
                        double a = curve.GetParam("a", 1);
                        double b = curve.GetParam("b", 0);
                        string activeNames = string.Join("/", (curve.Parameters ?? new List<FunctionParameterSpec>()).Select(p => p.DisplaySymbol));
                        string infText = Math.Abs(a) > 1e-5
                            ? $"拐点 ({FormatNumber(-b / (3 * a))}, {FormatNumber(FunctionFamilyAnalyzer.EvaluateCurve(curve, -b / (3 * a)))})"
                            : "三次函数";
                        return $"{infText} · 双击拖线联动 {activeNames}";
                    }
                    return "单击漫游，双击拖线改参";
            }
        }

        private void SyncToggleButtons()
        {
            _themeToggleButton.Content = _plotCanvas.IsDarkBoard ? "浅色白板" : "深色黑板";
            _piTickToggleButton.Content = _plotCanvas.Viewport.UsePiTicks ? "π 刻度:开" : "π 刻度";
            _keyPointToggleButton.Content = _plotCanvas.ShowKeyPoints ? "关键点:开" : "关键点";

            Brush activeBg = new SolidColorBrush(Color.FromRgb(230, 242, 255));
            Brush activeStroke = new SolidColorBrush(Color.FromRgb(37, 99, 235));
            Brush inactiveBg = Brushes.White;
            Brush inactiveStroke = new SolidColorBrush(Color.FromRgb(100, 116, 139));

            if (_plotTicksButton != null && _plotTicksIcon != null)
            {
                bool on = _plotCanvas.Viewport.ShowAxisTicks;
                _plotTicksButton.Background = on ? activeBg : inactiveBg;
                _plotTicksIcon.Stroke = on ? activeStroke : inactiveStroke;
            }
            if (_plotGridButton != null && _plotGridIcon != null)
            {
                bool on = _plotCanvas.Viewport.ShowGrid;
                _plotGridButton.Background = on ? activeBg : inactiveBg;
                _plotGridIcon.Stroke = on ? activeStroke : inactiveStroke;
            }

            if (_panModeSegmentButton != null && _dragModeSegmentButton != null)
            {
                bool edit = _plotCanvas.IsCurveEditMode;
                _panModeSegmentButton.Background = new SolidColorBrush(!edit ? Color.FromRgb(37, 99, 235) : Colors.Transparent);
                _panModeSegmentButton.Foreground = new SolidColorBrush(!edit ? Colors.White : Color.FromRgb(71, 85, 105));
                _dragModeSegmentButton.Background = new SolidColorBrush(edit ? Color.FromRgb(37, 99, 235) : Colors.Transparent);
                _dragModeSegmentButton.Foreground = new SolidColorBrush(edit ? Colors.White : Color.FromRgb(71, 85, 105));
            }
        }

        private static Path CreateVectorIcon(string pathData)
        {
            return new Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 15,
                Height = 15,
                Stretch = Stretch.Uniform
            };
        }

        private static Button CreatePlotOverlayButton(UIElement icon, string tooltip, Action onClick)
        {
            var btn = new Button
            {
                Content = icon,
                ToolTip = tooltip,
                Width = 30,
                Height = 28,
                Padding = new Thickness(0),
                Background = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btn.Click += (s, e) =>
            {
                e.Handled = true;
                onClick();
            };
            return btn;
        }

        private static Border CreatePillDivider()
        {
            return new Border
            {
                Width = 1,
                Background = new SolidColorBrush(Color.FromRgb(219, 227, 238)),
                Margin = new Thickness(0, 5, 0, 5)
            };
        }

        private static FunctionRecognitionCandidate BuildCandidateFromExpression(string expr)
        {
            if (string.IsNullOrWhiteSpace(expr)) return null;
            // Parse typed / preset / history formulas directly first so handwriting OCR heuristics
            // (e.g. turning multiplication '×' into 'x' or '|' into '1') never corrupt exact math syntax.
            if (MathFunctionExpression.TryParse(expr, out MathFunctionExpression parsed))
            {
                try
                {
                    FunctionCurveState curve = FunctionFamilyAnalyzer.AnalyzeAndBuildCurve(expr);
                    string printed = FunctionFamilyAnalyzer.FormatPrintedFormula(curve);
                    return new FunctionRecognitionCandidate(
                        expr, parsed.CanonicalSource, printed, curve.Family, 1.0, curve);
                }
                catch
                {
                }
            }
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
            if (value == 0) return "0";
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
            return value.ToString(Math.Abs(value) < 0.01 ? "G15" : "0.##", CultureInfo.InvariantCulture).Replace("-", "−");
        }

        private static string FormatNumber(double value)
        {
            if (value == 0) return "0";
            return value.ToString(Math.Abs(value) < 0.01 ? "G15" : "0.##", CultureInfo.InvariantCulture).Replace("-", "−");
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
                Padding = new Thickness(14, 6, 14, 6),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btn.Template = BuildRoundedButtonTemplate(6);
            return btn;
        }

        private static Button CreateTinyButton(string text)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(8, 3, 8, 3),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            btn.Template = BuildRoundedButtonTemplate(5);
            return btn;
        }

        private static Button CreateStepButton(string text)
        {
            var btn = new Button
            {
                Content = text,
                Width = 24,
                Height = 24,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            btn.Template = BuildRoundedButtonTemplate(4);
            return btn;
        }

        private static Button CreatePresetChip(string label, Color tint)
        {
            var btn = new Button
            {
                Content = label,
                Margin = new Thickness(0, 0, 4, 0),
                Padding = new Thickness(7, 2, 7, 2),
                FontSize = 11,
                Foreground = new SolidColorBrush(tint),
                Background = new SolidColorBrush(Color.FromArgb(18, tint.R, tint.G, tint.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(72, tint.R, tint.G, tint.B)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            btn.Template = BuildRoundedButtonTemplate(10);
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

            var pressTrigger = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.74, "BtnBorder"));
            template.Triggers.Add(pressTrigger);

            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "BtnBorder"));
            template.Triggers.Add(disabledTrigger);

            return template;
        }
    }
}
