using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Recognition;

namespace SolidGeometry.Wpf
{
    /// <summary>
    /// All-in-one portable WPF workspace hosting the 3D viewport, touch floating toolbar,
    /// GB/T three-view projection panel, and 2D extracted cross-section inspection card.
    /// Drop into any C# WPF canvas or window with zero Whiteboard dependencies.
    /// </summary>
    public sealed class SolidGeometryWorkspace : Grid
    {
        private readonly SolidGeometryToolbar _toolbar;
        private readonly Grid _bodyGrid;
        private readonly SolidGeometryViewport _viewport;
        private readonly SolidGeometryThreeViewsPanel _threeViewsPanel;
        private readonly SolidGeometrySectionCard _sectionCard;
        private readonly ColumnDefinition _sideColumn;
        private readonly Grid _sidePanel;
        private readonly RowDefinition _threeViewsRow;
        private readonly RowDefinition _sectionCardRow;
        private readonly Border _modeActionBar;
        private readonly Button _undoPickBtn;
        private SolidGeometryState _state;
        private bool _showSectionCard;

        public SolidGeometryWorkspace(SolidGeometryState state = null, bool interactive = true)
        {
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            Background = Brushes.Transparent;

            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _toolbar = new SolidGeometryToolbar(_state, interactive)
            {
                Margin = new Thickness(4, 2, 4, 4),
                Visibility = interactive ? Visibility.Visible : Visibility.Collapsed
            };
            _toolbar.StatePreviewChanged += Toolbar_StatePreviewChanged;
            _toolbar.StateCommitted += Toolbar_StateCommitted;
            _toolbar.UnfoldAnimationRequested += (s, target) => _viewport.AnimateUnfoldTo(target);
            _toolbar.ViewPresetRequested += (s, preset) => _viewport.AnimateToViewPreset(preset);
            _toolbar.InteractionModeRequested += (s, mode) => _viewport.InteractionMode = mode;
            _toolbar.PaintColorSelected += (s, hex) => _viewport.ActivePaintColorHex = hex;
            _toolbar.ExtractSectionCardToggled += (s, show) =>
            {
                _showSectionCard = show;
                RefreshSidePanels();
            };
            _toolbar.SnapshotToBoardRequested += (s, e) => RequestSnapshotToBoard();
            Grid.SetRow(_toolbar, 0);
            Children.Add(_toolbar);

            _bodyGrid = new Grid();
            _bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _sideColumn = new ColumnDefinition { Width = new GridLength(0) };
            _bodyGrid.ColumnDefinitions.Add(_sideColumn);

            _viewport = new SolidGeometryViewport(_state, interactive);
            _viewport.InteractionStarted += (s, e) => InteractionStarted?.Invoke(this, e);
            _viewport.StatePreviewChanged += Viewport_StatePreviewChanged;
            _viewport.StateCommitted += Viewport_StateCommitted;
            _viewport.InteractionModeChanged += Viewport_InteractionModeChanged;
            _viewport.PickedAnchorCountChanged += (s, count) => UpdateModeActionBar();
            Grid.SetColumn(_viewport, 0);
            _bodyGrid.Children.Add(_viewport);

            // Touch-friendly floating mode exit / undo-point bar (eliminates keyboard Esc dependency on smart blackboards)
            var modeStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _undoPickBtn = new Button
            {
                Content = "撤销上一点",
                Height = 30,
                Padding = new Thickness(9, 0, 9, 0),
                Margin = new Thickness(0, 0, 6, 0),
                FontSize = 11.5,
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = new SolidColorBrush(Color.FromRgb(255, 247, 237)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(251, 146, 60)),
                Foreground = new SolidColorBrush(Color.FromRgb(194, 65, 12)),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed
            };
            _undoPickBtn.Click += (s, e) => _viewport.UndoLastPickedAnchor();
            modeStack.Children.Add(_undoPickBtn);

            var exitModeBtn = new Button
            {
                Content = "退出模式",
                Height = 30,
                Padding = new Thickness(9, 0, 9, 0),
                FontSize = 11.5,
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = new SolidColorBrush(Color.FromRgb(239, 246, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250)),
                Foreground = new SolidColorBrush(Color.FromRgb(29, 78, 216)),
                BorderThickness = new Thickness(1)
            };
            exitModeBtn.Click += (s, e) => _viewport.InteractionMode = SolidViewportInteractionMode.Rotate;
            modeStack.Children.Add(exitModeBtn);

            _modeActionBar = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 8, 8, 0),
                Padding = new Thickness(6, 4, 6, 4),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(240, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(191, 219, 254)),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Child = modeStack
            };
            Grid.SetColumn(_modeActionBar, 0);
            _bodyGrid.Children.Add(_modeActionBar);

            _sidePanel = new Grid
            {
                Margin = new Thickness(6, 4, 4, 4),
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _threeViewsRow = new RowDefinition { Height = new GridLength(1, GridUnitType.Star) };
            _sectionCardRow = new RowDefinition { Height = new GridLength(1, GridUnitType.Star) };
            _sidePanel.RowDefinitions.Add(_threeViewsRow);
            _sidePanel.RowDefinitions.Add(_sectionCardRow);

            _threeViewsPanel = new SolidGeometryThreeViewsPanel(_state) { Margin = new Thickness(0, 0, 0, 4) };
            _sectionCard = new SolidGeometrySectionCard { Margin = new Thickness(0, 2, 0, 0) };
            _sectionCard.CloseRequested += (s, e) =>
            {
                _showSectionCard = false;
                _toolbar.SetExtractCardChecked(false);
                RefreshSidePanels();
            };
            Grid.SetRow(_threeViewsPanel, 0);
            Grid.SetRow(_sectionCard, 1);
            _sidePanel.Children.Add(_threeViewsPanel);
            _sidePanel.Children.Add(_sectionCard);
            Grid.SetColumn(_sidePanel, 1);
            _bodyGrid.Children.Add(_sidePanel);

            Grid.SetRow(_bodyGrid, 1);
            Children.Add(_bodyGrid);

            RefreshSidePanels();
        }

        public event EventHandler<SolidGeometryStateChangedEventArgs> InteractionStarted;
        public event EventHandler<SolidGeometryStateChangedEventArgs> StatePreviewChanged;
        public event EventHandler<SolidGeometryStateChangedEventArgs> StateCommitted;
        public event EventHandler<SolidGeometrySnapshotEventArgs> SnapshotRequested;

        public SolidGeometryState State => _state.Clone();
        public SolidGeometryViewport Viewport => _viewport;
        public SolidGeometryToolbar Toolbar => _toolbar;

        public static string BuildSnapshotTitle(SolidGeometryState state)
        {
            SolidGeometryState safe = state ?? SolidGeometryState.CreateDefault();
            string kindName = SolidSketchRecognizer.GetKindDisplayName(safe.Kind);
            if (safe.SectionEnabled) return $"{kindName}_切面定格";
            if (safe.UnfoldProgress > 0.05) return $"{kindName}_展开图定格";
            if (safe.ShowThreeViews) return $"{kindName}_三视图定格";
            return $"{kindName}_立体图定格";
        }

        /// <summary>
        /// Captures the 3D solid viewport (and active side panels such as Three-Views / 2D Section Card)
        /// without toolbar chrome into a crisp high-DPI card bitmap ready for whiteboard annotation.
        /// </summary>
        public BitmapSource RenderSnapshot(double dpiScale = 2.0)
        {
            double scale = Math.Max(1.0, Math.Min(3.0, dpiScale));
            double contentW = _bodyGrid.ActualWidth;
            double contentH = _bodyGrid.ActualHeight;
            if (contentW < 40 || contentH < 40)
            {
                contentW = _sidePanel.Visibility == Visibility.Visible ? 640 : 480;
                contentH = 360;
                _bodyGrid.Measure(new Size(contentW, contentH));
                _bodyGrid.Arrange(new Rect(0, 0, contentW, contentH));
                _bodyGrid.UpdateLayout();
            }

            double pad = 14;
            double totalW = contentW + pad * 2;
            double totalH = contentH + pad * 2;
            int pxW = Math.Max(64, (int)Math.Ceiling(totalW * scale));
            int pxH = Math.Max(64, (int)Math.Ceiling(totalH * scale));

            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                var cardRect = new Rect(1, 1, totalW - 2, totalH - 2);
                var bgBrush = new SolidColorBrush(Color.FromArgb(250, 255, 255, 255));
                var borderPen = new Pen(new SolidColorBrush(Color.FromRgb(203, 213, 225)), 1.5);
                dc.DrawRoundedRectangle(bgBrush, borderPen, cardRect, 12, 12);

                var bodyBrush = new VisualBrush(_bodyGrid) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
                dc.DrawRectangle(bodyBrush, null, new Rect(pad, pad, contentW, contentH));
            }

            var rtb = new RenderTargetBitmap(pxW, pxH, 96.0 * scale, 96.0 * scale, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }

        public void RequestSnapshotToBoard()
        {
            BitmapSource snapshot = RenderSnapshot(2.0);
            if (snapshot == null) return;
            string title = BuildSnapshotTitle(_state);
            SnapshotRequested?.Invoke(this, new SolidGeometrySnapshotEventArgs(snapshot, title, _state));
        }

        public bool ShowFloatingToolbar
        {
            get => _toolbar.Visibility == Visibility.Visible;
            set => _toolbar.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }

        public bool IsInteractive
        {
            get => _viewport.IsInteractive;
            set
            {
                _viewport.IsInteractive = value;
                _toolbar.SetInteractive(value);
                _toolbar.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        public void SetState(SolidGeometryState state)
        {
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            _viewport.SetState(_state);
            _toolbar.SetState(_state);
            RefreshSidePanels();
        }

        public void BeginRotationEdit() => _viewport.BeginRotationEdit();
        public void UpdateRotationEdit(double dx, double dy) => _viewport.UpdateRotationEdit(dx, dy);
        public void EndRotationEdit() => _viewport.EndRotationEdit();

        private void Toolbar_StatePreviewChanged(object sender, SolidGeometryStateChangedEventArgs e)
        {
            _state = e.Current.Clone();
            _viewport.SetState(_state);
            RefreshSidePanels();
            StatePreviewChanged?.Invoke(this, e);
        }

        private void Toolbar_StateCommitted(object sender, SolidGeometryStateChangedEventArgs e)
        {
            _state = e.Current.Clone();
            _viewport.SetState(_state);
            RefreshSidePanels();
            StateCommitted?.Invoke(this, e);
        }

        private void Viewport_StatePreviewChanged(object sender, SolidGeometryStateChangedEventArgs e)
        {
            _state = e.Current.Clone();
            _toolbar.SetState(_state);
            RefreshSidePanels();
            StatePreviewChanged?.Invoke(this, e);
        }

        private void Viewport_StateCommitted(object sender, SolidGeometryStateChangedEventArgs e)
        {
            _state = e.Current.Clone();
            _toolbar.SetState(_state);
            RefreshSidePanels();
            StateCommitted?.Invoke(this, e);
        }

        private void Viewport_InteractionModeChanged(object sender, SolidViewportInteractionMode mode)
        {
            _toolbar.SyncInteractionMode(mode);
            UpdateModeActionBar();
        }

        private void UpdateModeActionBar()
        {
            bool active = _viewport.IsInteractive && _viewport.InteractionMode != SolidViewportInteractionMode.Rotate;
            _modeActionBar.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            _undoPickBtn.Visibility = active &&
                _viewport.InteractionMode == SolidViewportInteractionMode.PickSectionPoints &&
                _viewport.PickedAnchorCount > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void RefreshSidePanels()
        {
            bool showThreeViews = _state.ShowThreeViews;
            SolidMesh mesh = SolidMeshCatalog.CreateMesh(_state);
            CrossSectionResult sec = CrossSectionSolver.ComputeSection(_state, mesh);
            bool showSectionCard = _showSectionCard && sec != null && sec.IsValid;

            _threeViewsPanel.Visibility = showThreeViews ? Visibility.Visible : Visibility.Collapsed;
            _sectionCard.Visibility = showSectionCard ? Visibility.Visible : Visibility.Collapsed;
            _threeViewsRow.Height = showThreeViews ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            _sectionCardRow.Height = showSectionCard ? new GridLength(1, GridUnitType.Star) : new GridLength(0);

            if (showThreeViews) _threeViewsPanel.SetState(_state);
            if (showSectionCard) _sectionCard.SetSection(sec, _state.SectionColorHex);

            bool anySide = showThreeViews || showSectionCard;
            _sidePanel.Visibility = anySide ? Visibility.Visible : Visibility.Collapsed;
            _sideColumn.Width = anySide ? new GridLength(168) : new GridLength(0);
        }
    }
}
