using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Rendering;

namespace SolidGeometry.Wpf
{
    /// <summary>
    /// Standalone interactive 3D solid geometry viewport powered by hardware-accelerated WPF Media3D
    /// (DirectX GPU smooth shading, 3-point studio lighting, and specular materials) layered with
    /// sub-pixel-aligned crisp vector edges, 3D section handles, and vertex annotations.
    /// </summary>
    public sealed class SolidGeometryViewport : Grid
    {
        private sealed class CallbackRenderLayer : FrameworkElement
        {
            private readonly Action<DrawingContext> _render;
            public CallbackRenderLayer(Action<DrawingContext> render)
            {
                _render = render;
                IsHitTestVisible = false;
                SnapsToDevicePixels = true;
            }
            protected override void OnRender(DrawingContext drawingContext)
            {
                _render?.Invoke(drawingContext);
            }
        }

        private readonly CallbackRenderLayer _shadowLayer;
        private readonly Viewport3D _viewport3D;
        private readonly CallbackRenderLayer _overlayLayer;
        private readonly CallbackRenderLayer _zoomHandleLayer;

        private SolidGeometryState _state;
        private SolidRenderScene _lastScene;
        private bool _interactive;
        private bool _isDarkBackground;
        private SolidViewportInteractionMode _interactionMode = SolidViewportInteractionMode.Rotate;
        private string _activePaintColorHex = "#EF4444";

        // Dragging state
        private SolidGeometryState _gestureStartState;
        private string _gestureOperation;
        private Point _lastPointer;
        private int _draggedAnchorIndex = -1;
        private bool _draggingNormalHandle;
        private double _normalDragStartOffset;
        private Point _normalDragStartPoint;
        private Vec2 _normalDragAxis2D = new Vec2(0, -1);
        private double _normalDragMinOffset = -1.2;
        private double _normalDragMaxOffset = 1.2;

        private static readonly Brush GuideDotBrush = CreateFrozenBrush(Color.FromArgb(145, 59, 130, 246));
        private static readonly Pen GuideDotPen = CreateFrozenPen(Color.FromArgb(190, 255, 255, 255), 1.2);
        private static readonly Brush PickedAnchorBrush = CreateFrozenBrush(Color.FromRgb(234, 88, 12));
        private static readonly Brush HoverSnapBrush = CreateFrozenBrush(Color.FromArgb(200, 37, 99, 235));
        private static readonly Pen AnchorWhiteBorderPen = CreateFrozenPen(Colors.White, 2.0);
        private static readonly Pen SectionPreviewDashPen = CreateFrozenDashPen(Color.FromRgb(234, 88, 12), 2.2, 4, 3);
        private static readonly Pen CutLineDashPen = CreateFrozenDashPen(Color.FromRgb(239, 68, 68), 2.5, 6, 4);

        private static Brush CreateFrozenBrush(Color color)
        {
            var b = new SolidColorBrush(color);
            b.Freeze();
            return b;
        }

        private static Pen CreateFrozenPen(Color color, double thickness)
        {
            var p = new Pen(CreateFrozenBrush(color), thickness);
            p.Freeze();
            return p;
        }

        private static Pen CreateFrozenDashPen(Color color, double thickness, double dash, double gap)
        {
            var p = new Pen(CreateFrozenBrush(color), thickness)
            {
                DashStyle = new DashStyle(new double[] { dash, gap }, 0)
            };
            p.Freeze();
            return p;
        }

        // Direct drag-to-scale corner grip & wheel/pinch zoom state
        private bool _draggingZoomHandle;
        private bool _hoverZoomHandle;
        private Point _zoomDragStartPoint;
        private double _zoomDragStartScale = 1.0;
        private bool _showZoomBadge;
        private readonly DispatcherTimer _zoomBadgeTimer;
        private bool _suppressZoomHandle;
        private readonly Dictionary<int, Point> _activeTouches = new Dictionary<int, Point>();
        private readonly Dictionary<int, TouchDevice> _activeTouchDevices = new Dictionary<int, TouchDevice>();
        private bool _isPinchZooming;
        private double _pinchStartDistance;
        private double _pinchStartZoom = 1.0;
        private SolidGeometryState _pinchStartState;

        // 3-point section picking state
        private readonly List<SolidEdgeAnchor> _pickedAnchors = new List<SolidEdgeAnchor>();
        private EdgeSnapResult _hoverSnap;
        private string _transientHint;

        // Line-cut section state
        private bool _isLineCutting;
        private Point _cutLineStart;
        private Point _cutLineEnd;

        // Smooth animation state (unfold or view preset)
        private readonly DispatcherTimer _animTimer;
        private DateTime _animStartUtc;
        private double _animDurationMs;
        private double _animUnfoldFrom, _animUnfoldTo;
        private bool _animatingUnfold;
        private Quat _animQuatFrom, _animQuatTo;
        private double _animYawTo, _animPitchTo;
        private bool _animatingView;
        private SolidGeometryState _animStartSnapshot;
        private string _animOperation;
        private SolidGeometryState _pendingPointerInputStart;

        public SolidGeometryViewport(SolidGeometryState state = null, bool interactive = true)
        {
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            _interactive = interactive;
            Background = Brushes.Transparent;
            ClipToBounds = true;
            Focusable = interactive;
            SnapsToDevicePixels = true;
            IsManipulationEnabled = false;
            Stylus.SetIsPressAndHoldEnabled(this, false);
            Stylus.SetIsFlicksEnabled(this, false);
            Cursor = interactive ? Cursors.Hand : Cursors.Arrow;

            _shadowLayer = new CallbackRenderLayer(RenderShadowLayer);
            _viewport3D = new Viewport3D
            {
                IsHitTestVisible = false,
                ClipToBounds = false,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            _overlayLayer = new CallbackRenderLayer(RenderOverlayLayer);
            _zoomHandleLayer = new CallbackRenderLayer(RenderZoomHandleLayer);

            Children.Add(_shadowLayer);
            Children.Add(_viewport3D);
            Children.Add(_overlayLayer);
            Children.Add(_zoomHandleLayer);

            _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _animTimer.Tick += AnimTimer_Tick;
            _zoomBadgeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
            _zoomBadgeTimer.Tick += (s, e) =>
            {
                _zoomBadgeTimer.Stop();
                if (!_draggingZoomHandle)
                {
                    _showZoomBadge = false;
                    _zoomHandleLayer.InvalidateVisual();
                }
            };
            Unloaded += SolidGeometryViewport_Unloaded;
        }

        private void SolidGeometryViewport_Unloaded(object sender, RoutedEventArgs e)
        {
            _animTimer.Stop();
            _zoomBadgeTimer.Stop();
            _animatingUnfold = false;
            _animatingView = false;
            _activeTouches.Clear();
            _activeTouchDevices.Clear();
            _isPinchZooming = false;
            _pinchStartState = null;
            if (_showZoomBadge)
            {
                _showZoomBadge = false;
                _zoomHandleLayer.InvalidateVisual();
            }
        }

        internal bool SuppressZoomHandle
        {
            get => _suppressZoomHandle;
            set
            {
                if (_suppressZoomHandle == value) return;
                _suppressZoomHandle = value;
                _zoomHandleLayer.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
                _zoomHandleLayer.InvalidateVisual();
            }
        }

        public bool IsDarkBackground
        {
            get => _isDarkBackground;
            set
            {
                if (_isDarkBackground == value) return;
                _isDarkBackground = value;
                RefreshVisuals();
            }
        }

        private void RefreshVisuals()
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 2 || h <= 2)
            {
                _shadowLayer.InvalidateVisual();
                _overlayLayer.InvalidateVisual();
                _zoomHandleLayer.InvalidateVisual();
                return;
            }

            _lastScene = SolidSceneBuilder.Build(_state, new Rect2D(0, 0, w, h),
                includeInteractiveHandles: _interactive, isDarkBackground: _isDarkBackground);
            Solid3DSceneBuilder.PopulateViewport(_viewport3D, _state, _lastScene, w, h);
            _shadowLayer.InvalidateVisual();
            _overlayLayer.InvalidateVisual();
            _zoomHandleLayer.InvalidateVisual();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            RefreshVisuals();
        }

        public event EventHandler<SolidGeometryStateChangedEventArgs> InteractionStarted;
        public event EventHandler<SolidGeometryStateChangedEventArgs> StatePreviewChanged;
        public event EventHandler<SolidGeometryStateChangedEventArgs> StateCommitted;
        public event EventHandler<SolidViewportInteractionMode> InteractionModeChanged;
        public event EventHandler<int> PickedAnchorCountChanged;

        public SolidGeometryState State => _state.Clone();
        public SolidRenderScene LastScene => _lastScene;
        public int PickedAnchorCount => _pickedAnchors.Count;

        public bool UndoLastPickedAnchor()
        {
            if (_interactionMode != SolidViewportInteractionMode.PickSectionPoints || _pickedAnchors.Count == 0)
                return false;
            _pickedAnchors.RemoveAt(_pickedAnchors.Count - 1);
            _transientHint = _pickedAnchors.Count == 0
                ? "请依次在立方体的棱上点击 3 个不共线点（拖空白处可旋转）"
                : $"已选 {_pickedAnchors.Count}/3 点，请继续点选棱上第 {_pickedAnchors.Count + 1} 个点";
            PickedAnchorCountChanged?.Invoke(this, _pickedAnchors.Count);
            RefreshVisuals();
            return true;
        }

        public bool IsInteractive
        {
            get => _interactive;
            set
            {
                _interactive = value;
                Focusable = value;
                UpdateCursor();
                RefreshVisuals();
            }
        }

        public SolidViewportInteractionMode InteractionMode
        {
            get => _interactionMode;
            set
            {
                if (_interactionMode == value) return;
                _interactionMode = value;
                _pickedAnchors.Clear();
                _hoverSnap = null;
                _isLineCutting = false;
                _transientHint = value == SolidViewportInteractionMode.PickSectionPoints
                    ? "请依次在立方体的棱上点击 3 个不共线点（拖空白处可旋转）"
                    : value == SolidViewportInteractionMode.LineCutSection
                        ? "请按住并在立方体上划一条切割直线"
                        : value == SolidViewportInteractionMode.FacePaint
                            ? "点击立方体任意面即可涂色"
                            : null;
                UpdateCursor();
                PickedAnchorCountChanged?.Invoke(this, 0);
                InteractionModeChanged?.Invoke(this, value);
                RefreshVisuals();
                CommitPendingPointerInput();
            }
        }

        public string ActivePaintColorHex
        {
            get => _activePaintColorHex;
            set
            {
                if (SolidGeometryState.IsValidHexColor(value))
                    _activePaintColorHex = value.ToUpperInvariant();
            }
        }

        public void SetState(SolidGeometryState state)
        {
            StopAnimation(commit: false);
            _pendingPointerInputStart = null;
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            RefreshVisuals();
        }

        public void AnimateUnfoldTo(double targetProgress, string operationName = null)
        {
            if (_state.Kind != SolidGeometryKind.Cube) return;
            SolidGeometryState previous = StopAnimationForReplacement();
            _animStartSnapshot = previous;
            _animUnfoldFrom = _state.UnfoldProgress;
            _animUnfoldTo = SolidGeometryState.Clamp(targetProgress, 0.0, 1.0);
            _animDurationMs = 600.0;
            _animStartUtc = DateTime.UtcNow;
            _animatingUnfold = true;
            _animatingView = false;
            _animOperation = operationName ?? (_animUnfoldTo > _animUnfoldFrom ? "展开立方体" : "收起立方体");
            if (Math.Abs(_animUnfoldTo - _animUnfoldFrom) < 1e-4)
            {
                _animatingUnfold = false;
                CommitAnimationSnapshotIfChanged();
                return;
            }
            _animTimer.Start();
        }

        public void AnimateToViewPreset(SolidViewPreset preset, bool resetZoom = false)
        {
            _animStartSnapshot = StopAnimationForReplacement();
            if (resetZoom && Math.Abs(_state.EffectiveZoom - SolidGeometryState.DefaultZoomScale) > 1e-3)
            {
                _state.SetZoomScale(SolidGeometryState.DefaultZoomScale);
                ShowTransientZoomBadge();
            }
            _animQuatFrom = _state.GetEffectiveOrientation();
            SolidGeometryState target = _state.Clone();
            target.ApplyViewPreset(preset);
            _animQuatTo = target.GetEffectiveOrientation();
            _animYawTo = target.YawDegrees;
            _animPitchTo = target.PitchDegrees;
            _animDurationMs = 260.0;
            _animStartUtc = DateTime.UtcNow;
            _animatingView = true;
            _animatingUnfold = false;
            _animOperation = resetZoom ? "复位视角与缩放" : "切换观察视角";
            _animTimer.Start();
        }

        private SolidGeometryState StopAnimationForReplacement()
        {
            SolidGeometryState previous = _pendingPointerInputStart?.Clone() ??
                (((_animatingUnfold || _animatingView) && _animStartSnapshot != null)
                    ? _animStartSnapshot.Clone()
                    : _state.Clone());
            StopAnimation(commit: false);
            _pendingPointerInputStart = null;
            return previous;
        }

        private void PrepareForPointerInput()
        {
            if (!_animatingUnfold && !_animatingView) return;
            _pendingPointerInputStart = _pendingPointerInputStart?.Clone() ??
                (_animStartSnapshot?.Clone() ?? _state.Clone());
            StopAnimation(commit: false);
        }

        private SolidGeometryState TakePointerInputStartState()
        {
            SolidGeometryState previous = _pendingPointerInputStart ?? _state;
            _pendingPointerInputStart = null;
            return previous.Clone();
        }

        private void CommitPendingPointerInput()
        {
            SolidGeometryState previous = TakePointerInputStartState();
            if (!StatesEquivalent(previous, _state))
                StateCommitted?.Invoke(this,
                    new SolidGeometryStateChangedEventArgs(previous, _state, "停止立体动画"));
        }

        private void CommitPointerInput(SolidGeometryState previous, string operation)
        {
            if (previous != null && !StatesEquivalent(previous, _state))
                RaiseDiscreteChange(previous, operation);
        }

        private void CommitAnimationSnapshotIfChanged()
        {
            SolidGeometryState previous = _animStartSnapshot;
            string operation = _animOperation;
            _animStartSnapshot = null;
            _animOperation = null;
            if (previous != null && !StatesEquivalent(previous, _state))
                StateCommitted?.Invoke(this, new SolidGeometryStateChangedEventArgs(previous, _state, operation));
        }

        // Programmatic rotation entry points (compatible with automated verification tests)
        public void BeginRotationEdit()
        {
            if (!_interactive || _gestureStartState != null) return;
            if (_pendingPointerInputStart != null)
            {
                BeginPointerRotationEdit();
                return;
            }
            StopAnimation(commit: true);
            _gestureStartState = _state.Clone();
            _gestureOperation = "旋转立体";
            InteractionStarted?.Invoke(this, new SolidGeometryStateChangedEventArgs(_gestureStartState, _state, _gestureOperation));
        }

        private void BeginPointerRotationEdit()
        {
            if (!_interactive || _gestureStartState != null) return;
            _gestureStartState = TakePointerInputStartState();
            _gestureOperation = "旋转立体";
            InteractionStarted?.Invoke(this, new SolidGeometryStateChangedEventArgs(_gestureStartState, _state, _gestureOperation));
        }

        public void UpdateRotationEdit(double horizontalDelta, double verticalDelta)
        {
            if (_gestureStartState == null) return;
            _state.RotateFree(horizontalDelta * 0.72, verticalDelta * 0.62);
            RefreshVisuals();
            StatePreviewChanged?.Invoke(this, new SolidGeometryStateChangedEventArgs(_gestureStartState, _state, _gestureOperation));
        }

        public void EndRotationEdit()
        {
            if (_gestureStartState == null) return;
            SolidGeometryState prev = _gestureStartState;
            string op = _gestureOperation;
            _gestureStartState = null;
            _gestureOperation = null;
            if (!StatesEquivalent(prev, _state))
                StateCommitted?.Invoke(this, new SolidGeometryStateChangedEventArgs(prev, _state, op));
        }

        private void RenderShadowLayer(DrawingContext drawingContext)
        {
            if (_lastScene == null && ActualWidth > 2 && ActualHeight > 2)
                _lastScene = SolidSceneBuilder.Build(_state, new Rect2D(0, 0, ActualWidth, ActualHeight),
                    includeInteractiveHandles: _interactive, isDarkBackground: _isDarkBackground);
            SolidGeometryRenderer.DrawGroundShadowOnly(drawingContext, _lastScene);
        }

        private void RenderOverlayLayer(DrawingContext drawingContext)
        {
            if (_lastScene == null && ActualWidth > 2 && ActualHeight > 2)
                _lastScene = SolidSceneBuilder.Build(_state, new Rect2D(0, 0, ActualWidth, ActualHeight),
                    includeInteractiveHandles: _interactive, isDarkBackground: _isDarkBackground);

            SolidGeometryRenderer.DrawOverlayOnly(drawingContext, _lastScene, _state.RenderMode == SolidRenderMode.Wireframe);

            // Overlay 3-point section picking preview (including touch-friendly edge midpoint guides)
            if (_interactionMode == SolidViewportInteractionMode.PickSectionPoints && _lastScene?.Camera != null)
            {
                for (int e = 0; e < SolidMeshCatalog.CubeEdges.Length; e++)
                {
                    Vec2 midScreen = _lastScene.Camera.ProjectToScreen(SolidMeshCatalog.EvaluateCubeEdge(e, 0.5));
                    drawingContext.DrawEllipse(GuideDotBrush, GuideDotPen, new Point(midScreen.X, midScreen.Y), 3.6, 3.6);
                }

                var pickedPoints = _pickedAnchors
                    .Select(a => _lastScene.Camera.ProjectToScreen(SolidMeshCatalog.EvaluateCubeEdge(a.EdgeIndex, a.Parameter)))
                    .ToList();

                for (int i = 0; i < pickedPoints.Count; i++)
                {
                    Point pt = new Point(pickedPoints[i].X, pickedPoints[i].Y);
                    if (i > 0)
                        drawingContext.DrawLine(SectionPreviewDashPen, new Point(pickedPoints[i - 1].X, pickedPoints[i - 1].Y), pt);
                    drawingContext.DrawEllipse(PickedAnchorBrush, AnchorWhiteBorderPen, pt, 7, 7);
                }

                if (_hoverSnap != null)
                {
                    Point sp = new Point(_hoverSnap.ScreenPoint.X, _hoverSnap.ScreenPoint.Y);
                    if (pickedPoints.Count > 0)
                        drawingContext.DrawLine(SectionPreviewDashPen, new Point(pickedPoints[pickedPoints.Count - 1].X, pickedPoints[pickedPoints.Count - 1].Y), sp);
                    drawingContext.DrawEllipse(HoverSnapBrush, AnchorWhiteBorderPen, sp, 7.5, 7.5);
                    DrawHintPill(drawingContext, _hoverSnap.Description, new Point(sp.X + 12, sp.Y - 24));
                }
            }

            // Overlay line-cut gesture preview
            if (_interactionMode == SolidViewportInteractionMode.LineCutSection && _isLineCutting)
            {
                drawingContext.DrawLine(CutLineDashPen, _cutLineStart, _cutLineEnd);
            }

            if (!string.IsNullOrEmpty(_transientHint) && _interactive)
            {
                DrawHintPill(drawingContext, _transientHint, new Point(10, Math.Max(8, ActualHeight - 32)));
            }
        }

        private void RenderZoomHandleLayer(DrawingContext drawingContext)
        {
            // Sleek drag-to-scale corner grip & live zoom badge (works in both Prep & Teaching modes!)
            if (_interactive && !_suppressZoomHandle && ActualWidth >= 140 && ActualHeight >= 110)
            {
                DrawZoomCornerHandle(drawingContext);
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!_interactive)
            {
                base.OnMouseLeftButtonDown(e);
                return;
            }

            PrepareForPointerInput();
            Point pos = e.GetPosition(this);
            Vec2 vPos = new Vec2(pos.X, pos.Y);
            EnsureSceneUpToDate();

            // 0. Direct drag-to-scale corner grip (drag outward to enlarge, inward to shrink; double-click resets 100%)
            if (HitTestZoomHandle(pos))
            {
                if (e.ClickCount >= 2)
                {
                    SolidGeometryState prev = TakePointerInputStartState();
                    if (Math.Abs(_state.EffectiveZoom - SolidGeometryState.DefaultZoomScale) > 1e-3)
                    {
                        _state.SetZoomScale(SolidGeometryState.DefaultZoomScale);
                        ShowTransientZoomBadge();
                        RefreshVisuals();
                    }
                    CommitPointerInput(prev, "重置立体缩放");
                    e.Handled = true;
                    return;
                }

                _draggingZoomHandle = true;
                _zoomDragStartPoint = pos;
                _zoomDragStartScale = _state.EffectiveZoom;
                _showZoomBadge = true;
                _zoomBadgeTimer.Stop();
                _gestureStartState = TakePointerInputStartState();
                _gestureOperation = "缩放立体图形";
                InteractionStarted?.Invoke(this, new SolidGeometryStateChangedEventArgs(_gestureStartState, _state, _gestureOperation));
                CaptureMouse();
                Cursor = Cursors.SizeNWSE;
                _zoomHandleLayer.InvalidateVisual();
                e.Handled = true;
                return;
            }

            // 1. Face paint click
            if (_interactionMode == SolidViewportInteractionMode.FacePaint)
            {
                int faceIdx = SolidSceneBuilder.HitTestFace(_lastScene, vPos);
                if (faceIdx >= 0)
                {
                    SolidGeometryState prev = TakePointerInputStartState();
                    if (_state.RenderMode == SolidRenderMode.Wireframe)
                        _state.SetRenderMode(SolidRenderMode.Translucent);
                    _state.SetFaceColor(faceIdx, _activePaintColorHex);
                    RefreshVisuals();
                    CommitPointerInput(prev, "单面填色");
                    e.Handled = true;
                    return;
                }
            }

            // 2. 3-point arbitrary section picking (generous 28px touch snap radius)
            if (_interactionMode == SolidViewportInteractionMode.PickSectionPoints && _state.Kind == SolidGeometryKind.Cube)
            {
                EdgeSnapResult snap = SolidSceneBuilder.SnapPointToCubeEdge(_lastScene, vPos, 28.0);
                if (snap != null)
                {
                    TryAddPickedSectionAnchor(new SolidEdgeAnchor(snap.EdgeIndex, snap.Parameter));
                    e.Handled = true;
                    return;
                }
            }

            // 3. Line-cut arbitrary section drawing (works on all 9 solids!)
            if (_interactionMode == SolidViewportInteractionMode.LineCutSection)
            {
                _isLineCutting = true;
                _cutLineStart = pos;
                _cutLineEnd = pos;
                CaptureMouse();
                e.Handled = true;
                RefreshVisuals();
                return;
            }

            // 4. Dragging arbitrary section handles (edge anchors on Cube, normal push handle on all solids)
            if (_state.SectionMode == SolidSectionMode.Arbitrary)
            {
                int anchorIdx = _state.Kind == SolidGeometryKind.Cube
                    ? SolidSceneBuilder.HitTestAnchorHandle(_lastScene, vPos, 18.0)
                    : -1;
                if (anchorIdx >= 0)
                {
                    _gestureStartState = TakePointerInputStartState();
                    // If the plane was shifted along its normal, materialize the shifted boundary into 3 edge anchors
                    // so dragging starts seamlessly from the exact rendered handle position with zero jump.
                    if (Math.Abs(_state.SectionNormalOffset) > 1e-4)
                    {
                        var materialized = CrossSectionSolver.MaterializeShiftedAnchors(_state.SectionAnchors, _state.SectionNormalOffset);
                        if (materialized != null && materialized.Count == 3)
                            _state.SetArbitrarySection(materialized, 0.0);
                    }
                    _draggedAnchorIndex = anchorIdx;
                    _gestureOperation = "调节任意切面";
                    InteractionStarted?.Invoke(this, new SolidGeometryStateChangedEventArgs(_gestureStartState, _state, _gestureOperation));
                    CaptureMouse();
                    Cursor = Cursors.Cross;
                    e.Handled = true;
                    return;
                }
                if (SolidSceneBuilder.HitTestNormalHandle(_lastScene, vPos, 20.0))
                {
                    _draggingNormalHandle = true;
                    _normalDragStartOffset = _state.SectionNormalOffset;
                    _normalDragStartPoint = pos;
                    Vec2 origin = _lastScene.NormalHandleOrigin;
                    Vec2 tip = _lastScene.NormalHandle.Position;
                    Vec2 axis2D = (tip - origin).Normalized();
                    _normalDragAxis2D = axis2D.LengthSquared < 0.01 ? new Vec2(0, -1) : axis2D;
                    (_normalDragMinOffset, _normalDragMaxOffset) = CrossSectionSolver.GetValidNormalOffsetRange(_state);
                    _gestureStartState = TakePointerInputStartState();
                    _gestureOperation = "平移切面";
                    InteractionStarted?.Invoke(this, new SolidGeometryStateChangedEventArgs(_gestureStartState, _state, _gestureOperation));
                    CaptureMouse();
                    Cursor = Cursors.SizeAll;
                    e.Handled = true;
                    return;
                }
            }

            // 5. Default: direct single-finger / left-drag 360-degree rotation!
            _lastPointer = pos;
            BeginPointerRotationEdit();
            CaptureMouse();
            Cursor = Cursors.SizeAll;
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_interactive)
            {
                base.OnMouseMove(e);
                return;
            }

            Point pos = e.GetPosition(this);
            Vec2 vPos = new Vec2(pos.X, pos.Y);

            if (_draggingZoomHandle && e.LeftButton == MouseButtonState.Pressed)
            {
                double deltaDiag = ((pos.X - _zoomDragStartPoint.X) + (pos.Y - _zoomDragStartPoint.Y)) * 0.5;
                double sensitivity = Math.Max(105.0, Math.Min(ActualWidth, ActualHeight) * 0.40);
                double factor = Math.Exp(deltaDiag / sensitivity);
                double nextZoom = SolidGeometryState.Clamp(_zoomDragStartScale * factor,
                    SolidGeometryState.MinZoomScale, SolidGeometryState.MaxZoomScale);
                if (Math.Abs(nextZoom - _state.EffectiveZoom) > 0.002)
                {
                    _state.SetZoomScale(nextZoom);
                    RefreshVisuals();
                    StatePreviewChanged?.Invoke(this, new SolidGeometryStateChangedEventArgs(_gestureStartState, _state, _gestureOperation));
                }
                e.Handled = true;
                return;
            }

            if (_interactionMode == SolidViewportInteractionMode.PickSectionPoints && e.LeftButton == MouseButtonState.Released)
            {
                EnsureSceneUpToDate();
                _hoverSnap = SolidSceneBuilder.SnapPointToCubeEdge(_lastScene, vPos, 24.0);
                RefreshVisuals();
                return;
            }

            if (_isLineCutting && e.LeftButton == MouseButtonState.Pressed)
            {
                _cutLineEnd = pos;
                RefreshVisuals();
                e.Handled = true;
                return;
            }

            if (_draggedAnchorIndex >= 0 && e.LeftButton == MouseButtonState.Pressed && _lastScene?.Camera != null)
            {
                SolidEdgeAnchor moved = CrossSectionSolver.SolveDraggedAnchor(
                    _state.SectionAnchors, _draggedAnchorIndex, vPos, _lastScene.Camera.ProjectToScreen, enableSnapping: true);
                List<SolidEdgeAnchor> updatedAnchors = _state.SectionAnchors
                    .Select(anchor => anchor.Clone()).ToList();
                updatedAnchors[_draggedAnchorIndex] = moved;
                try
                {
                    // Keep the persisted plane equation synchronized with the moved edge point.
                    // ComputeSection prioritizes this equation for arbitrary sections.
                    _state.SetArbitrarySection(updatedAnchors, _state.SectionNormalOffset);
                }
                catch (ArgumentException)
                {
                    _transientHint = "三个控制点不能共线，请换一个位置";
                    e.Handled = true;
                    return;
                }
                _transientHint = CrossSectionSolver.DescribeSnapParameter(moved.EdgeIndex, moved.Parameter);
                RefreshVisuals();
                StatePreviewChanged?.Invoke(this, new SolidGeometryStateChangedEventArgs(_gestureStartState, _state, _gestureOperation));
                e.Handled = true;
                return;
            }

            if (_draggingNormalHandle && e.LeftButton == MouseButtonState.Pressed && _lastScene?.Camera != null)
            {
                Vec2 delta = new Vec2(pos.X - _normalDragStartPoint.X, pos.Y - _normalDragStartPoint.Y);
                double projectedPixels = Vec2.Dot(delta, _normalDragAxis2D);
                double worldDelta = projectedPixels / Math.Max(20.0, _lastScene.Camera.Scale);
                double nextOffset = SolidGeometryState.Clamp(_normalDragStartOffset + worldDelta,
                    _normalDragMinOffset, _normalDragMaxOffset);
                _state.SetSectionNormalOffset(nextOffset);
                RefreshVisuals();
                StatePreviewChanged?.Invoke(this, new SolidGeometryStateChangedEventArgs(_gestureStartState, _state, _gestureOperation));
                e.Handled = true;
                return;
            }

            if (_gestureStartState != null && _draggedAnchorIndex < 0 && !_draggingNormalHandle &&
                e.LeftButton == MouseButtonState.Pressed)
            {
                UpdateRotationEdit(pos.X - _lastPointer.X, pos.Y - _lastPointer.Y);
                _lastPointer = pos;
                e.Handled = true;
                return;
            }

            // Hover highlight & NWSE cursor over drag-to-scale corner grip
            bool overZoom = e.LeftButton == MouseButtonState.Released && HitTestZoomHandle(pos);
            if (overZoom != _hoverZoomHandle)
            {
                _hoverZoomHandle = overZoom;
                UpdateCursor();
                _zoomHandleLayer.InvalidateVisual();
            }

            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            if (_hoverZoomHandle)
            {
                _hoverZoomHandle = false;
                UpdateCursor();
                _zoomHandleLayer.InvalidateVisual();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (!_interactive || e.Delta == 0)
            {
                base.OnMouseWheel(e);
                return;
            }

            PrepareForPointerInput();
            SolidGeometryState prev = TakePointerInputStartState();
            double step = e.Delta > 0 ? 1.10 : (1.0 / 1.10);
            double nextZoom = SolidGeometryState.Clamp(_state.EffectiveZoom * step,
                SolidGeometryState.MinZoomScale, SolidGeometryState.MaxZoomScale);
            if (Math.Abs(nextZoom - _state.EffectiveZoom) > 0.002)
            {
                _state.SetZoomScale(nextZoom);
                ShowTransientZoomBadge();
                RefreshVisuals();
                CommitPointerInput(prev, "缩放立体图形");
            }
            else
            {
                ShowTransientZoomBadge();
                CommitPointerInput(prev, "缩放立体图形");
            }
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_isLineCutting)
            {
                _isLineCutting = false;
                ReleaseMouseCapture();
                CommitLineCut(_cutLineStart, e.GetPosition(this));
                e.Handled = true;
                return;
            }

            if (_draggingZoomHandle)
            {
                _draggingZoomHandle = false;
                EndRotationEdit();
                ReleaseMouseCapture();
                ShowTransientZoomBadge();
                UpdateCursor();
                _zoomHandleLayer.InvalidateVisual();
                e.Handled = true;
                return;
            }

            if (_draggedAnchorIndex >= 0 || _draggingNormalHandle)
            {
                _draggedAnchorIndex = -1;
                _draggingNormalHandle = false;
                _transientHint = null;
                EndRotationEdit();
                ReleaseMouseCapture();
                UpdateCursor();
                RefreshVisuals();
                e.Handled = true;
                return;
            }

            if (_gestureStartState != null)
            {
                EndRotationEdit();
                ReleaseMouseCapture();
                UpdateCursor();
                e.Handled = true;
                return;
            }

            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape && _interactionMode != SolidViewportInteractionMode.Rotate)
            {
                InteractionMode = SolidViewportInteractionMode.Rotate;
                CommitPendingPointerInput();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnTouchDown(TouchEventArgs e)
        {
            if (!_interactive)
            {
                base.OnTouchDown(e);
                return;
            }

            _activeTouches[e.TouchDevice.Id] = e.GetTouchPoint(this).Position;
            _activeTouchDevices[e.TouchDevice.Id] = e.TouchDevice;
            if (_activeTouches.Count == 2)
            {
                // Transition smoothly into two-finger pinch-to-zoom on classroom touchscreens
                if (_gestureStartState != null)
                {
                    EndRotationEdit();
                    ReleaseMouseCapture();
                }
                _isLineCutting = false;
                _draggedAnchorIndex = -1;
                _draggingNormalHandle = false;
                _draggingZoomHandle = false;
                PrepareForPointerInput();

                var pts = _activeTouches.Values.ToArray();
                double dist = (pts[0] - pts[1]).Length;
                if (dist > 8.0)
                {
                    _isPinchZooming = true;
                    _pinchStartDistance = dist;
                    _pinchStartZoom = _state.EffectiveZoom;
                    _pinchStartState = TakePointerInputStartState();
                    _showZoomBadge = true;
                    _zoomBadgeTimer.Stop();
                    InteractionStarted?.Invoke(this, new SolidGeometryStateChangedEventArgs(_pinchStartState, _state, "双指缩放立体"));
                    foreach (TouchDevice device in _activeTouchDevices.Values)
                        device?.Capture(this);
                    e.Handled = true;
                    return;
                }
            }
            base.OnTouchDown(e);
        }

        protected override void OnTouchMove(TouchEventArgs e)
        {
            if (!_interactive)
            {
                base.OnTouchMove(e);
                return;
            }

            if (_activeTouches.ContainsKey(e.TouchDevice.Id))
                _activeTouches[e.TouchDevice.Id] = e.GetTouchPoint(this).Position;

            if (_isPinchZooming && _activeTouches.Count >= 2 && _pinchStartDistance > 8.0)
            {
                var pts = _activeTouches.Values.Take(2).ToArray();
                double dist = (pts[0] - pts[1]).Length;
                double factor = dist / _pinchStartDistance;
                double nextZoom = SolidGeometryState.Clamp(_pinchStartZoom * factor,
                    SolidGeometryState.MinZoomScale, SolidGeometryState.MaxZoomScale);
                if (Math.Abs(nextZoom - _state.EffectiveZoom) > 0.002)
                {
                    _state.SetZoomScale(nextZoom);
                    RefreshVisuals();
                    StatePreviewChanged?.Invoke(this, new SolidGeometryStateChangedEventArgs(_pinchStartState, _state, "双指缩放立体"));
                }
                e.Handled = true;
                return;
            }
            base.OnTouchMove(e);
        }

        protected override void OnTouchUp(TouchEventArgs e)
        {
            if (RemoveTouch(e.TouchDevice.Id))
            {
                e.Handled = true;
                return;
            }
            base.OnTouchUp(e);
        }

        protected override void OnTouchLeave(TouchEventArgs e)
        {
            if (!ReferenceEquals(e.TouchDevice.Captured, this))
                RemoveTouch(e.TouchDevice.Id);
            base.OnTouchLeave(e);
        }

        protected override void OnLostTouchCapture(TouchEventArgs e)
        {
            RemoveTouch(e.TouchDevice.Id);
            base.OnLostTouchCapture(e);
        }

        private bool RemoveTouch(int touchId)
        {
            _activeTouches.Remove(touchId);
            _activeTouchDevices.Remove(touchId);
            if (_isPinchZooming && _activeTouches.Count < 2)
            {
                _isPinchZooming = false;
                SolidGeometryState prev = _pinchStartState;
                _pinchStartState = null;
                ReleaseAllTouchCaptures();
                ShowTransientZoomBadge();
                if (prev != null && !StatesEquivalent(prev, _state))
                    StateCommitted?.Invoke(this, new SolidGeometryStateChangedEventArgs(prev, _state, "双指缩放立体"));
                return true;
            }
            return false;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            bool cancelledLineCut = _isLineCutting;
            _isLineCutting = false;
            _draggedAnchorIndex = -1;
            _draggingNormalHandle = false;
            _draggingZoomHandle = false;
            if (_gestureStartState != null) EndRotationEdit();
            UpdateCursor();
            base.OnLostMouseCapture(e);
            if (cancelledLineCut) CommitPendingPointerInput();
        }

        private void TryAddPickedSectionAnchor(SolidEdgeAnchor anchor)
        {
            Vec3 newPt = SolidMeshCatalog.EvaluateCubeEdge(anchor.EdgeIndex, anchor.Parameter);
            foreach (SolidEdgeAnchor existing in _pickedAnchors)
            {
                Vec3 pt = SolidMeshCatalog.EvaluateCubeEdge(existing.EdgeIndex, existing.Parameter);
                if (Vec3.Distance(pt, newPt) < 0.08)
                {
                    _transientHint = "该点与已选点重合，请选择其他位置";
                    RefreshVisuals();
                    return;
                }
            }

            if (_pickedAnchors.Count == 2)
            {
                Vec3 p1 = SolidMeshCatalog.EvaluateCubeEdge(_pickedAnchors[0].EdgeIndex, _pickedAnchors[0].Parameter);
                Vec3 p2 = SolidMeshCatalog.EvaluateCubeEdge(_pickedAnchors[1].EdgeIndex, _pickedAnchors[1].Parameter);
                if (Vec3.Cross(p2 - p1, newPt - p1).Length < 1e-3)
                {
                    _transientHint = "三点共线无法成面，请选择不共线的第三点";
                    RefreshVisuals();
                    return;
                }
            }

            _pickedAnchors.Add(anchor);
            PickedAnchorCountChanged?.Invoke(this, _pickedAnchors.Count);
            if (_pickedAnchors.Count < 3)
            {
                _transientHint = $"已选 {_pickedAnchors.Count}/3 点，请继续点选棱上第 {_pickedAnchors.Count + 1} 个点";
                RefreshVisuals();
                return;
            }

            SolidGeometryState prev = TakePointerInputStartState();
            _state.SetArbitrarySection(_pickedAnchors, 0.0);
            if (_state.RenderMode == SolidRenderMode.Solid)
                _state.SetRenderMode(SolidRenderMode.Translucent);
            _pickedAnchors.Clear();
            PickedAnchorCountChanged?.Invoke(this, 0);
            _hoverSnap = null;
            _transientHint = null;
            InteractionMode = SolidViewportInteractionMode.Rotate;
            RefreshVisuals();
            CommitPointerInput(prev, "三点绘制任意切面");
        }

        private void CommitLineCut(Point start, Point end)
        {
            EnsureSceneUpToDate();
            if (_lastScene?.Camera == null || (end - start).Length < 20)
            {
                _transientHint = "切割线过短，请划过立方体";
                RefreshVisuals();
                CommitPendingPointerInput();
                return;
            }
            bool hasPlane = _lastScene.Camera.TryBuildPlaneFromScreenCutLine(
                new Vec2(start.X, start.Y), new Vec2(end.X, end.Y), out Vec3 worldNormal, out double planeOffset);
            List<SolidEdgeAnchor> anchors = hasPlane && _state.Kind == SolidGeometryKind.Cube
                ? CrossSectionSolver.BuildAnchorsFromPlane(worldNormal, planeOffset)
                : null;
            if (!hasPlane || (_state.Kind == SolidGeometryKind.Cube && (anchors == null || anchors.Count != 3)))
            {
                _transientHint = "未切中立方体，请重新划过模型内部";
                RefreshVisuals();
                CommitPendingPointerInput();
                return;
            }

            SolidMesh targetMesh = SolidMeshCatalog.CreateMesh(_state);
            CrossSectionResult targetSection = CrossSectionSolver.ComputePlaneSectionByEquation(
                targetMesh, worldNormal, planeOffset, _state.Kind);
            if (!targetSection.IsValid)
            {
                _transientHint = "切线没有穿过实体，请重新划过模型内部";
                RefreshVisuals();
                CommitPendingPointerInput();
                return;
            }
            SolidGeometryState prev = TakePointerInputStartState();
            _state.SetArbitrarySectionPlane(worldNormal, planeOffset, 0.0,
                _state.Kind == SolidGeometryKind.Cube ? anchors : null);
            if (_state.RenderMode == SolidRenderMode.Solid)
                _state.SetRenderMode(SolidRenderMode.Translucent);
            _transientHint = null;
            InteractionMode = SolidViewportInteractionMode.Rotate;
            RefreshVisuals();
            CommitPointerInput(prev, "划线绘制任意切面");
        }

        private void AnimTimer_Tick(object sender, EventArgs e)
        {
            double elapsed = (DateTime.UtcNow - _animStartUtc).TotalMilliseconds;
            double t = Math.Min(1.0, elapsed / Math.Max(1.0, _animDurationMs));
            // Smooth cubic ease-in-out
            double eased = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;

            if (_animatingUnfold)
            {
                _state.SetUnfoldProgress(_animUnfoldFrom + (_animUnfoldTo - _animUnfoldFrom) * eased);
            }
            else if (_animatingView)
            {
                Quat q = Quat.Slerp(_animQuatFrom, _animQuatTo, eased);
                _state.SetOrientationQuaternion(q);
                if (t >= 1.0)
                {
                    _state.YawDegrees = _animYawTo;
                    _state.PitchDegrees = _animPitchTo;
                }
            }

            RefreshVisuals();
            StatePreviewChanged?.Invoke(this, new SolidGeometryStateChangedEventArgs(_animStartSnapshot, _state, _animOperation));

            if (t >= 1.0)
            {
                StopAnimation(commit: true);
            }
        }

        public void CommitPendingAnimation()
        {
            if (_animatingUnfold || _animatingView)
                StopAnimation(commit: true);
            else
                CommitPendingPointerInput();
        }

        private void StopAnimation(bool commit)
        {
            if (!_animatingUnfold && !_animatingView) return;
            _animTimer.Stop();
            SolidGeometryState prev = _animStartSnapshot;
            string op = _animOperation;
            _animatingUnfold = false;
            _animatingView = false;
            if (commit && prev != null && !StatesEquivalent(prev, _state))
            {
                _animStartSnapshot = null;
                _animOperation = null;
                StateCommitted?.Invoke(this, new SolidGeometryStateChangedEventArgs(prev, _state, op));
            }
            else if (!commit || prev == null || StatesEquivalent(prev, _state))
            {
                _animStartSnapshot = null;
                _animOperation = null;
            }
        }

        private void RaiseDiscreteChange(SolidGeometryState previous, string operation)
        {
            var args = new SolidGeometryStateChangedEventArgs(previous, _state, operation);
            StatePreviewChanged?.Invoke(this, args);
            StateCommitted?.Invoke(this, args);
        }

        private void EnsureSceneUpToDate()
        {
            if (_lastScene?.Camera == null)
            {
                _lastScene = SolidSceneBuilder.Build(_state,
                    new Rect2D(0, 0, Math.Max(100, ActualWidth), Math.Max(100, ActualHeight)),
                    includeInteractiveHandles: _interactive,
                    isDarkBackground: _isDarkBackground);
            }
        }

        private void UpdateCursor()
        {
            if (!_interactive) { Cursor = Cursors.Arrow; return; }
            if (_draggingZoomHandle || _hoverZoomHandle) { Cursor = Cursors.SizeNWSE; return; }
            Cursor = _interactionMode == SolidViewportInteractionMode.Rotate ? Cursors.Hand : Cursors.Cross;
        }

        private Rect GetZoomHandleRect()
        {
            const double size = 30.0;
            const double margin = 10.0;
            return new Rect(Math.Max(0, ActualWidth - size - margin), Math.Max(0, ActualHeight - size - margin), size, size);
        }

        private bool HitTestZoomHandle(Point pos)
        {
            if (!_interactive || _suppressZoomHandle || ActualWidth < 140 || ActualHeight < 110) return false;
            Rect r = GetZoomHandleRect();
            r.Inflate(5, 5);
            return r.Contains(pos);
        }

        private void ShowTransientZoomBadge()
        {
            _showZoomBadge = true;
            _zoomBadgeTimer.Stop();
            _zoomBadgeTimer.Start();
            _zoomHandleLayer.InvalidateVisual();
        }

        private void DrawZoomCornerHandle(DrawingContext dc)
        {
            Rect r = GetZoomHandleRect();
            bool active = _draggingZoomHandle || _hoverZoomHandle;

            Color bgCol = _isDarkBackground
                ? (active ? Color.FromArgb(228, 37, 99, 235) : Color.FromArgb(148, 12, 36, 30))
                : (active ? Color.FromArgb(232, 37, 99, 235) : Color.FromArgb(215, 255, 255, 255));
            Color borderCol = _isDarkBackground
                ? (active ? Color.FromArgb(235, 147, 197, 253) : Color.FromArgb(115, 125, 211, 252))
                : (active ? Color.FromArgb(220, 29, 78, 216) : Color.FromArgb(190, 203, 213, 225));
            Color strokeCol = active
                ? Colors.White
                : (_isDarkBackground ? Color.FromRgb(186, 230, 253) : Color.FromRgb(51, 65, 85));

            dc.DrawRoundedRectangle(new SolidColorBrush(bgCol), new Pen(new SolidColorBrush(borderCol), 1.15), r, 9, 9);

            // Crisp diagonal double-headed scale arrow (NW <-> SE)
            var arrowPen = new Pen(new SolidColorBrush(strokeCol), 1.65)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            double p1 = r.Left + 8.5, q1 = r.Top + 8.5;
            double p2 = r.Right - 8.5, q2 = r.Bottom - 8.5;
            dc.DrawLine(arrowPen, new Point(p1, q1), new Point(p2, q2));
            // Top-left arrowhead
            dc.DrawLine(arrowPen, new Point(p1, q1), new Point(p1 + 4.8, q1));
            dc.DrawLine(arrowPen, new Point(p1, q1), new Point(p1, q1 + 4.8));
            // Bottom-right arrowhead
            dc.DrawLine(arrowPen, new Point(p2, q2), new Point(p2 - 4.8, q2));
            dc.DrawLine(arrowPen, new Point(p2, q2), new Point(p2, q2 - 4.8));

            // Show live zoom percentage pill while dragging, wheel-zooming, hovering, or zoomed away from 100%
            bool zoomed = Math.Abs(_state.EffectiveZoom - 1.0) > 0.015;
            if (_showZoomBadge || active || zoomed)
            {
                int pct = (int)Math.Round(_state.EffectiveZoom * 100.0);
                string label = active ? $"拖拉缩放 {pct}%" : $"{pct}%";
                var ft = new FormattedText(label, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                    11, new SolidColorBrush(_isDarkBackground || active ? Color.FromRgb(240, 249, 255) : Color.FromRgb(30, 41, 59)), 1.0);
                double pillW = ft.Width + 14;
                double pillH = 24;
                var pillRect = new Rect(Math.Max(6, r.Left - pillW - 6), r.Top + (r.Height - pillH) * 0.5, pillW, pillH);
                Color pillBg = _isDarkBackground
                    ? Color.FromArgb(205, 12, 34, 29)
                    : Color.FromArgb(228, 255, 255, 255);
                Color pillBorder = _isDarkBackground
                    ? Color.FromArgb(115, 125, 211, 252)
                    : Color.FromArgb(185, 203, 213, 225);
                dc.DrawRoundedRectangle(new SolidColorBrush(pillBg), new Pen(new SolidColorBrush(pillBorder), 1.0), pillRect, 8, 8);
                dc.DrawText(ft, new Point(pillRect.Left + 7, pillRect.Top + (pillH - ft.Height) * 0.5 - 0.5));
            }
        }

        private static void DrawHintPill(DrawingContext dc, string text, Point pos)
        {
            var ft = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Microsoft YaHei UI"), 11, Brushes.White, 1.0);
            var rect = new Rect(pos.X, pos.Y, ft.Width + 16, ft.Height + 8);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(215, 30, 41, 59)), null, rect, 6, 6);
            dc.DrawText(ft, new Point(rect.Left + 8, rect.Top + 4));
        }

        private static bool StatesEquivalent(SolidGeometryState a, SolidGeometryState b) =>
            string.Equals(a?.ToJson(), b?.ToJson(), StringComparison.Ordinal);
    }
}
