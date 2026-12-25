using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Recognition;

namespace SolidGeometry.Wpf
{
    /// <summary>
    /// Seewo-style clean white floating bottom action bar with vector icon-above-label buttons
    /// for interactive 3D solid geometry teaching operations and board object actions.
    /// Shown only when the 3D solid is selected; hidden when unselected so the board stays spotless.
    /// </summary>
    public sealed class SolidGeometryToolbar : Border
    {
        private static readonly string[] PaletteColors =
        {
            "#487CCB", "#EF4444", "#F59E0B", "#10B981", "#8B5CF6",
            "#EC4899", "#06B6D4", "#84CC16", "#64748B", "#F97316"
        };

        // Icon-above-label action buttons
        private readonly Button _shapeBtn;
        private readonly TextBlock _shapeBtnLabel;
        private readonly Button _unfoldBtn;
        private readonly TextBlock _unfoldBtnLabel;
        private readonly Button _fillBtn;
        private readonly Button _threeViewBtn;
        private readonly Button _sectionBtn;
        private readonly Button _labelsBtn;
        private readonly Button _resetViewBtn;
        private readonly Button _snapshotBtn;
        private readonly Button _bringToFrontBtn;
        private readonly Button _cloneBtn;
        private readonly Button _deleteBtn;

        // Backward-compatible controls (hosted inside the Shape / Section popups)
        private readonly ComboBox _kindSelector;
        private readonly StackPanel _stackDimensions;
        private readonly ComboBox _columnsSelector;
        private readonly ComboBox _rowsSelector;
        private readonly ComboBox _layersSelector;

        // Popups (all open upward cleanly above the bottom action bar)
        private readonly Popup _shapePopup;
        private readonly Popup _unfoldPopup;
        private readonly Slider _unfoldSlider;
        private readonly ComboBox _netPatternSelector;

        private readonly Popup _fillPopup;
        private readonly ComboBox _renderModeSelector;
        private readonly Slider _opacitySlider;
        private readonly CheckBox _hiddenEdgesCheck;
        private readonly CheckBox _perspectiveCheck;
        private readonly CheckBox _groundShadowCheck;
        private readonly RadioButton _paintWholeRadio;
        private readonly RadioButton _paintFaceRadio;

        private readonly Popup _threeViewPopup;
        private readonly CheckBox _threeViewsToggle;

        private readonly Popup _sectionPopup;
        private readonly Button _pick3SectionBtn;
        private readonly TextBlock _sectionPresetHeader;
        private readonly UniformGrid _sectionPresetGrid;
        private readonly CheckBox _horizontalSectionToggle;
        private readonly Slider _horizontalSectionSlider;
        private readonly Slider _normalOffsetSlider;
        private readonly Slider _splitGapSlider;
        private readonly CheckBox _extractCardToggle;
        private readonly CheckBox _sectionHandlesCheck;
        private readonly UniformGrid _tiltButtonsGrid;
        private SolidGeometryKind? _populatedSectionPresetKind;
        private Style _panelActionButtonStyle;

        private readonly List<Button> _panelActionButtons = new List<Button>();
        private readonly List<ComboBox> _styledCombos = new List<ComboBox>();

        private SolidGeometryState _state;
        private SolidGeometryState _sliderStartState;
        private string _sliderOperation;
        private bool _updating;
        private bool _interactive;
        private bool _isDarkBackground;
        private string _selectedSwatchHex = "#EF4444";

        public SolidGeometryToolbar(SolidGeometryState state, bool interactive, bool isDarkBackground = false)
        {
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            _interactive = interactive;
            _isDarkBackground = isDarkBackground;

            // Crisp Seewo-style floating capsule: shadow lives on a separate empty layer so WPF NEVER
            // bitmap-rasterizes or blurs the vector icons and ClearType text!
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Bottom;
            Background = Brushes.Transparent;
            BorderThickness = new Thickness(0);
            Padding = new Thickness(0);
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            var rowPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            // 0. Subtle drag-to-move grip
            var moveGrip = new Border
            {
                Width = 14,
                Height = 44,
                Margin = new Thickness(0, 0, 1, 0),
                Background = Brushes.Transparent,
                Cursor = Cursors.SizeAll,
                ToolTip = "按住此处拖动移动立体对象位置",
                Child = new TextBlock
                {
                    Text = "⠿",
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(176, 186, 198)),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            rowPanel.Children.Add(moveGrip);

            // 1. Shape selector button (opens 9-solid picker popup + stacked dimensions)
            (_shapeBtn, _shapeBtnLabel) = CreateIconLabelButton(
                "M12 3 L20 7.5 V16.5 L12 21 L4 16.5 V7.5 Z M12 12 L20 7.5 M12 12 L4 7.5 M12 12 V21",
                SolidSketchRecognizer.GetKindDisplayName(_state.Kind),
                "切换 9 种立体几何形状");
            _shapeBtn.Click += (s, e) => TogglePopup(_shapePopup);
            rowPanel.Children.Add(_shapeBtn);

            // 2. Unfold / Fold (opens unfold/fold + slider + 11 nets popup)
            (_unfoldBtn, _unfoldBtnLabel) = CreateIconLabelButton(
                "M9 3 H15 V9 H9 Z M3 9 H9 V15 H3 Z M9 9 H15 V15 H9 Z M15 9 H21 V15 H15 Z M9 15 H15 V21 H9 Z",
                "展开",
                "一键展开/收起立方体、调节进度与切换 11 种展开图");
            _unfoldBtn.Click += (s, e) => TogglePopup(_unfoldPopup);
            rowPanel.Children.Add(_unfoldBtn);

            // 3. Fill / Material (paint bucket icon matching reference!)
            (_fillBtn, _) = CreateIconLabelButton(
                "M12 3 L4.5 10.5 L11.5 17.5 L19 10 Z M19.5 15 C19.5 15 21 17 21 18.2 A1.5 1.5 0 0 1 18 18.2 C18 17 19.5 15 19.5 15 Z M8 7 L14 13",
                "填充",
                "切换透明/实心/线框，支持整体与单面填色");
            _fillBtn.Click += (s, e) => TogglePopup(_fillPopup);
            rowPanel.Children.Add(_fillBtn);

            // 4. Three Views
            (_threeViewBtn, _) = CreateIconLabelButton(
                "M4 4 H10 V10 H4 Z M14 4 H20 V10 H14 Z M4 14 H10 V20 H4 Z M14 14 H20 V20 H14 Z",
                "三视图",
                "切换主/左/俯视图及三视图联动面板");
            _threeViewBtn.Click += (s, e) => TogglePopup(_threeViewPopup);
            rowPanel.Children.Add(_threeViewBtn);

            // 5. Cross-Section
            (_sectionBtn, _) = CreateIconLabelButton(
                "M5 19 L19 5 M6 6 H14 L18 10 V18 H10 L6 14 Z",
                "切面",
                "绘制立体图形内部任意切面、平移/倾角调节与 3D 剖开");
            _sectionBtn.Click += (s, e) => TogglePopup(_sectionPopup);
            rowPanel.Children.Add(_sectionBtn);

            // 6. Vertex Labels
            (_labelsBtn, _) = CreateIconLabelButton(
                "M5 19 L10.5 5 H13.5 L19 19 M7.5 14 H16.5",
                "标注",
                "显示/隐藏 A-D₁ 顶点字母标注");
            _labelsBtn.Click += (s, e) => ApplyDiscreteEdit("切换顶点标注", st => st.ShowVertexLabels = !st.ShowVertexLabels);
            rowPanel.Children.Add(_labelsBtn);

            // 7. Reset Rotation + Zoom (matching reference rotate icon!)
            (_resetViewBtn, _) = CreateIconLabelButton(
                "M4.5 12 A7.5 7.5 0 1 1 7.2 17.8 M4.5 12 V7.5 M4.5 12 H9",
                "复位",
                "恢复标准立体视角与 100% 缩放，并回到旋转模式");
            _resetViewBtn.Click += (s, e) =>
            {
                _paintWholeRadio.IsChecked = true;
                InteractionModeRequested?.Invoke(this, SolidViewportInteractionMode.Rotate);
                ResetViewRequested?.Invoke(this, EventArgs.Empty);
            };
            rowPanel.Children.Add(_resetViewBtn);

            rowPanel.Children.Add(CreateDivider());

            // 8. Board & Object Actions (matching reference: 贴图 | 置顶 | 克隆 | 删除)
            (_snapshotBtn, _) = CreateIconLabelButton(
                "M4 7 H7.5 L9.5 4.5 H14.5 L16.5 7 H20 V19 H4 Z M12 10 A3.5 3.5 0 1 0 12 17 A3.5 3.5 0 1 0 12 10",
                "贴图",
                "将当前立体图/展开图/切面/三视图高清定格到白板，方便画辅助线");
            _snapshotBtn.Click += (s, e) => SnapshotToBoardRequested?.Invoke(this, EventArgs.Empty);
            rowPanel.Children.Add(_snapshotBtn);

            (_bringToFrontBtn, _) = CreateIconLabelButton(
                "M12 19 V6 M7.5 10.5 L12 6 L16.5 10.5 M5 4 H19",
                "置顶",
                "将立体图形置于顶层");
            _bringToFrontBtn.Click += (s, e) => BringToFrontRequested?.Invoke(this, EventArgs.Empty);
            rowPanel.Children.Add(_bringToFrontBtn);

            (_cloneBtn, _) = CreateIconLabelButton(
                "M8 8 H19 V19 H8 Z M5 16 H4 V4 H16 V5 M13.5 11 V16 M11 13.5 H16",
                "克隆",
                "快速克隆一个相同的立体图形");
            _cloneBtn.Click += (s, e) => CloneRequested?.Invoke(this, EventArgs.Empty);
            rowPanel.Children.Add(_cloneBtn);

            (_deleteBtn, _) = CreateIconLabelButton(
                "M5 7 H19 M9 7 V4.5 H15 V7 M7.5 7 L8.5 19.5 H15.5 L16.5 7 M10.5 10.5 V16 M13.5 10.5 V16",
                "删除",
                "删除此立体图形",
                isDanger: true);
            _deleteBtn.Click += (s, e) => DeleteRequested?.Invoke(this, EventArgs.Empty);
            rowPanel.Children.Add(_deleteBtn);

            // === Build Popups (all open upward cleanly above the bottom bar) ===
            (_shapePopup, _kindSelector, _stackDimensions, _columnsSelector, _rowsSelector, _layersSelector) = BuildShapePopup(_shapeBtn);
            (_unfoldPopup, _unfoldSlider, _netPatternSelector) = BuildUnfoldPopup(_unfoldBtn);
            (_fillPopup, _renderModeSelector, _opacitySlider, _hiddenEdgesCheck, _perspectiveCheck, _groundShadowCheck, _paintWholeRadio, _paintFaceRadio) = BuildFillPopup(_fillBtn);
            (_threeViewPopup, _threeViewsToggle) = BuildThreeViewPopup(_threeViewBtn);
            (_sectionPopup, _pick3SectionBtn, _sectionPresetHeader, _sectionPresetGrid, _horizontalSectionToggle, _horizontalSectionSlider, _normalOffsetSlider, _splitGapSlider, _extractCardToggle, _tiltButtonsGrid, _sectionHandlesCheck) = BuildSectionPopup(_sectionBtn);

            _panelActionButtonStyle = BuildPopupActionButtonStyle();
            foreach (Button b in _panelActionButtons) b.Style = _panelActionButtonStyle;
            Style comboStyle = BuildLightComboBoxStyle();
            foreach (ComboBox cb in _styledCombos) cb.Style = comboStyle;

            // Empty shadowed backdrop sibling (keeps icons & text 100% vector-crisp, zero DropShadowEffect blur!)
            var backdrop = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                IsHitTestVisible = false,
                SnapsToDevicePixels = true,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(15, 23, 42),
                    BlurRadius = 16,
                    ShadowDepth = 3,
                    Direction = 270,
                    Opacity = 0.16
                }
            };

            var contentPad = new Border
            {
                Padding = new Thickness(6, 3, 6, 3),
                Background = Brushes.Transparent,
                Child = rowPanel
            };

            var host = new Grid();
            host.Children.Add(backdrop);
            host.Children.Add(contentPad);
            host.Children.Add(_shapePopup);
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
        public event EventHandler ResetViewRequested;
        public event EventHandler<SolidViewportInteractionMode> InteractionModeRequested;
        public event EventHandler<string> PaintColorSelected;
        public event EventHandler<bool> ExtractSectionCardToggled;
        public event EventHandler SnapshotToBoardRequested;
        public event EventHandler BringToFrontRequested;
        public event EventHandler CloneRequested;
        public event EventHandler DeleteRequested;

        public bool IsDarkBackground
        {
            get => _isDarkBackground;
            set => _isDarkBackground = value;
        }

        // Public accessors preserved for thin host adapters and automated UI verification
        public ComboBox KindSelector => _kindSelector;
        public Button SnapshotButton => _snapshotBtn;
        public Button DeleteButton => _deleteBtn;
        public ComboBox ColumnsSelector => _columnsSelector;
        public ComboBox RowsSelector => _rowsSelector;
        public ComboBox LayersSelector => _layersSelector;
        public CheckBox HorizontalSectionToggle => _horizontalSectionToggle;
        public Slider HorizontalSectionSlider => _horizontalSectionSlider;

        public void CloseAllPopups()
        {
            _shapePopup.IsOpen = false;
            _unfoldPopup.IsOpen = false;
            _fillPopup.IsOpen = false;
            _threeViewPopup.IsOpen = false;
            _sectionPopup.IsOpen = false;
        }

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

        private (Popup, ComboBox, StackPanel, ComboBox, ComboBox, ComboBox) BuildShapePopup(UIElement target)
        {
            var panel = new StackPanel { Width = 282 };
            panel.Children.Add(CreateSectionHeader("切换立体图形"));

            var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 4, 0, 6) };
            foreach (SolidGeometryKind kind in Enum.GetValues(typeof(SolidGeometryKind)).Cast<SolidGeometryKind>())
            {
                SolidGeometryKind captured = kind;
                string fullName = SolidSketchRecognizer.GetKindDisplayName(kind);
                string shortName = kind == SolidGeometryKind.StackedCubes ? "立方体堆叠" : fullName;
                var btn = CreatePanelActionButton(shortName);
                btn.Height = 33;
                btn.FontSize = 12;
                btn.ToolTip = fullName;
                btn.Click += (s, e) =>
                {
                    _shapePopup.IsOpen = false;
                    ApplyDiscreteEdit("更改立体类型", st => st.SetKind(captured));
                };
                grid.Children.Add(btn);
            }
            panel.Children.Add(grid);

            // Hidden/synced ComboBox preserved for legacy automation/reflection accessors
            var kindCombo = new ComboBox
            {
                Height = 30,
                FontSize = 12,
                Visibility = Visibility.Collapsed,
                IsEnabled = _interactive,
                ItemsSource = Enum.GetValues(typeof(SolidGeometryKind))
                    .Cast<SolidGeometryKind>()
                    .Select(SolidSketchRecognizer.GetKindDisplayName)
                    .ToList(),
                SelectedIndex = (int)_state.Kind
            };
            kindCombo.SelectionChanged += KindSelector_SelectionChanged;
            _styledCombos.Add(kindCombo);
            panel.Children.Add(kindCombo);

            var stackDim = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 4, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            stackDim.Children.Add(new TextBlock
            {
                Text = "堆叠 列×行×层",
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105))
            });
            var cols = CreateDimBox("堆叠列数");
            var rows = CreateDimBox("堆叠行数");
            var layers = CreateDimBox("堆叠层数");
            cols.SelectionChanged += StackDim_SelectionChanged;
            rows.SelectionChanged += StackDim_SelectionChanged;
            layers.SelectionChanged += StackDim_SelectionChanged;
            stackDim.Children.Add(cols);
            stackDim.Children.Add(rows);
            stackDim.Children.Add(layers);
            panel.Children.Add(stackDim);

            return (WrapPopup(target, panel), kindCombo, stackDim, cols, rows, layers);
        }

        private (Popup, Slider, ComboBox) BuildUnfoldPopup(UIElement target)
        {
            var panel = new StackPanel { Width = 232 };
            panel.Children.Add(CreateSectionHeader("立方体展开与收起"));

            var quickRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 8) };
            var unfoldBtn = CreatePanelActionButton("一键展开");
            unfoldBtn.Click += (s, e) => { _unfoldPopup.IsOpen = false; UnfoldAnimationRequested?.Invoke(this, 1.0); };
            var foldBtn = CreatePanelActionButton("一键收起");
            foldBtn.Click += (s, e) => { _unfoldPopup.IsOpen = false; UnfoldAnimationRequested?.Invoke(this, 0.0); };
            quickRow.Children.Add(unfoldBtn);
            quickRow.Children.Add(foldBtn);
            panel.Children.Add(quickRow);

            panel.Children.Add(CreateFieldLabel("展开进度"));
            var slider = new Slider { Minimum = 0, Maximum = 1, Height = 24, Margin = new Thickness(0, 0, 0, 8) };
            HookSlider(slider, "调节展开进度", val => _state.SetUnfoldProgress(val));
            panel.Children.Add(slider);

            panel.Children.Add(CreateFieldLabel("展开图类型（全部 11 种）"));
            var netCombo = new ComboBox
            {
                Height = 32,
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 0),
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
            _styledCombos.Add(netCombo);
            panel.Children.Add(netCombo);

            return (WrapPopup(target, panel), slider, netCombo);
        }

        private (Popup, ComboBox, Slider, CheckBox, CheckBox, CheckBox, RadioButton, RadioButton) BuildFillPopup(UIElement target)
        {
            var panel = new StackPanel { Width = 304 };
            panel.Children.Add(CreateSectionHeader("材质与填充"));

            // Row 1: Display mode + Opacity side-by-side (compact & clean)
            var topRow = new Grid { Margin = new Thickness(0, 2, 0, 6) };
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(122) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var modeCombo = new ComboBox
            {
                Height = 30,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                ItemsSource = new[] { "半透明填充", "实心填充", "纯线框模式" }
            };
            modeCombo.SelectionChanged += (s, e) =>
            {
                if (_updating || modeCombo.SelectedIndex < 0) return;
                ApplyDiscreteEdit("切换显示模式", st => st.SetRenderMode((SolidRenderMode)modeCombo.SelectedIndex));
            };
            _styledCombos.Add(modeCombo);
            Grid.SetColumn(modeCombo, 0);
            topRow.Children.Add(modeCombo);

            var opacityBox = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            opacityBox.Children.Add(new TextBlock
            {
                Text = "面透明度",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                Margin = new Thickness(2, 0, 0, 1)
            });
            var opacitySlider = new Slider { Minimum = 0.15, Maximum = 1.0, Height = 20 };
            HookSlider(opacitySlider, "调整填充透明度", val => _state.SetFillOpacity(val));
            opacityBox.Children.Add(opacitySlider);
            Grid.SetColumn(opacityBox, 2);
            topRow.Children.Add(opacityBox);
            panel.Children.Add(topRow);

            // Row 2: All 3 display checkboxes on 1 clean horizontal row
            var checkRow = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 6) };
            var hiddenCheck = new CheckBox { Content = "隐藏虚线棱", FontSize = 11.5 };
            hiddenCheck.Click += (s, e) =>
            {
                if (_updating) return;
                ApplyDiscreteEdit("切换隐藏虚线棱", st => st.ShowHiddenEdges = hiddenCheck.IsChecked == true);
            };
            var perspectiveCheck = new CheckBox { Content = "3D 轻透视", FontSize = 11.5 };
            perspectiveCheck.Click += (s, e) =>
            {
                if (_updating) return;
                ApplyDiscreteEdit("切换 3D 透视效果", st => st.UsePerspective = perspectiveCheck.IsChecked == true);
            };
            var shadowCheck = new CheckBox { Content = "悬浮软阴影", FontSize = 11.5 };
            shadowCheck.Click += (s, e) =>
            {
                if (_updating) return;
                ApplyDiscreteEdit("切换底部软阴影", st => st.ShowGroundShadow = shadowCheck.IsChecked == true);
            };
            checkRow.Children.Add(hiddenCheck);
            checkRow.Children.Add(perspectiveCheck);
            checkRow.Children.Add(shadowCheck);
            panel.Children.Add(checkRow);

            // Row 3: Paint mode radio row + compact 10-color swatch strip (5x2, 22px tall)
            var paintModeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            var wholeRadio = new RadioButton { Content = "整体填色", IsChecked = true, Margin = new Thickness(0, 0, 14, 0), FontSize = 11.5 };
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
                var btn = new Button
                {
                    Height = 23,
                    Margin = new Thickness(2),
                    Style = BuildSwatchButtonStyle(hex),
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
                            st.ClearFaceColors();
                            st.SetBaseColor(capturedHex);
                            if (st.RenderMode == SolidRenderMode.Wireframe)
                                st.SetRenderMode(SolidRenderMode.Translucent);
                        });
                    }
                };
                swatches.Children.Add(btn);
            }
            panel.Children.Add(swatches);

            panel.Children.Add(CreateFieldLabel("多面晶体配色方案"));
            var schemeGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 1, 0, 0) };

            var oppositeBtn = CreatePalettePresetButton("相对面三色", new[] { "#3B82F6", "#EF4444", "#10B981" });
            oppositeBtn.ToolTip = "上下/前后/左右三组相对面同色，便于展开图找对面与三视图对照";
            oppositeBtn.Click += (s, e) => ApplyFaceColorPreset("相对面三色填充", new[]
            {
                "#3B82F6", "#EF4444", "#10B981", "#EF4444", "#10B981", "#3B82F6"
            });

            var rainbowBtn = CreatePalettePresetButton("六面彩虹晶", new[] { "#3B82F6", "#EF4444", "#10B981", "#F59E0B", "#8B5CF6", "#06B6D4" });
            rainbowBtn.ToolTip = "六个面分别使用不同宝石色，立体感与空间方位辨识更清晰";
            rainbowBtn.Click += (s, e) => ApplyFaceColorPreset("六面彩虹晶体配色", new[]
            {
                "#3B82F6", "#EF4444", "#10B981", "#F59E0B", "#8B5CF6", "#06B6D4"
            });

            var pastelBtn = CreatePalettePresetButton("马卡龙六色", new[] { "#38BDF8", "#FB7185", "#34D399", "#FBBF24", "#A78BFA", "#2DD4BF" });
            pastelBtn.ToolTip = "柔和 K12 糖果六面亚克力配色，白板与深绿黑板皆清晰通透";
            pastelBtn.Click += (s, e) => ApplyFaceColorPreset("马卡龙六色配色", new[]
            {
                "#38BDF8", "#FB7185", "#34D399", "#FBBF24", "#A78BFA", "#2DD4BF"
            });

            var clearBtn = CreatePalettePresetButton("恢复纯色晶", new[] { "#487CCB" });
            clearBtn.ToolTip = "清除单面多色，恢复统一纯色亚克力晶体";
            clearBtn.Click += (s, e) =>
            {
                ApplyDiscreteEdit("恢复单色晶体", st => st.ClearFaceColors());
                wholeRadio.IsChecked = true;
            };

            schemeGrid.Children.Add(oppositeBtn);
            schemeGrid.Children.Add(rainbowBtn);
            schemeGrid.Children.Add(pastelBtn);
            schemeGrid.Children.Add(clearBtn);
            panel.Children.Add(schemeGrid);

            return (WrapPopup(target, panel), modeCombo, opacitySlider, hiddenCheck, perspectiveCheck, shadowCheck, wholeRadio, faceRadio);
        }

        private void ApplyFaceColorPreset(string operation, string[] faceHexes)
        {
            ApplyDiscreteEdit(operation, st =>
            {
                st.ClearFaceColors();
                for (int i = 0; i < faceHexes.Length; i++)
                    st.SetFaceColor(i, faceHexes[i]);
                if (st.RenderMode == SolidRenderMode.Wireframe)
                    st.SetRenderMode(SolidRenderMode.Translucent);
            });
        }

        private Button CreatePalettePresetButton(string title, string[] previewHexes)
        {
            var dots = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0)
            };
            int dotCount = Math.Min(3, previewHexes.Length);
            for (int i = 0; i < dotCount; i++)
            {
                dots.Children.Add(new Ellipse
                {
                    Width = 7,
                    Height = 7,
                    Margin = new Thickness(i == 0 ? 0 : -1.5, 0, 0, 0),
                    Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(previewHexes[i])),
                    Stroke = Brushes.White,
                    StrokeThickness = 0.8
                });
            }
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(dots);
            row.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            });
            var btn = new Button
            {
                Content = row,
                Height = 34,
                Margin = new Thickness(2.5),
                Padding = new Thickness(6, 0, 6, 0),
                Cursor = Cursors.Hand
            };
            _panelActionButtons.Add(btn);
            return btn;
        }

        private (Popup, CheckBox) BuildThreeViewPopup(UIElement target)
        {
            var panel = new StackPanel { Width = 224 };
            panel.Children.Add(CreateSectionHeader("三视图与标准视角"));

            var viewsCheck = new CheckBox
            {
                Content = "显示三视图联动面板（主/左/俯）",
                Margin = new Thickness(0, 4, 0, 8),
                FontSize = 12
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

        private (Popup, Button, TextBlock, UniformGrid, CheckBox, Slider, Slider, Slider, CheckBox, UniformGrid, CheckBox) BuildSectionPopup(UIElement target)
        {
            var panel = new StackPanel { Width = 314 };
            panel.Children.Add(CreateSectionHeader("任意切面绘制与调节"));

            var drawRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, 0, 5) };
            var pick3Btn = CreatePanelActionButton("三点绘制切面");
            pick3Btn.Height = 32;
            pick3Btn.ToolTip = "在正方体棱上点选 3 个点确定任意切面（非正方体请使用右侧「一笔划线切割」）";
            pick3Btn.Click += (s, e) =>
            {
                _sectionPopup.IsOpen = false;
                PrepareSolidForArbitrarySection();
                InteractionModeRequested?.Invoke(this, _state.Kind == SolidGeometryKind.Cube
                    ? SolidViewportInteractionMode.PickSectionPoints
                    : SolidViewportInteractionMode.LineCutSection);
            };
            var lineCutBtn = CreatePanelActionButton("一笔划线切割");
            lineCutBtn.Height = 32;
            lineCutBtn.Click += (s, e) =>
            {
                _sectionPopup.IsOpen = false;
                PrepareSolidForArbitrarySection();
                InteractionModeRequested?.Invoke(this, SolidViewportInteractionMode.LineCutSection);
            };
            drawRow.Children.Add(pick3Btn);
            drawRow.Children.Add(lineCutBtn);
            panel.Children.Add(drawRow);

            var presetHeader = CreateFieldLabel("经典截面快捷预设");
            panel.Children.Add(presetHeader);
            var presetGrid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 1, 0, 5) };
            panel.Children.Add(presetGrid);

            // Place Normal Translate & 3D Split sliders side-by-side to keep popup compact
            var sliderGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 4) };
            var normalCol = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            normalCol.Children.Add(CreateFieldLabel("切面法向平移"));
            var normalSlider = new Slider { Minimum = -1.25, Maximum = 1.25, Value = 0, Height = 20 };
            HookSlider(normalSlider, "平移切面", val =>
            {
                var (minOff, maxOff) = CrossSectionSolver.GetValidNormalOffsetRange(_state);
                _state.SetSectionNormalOffset(SolidGeometryState.Clamp(val, minOff, maxOff));
            });
            normalCol.Children.Add(normalSlider);

            var splitCol = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
            splitCol.Children.Add(CreateFieldLabel("3D 沿切面剖开"));
            var splitSlider = new Slider { Minimum = 0, Maximum = 1, Value = 0, Height = 20 };
            HookSlider(splitSlider, "3D 剖开立体", val => _state.SetSectionSplitGap(val));
            splitCol.Children.Add(splitSlider);

            sliderGrid.Children.Add(normalCol);
            sliderGrid.Children.Add(splitCol);
            panel.Children.Add(sliderGrid);

            panel.Children.Add(CreateFieldLabel("切面倾角微调"));
            var tiltGrid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 1, 0, 5) };
            AddTiltButton(tiltGrid, "俯仰-", -12, 0);
            AddTiltButton(tiltGrid, "俯仰+", 12, 0);
            AddTiltButton(tiltGrid, "左旋", 0, -15);
            AddTiltButton(tiltGrid, "右旋", 0, 15);
            panel.Children.Add(tiltGrid);

            var extractCheck = new CheckBox { Content = "取出截面单独观察（2D 真实比例）", Margin = new Thickness(0, 0, 0, 5), FontSize = 11.5 };
            extractCheck.Click += (s, e) =>
            {
                if (_updating) return;
                bool show = extractCheck.IsChecked == true;
                ApplyDiscreteEdit("切换 2D 截面观察卡", st => st.ShowSectionCard = show);
                ExtractSectionCardToggled?.Invoke(this, show);
            };
            panel.Children.Add(extractCheck);

            var handlesCheck = new CheckBox
            {
                Content = "显示切面控制点（用于拖动调整）",
                Margin = new Thickness(0, 0, 0, 5),
                FontSize = 11.5
            };
            handlesCheck.Click += (s, e) =>
            {
                if (_updating) return;
                ApplyDiscreteEdit("切换切面控制点", st => st.ShowSectionHandles = handlesCheck.IsChecked == true);
            };
            panel.Children.Add(handlesCheck);

            var horizRow = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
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
            var horizSlider = new Slider { Minimum = 0.1, Maximum = 0.9, Value = 0.5, Height = 20, VerticalAlignment = VerticalAlignment.Center };
            HookSlider(horizSlider, "调整截面高度", val => _state.SetSectionPosition(val));
            DockPanel.SetDock(horizToggle, Dock.Left);
            horizRow.Children.Add(horizToggle);
            horizRow.Children.Add(horizSlider);
            panel.Children.Add(horizRow);

            return (WrapPopup(target, panel), pick3Btn, presetHeader, presetGrid, horizToggle, horizSlider, normalSlider, splitSlider, extractCheck, tiltGrid, handlesCheck);
        }

        private void RebuildSectionPresetButtons(SolidGeometryKind kind)
        {
            if (_populatedSectionPresetKind == kind) return;
            _populatedSectionPresetKind = kind;
            foreach (UIElement existing in _sectionPresetGrid.Children)
            {
                if (existing is Button existingBtn) _panelActionButtons.Remove(existingBtn);
            }
            _sectionPresetGrid.Children.Clear();

            (string Label, string Key)[] presets;
            if (kind == SolidGeometryKind.Sphere)
            {
                _sectionPresetHeader.Text = "球体截面预设（任意平面截球均为圆形）";
                presets = new[]
                {
                    ("水平大圆", "SphereHorizontalGreat"),
                    ("竖直大圆", "SphereVerticalGreat"),
                    ("斜切大圆", "SphereTiltedGreat"),
                    ("偏心小圆", "SphereOffsetSmall"),
                    ("高纬小圆", "SphereHighLatSmall")
                };
            }
            else if (kind == SolidGeometryKind.Cylinder)
            {
                _sectionPresetHeader.Text = "圆柱经典截面预设";
                presets = new[]
                {
                    ("水平圆形", "CylinderHorizontalCircle"),
                    ("轴截面矩形", "CylinderAxialRect"),
                    ("斜切椭圆", "CylinderTiltedEllipse"),
                    ("竖直矩形", "CylinderVerticalRect"),
                    ("斜切拱形", "CylinderArch")
                };
            }
            else if (kind == SolidGeometryKind.Cone)
            {
                _sectionPresetHeader.Text = "圆锥经典截面预设";
                presets = new[]
                {
                    ("轴截面△", "ConeAxialTriangle"),
                    ("水平圆形", "ConeHorizontalCircle"),
                    ("斜切椭圆", "ConeTiltedEllipse"),
                    ("抛物线面", "ConeParabola"),
                    ("双曲线面", "ConeHyperbola")
                };
            }
            else if (kind == SolidGeometryKind.Cuboid || kind == SolidGeometryKind.StackedCubes)
            {
                _sectionPresetHeader.Text = "长方体截面预设";
                presets = new[] { ("水平矩形", "BoxHorizontalRectangle"), ("竖直矩形", "BoxVerticalRectangle") };
            }
            else if (kind == SolidGeometryKind.TriangularPrism)
            {
                _sectionPresetHeader.Text = "三棱柱截面预设";
                presets = new[] { ("三角形", "EquilateralTriangle") };
            }
            else if (kind == SolidGeometryKind.TriangularPyramid)
            {
                _sectionPresetHeader.Text = "三棱锥截面预设";
                presets = new[] { ("水平三角形", "EquilateralTriangle") };
            }
            else if (kind == SolidGeometryKind.SquarePyramid)
            {
                _sectionPresetHeader.Text = "四棱锥截面预设";
                presets = new[] { ("水平正方形", "BoxHorizontalRectangle") };
            }
            else
            {
                _sectionPresetHeader.Text = "经典截面快捷预设";
                presets = new[]
                {
                    ("正三角形", "EquilateralTriangle"),
                    ("对角矩形", "DiagonalRectangle"),
                    ("等腰梯形", "Trapezoid"),
                    ("五边形", "Pentagon"),
                    ("正六边形", "RegularHexagon")
                };
            }

            foreach (var preset in presets)
                AddSectionPresetButton(_sectionPresetGrid, preset.Label, preset.Key);

            var clearSecBtn = CreatePanelActionButton("清除切面");
            clearSecBtn.Height = 30;
            if (_panelActionButtonStyle != null) clearSecBtn.Style = _panelActionButtonStyle;
            clearSecBtn.Click += (s, e) =>
            {
                ApplyDiscreteEdit("清除切面", st => st.ClearSection());
                ExtractSectionCardToggled?.Invoke(this, false);
                _extractCardToggle.IsChecked = false;
            };
            _sectionPresetGrid.Children.Add(clearSecBtn);
        }

        private void AddTiltButton(Panel container, string text, double deltaPitchDeg, double deltaYawDeg)
        {
            var btn = CreatePanelActionButton(text);
            btn.Height = 32;
            btn.FontSize = 11.5;
            btn.Padding = new Thickness(4, 0, 4, 0);
            btn.Click += (s, e) =>
            {
                if (!CrossSectionSolver.TryRotateArbitrarySectionPlane(_state, deltaPitchDeg, deltaYawDeg,
                    out Vec3 normal, out double offset, out List<SolidEdgeAnchor> anchors)) return;
                ApplyDiscreteEdit("微调切面倾角", st => st.SetArbitrarySectionPlane(normal, offset, 0.0, anchors));
            };
            container.Children.Add(btn);
        }

        private void PrepareSolidForArbitrarySection()
        {
            ApplyDiscreteEdit("准备切面绘制", st =>
            {
                if (st.Kind == SolidGeometryKind.Cube && st.UnfoldProgress > 1e-4) st.SetUnfoldProgress(0.0);
                if (st.SectionSplitGap > 1e-4) st.SetSectionSplitGap(0.0);
                if (st.RenderMode == SolidRenderMode.Solid) st.SetRenderMode(SolidRenderMode.Translucent);
                st.ShowHiddenEdges = true;
            });
        }

        private void AddSectionPresetButton(Panel container, string text, string presetKey)
        {
            var btn = CreatePanelActionButton(text);
            btn.Height = 30;
            if (_panelActionButtonStyle != null) btn.Style = _panelActionButtonStyle;
            btn.Click += (s, e) =>
            {
                ApplyDiscreteEdit("应用" + text + "截面", st =>
                {
                    if (st.Kind == SolidGeometryKind.Cube && st.UnfoldProgress > 1e-4) st.SetUnfoldProgress(0.0);
                    List<SolidEdgeAnchor> anchors = CrossSectionSolver.CreatePresetAnchors(presetKey, st.Kind);
                    if (st.Kind == SolidGeometryKind.StackedCubes)
                    {
                        Vec3 p1 = SolidMeshCatalog.EvaluateCubeEdge(anchors[0].EdgeIndex, anchors[0].Parameter);
                        Vec3 p2 = SolidMeshCatalog.EvaluateCubeEdge(anchors[1].EdgeIndex, anchors[1].Parameter);
                        Vec3 p3 = SolidMeshCatalog.EvaluateCubeEdge(anchors[2].EdgeIndex, anchors[2].Parameter);
                        Vec3 normal = Vec3.Cross(p2 - p1, p3 - p1).Normalized();
                        double support = Math.Abs(normal.X) * st.StackColumns * 0.5 +
                            Math.Abs(normal.Y) * st.StackRows * 0.5 + Math.Abs(normal.Z) * st.StackLayers * 0.5;
                        double baseOffset = Vec3.Dot(normal, p1);
                        double margin = Math.Min(0.12, support * 0.08);
                        st.SetArbitrarySectionPlane(normal,
                            SolidGeometryState.Clamp(baseOffset, -support + margin, support - margin), 0, anchors);
                    }
                    else st.SetArbitrarySection(anchors, 0.0);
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
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, e) => EndSliderEdit()));
            slider.LostMouseCapture += (s, e) => EndSliderEdit();
            slider.LostKeyboardFocus += (s, e) => EndSliderEdit();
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
            _shapeBtnLabel.Text = _state.Kind == SolidGeometryKind.StackedCubes
                ? "堆叠体"
                : SolidSketchRecognizer.GetKindDisplayName(_state.Kind);
            bool isCube = _state.Kind == SolidGeometryKind.Cube;
            _unfoldBtn.Visibility = isCube ? Visibility.Visible : Visibility.Collapsed;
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
            _perspectiveCheck.IsChecked = _state.UsePerspective;
            _groundShadowCheck.IsChecked = _state.ShowGroundShadow;
            _threeViewsToggle.IsChecked = _state.ShowThreeViews;

            _horizontalSectionToggle.IsChecked = _state.SectionEnabled && _state.SectionMode == SolidSectionMode.Horizontal;
            _horizontalSectionSlider.Value = _state.SectionPosition;
            _horizontalSectionSlider.IsEnabled = _interactive && _state.SectionEnabled && _state.SectionMode == SolidSectionMode.Horizontal;

            _pick3SectionBtn.IsEnabled = _interactive && isCube;
            RebuildSectionPresetButtons(_state.Kind);
            bool hasArbitrary = _state.SectionEnabled && _state.SectionMode == SolidSectionMode.Arbitrary;
            if (hasArbitrary)
            {
                var (minOff, maxOff) = CrossSectionSolver.GetValidNormalOffsetRange(_state);
                _normalOffsetSlider.Minimum = minOff;
                _normalOffsetSlider.Maximum = maxOff;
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
            _splitGapSlider.IsEnabled = _interactive && _state.SectionEnabled;
            _extractCardToggle.IsEnabled = _interactive && _state.SectionEnabled;
            _extractCardToggle.IsChecked = _state.SectionEnabled && _state.ShowSectionCard;
            _sectionHandlesCheck.IsEnabled = _interactive && hasArbitrary;
            _sectionHandlesCheck.IsChecked = _state.SectionEnabled && _state.SectionMode == SolidSectionMode.Arbitrary && _state.ShowSectionHandles;

            SyncButtonLabelsOnly();
            _updating = false;
        }

        private void SyncButtonLabelsOnly()
        {
            _unfoldBtnLabel.Text = _state.UnfoldProgress > 0.5 ? "收起" : "展开";
            HighlightIconButton(_unfoldBtn, _state.Kind == SolidGeometryKind.Cube && _state.UnfoldProgress > 0.05);
            HighlightIconButton(_labelsBtn, _state.ShowVertexLabels);
            HighlightIconButton(_threeViewBtn, _state.ShowThreeViews);
            HighlightIconButton(_sectionBtn, _state.SectionEnabled);
        }

        private void TogglePopup(Popup target)
        {
            bool wasOpen = target.IsOpen;
            CloseAllPopups();
            target.IsOpen = !wasOpen;
        }

        private static Popup WrapPopup(UIElement target, UIElement content)
        {
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = 420,
                Content = content
            };
            // Separate shadow layer inside Popup card so popup text stays razor-sharp ClearType too
            var cardShadow = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(219, 228, 240)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                IsHitTestVisible = false,
                SnapsToDevicePixels = true,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(15, 23, 42),
                    BlurRadius = 20,
                    ShadowDepth = 4,
                    Direction = 270,
                    Opacity = 0.16
                }
            };
            var cardContent = new Border
            {
                Background = Brushes.Transparent,
                Padding = new Thickness(12, 10, 12, 10),
                Child = scroll
            };
            var card = new Grid { Margin = new Thickness(8) };
            TextOptions.SetTextFormattingMode(card, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(card, TextRenderingMode.ClearType);
            card.Children.Add(cardShadow);
            card.Children.Add(cardContent);
            var popup = new Popup
            {
                PlacementTarget = target,
                Placement = PlacementMode.Top,
                VerticalOffset = -8,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = card
            };
            // Clamp ScrollViewer MaxHeight to available screen space without shrinking the popup's native 1:1 scale
            popup.Opened += (s, e) =>
            {
                try
                {
                    double maxScreenAvail = Math.Max(260.0, SystemParameters.WorkArea.Height * 0.72);
                    Window owner = Window.GetWindow(target);
                    if (owner != null && PresentationSource.FromVisual(target) != null && PresentationSource.FromVisual(owner) != null)
                    {
                        GeneralTransform xf = target.TransformToAncestor(owner);
                        Point p0 = xf.Transform(new Point(0, 0));
                        if (p0.Y > 180)
                            maxScreenAvail = Math.Min(maxScreenAvail, p0.Y - 24.0);
                    }
                    scroll.MaxHeight = Math.Max(220.0, maxScreenAvail - 24.0);
                }
                catch
                {
                    scroll.MaxHeight = 420.0;
                }
            };
            return popup;
        }

        private static Border CreateDivider() => new Border
        {
            Width = 1,
            Height = 22,
            Margin = new Thickness(4, 0, 4, 0),
            Background = new SolidColorBrush(Color.FromRgb(229, 234, 240)),
            VerticalAlignment = VerticalAlignment.Center
        };

        private static (Button, TextBlock) CreateIconLabelButton(string svgPath, string label, string toolTip, bool isDanger = false)
        {
            var iconPath = new Path
            {
                Data = Geometry.Parse(svgPath),
                StrokeThickness = 1.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            iconPath.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
            });

            var textBlock = new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 10.5,
                FontWeight = FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0)
            };
            textBlock.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
            });

            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(iconPath);
            stack.Children.Add(textBlock);

            var btn = new Button
            {
                Content = stack,
                Height = 44,
                MinWidth = 42,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(1, 0, 1, 0),
                Cursor = Cursors.Hand,
                ToolTip = toolTip,
                Style = GetSeewoIconButtonStyle(active: false, isDanger: isDanger)
            };
            return (btn, textBlock);
        }

        private static Style _idleIconButtonStyle;
        private static Style _activeIconButtonStyle;
        private static Style _dangerIconButtonStyle;

        private static Style GetSeewoIconButtonStyle(bool active, bool isDanger)
        {
            if (isDanger)
                return _dangerIconButtonStyle ?? (_dangerIconButtonStyle = BuildSeewoIconButtonStyle(active: false, isDanger: true));
            if (active)
                return _activeIconButtonStyle ?? (_activeIconButtonStyle = BuildSeewoIconButtonStyle(active: true, isDanger: false));
            return _idleIconButtonStyle ?? (_idleIconButtonStyle = BuildSeewoIconButtonStyle(active: false, isDanger: false));
        }

        private static void HighlightIconButton(Button btn, bool active)
        {
            Style targetStyle = GetSeewoIconButtonStyle(active: active, isDanger: false);
            if (!ReferenceEquals(btn.Style, targetStyle))
                btn.Style = targetStyle;
        }

        private Button CreatePanelActionButton(string text)
        {
            var btn = new Button
            {
                Content = text,
                Height = 36,
                MinWidth = 44,
                Margin = new Thickness(2.5),
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand
            };
            _panelActionButtons.Add(btn);
            return btn;
        }

        private ComboBox CreateDimBox(string tip)
        {
            var cb = new ComboBox
            {
                Width = 46,
                Height = 30,
                FontSize = 12,
                Margin = new Thickness(1.5, 0, 1.5, 0),
                ItemsSource = new[] { "1", "2", "3", "4", "5" },
                ToolTip = tip
            };
            _styledCombos.Add(cb);
            return cb;
        }

        private static TextBlock CreateSectionHeader(string text) => new TextBlock
        {
            Text = text,
            FontWeight = FontWeights.SemiBold,
            FontSize = 13,
            Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
            Margin = new Thickness(0, 0, 0, 4)
        };

        private static TextBlock CreateFieldLabel(string text) => new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
            Margin = new Thickness(0, 2, 0, 3)
        };

        // === Seewo-Style Clean Custom WPF ControlTemplates ===

        private static Style BuildSeewoIconButtonStyle(bool active, bool isDanger)
        {
            string idleBg = active ? "#EFF6FF" : "#00FFFFFF";
            string hoverBg = isDanger ? "#FEF2F2" : (active ? "#DBEAFE" : "#F1F5F9");
            string pressBg = isDanger ? "#FEE2E2" : "#DBEAFE";
            string idleFg = active ? "#2563EB" : "#334155";
            string hoverFg = isDanger ? "#DC2626" : (active ? "#1D4ED8" : "#0F172A");

            string xaml =
$@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
          xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
          TargetType='Button'>
    <Setter Property='Background' Value='{idleBg}'/>
    <Setter Property='Foreground' Value='{idleFg}'/>
    <Setter Property='BorderThickness' Value='0'/>
    <Setter Property='FocusVisualStyle' Value='{{x:Null}}'/>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='Button'>
                <Border x:Name='Bd'
                        Background='{{TemplateBinding Background}}'
                        CornerRadius='9'
                        Padding='{{TemplateBinding Padding}}'
                        SnapsToDevicePixels='True'>
                    <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='Bd' Property='Background' Value='{hoverBg}'/>
                        <Setter Property='Foreground' Value='{hoverFg}'/>
                    </Trigger>
                    <Trigger Property='IsPressed' Value='True'>
                        <Setter TargetName='Bd' Property='Background' Value='{pressBg}'/>
                    </Trigger>
                    <Trigger Property='IsEnabled' Value='False'>
                        <Setter TargetName='Bd' Property='Opacity' Value='0.36'/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>";
            var style = (Style)XamlReader.Parse(xaml);
            style.Seal();
            return style;
        }

        private static Style BuildPopupActionButtonStyle()
        {
            string xaml =
@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
         xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
         TargetType='Button'>
    <Setter Property='Background' Value='#F4F7FB'/>
    <Setter Property='BorderBrush' Value='#D8E2F0'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Foreground' Value='#1E293B'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='Button'>
                <Border x:Name='Bd'
                        Background='{TemplateBinding Background}'
                        BorderBrush='{TemplateBinding BorderBrush}'
                        BorderThickness='{TemplateBinding BorderThickness}'
                        CornerRadius='8'
                        Padding='{TemplateBinding Padding}'
                        SnapsToDevicePixels='True'>
                    <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='Bd' Property='Background' Value='#EFF6FF'/>
                        <Setter TargetName='Bd' Property='BorderBrush' Value='#60A5FA'/>
                        <Setter Property='Foreground' Value='#1D4ED8'/>
                    </Trigger>
                    <Trigger Property='IsPressed' Value='True'>
                        <Setter TargetName='Bd' Property='Background' Value='#DBEAFE'/>
                    </Trigger>
                    <Trigger Property='IsEnabled' Value='False'>
                        <Setter TargetName='Bd' Property='Opacity' Value='0.40'/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        private static Style BuildSwatchButtonStyle(string hex)
        {
            string xaml =
$@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
          xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
          TargetType='Button'>
    <Setter Property='FocusVisualStyle' Value='{{x:Null}}'/>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='Button'>
                <Border x:Name='Bd'
                        Background='{hex}'
                        BorderBrush='#CBD5E1'
                        BorderThickness='1.2'
                        CornerRadius='7'
                        SnapsToDevicePixels='True'/>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='Bd' Property='BorderBrush' Value='#2563EB'/>
                        <Setter TargetName='Bd' Property='BorderThickness' Value='2.2'/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        private static Style BuildLightComboBoxStyle()
        {
            string xaml =
@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
         xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
         TargetType='ComboBox'>
    <Setter Property='Foreground' Value='#0F172A'/>
    <Setter Property='Background' Value='#F4F7FB'/>
    <Setter Property='BorderBrush' Value='#CBD8EA'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='VerticalContentAlignment' Value='Center'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='ItemContainerStyle'>
        <Setter.Value>
            <Style TargetType='ComboBoxItem'>
                <Setter Property='Foreground' Value='#1E293B'/>
                <Setter Property='FontSize' Value='12.5'/>
                <Setter Property='Padding' Value='10,6,10,6'/>
                <Setter Property='Cursor' Value='Hand'/>
                <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
                <Setter Property='Template'>
                    <Setter.Value>
                        <ControlTemplate TargetType='ComboBoxItem'>
                            <Border x:Name='ItemBd' Background='Transparent' CornerRadius='7'
                                    Margin='2,1' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>
                                <ContentPresenter VerticalAlignment='Center'/>
                            </Border>
                            <ControlTemplate.Triggers>
                                <Trigger Property='IsHighlighted' Value='True'>
                                    <Setter TargetName='ItemBd' Property='Background' Value='#EEF5FF'/>
                                </Trigger>
                                <Trigger Property='IsSelected' Value='True'>
                                    <Setter TargetName='ItemBd' Property='Background' Value='#DBEAFE'/>
                                    <Setter Property='Foreground' Value='#1D4ED8'/>
                                    <Setter Property='FontWeight' Value='SemiBold'/>
                                </Trigger>
                            </ControlTemplate.Triggers>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>
        </Setter.Value>
    </Setter>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='ComboBox'>
                <Grid SnapsToDevicePixels='True'>
                    <ToggleButton x:Name='ToggleBtn' Focusable='False'
                                  IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'
                                  ClickMode='Press'>
                        <ToggleButton.Template>
                            <ControlTemplate TargetType='ToggleButton'>
                                <Border x:Name='BoxBd' Background='#F4F7FB' BorderBrush='#CBD8EA'
                                        BorderThickness='1' CornerRadius='8' SnapsToDevicePixels='True'>
                                    <Grid>
                                        <Grid.ColumnDefinitions>
                                            <ColumnDefinition Width='*'/>
                                            <ColumnDefinition Width='22'/>
                                        </Grid.ColumnDefinitions>
                                        <Path Grid.Column='1' Data='M 0 0 L 4 4 L 8 0'
                                              Stroke='#475569' StrokeThickness='1.7'
                                              StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'
                                              HorizontalAlignment='Center' VerticalAlignment='Center'/>
                                    </Grid>
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property='IsMouseOver' Value='True'>
                                        <Setter TargetName='BoxBd' Property='Background' Value='#EAF2FE'/>
                                        <Setter TargetName='BoxBd' Property='BorderBrush' Value='#60A5FA'/>
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </ToggleButton.Template>
                    </ToggleButton>
                    <ContentPresenter IsHitTestVisible='False'
                                      Content='{TemplateBinding SelectionBoxItem}'
                                      ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'
                                      Margin='10,0,22,0' VerticalAlignment='Center' HorizontalAlignment='Left'/>
                    <Popup Placement='Bottom' VerticalOffset='4'
                           IsOpen='{TemplateBinding IsDropDownOpen}'
                           AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
                        <Border Background='#FFFFFFFF' BorderBrush='#CBD8EA' BorderThickness='1'
                                CornerRadius='10' Padding='4' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='260'>
                            <Border.Effect>
                                <DropShadowEffect Color='#0F172A' BlurRadius='18' ShadowDepth='4' Opacity='0.18'/>
                            </Border.Effect>
                            <ScrollViewer VerticalScrollBarVisibility='Auto'>
                                <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/>
                            </ScrollViewer>
                        </Border>
                    </Popup>
                </Grid>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>";
            return (Style)XamlReader.Parse(xaml);
        }
    }
}
