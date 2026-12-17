using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Rendering;

namespace SolidGeometry.Wpf
{
    /// <summary>
    /// Standalone interactive 3D solid geometry viewport supporting direct single-finger 360-degree rotation,
    /// smooth unfolding/view animations, single-face coloring, 3-point &amp; line-cut arbitrary cross-section creation,
    /// and edge-crossing anchor dragging.
    /// </summary>
    public sealed class SolidGeometryViewport : FrameworkElement
    {
        private SolidGeometryState _state;
        private SolidRenderScene _lastScene;
        private bool _interactive;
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

        public SolidGeometryViewport(SolidGeometryState state = null, bool interactive = true)
        {
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            _interactive = interactive;
            Focusable = interactive;
            SnapsToDevicePixels = true;
            IsManipulationEnabled = false;
            Stylus.SetIsPressAndHoldEnabled(this, false);
            Stylus.SetIsFlicksEnabled(this, false);
            Cursor = interactive ? Cursors.Hand : Cursors.Arrow;

            _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _animTimer.Tick += AnimTimer_Tick;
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
            InvalidateVisual();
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
                InvalidateVisual();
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
                InvalidateVisual();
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
            _state = (state ?? SolidGeometryState.CreateDefault()).Clone();
            InvalidateVisual();
        }

        public void AnimateUnfoldTo(double targetProgress, string operationName = null)
        {
            if (_state.Kind != SolidGeometryKind.Cube) return;
            StopAnimation(commit: false);
            _animStartSnapshot = _state.Clone();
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
                return;
            }
            _animTimer.Start();
        }

        public void AnimateToViewPreset(SolidViewPreset preset)
        {
            StopAnimation(commit: false);
            _animStartSnapshot = _state.Clone();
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
            _animOperation = "切换观察视角";
            _animTimer.Start();
        }

        // Programmatic rotation entry points (compatible with automated verification tests)
        public void BeginRotationEdit()
        {
            if (!_interactive || _gestureStartState != null) return;
            StopAnimation(commit: false);
            _gestureStartState = _state.Clone();
            _gestureOperation = "旋转立体";
            InteractionStarted?.Invoke(this, new SolidGeometryStateChangedEventArgs(_gestureStartState, _state, _gestureOperation));
        }

        public void UpdateRotationEdit(double horizontalDelta, double verticalDelta)
        {
            if (_gestureStartState == null) return;
            _state.RotateFree(horizontalDelta * 0.72, verticalDelta * 0.62);
            InvalidateVisual();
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

        protected override void OnRender(DrawingContext drawingContext)
        {
            // Transparent hit-test surface so direct drags anywhere inside bounds are received
            drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            _lastScene = SolidGeometryRenderer.Draw(drawingContext, _state,
                new Rect(0, 0, ActualWidth, ActualHeight), includeInteractiveHandles: _interactive);

            // Overlay 3-point section picking preview (including touch-friendly edge midpoint guides)
            if (_interactionMode == SolidViewportInteractionMode.PickSectionPoints && _lastScene?.Camera != null)
            {
                var guideDotBrush = new SolidColorBrush(Color.FromArgb(145, 59, 130, 246));
                var guideDotPen = new Pen(new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)), 1.2);
                for (int e = 0; e < SolidMeshCatalog.CubeEdges.Length; e++)
                {
                    Vec2 midScreen = _lastScene.Camera.ProjectToScreen(SolidMeshCatalog.EvaluateCubeEdge(e, 0.5));
                    drawingContext.DrawEllipse(guideDotBrush, guideDotPen, new Point(midScreen.X, midScreen.Y), 3.6, 3.6);
                }

                var pickedPoints = _pickedAnchors
                    .Select(a => _lastScene.Camera.ProjectToScreen(SolidMeshCatalog.EvaluateCubeEdge(a.EdgeIndex, a.Parameter)))
                    .ToList();

                var previewPen = new Pen(new SolidColorBrush(Color.FromRgb(234, 88, 12)), 2.2)
                {
                    DashStyle = new DashStyle(new double[] { 4, 3 }, 0)
                };
                for (int i = 0; i < pickedPoints.Count; i++)
                {
                    Point pt = new Point(pickedPoints[i].X, pickedPoints[i].Y);
                    if (i > 0)
                        drawingContext.DrawLine(previewPen, new Point(pickedPoints[i - 1].X, pickedPoints[i - 1].Y), pt);
                    drawingContext.DrawEllipse(new SolidColorBrush(Color.FromRgb(234, 88, 12)),
                        new Pen(Brushes.White, 2), pt, 7, 7);
                }

                if (_hoverSnap != null)
                {
                    Point sp = new Point(_hoverSnap.ScreenPoint.X, _hoverSnap.ScreenPoint.Y);
                    if (pickedPoints.Count > 0)
                        drawingContext.DrawLine(previewPen, new Point(pickedPoints[pickedPoints.Count - 1].X, pickedPoints[pickedPoints.Count - 1].Y), sp);
                    drawingContext.DrawEllipse(new SolidColorBrush(Color.FromArgb(200, 37, 99, 235)),
                        new Pen(Brushes.White, 2), sp, 7.5, 7.5);
                    DrawHintPill(drawingContext, _hoverSnap.Description, new Point(sp.X + 12, sp.Y - 24));
                }
            }

            // Overlay line-cut gesture preview
            if (_interactionMode == SolidViewportInteractionMode.LineCutSection && _isLineCutting)
            {
                var cutPen = new Pen(new SolidColorBrush(Color.FromRgb(239, 68, 68)), 2.5)
                {
                    DashStyle = new DashStyle(new double[] { 6, 4 }, 0)
                };
                drawingContext.DrawLine(cutPen, _cutLineStart, _cutLineEnd);
            }

            if (!string.IsNullOrEmpty(_transientHint) && _interactive)
            {
                DrawHintPill(drawingContext, _transientHint, new Point(10, Math.Max(8, ActualHeight - 32)));
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!_interactive)
            {
                base.OnMouseLeftButtonDown(e);
                return;
            }

            StopAnimation(commit: true);
            Point pos = e.GetPosition(this);
            Vec2 vPos = new Vec2(pos.X, pos.Y);
            EnsureSceneUpToDate();

            // 1. Face paint click
            if (_interactionMode == SolidViewportInteractionMode.FacePaint)
            {
                int faceIdx = SolidSceneBuilder.HitTestFace(_lastScene, vPos);
                if (faceIdx >= 0)
                {
                    SolidGeometryState prev = _state.Clone();
                    if (_state.RenderMode == SolidRenderMode.Wireframe)
                        _state.SetRenderMode(SolidRenderMode.Translucent);
                    _state.SetFaceColor(faceIdx, _activePaintColorHex);
                    InvalidateVisual();
                    RaiseDiscreteChange(prev, "单面填色");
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

            // 3. Line-cut arbitrary section drawing
            if (_interactionMode == SolidViewportInteractionMode.LineCutSection && _state.Kind == SolidGeometryKind.Cube)
            {
                _isLineCutting = true;
                _cutLineStart = pos;
                _cutLineEnd = pos;
                CaptureMouse();
                e.Handled = true;
                InvalidateVisual();
                return;
            }

            // 4. Dragging arbitrary section handles (anchors or normal push handle)
            if (_state.SectionMode == SolidSectionMode.Arbitrary && _state.Kind == SolidGeometryKind.Cube)
            {
                int anchorIdx = SolidSceneBuilder.HitTestAnchorHandle(_lastScene, vPos, 18.0);
                if (anchorIdx >= 0)
                {
                    _gestureStartState = _state.Clone();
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
                    (_normalDragMinOffset, _normalDragMaxOffset) = CrossSectionSolver.GetValidNormalOffsetRange(_state.SectionAnchors);
                    _gestureStartState = _state.Clone();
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
            BeginRotationEdit();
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

            if (_interactionMode == SolidViewportInteractionMode.PickSectionPoints && e.LeftButton == MouseButtonState.Released)
            {
                EnsureSceneUpToDate();
                _hoverSnap = SolidSceneBuilder.SnapPointToCubeEdge(_lastScene, vPos, 24.0);
                InvalidateVisual();
                return;
            }

            if (_isLineCutting && e.LeftButton == MouseButtonState.Pressed)
            {
                _cutLineEnd = pos;
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            if (_draggedAnchorIndex >= 0 && e.LeftButton == MouseButtonState.Pressed && _lastScene?.Camera != null)
            {
                SolidEdgeAnchor moved = CrossSectionSolver.SolveDraggedAnchor(
                    _state.SectionAnchors, _draggedAnchorIndex, vPos, _lastScene.Camera.ProjectToScreen, enableSnapping: true);
                _state.SectionAnchors[_draggedAnchorIndex] = moved;
                _transientHint = CrossSectionSolver.DescribeSnapParameter(moved.EdgeIndex, moved.Parameter);
                InvalidateVisual();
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
                InvalidateVisual();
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

            base.OnMouseMove(e);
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

            if (_draggedAnchorIndex >= 0 || _draggingNormalHandle)
            {
                _draggedAnchorIndex = -1;
                _draggingNormalHandle = false;
                _transientHint = null;
                EndRotationEdit();
                ReleaseMouseCapture();
                UpdateCursor();
                InvalidateVisual();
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
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            _isLineCutting = false;
            _draggedAnchorIndex = -1;
            _draggingNormalHandle = false;
            if (_gestureStartState != null) EndRotationEdit();
            UpdateCursor();
            base.OnLostMouseCapture(e);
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
                    InvalidateVisual();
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
                    InvalidateVisual();
                    return;
                }
            }

            _pickedAnchors.Add(anchor);
            PickedAnchorCountChanged?.Invoke(this, _pickedAnchors.Count);
            if (_pickedAnchors.Count < 3)
            {
                _transientHint = $"已选 {_pickedAnchors.Count}/3 点，请继续点选棱上第 {_pickedAnchors.Count + 1} 个点";
                InvalidateVisual();
                return;
            }

            SolidGeometryState prev = _state.Clone();
            _state.SetArbitrarySection(_pickedAnchors, 0.0);
            if (_state.RenderMode == SolidRenderMode.Solid)
                _state.SetRenderMode(SolidRenderMode.Translucent);
            _pickedAnchors.Clear();
            PickedAnchorCountChanged?.Invoke(this, 0);
            _hoverSnap = null;
            _transientHint = null;
            InteractionMode = SolidViewportInteractionMode.Rotate;
            InvalidateVisual();
            RaiseDiscreteChange(prev, "三点绘制任意切面");
        }

        private void CommitLineCut(Point start, Point end)
        {
            EnsureSceneUpToDate();
            if (_lastScene?.Camera == null || (end - start).Length < 20)
            {
                _transientHint = "切割线过短，请划过立方体";
                InvalidateVisual();
                return;
            }
            Vec2 vStart = _lastScene.Camera.ScreenToView2D(new Vec2(start.X, start.Y));
            Vec2 vEnd = _lastScene.Camera.ScreenToView2D(new Vec2(end.X, end.Y));
            List<SolidEdgeAnchor> anchors = CrossSectionSolver.BuildAnchorsFromViewCutLine(
                _lastScene.Camera.Orientation, vStart, vEnd);
            if (anchors == null || anchors.Count != 3)
            {
                _transientHint = "未切中立方体，请重新划过模型内部";
                InvalidateVisual();
                return;
            }

            SolidGeometryState prev = _state.Clone();
            _state.SetArbitrarySection(anchors, 0.0);
            if (_state.RenderMode == SolidRenderMode.Solid)
                _state.SetRenderMode(SolidRenderMode.Translucent);
            _transientHint = null;
            InteractionMode = SolidViewportInteractionMode.Rotate;
            InvalidateVisual();
            RaiseDiscreteChange(prev, "划线绘制任意切面");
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

            InvalidateVisual();
            StatePreviewChanged?.Invoke(this, new SolidGeometryStateChangedEventArgs(_animStartSnapshot, _state, _animOperation));

            if (t >= 1.0)
            {
                StopAnimation(commit: true);
            }
        }

        private void StopAnimation(bool commit)
        {
            if (!_animatingUnfold && !_animatingView) return;
            _animTimer.Stop();
            SolidGeometryState prev = _animStartSnapshot;
            string op = _animOperation;
            _animatingUnfold = false;
            _animatingView = false;
            _animStartSnapshot = null;
            _animOperation = null;
            if (commit && prev != null && !StatesEquivalent(prev, _state))
                StateCommitted?.Invoke(this, new SolidGeometryStateChangedEventArgs(prev, _state, op));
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
                    includeInteractiveHandles: _interactive);
            }
        }

        private void UpdateCursor()
        {
            if (!_interactive) { Cursor = Cursors.Arrow; return; }
            Cursor = _interactionMode == SolidViewportInteractionMode.Rotate ? Cursors.Hand : Cursors.Cross;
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
