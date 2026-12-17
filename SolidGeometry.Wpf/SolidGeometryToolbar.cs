using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Recognition;

namespace SolidGeometry.Wpf
{
    /// <summary>
    /// Touch-friendly floating toolbar for interactive solid geometry teaching operations:
    /// shape switching, unfold/fold + 11 cube net templates, render mode &amp; per-face coloring,
    /// three-view projections &amp; presets, arbitrary cross-sections (3-point / line-cut / presets / split / extract), and vertex labels.
    /// </summary>
    public sealed class SolidGeometryToolbar : Border
    {
        private static readonly string[] PaletteColors =
        {
            "#487CCB", "#EF4444", "#F59E0B", "#10B981", "#8B5CF6",
            "#EC4899", "#06B6D4", "#84CC16", "#64748B", "#F97316"
        };

        private readonly ComboBox _kindSelector;
        private readonly Button _unfoldToggleBtn;
        private readonly Button _unfoldOptionsBtn;
        private readonly Button _fillBtn;
        private readonly Button _threeViewBtn;
        private readonly Button _sectionBtn;
        private readonly Button _labelsBtn;
        private readonly Button _resetViewBtn;
        private readonly Button _snapshotBtn;
        private readonly StackPanel _stackDimensions;
        private readonly ComboBox _columnsSelector;
        private readonly ComboBox _rowsSelector;
        private readonly ComboBox _layersSelector;

        // Popups
        private readonly Popup _unfoldPopup;
        private readonly Slider _unfoldSlider;
        private readonly ComboBox _netPatternSelector;

        private readonly Popup _fillPopup;
        private readonly ComboBox _renderModeSelector;
        private readonly Slider _opacitySlider;
        private readonly CheckBox _hiddenEdgesCheck;
        private readonly RadioButton _paintWholeRadio;
        private readonly RadioButton _paintFaceRadio;

        private readonly Popup _threeViewPopup;
        private readonly CheckBox _threeViewsToggle;

        private readonly Popup _sectionPopup;
        private readonly CheckBox _horizontalSectionToggle;
        private readonly Slider _horizontalSectionSlider;
        private readonly Slider _normalOffsetSlider;
        private readonly Slider _splitGapSlider;
        private readonly CheckBox _extractCardToggle;
        private readonly UniformGrid _tiltButtonsGrid;

        private SolidGeometryState _state;
        private SolidGeometryState _sliderStartState;
        private string _sliderOperation;
        private bool _updating;
        private bool _interactive;
        private string _selectedSwatchHex = "#EF4444";

        public SolidGeometryToolbar(SolidGeometryState state, bool interactive)
        {
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            _interactive = interactive;

            Background = new SolidColorBrush(Color.FromArgb(245, 255, 255, 255));
            BorderBrush = new SolidColorBrush(Color.FromRgb(215, 224, 236));
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(10);
            Padding = new Thickness(6, 4, 6, 4);

            var rootPanel = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // 0. Drag-to-move grip (touch-friendly 36 DIP height for 4K smart blackboards)
            var moveGrip = new Border
            {
                Height = 36,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 2, 4, 2),
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromRgb(239, 244, 250)),
                Cursor = Cursors.SizeAll,
                ToolTip = "按住此处拖动移动立体对象位置",
                Child = new TextBlock
                {
                    Text = "⠿",
                    FontSize = 15,
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            rootPanel.Children.Add(moveGrip);

            // 1. Shape selector (all 9 solids)
            _kindSelector = new ComboBox
            {
                Width = 104,
                Height = 36,
                Margin = new Thickness(2),
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12.5,
                IsEnabled = interactive,
                ItemsSource = Enum.GetValues(typeof(SolidGeometryKind))
                    .Cast<SolidGeometryKind>()
                    .Select(SolidSketchRecognizer.GetKindDisplayName)
                    .ToList(),
                SelectedIndex = (int)_state.Kind
            };
            _kindSelector.SelectionChanged += KindSelector_SelectionChanged;
            rootPanel.Children.Add(_kindSelector);

            // 2. Unfold / Fold quick toggle + options popup
            _unfoldToggleBtn = CreateToolButton("展开", "一键展开/收起立方体");
            _unfoldToggleBtn.Click += (s, e) => UnfoldAnimationRequested?.Invoke(this, _state.UnfoldProgress > 0.5 ? 0.0 : 1.0);
            rootPanel.Children.Add(_unfoldToggleBtn);

            _unfoldOptionsBtn = CreateToolButton("展开图▾", "调节展开进度和展开图模板");
            _unfoldOptionsBtn.Click += (s, e) => TogglePopup(_unfoldPopup);
            rootPanel.Children.Add(_unfoldOptionsBtn);

            // 3. Fill / Material
            _fillBtn = CreateToolButton("填充▾", "切换透明/实心/线框，支持整体与单面填色");
            _fillBtn.Click += (s, e) => TogglePopup(_fillPopup);
            rootPanel.Children.Add(_fillBtn);

            // 4. Three Views
            _threeViewBtn = CreateToolButton("三视图▾", "切换主/左/俯视图及三视图联动面板");
            _threeViewBtn.Click += (s, e) => TogglePopup(_threeViewPopup);
            rootPanel.Children.Add(_threeViewBtn);

            // 5. Cross-Section
            _sectionBtn = CreateToolButton("切面▾", "绘制立方体内部任意切面与自由调节");
            _sectionBtn.Click += (s, e) => TogglePopup(_sectionPopup);
            rootPanel.Children.Add(_sectionBtn);

            // 6. Vertex Labels
            _labelsBtn = CreateToolButton("标注", "显示/隐藏 A-D₁ 顶点字母");
            _labelsBtn.Click += (s, e) => ApplyDiscreteEdit("切换顶点标注", st => st.ShowVertexLabels = !st.ShowVertexLabels);
            rootPanel.Children.Add(_labelsBtn);

            // 7. Reset Rotation (also exits special paint / section-picking modes cleanly)
            _resetViewBtn = CreateToolButton("复位", "恢复标准立体视角并回到旋转模式");
            _resetViewBtn.Click += (s, e) =>
            {
                _paintWholeRadio.IsChecked = true;
                InteractionModeRequested?.Invoke(this, SolidViewportInteractionMode.Rotate);
                ViewPresetRequested?.Invoke(this, SolidViewPreset.Isometric);
            };
            rootPanel.Children.Add(_resetViewBtn);

            // 7b. One-click High-DPI Snapshot to Whiteboard for direct red-pen auxiliary-line annotation
            _snapshotBtn = CreateToolButton("📌 定格贴图", "将当前立体图/展开图/切面/三视图高清定格到白板，直接画辅助线与公式批注");
            _snapshotBtn.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255));
            _snapshotBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250));
            _snapshotBtn.Foreground = new SolidColorBrush(Color.FromRgb(29, 78, 216));
            _snapshotBtn.FontWeight = FontWeights.SemiBold;
            _snapshotBtn.Click += (s, e) => SnapshotToBoardRequested?.Invoke(this, EventArgs.Empty);
            rootPanel.Children.Add(_snapshotBtn);

            // 8. Stacked cubes dimensions (visible only for StackedCubes)
            _stackDimensions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _stackDimensions.Children.Add(new TextBlock
            {
                Text = "列×行×层",
                FontSize = 11,
                Margin = new Thickness(0, 0, 3, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(82, 94, 112))
            });
            _columnsSelector = CreateDimBox("堆叠列数");
            _rowsSelector = CreateDimBox("堆叠行数");
            _layersSelector = CreateDimBox("堆叠层数");
            _columnsSelector.SelectionChanged += StackDim_SelectionChanged;
            _rowsSelector.SelectionChanged += StackDim_SelectionChanged;
            _layersSelector.SelectionChanged += StackDim_SelectionChanged;
            _stackDimensions.Children.Add(_columnsSelector);
            _stackDimensions.Children.Add(_rowsSelector);
            _stackDimensions.Children.Add(_layersSelector);
            rootPanel.Children.Add(_stackDimensions);

            // === Build Popups ===
            (_unfoldPopup, _unfoldSlider, _netPatternSelector) = BuildUnfoldPopup(_unfoldOptionsBtn);
            (_fillPopup, _renderModeSelector, _opacitySlider, _hiddenEdgesCheck, _paintWholeRadio, _paintFaceRadio) = BuildFillPopup(_fillBtn);
            (_threeViewPopup, _threeViewsToggle) = BuildThreeViewPopup(_threeViewBtn);
            (_sectionPopup, _horizontalSectionToggle, _horizontalSectionSlider, _normalOffsetSlider, _splitGapSlider, _extractCardToggle, _tiltButtonsGrid) = BuildSectionPopup(_sectionBtn);

            var host = new Grid();
            host.Children.Add(rootPanel);
            host.Children.Add(_unfoldPopup);
            host.Children.Add(_fillPopup);
            host.Children.Add(_threeViewPopup);
            host.Children.Add(_sectionPopup);
            Child = host;

            SyncControlsFromState();
        }

        public event EventHandler<SolidGeometryStateChangedEventArgs> StatePreviewChanged;
        public event EventHandler<SolidGeometryStateChangedEventArgs> StateCommitted;
        public event EventHandler<double> UnfoldAnimationRequested;
        public event EventHandler<SolidViewPreset> ViewPresetRequested;
        public event EventHandler<SolidViewportInteractionMode> InteractionModeRequested;
        public event EventHandler<string> PaintColorSelected;
        public event EventHandler<bool> ExtractSectionCardToggled;
        public event EventHandler SnapshotToBoardRequested;

        // Public accessors for thin host adapters and automated UI verification
        public ComboBox KindSelector => _kindSelector;
        public Button SnapshotButton => _snapshotBtn;
        public ComboBox ColumnsSelector => _columnsSelector;
        public ComboBox RowsSelector => _rowsSelector;
        public ComboBox LayersSelector => _layersSelector;
        public CheckBox HorizontalSectionToggle => _horizontalSectionToggle;
        public Slider HorizontalSectionSlider => _horizontalSectionSlider;

        public void SetState(SolidGeometryState state)
        {
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            SyncControlsFromState();
        }

        public void SetInteractive(bool interactive)
        {
            _interactive = interactive;
            IsEnabled = interactive;
            _kindSelector.IsEnabled = interactive;
            SyncControlsFromState();
        }

        public void SetExtractCardChecked(bool isChecked)
        {
            _updating = true;
            _extractCardToggle.IsChecked = isChecked;
            _updating = false;
        }

        public void SyncInteractionMode(SolidViewportInteractionMode mode)
        {
            if (mode != SolidViewportInteractionMode.FacePaint && _paintFaceRadio.IsChecked == true)
            {
                _updating = true;
                _paintWholeRadio.IsChecked = true;
                _updating = false;
            }
        }

        public void BeginSliderEdit(string operation)
        {
            if (_sliderStartState != null) return;
            _sliderStartState = _state.Clone();
            _sliderOperation = operation;
        }

        public void EndSliderEdit()
        {
            if (_sliderStartState == null) return;
            SolidGeometryState prev = _sliderStartState;
            string op = _sliderOperation;
            _sliderStartState = null;
            _sliderOperation = null;
            if (!string.Equals(prev.ToJson(), _state.ToJson(), StringComparison.Ordinal))
                StateCommitted?.Invoke(this, new SolidGeometryStateChangedEventArgs(prev, _state, op));
        }

        private (Popup, Slider, ComboBox) BuildUnfoldPopup(UIElement target)
        {
            var panel = new StackPanel { Width = 220 };
            panel.Children.Add(CreateSectionHeader("立方体展开与收起"));

            var quickRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 6) };
            var unfoldBtn = CreatePanelActionButton("一键展开");
            unfoldBtn.Click += (s, e) => { _unfoldPopup.IsOpen = false; UnfoldAnimationRequested?.Invoke(this, 1.0); };
            var foldBtn = CreatePanelActionButton("一键收起");
            foldBtn.Click += (s, e) => { _unfoldPopup.IsOpen = false; UnfoldAnimationRequested?.Invoke(this, 0.0); };
            quickRow.Children.Add(unfoldBtn);
            quickRow.Children.Add(foldBtn);
            panel.Children.Add(quickRow);

            panel.Children.Add(CreateFieldLabel("展开进度"));
            var slider = new Slider { Minimum = 0, Maximum = 1, Height = 24, Margin = new Thickness(0, 0, 0, 6) };
            HookSlider(slider, "调节展开进度", val => _state.SetUnfoldProgress(val));
            panel.Children.Add(slider);

            panel.Children.Add(CreateFieldLabel("展开图类型（全部 11 种）"));
            var netCombo = new ComboBox
            {
                Height = 28,
                ItemsSource = Enum.GetValues(typeof(CubeNetPattern))
                    .Cast<CubeNetPattern>()
                    .Select(CubeUnfoldSolver.GetPatternDisplayName)
                    .ToList()
            };
            netCombo.SelectionChanged += (s, e) =>
            {
                if (_updating || netCombo.SelectedIndex < 0) return;
                ApplyDiscreteEdit("切换正方体展开图", st => st.SetCubeNetPattern((CubeNetPattern)netCombo.SelectedIndex));
            };
            panel.Children.Add(netCombo);

            return (WrapPopup(target, panel), slider, netCombo);
        }

        private (Popup, ComboBox, Slider, CheckBox, RadioButton, RadioButton) BuildFillPopup(UIElement target)
        {
            var panel = new StackPanel { Width = 236 };
            panel.Children.Add(CreateSectionHeader("材质与填充"));

            var modeCombo = new ComboBox
            {
                Height = 28,
                Margin = new Thickness(0, 4, 0, 6),
                ItemsSource = new[] { "半透明填充", "实心填充", "纯线框模式" }
            };
            modeCombo.SelectionChanged += (s, e) =>
            {
                if (_updating || modeCombo.SelectedIndex < 0) return;
                ApplyDiscreteEdit("切换显示模式", st => st.SetRenderMode((SolidRenderMode)modeCombo.SelectedIndex));
            };
            panel.Children.Add(modeCombo);

            panel.Children.Add(CreateFieldLabel("面透明度"));
            var opacitySlider = new Slider { Minimum = 0.15, Maximum = 1.0, Height = 24, Margin = new Thickness(0, 0, 0, 4) };
            HookSlider(opacitySlider, "调整填充透明度", val => _state.SetFillOpacity(val));
            panel.Children.Add(opacitySlider);

            var hiddenCheck = new CheckBox { Content = "显示背面隐藏虚线棱", Margin = new Thickness(0, 2, 0, 8), FontSize = 11.5 };
            hiddenCheck.Click += (s, e) =>
            {
                if (_updating) return;
                ApplyDiscreteEdit("切换隐藏虚线棱", st => st.ShowHiddenEdges = hiddenCheck.IsChecked == true);
            };
            panel.Children.Add(hiddenCheck);

            var paintModeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var wholeRadio = new RadioButton { Content = "整体填色", IsChecked = true, Margin = new Thickness(0, 0, 12, 0), FontSize = 11.5 };
            var faceRadio = new RadioButton { Content = "点击单面填色", FontSize = 11.5 };
            wholeRadio.Checked += (s, e) => InteractionModeRequested?.Invoke(this, SolidViewportInteractionMode.Rotate);
            faceRadio.Checked += (s, e) =>
            {
                PaintColorSelected?.Invoke(this, _selectedSwatchHex);
                InteractionModeRequested?.Invoke(this, SolidViewportInteractionMode.FacePaint);
            };
            paintModeRow.Children.Add(wholeRadio);
            paintModeRow.Children.Add(faceRadio);
            panel.Children.Add(paintModeRow);

            var swatches = new UniformGrid { Columns = 5, Margin = new Thickness(0, 0, 0, 6) };
            foreach (string hex in PaletteColors)
            {
                var color = (Color)ColorConverter.ConvertFromString(hex);
                var btn = new Button
                {
                    Width = 34,
                    Height = 26,
                    Margin = new Thickness(2),
                    Background = new SolidColorBrush(color),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    ToolTip = hex
                };
                string capturedHex = hex;
                btn.Click += (s, e) =>
                {
                    _selectedSwatchHex = capturedHex;
                    PaintColorSelected?.Invoke(this, capturedHex);
                    if (faceRadio.IsChecked == true)
                    {
                        InteractionModeRequested?.Invoke(this, SolidViewportInteractionMode.FacePaint);
                        _fillPopup.IsOpen = false;
                    }
                    else
                    {
                        ApplyDiscreteEdit("更改整体填充色", st =>
                        {
                            st.SetBaseColor(capturedHex);
                            if (st.RenderMode == SolidRenderMode.Wireframe)
                                st.SetRenderMode(SolidRenderMode.Translucent);
                        });
                    }
                };
                swatches.Children.Add(btn);
            }
            panel.Children.Add(swatches);

            var actionRow = new UniformGrid { Columns = 2 };
            var oppositeBtn = CreatePanelActionButton("相对面同色");
            oppositeBtn.ToolTip = "一键将上下/前后/左右三组相对面涂成不同颜色，便于展开图找对面与三视图对照";
            oppositeBtn.Click += (s, e) =>
            {
                ApplyDiscreteEdit("相对面同色填充", st =>
                {
                    st.ClearFaceColors();
                    st.SetFaceColor(0, "#3B82F6"); // Bottom
                    st.SetFaceColor(5, "#3B82F6"); // Top
                    st.SetFaceColor(1, "#EF4444"); // Front
                    st.SetFaceColor(3, "#EF4444"); // Back
                    st.SetFaceColor(2, "#10B981"); // Right
                    st.SetFaceColor(4, "#10B981"); // Left
                    if (st.RenderMode == SolidRenderMode.Wireframe)
                        st.SetRenderMode(SolidRenderMode.Translucent);
                });
            };
            var clearBtn = CreatePanelActionButton("清除单面色");
            clearBtn.Click += (s, e) =>
            {
                ApplyDiscreteEdit("清除单面填色", st => st.ClearFaceColors());
                wholeRadio.IsChecked = true;
            };
            actionRow.Children.Add(oppositeBtn);
            actionRow.Children.Add(clearBtn);
            panel.Children.Add(actionRow);

            return (WrapPopup(target, panel), modeCombo, opacitySlider, hiddenCheck, wholeRadio, faceRadio);
        }

        private (Popup, CheckBox) BuildThreeViewPopup(UIElement target)
        {
            var panel = new StackPanel { Width = 210 };
            panel.Children.Add(CreateSectionHeader("三视图与标准视角"));

            var viewsCheck = new CheckBox
            {
                Content = "显示三视图联动面板（主/左/俯）",
                Margin = new Thickness(0, 4, 0, 8),
                FontSize = 11.5
            };
            viewsCheck.Click += (s, e) =>
            {
                if (_updating) return;
                ApplyDiscreteEdit("切换三视图面板", st => st.ShowThreeViews = viewsCheck.IsChecked == true);
            };
            panel.Children.Add(viewsCheck);

            var grid = new UniformGrid { Columns = 2 };
            AddPresetButton(grid, "主视图视角", SolidViewPreset.Front);
            AddPresetButton(grid, "左视图视角", SolidViewPreset.Left);
            AddPresetButton(grid, "俯视图视角", SolidViewPreset.Top);
            AddPresetButton(grid, "立体默认视角", SolidViewPreset.Isometric);
            panel.Children.Add(grid);

            return (WrapPopup(target, panel), viewsCheck);
        }

        private void AddPresetButton(Panel container, string text, SolidViewPreset preset)
        {
            var btn = CreatePanelActionButton(text);
            btn.Click += (s, e) =>
            {
                _threeViewPopup.IsOpen = false;
                ViewPresetRequested?.Invoke(this, preset);
            };
            container.Children.Add(btn);
        }

        private (Popup, CheckBox, Slider, Slider, Slider, CheckBox, UniformGrid) BuildSectionPopup(UIElement target)
        {
            var panel = new StackPanel { Width = 250 };
            panel.Children.Add(CreateSectionHeader("任意切面绘制与调节"));

            var drawRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 6) };
            var pick3Btn = CreatePanelActionButton("三点绘制切面");
            pick3Btn.Click += (s, e) =>
            {
                _sectionPopup.IsOpen = false;
                PrepareCubeForArbitrarySection();
                InteractionModeRequested?.Invoke(this, SolidViewportInteractionMode.PickSectionPoints);
            };
            var lineCutBtn = CreatePanelActionButton("一笔划线切割");
            lineCutBtn.Click += (s, e) =>
            {
                _sectionPopup.IsOpen = false;
                PrepareCubeForArbitrarySection();
                InteractionModeRequested?.Invoke(this, SolidViewportInteractionMode.LineCutSection);
            };
            drawRow.Children.Add(pick3Btn);
            drawRow.Children.Add(lineCutBtn);
            panel.Children.Add(drawRow);

            panel.Children.Add(CreateFieldLabel("经典截面快捷预设"));
            var presetGrid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 2, 0, 6) };
            AddSectionPresetButton(presetGrid, "正三角形", "EquilateralTriangle");
            AddSectionPresetButton(presetGrid, "对角矩形", "DiagonalRectangle");
            AddSectionPresetButton(presetGrid, "等腰梯形", "Trapezoid");
            AddSectionPresetButton(presetGrid, "五边形", "Pentagon");
            AddSectionPresetButton(presetGrid, "正六边形", "RegularHexagon");
            var clearSecBtn = CreatePanelActionButton("清除切面");
            clearSecBtn.Click += (s, e) =>
            {
                ApplyDiscreteEdit("清除切面", st => st.ClearSection());
                ExtractSectionCardToggled?.Invoke(this, false);
                _extractCardToggle.IsChecked = false;
            };
            presetGrid.Children.Add(clearSecBtn);
            panel.Children.Add(presetGrid);

            panel.Children.Add(CreateFieldLabel("切面法向平移"));
            var normalSlider = new Slider { Minimum = -1.25, Maximum = 1.25, Value = 0, Height = 24, Margin = new Thickness(0, 0, 0, 4) };
            HookSlider(normalSlider, "平移切面", val =>
            {
                var (minOff, maxOff) = CrossSectionSolver.GetValidNormalOffsetRange(_state.SectionAnchors);
                _state.SetSectionNormalOffset(SolidGeometryState.Clamp(val, minOff, maxOff));
            });
            panel.Children.Add(normalSlider);

            panel.Children.Add(CreateFieldLabel("切面倾角自由微调"));
            var tiltGrid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 6) };
            AddTiltButton(tiltGrid, "俯仰-", -12, 0);
            AddTiltButton(tiltGrid, "俯仰+", 12, 0);
            AddTiltButton(tiltGrid, "左旋", 0, -15);
            AddTiltButton(tiltGrid, "右旋", 0, 15);
            panel.Children.Add(tiltGrid);

            panel.Children.Add(CreateFieldLabel("3D 沿切面剖开 / 合拢"));
            var splitSlider = new Slider { Minimum = 0, Maximum = 1, Value = 0, Height = 24, Margin = new Thickness(0, 0, 0, 6) };
            HookSlider(splitSlider, "3D 剖开立体", val => _state.SetSectionSplitGap(val));
            panel.Children.Add(splitSlider);

            var extractCheck = new CheckBox { Content = "取出截面单独观察（2D 真实比例）", Margin = new Thickness(0, 0, 0, 8), FontSize = 11.5 };
            extractCheck.Click += (s, e) =>
            {
                if (_updating) return;
                ExtractSectionCardToggled?.Invoke(this, extractCheck.IsChecked == true);
            };
            panel.Children.Add(extractCheck);

            // Legacy horizontal section toggle & height slider (for all solids & backward compatibility)
            var horizRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var horizToggle = new CheckBox { Content = "水平截面", VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, Margin = new Thickness(0, 0, 8, 0) };
            horizToggle.Click += (s, e) =>
            {
                if (_updating) return;
                ApplyDiscreteEdit("切换截面显示", st =>
                {
                    bool on = horizToggle.IsChecked == true;
                    st.SetSectionEnabled(on);
                    if (on) st.SectionMode = SolidSectionMode.Horizontal;
                });
            };
            var horizSlider = new Slider { Minimum = 0.1, Maximum = 0.9, Value = 0.5, Height = 24, VerticalAlignment = VerticalAlignment.Center };
            HookSlider(horizSlider, "调整截面高度", val => _state.SetSectionPosition(val));
            DockPanel.SetDock(horizToggle, Dock.Left);
            horizRow.Children.Add(horizToggle);
            horizRow.Children.Add(horizSlider);
            panel.Children.Add(horizRow);

            return (WrapPopup(target, panel), horizToggle, horizSlider, normalSlider, splitSlider, extractCheck, tiltGrid);
        }

        private void AddTiltButton(Panel container, string text, double deltaPitchDeg, double deltaYawDeg)
        {
            var btn = CreatePanelActionButton(text);
            btn.Height = 32;
            btn.FontSize = 11.5;
            btn.Padding = new Thickness(4, 0, 4, 0);
            btn.Click += (s, e) =>
            {
                if (_state.Kind != SolidGeometryKind.Cube || _state.SectionMode != SolidSectionMode.Arbitrary) return;
                var rotated = CrossSectionSolver.RotateArbitrarySectionPlane(
                    _state.SectionAnchors, _state.SectionNormalOffset, deltaPitchDeg, deltaYawDeg);
                if (rotated == null || rotated.Count != 3) return;
                ApplyDiscreteEdit("微调切面倾角", st => st.SetArbitrarySection(rotated, 0.0));
            };
            container.Children.Add(btn);
        }

        private void PrepareCubeForArbitrarySection()
        {
            // Ensure the solid is a closed, translucent cube with visible hidden edges before picking/cutting a section.
            ApplyDiscreteEdit("准备切面绘制", st =>
            {
                if (st.Kind != SolidGeometryKind.Cube) st.SetKind(SolidGeometryKind.Cube);
                if (st.UnfoldProgress > 1e-4) st.SetUnfoldProgress(0.0);
                if (st.SectionSplitGap > 1e-4) st.SetSectionSplitGap(0.0);
                if (st.RenderMode == SolidRenderMode.Solid) st.SetRenderMode(SolidRenderMode.Translucent);
                st.ShowHiddenEdges = true;
            });
        }

        private void AddSectionPresetButton(Panel container, string text, string presetKey)
        {
            var btn = CreatePanelActionButton(text);
            btn.Click += (s, e) =>
            {
                ApplyDiscreteEdit("应用" + text + "截面", st =>
                {
                    st.SetKind(SolidGeometryKind.Cube);
                    st.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors(presetKey), 0.0);
                    if (st.RenderMode == SolidRenderMode.Solid)
                        st.SetRenderMode(SolidRenderMode.Translucent);
                });
            };
            container.Children.Add(btn);
        }

        private void HookSlider(Slider slider, string operation, Action<double> apply)
        {
            slider.PreviewMouseLeftButtonDown += (s, e) => BeginSliderEdit(operation);
            slider.PreviewMouseLeftButtonUp += (s, e) => EndSliderEdit();
            slider.PreviewKeyDown += (s, e) => BeginSliderEdit(operation);
            slider.PreviewKeyUp += (s, e) => EndSliderEdit();
            slider.ValueChanged += (s, e) =>
            {
                if (_updating || !slider.IsEnabled) return;
                if (_sliderStartState == null) BeginSliderEdit(operation);
                apply(slider.Value);
                StatePreviewChanged?.Invoke(this, new SolidGeometryStateChangedEventArgs(_sliderStartState, _state, _sliderOperation));
                SyncButtonLabelsOnly();
            };
        }

        private void KindSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_updating || !_kindSelector.IsEnabled || _kindSelector.SelectedIndex < 0) return;
            ApplyDiscreteEdit("更改立体类型", st => st.SetKind((SolidGeometryKind)_kindSelector.SelectedIndex));
            SyncControlsFromState();
        }

        private void StackDim_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_updating || !_columnsSelector.IsEnabled || _columnsSelector.SelectedIndex < 0 ||
                _rowsSelector.SelectedIndex < 0 || _layersSelector.SelectedIndex < 0) return;
            ApplyDiscreteEdit("调整单位立方体堆叠", st => st.SetStackDimensions(
                _columnsSelector.SelectedIndex + 1, _rowsSelector.SelectedIndex + 1, _layersSelector.SelectedIndex + 1));
        }

        private void ApplyDiscreteEdit(string operation, Action<SolidGeometryState> edit)
        {
            SolidGeometryState previous = _state.Clone();
            edit(_state);
            if (string.Equals(previous.ToJson(), _state.ToJson(), StringComparison.Ordinal)) return;
            SyncControlsFromState();
            var args = new SolidGeometryStateChangedEventArgs(previous, _state, operation);
            StatePreviewChanged?.Invoke(this, args);
            StateCommitted?.Invoke(this, args);
        }

        private void SyncControlsFromState()
        {
            _updating = true;
            _kindSelector.SelectedIndex = (int)_state.Kind;
            bool isCube = _state.Kind == SolidGeometryKind.Cube;
            _unfoldToggleBtn.Visibility = isCube ? Visibility.Visible : Visibility.Collapsed;
            _unfoldOptionsBtn.Visibility = isCube ? Visibility.Visible : Visibility.Collapsed;
            _stackDimensions.Visibility = _state.Kind == SolidGeometryKind.StackedCubes ? Visibility.Visible : Visibility.Collapsed;

            _columnsSelector.SelectedIndex = _state.StackColumns - 1;
            _rowsSelector.SelectedIndex = _state.StackRows - 1;
            _layersSelector.SelectedIndex = _state.StackLayers - 1;
            bool stackEnabled = _interactive && _state.Kind == SolidGeometryKind.StackedCubes;
            _columnsSelector.IsEnabled = stackEnabled;
            _rowsSelector.IsEnabled = stackEnabled;
            _layersSelector.IsEnabled = stackEnabled;

            _unfoldSlider.Value = _state.UnfoldProgress;
            _netPatternSelector.SelectedIndex = (int)_state.CubeNetPattern;
            _renderModeSelector.SelectedIndex = (int)_state.RenderMode;
            _opacitySlider.Value = _state.FillOpacity;
            _opacitySlider.IsEnabled = _interactive && _state.RenderMode == SolidRenderMode.Translucent;
            _hiddenEdgesCheck.IsChecked = _state.ShowHiddenEdges;
            _threeViewsToggle.IsChecked = _state.ShowThreeViews;

            _horizontalSectionToggle.IsChecked = _state.SectionEnabled && _state.SectionMode == SolidSectionMode.Horizontal;
            _horizontalSectionSlider.Value = _state.SectionPosition;
            _horizontalSectionSlider.IsEnabled = _interactive && _state.SectionEnabled && _state.SectionMode == SolidSectionMode.Horizontal;

            bool hasArbitrary = _state.SectionEnabled && _state.SectionMode == SolidSectionMode.Arbitrary && isCube;
            if (hasArbitrary && _state.SectionAnchors != null && _state.SectionAnchors.Count == 3)
            {
                var (minOff, maxOff) = CrossSectionSolver.GetValidNormalOffsetRange(_state.SectionAnchors);
                _normalOffsetSlider.Minimum = minOff;
                _normalOffsetSlider.Maximum = Math.Max(minOff + 0.01, maxOff);
                _normalOffsetSlider.Value = SolidGeometryState.Clamp(_state.SectionNormalOffset, minOff, maxOff);
            }
            else
            {
                _normalOffsetSlider.Minimum = -1.25;
                _normalOffsetSlider.Maximum = 1.25;
                _normalOffsetSlider.Value = _state.SectionNormalOffset;
            }
            _normalOffsetSlider.IsEnabled = _interactive && hasArbitrary;
            _tiltButtonsGrid.IsEnabled = _interactive && hasArbitrary;
            _splitGapSlider.Value = _state.SectionSplitGap;
            _splitGapSlider.IsEnabled = _interactive && hasArbitrary;
            _extractCardToggle.IsEnabled = _interactive && _state.SectionEnabled;
            if (!_state.SectionEnabled) _extractCardToggle.IsChecked = false;

            SyncButtonLabelsOnly();
            _updating = false;
        }

        private void SyncButtonLabelsOnly()
        {
            _unfoldToggleBtn.Content = _state.UnfoldProgress > 0.5 ? "收起" : "展开";
            HighlightButton(_labelsBtn, _state.ShowVertexLabels);
            HighlightButton(_threeViewBtn, _state.ShowThreeViews);
            HighlightButton(_sectionBtn, _state.SectionEnabled);
        }

        private void TogglePopup(Popup target)
        {
            bool wasOpen = target.IsOpen;
            _unfoldPopup.IsOpen = false;
            _fillPopup.IsOpen = false;
            _threeViewPopup.IsOpen = false;
            _sectionPopup.IsOpen = false;
            target.IsOpen = !wasOpen;
        }

        private static Popup WrapPopup(UIElement target, UIElement content)
        {
            return new Popup
            {
                PlacementTarget = target,
                Placement = PlacementMode.Bottom,
                VerticalOffset = 4,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = new Border
                {
                    Background = Brushes.White,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(209, 219, 232)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(4),
                    Child = content
                }
            };
        }

        private static Button CreateToolButton(string text, string toolTip) => new Button
        {
            Content = text,
            Height = 36,
            MinWidth = 44,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(2),
            FontSize = 12.5,
            Background = new SolidColorBrush(Color.FromRgb(245, 248, 252)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(215, 224, 236)),
            BorderThickness = new Thickness(1),
            Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
            Cursor = Cursors.Hand,
            ToolTip = toolTip
        };

        private static Button CreatePanelActionButton(string text) => new Button
        {
            Content = text,
            Height = 38,
            MinWidth = 44,
            Margin = new Thickness(2),
            Padding = new Thickness(8, 0, 8, 0),
            FontSize = 12.5,
            Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1),
            Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
            Cursor = Cursors.Hand
        };

        private static void HighlightButton(Button btn, bool active)
        {
            btn.Background = active
                ? new SolidColorBrush(Color.FromRgb(219, 234, 254))
                : new SolidColorBrush(Color.FromRgb(245, 248, 252));
            btn.BorderBrush = active
                ? new SolidColorBrush(Color.FromRgb(59, 130, 246))
                : new SolidColorBrush(Color.FromRgb(215, 224, 236));
        }

        private static ComboBox CreateDimBox(string tip) => new ComboBox
        {
            Width = 42,
            Height = 34,
            FontSize = 12,
            Margin = new Thickness(1, 0, 1, 0),
            ItemsSource = new[] { "1", "2", "3", "4", "5" },
            ToolTip = tip
        };

        private static TextBlock CreateSectionHeader(string text) => new TextBlock
        {
            Text = text,
            FontWeight = FontWeights.SemiBold,
            FontSize = 12.5,
            Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
            Margin = new Thickness(0, 0, 0, 4)
        };

        private static TextBlock CreateFieldLabel(string text) => new TextBlock
        {
            Text = text,
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
            Margin = new Thickness(0, 2, 0, 2)
        };
    }
}
