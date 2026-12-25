using ClassroomAi.Wpf;
using FunctionGraph.Core.Models;
using FunctionGraph.Wpf;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Recognition;
using SolidGeometry.Wpf;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Whiteboard.App;

namespace TeachingBoard.Host
{
    public partial class MiniBoardWindow : Window
    {
        private enum CanvasToolMode
        {
            Select,
            Pen,
            Highlighter,
            Eraser
        }

        private sealed class ModuleBoardState
        {
            public List<MiniBoardCard> Cards { get; } = new List<MiniBoardCard>();
            public List<MiniBoardCanvasItem> CanvasItems { get; } = new List<MiniBoardCanvasItem>();
            public List<SolidGeometryWorkspace> SolidWorkspaces { get; } = new List<SolidGeometryWorkspace>();
            public List<MiniBoardFunctionCard> FunctionCards { get; } = new List<MiniBoardFunctionCard>();
            public StrokeCollection InkStrokes { get; } = new StrokeCollection();
            public LinkedList<StrokeCollection> InkHistory { get; } = new LinkedList<StrokeCollection>();
            public int CascadeIndex { get; set; }
            public bool HasAutoSeeded { get; set; }
        }

        private const int MaxInkUndoSteps = 50;

        private readonly Dictionary<TeachingModuleMode, ModuleBoardState> _boardStates =
            new Dictionary<TeachingModuleMode, ModuleBoardState>
            {
                [TeachingModuleMode.SolidGeometry] = new ModuleBoardState(),
                [TeachingModuleMode.FunctionGraph] = new ModuleBoardState(),
                [TeachingModuleMode.AiTutor] = new ModuleBoardState(),
            };

        private ModuleBoardState CurrentBoardState => _boardStates[_currentMode];
        private List<MiniBoardCard> _cards => CurrentBoardState.Cards;
        private List<MiniBoardCanvasItem> _canvasItems => CurrentBoardState.CanvasItems;
        private List<SolidGeometryWorkspace> _solidWorkspaces => CurrentBoardState.SolidWorkspaces;
        private List<MiniBoardFunctionCard> _functionCards => CurrentBoardState.FunctionCards;
        private LinkedList<StrokeCollection> _inkHistory => CurrentBoardState.InkHistory;
        private int _cascadeIndex
        {
            get => CurrentBoardState.CascadeIndex;
            set => CurrentBoardState.CascadeIndex = value;
        }

        private MiniBoardCanvasItem _selectedItem;
        private MiniBoardFunctionCard _editingFunctionCard;
        private bool _hasActivatedModule;
        private bool _tutorWasMinimizedToOrb;
        private DateTime _dockEraserPopupClosedUtc;
        private bool _dockEraserPopupHooked;

        // AI Box Recognition & Candidate Switching State
        private OnnxSketchShapeClassifier _onnxSketchClassifier;
        private CancellationTokenSource _boxRecognizeCts;
        private CancellationTokenSource _sketchOverlayRecognizeCts;
        private MiniBoardCanvasItem _lastRecognizedItem;
        private List<Stroke> _lastRecognizedOriginalStrokes;
        private UnifiedSketchRecognitionResult _lastUnifiedRecognitionResult;
        private Rect _lastRecognizedCanvasRect;

        // Function Graph Offline ONNX Formula Recognizer
        private OnnxMathFormulaRecognizer _onnxMathFormulaRecognizer;

        // AI English Tutor
        private TutorWindow _tutorWindow;
        private StandaloneTutorServiceFactory _tutorFactory;
        private Task<TutorWindowServices> _tutorInitializationTask;
        private readonly List<Task> _activeUnusedTutorDisposeTasks = new List<Task>();
        private Task _pendingShutdownCleanupTask;
        private volatile bool _tutorUiConsumerActive;
        private bool _hostClosed;

        internal Task PendingShutdownCleanupTask => _pendingShutdownCleanupTask;

        private TeachingModuleMode _currentMode = TeachingModuleMode.SolidGeometry;
        private CanvasToolMode _currentTool = CanvasToolMode.Select;
        private bool _isDarkBoard;
        private Color _activeInkColor = Color.FromRgb(15, 23, 42);
        private int _zCounter = 10;
        private string _currentTopic = string.Empty;
        private string _customModelsDir;
        private bool _customModelsDirLocked;
        private IntPtr _externalOwnerHwnd = IntPtr.Zero;
        private DispatcherTimer _externalOwnerWatchdogTimer;
        private HostLaunchArgs _pendingLaunchArgs;

        public MiniBoardWindow(HostLaunchArgs initialArgs)
        {
            InitializeComponent();
            _pendingLaunchArgs = initialArgs ?? new HostLaunchArgs();
            _customModelsDir = TryNormalizeExistingModelDirectory(_pendingLaunchArgs.ModelsDirectory);
            _customModelsDirLocked = _customModelsDir != null;
            AnnotationInkCanvas.Strokes = CurrentBoardState.InkStrokes;

            AnnotationInkCanvas.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (e.StylusDevice != null) return;
                if (_currentTool == CanvasToolMode.Pen || _currentTool == CanvasToolMode.Highlighter ||
                    (_currentTool == CanvasToolMode.Eraser && AnnotationInkCanvas.Strokes.Count > 0))
                    PushInkUndoSnapshot();
            };
            AnnotationInkCanvas.PreviewStylusDown += (s, e) =>
            {
                if (_currentTool == CanvasToolMode.Pen || _currentTool == CanvasToolMode.Highlighter ||
                    (_currentTool == CanvasToolMode.Eraser && AnnotationInkCanvas.Strokes.Count > 0))
                    PushInkUndoSnapshot();
            };

            BoardSurface.SizeChanged += (s, e) =>
            {
                if (_selectedItem?.ContentElement is SolidGeometryWorkspace solid)
                    UpdateSolidToolbarPosition(_selectedItem, solid);
            };

            WireSketchOverlay();
            WireEmbeddedFunctionWorkspace();
            ApplyCanvasTool(CanvasToolMode.Select);
            ApplyInkColor(_activeInkColor);

            SourceInitialized += (s, e) =>
            {
                IntPtr owner = (_pendingLaunchArgs != null && _pendingLaunchArgs.OwnerHwnd != 0)
                    ? new IntPtr(_pendingLaunchArgs.OwnerHwnd)
                    : _externalOwnerHwnd;
                if (owner != IntPtr.Zero && Win32OwnerHelper.IsValidWindow(owner))
                {
                    _externalOwnerHwnd = owner;
                    Win32OwnerHelper.BindExternalOwner(this, owner);
                    Win32OwnerHelper.SyncBoundsToOwner(this, owner);
                    EnsureExternalOwnerWatchdogRunning();
                }
            };
        }

        private void EnsureExternalOwnerWatchdogRunning()
        {
            if (_hostClosed || _externalOwnerHwnd == IntPtr.Zero) return;
            if (_externalOwnerWatchdogTimer == null)
            {
                _externalOwnerWatchdogTimer = new DispatcherTimer(DispatcherPriority.Background)
                {
                    Interval = TimeSpan.FromSeconds(2)
                };
                _externalOwnerWatchdogTimer.Tick += ExternalOwnerWatchdogTimer_Tick;
            }
            if (!_externalOwnerWatchdogTimer.IsEnabled)
                _externalOwnerWatchdogTimer.Start();
        }

        private void ExternalOwnerWatchdogTimer_Tick(object sender, EventArgs e)
        {
            if (_hostClosed)
            {
                StopExternalOwnerWatchdog();
                return;
            }
            if (_externalOwnerHwnd != IntPtr.Zero && !Win32OwnerHelper.IsValidWindow(_externalOwnerHwnd))
            {
                StopExternalOwnerWatchdog();
                Close();
            }
        }

        private void StopExternalOwnerWatchdog()
        {
            if (_externalOwnerWatchdogTimer != null)
            {
                _externalOwnerWatchdogTimer.Stop();
                _externalOwnerWatchdogTimer.Tick -= ExternalOwnerWatchdogTimer_Tick;
                _externalOwnerWatchdogTimer = null;
            }
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_pendingLaunchArgs != null)
            {
                HostLaunchArgs args = _pendingLaunchArgs;
                _pendingLaunchArgs = null;
                ApplyLaunchCommand(args);
            }
        }

        public void ApplyLaunchCommand(HostLaunchArgs args)
        {
            if (args == null) return;
            _pendingLaunchArgs = null;

            if (args.ExitRequested)
            {
                Close();
                return;
            }

            if (args.Topic != null && (args.ParsedMode == TeachingModuleMode.AiTutor || !string.IsNullOrWhiteSpace(args.Topic)))
            {
                _currentTopic = args.Topic;
                _tutorWindow?.UpdateClassroomTopic(_currentTopic);
            }

            if (!_customModelsDirLocked && _tutorFactory == null)
            {
                string modelsDirectory = TryNormalizeExistingModelDirectory(args.ModelsDirectory);
                if (modelsDirectory != null)
                {
                    _customModelsDir = modelsDirectory;
                    _customModelsDirLocked = true;
                }
            }

            if (args.OwnerHwnd != 0)
            {
                IntPtr ownerHwnd = new IntPtr(args.OwnerHwnd);
                if (Win32OwnerHelper.IsValidWindow(ownerHwnd))
                {
                    _externalOwnerHwnd = ownerHwnd;
                    Win32OwnerHelper.BindExternalOwner(this, _externalOwnerHwnd);
                    Win32OwnerHelper.SyncBoundsToOwner(this, _externalOwnerHwnd);
                    EnsureExternalOwnerWatchdogRunning();
                }
            }

            Win32OwnerHelper.BringToFront(this);
            ActivateModuleMode(args.ParsedMode);
        }

        private static string TryNormalizeExistingModelDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try { return Directory.Exists(path) ? System.IO.Path.GetFullPath(path) : null; }
            catch (Exception ex)
            {
                ClassroomAiLog.Info("Ignoring an invalid models directory in the launch command: " + ex.Message);
                return null;
            }
        }

        private void ActivateModuleMode(TeachingModuleMode mode)
        {
            bool switchingModule = _hasActivatedModule && mode != _currentMode;

            CloseSketchOverlay(clearStrokes: false);
            CloseBoxRecognizeMode();
            FunctionWorkspaceOverlay.Visibility = Visibility.Collapsed;
            if (DockEraserPopup != null) DockEraserPopup.IsOpen = false;
            _editingFunctionCard = null;

            if (switchingModule)
            {
                SelectCanvasItem(null);
                SolidCandidateBar.Hide();
                _lastRecognizedItem = null;
                _lastRecognizedOriginalStrokes = null;
                _lastUnifiedRecognitionResult = null;

                if (_currentMode == TeachingModuleMode.AiTutor)
                {
                    _tutorWasMinimizedToOrb = AiTutorFloatingOrb.Visibility == Visibility.Visible;
                    AiTutorFloatingOrb.Visibility = Visibility.Collapsed;
                    if (_tutorWindow != null && _tutorWindow.IsVisible)
                    {
                        SetTutorUiConsumerActive(false);
                        _tutorWindow.Hide();
                    }
                }

                // Detach outgoing module's visuals (items stay preserved in _boardStates[_currentMode])
                CardsLayer.Children.Clear();
            }

            _currentMode = mode;

            if (switchingModule || !_hasActivatedModule)
            {
                ModuleBoardState incoming = CurrentBoardState;
                if (switchingModule)
                {
                    foreach (MiniBoardCard card in incoming.Cards)
                        CardsLayer.Children.Add(card);
                    foreach (MiniBoardCanvasItem item in incoming.CanvasItems)
                        CardsLayer.Children.Add(item);
                }
                AnnotationInkCanvas.Strokes = incoming.InkStrokes;
                UpdateEmptyBoardHintVisibility();
            }

            _hasActivatedModule = true;
            UpdateDockModuleVisuals();

            switch (mode)
            {
                case TeachingModuleMode.SolidGeometry:
                    ActiveModuleBadgeText.Text = "立体几何";
                    SolidQuickActions.Visibility = Visibility.Visible;
                    FunctionQuickActions.Visibility = Visibility.Collapsed;
                    TutorQuickActions.Visibility = Visibility.Collapsed;
                    if (!CurrentBoardState.HasAutoSeeded && _solidWorkspaces.Count == 0)
                    {
                        CurrentBoardState.HasAutoSeeded = true;
                        InsertSolidGeometryItem(SolidGeometryState.CreateDefault(SolidGeometryKind.Cube));
                    }
                    StatusHintText.Text = "选中立体可操作下方悬浮工具栏（切换/截面/展开/三视图），或使用 AI框选识别";
                    break;

                case TeachingModuleMode.FunctionGraph:
                    ActiveModuleBadgeText.Text = "函数图像";
                    SolidQuickActions.Visibility = Visibility.Collapsed;
                    FunctionQuickActions.Visibility = Visibility.Visible;
                    TutorQuickActions.Visibility = Visibility.Collapsed;
                    if (_functionCards.Count == 0 && _canvasItems.Count == 0 && _cards.Count == 0)
                        OpenEmbeddedFunctionWorkspace();
                    StatusHintText.Text = "手写转写、动态调参并一键插入交互坐标系";
                    break;

                case TeachingModuleMode.AiTutor:
                    ActiveModuleBadgeText.Text = "AI 英语外教";
                    SolidQuickActions.Visibility = Visibility.Collapsed;
                    FunctionQuickActions.Visibility = Visibility.Collapsed;
                    TutorQuickActions.Visibility = Visibility.Visible;
                    if (_tutorWindow != null && _tutorWasMinimizedToOrb)
                    {
                        AiTutorFloatingOrb.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        OpenTutorWindow(dockRight: true);
                    }
                    StatusHintText.Text = "右侧外教实时互动，单词闪卡与课堂总结直接贴板";
                    break;
            }
        }

        private void UpdateDockModuleVisuals()
        {
            Brush activeBg = (Brush)FindResource("ActiveModuleGradient");
            Brush normalFg = new SolidColorBrush(Color.FromRgb(203, 213, 225));

            SetDockButtonActive(DockSolidButton, _currentMode == TeachingModuleMode.SolidGeometry, activeBg, normalFg);
            SetDockButtonActive(DockFunctionButton, _currentMode == TeachingModuleMode.FunctionGraph, activeBg, normalFg);
            SetDockButtonActive(DockTutorButton, _currentMode == TeachingModuleMode.AiTutor, activeBg, normalFg);
        }

        private void UpdateDockToolVisuals()
        {
            Brush activeBg = new SolidColorBrush(Color.FromArgb(64, 59, 130, 246));
            Brush normalFg = new SolidColorBrush(Color.FromRgb(203, 213, 225));

            SetDockButtonActive(DockSelectButton, _currentTool == CanvasToolMode.Select, activeBg, normalFg);
            SetDockButtonActive(DockPenButton, _currentTool == CanvasToolMode.Pen, activeBg, normalFg);
            SetDockButtonActive(DockHighlighterButton, _currentTool == CanvasToolMode.Highlighter, activeBg, normalFg);
            SetDockButtonActive(DockEraserButton, _currentTool == CanvasToolMode.Eraser, activeBg, normalFg);
        }

        private static void SetDockButtonActive(Button btn, bool active, Brush activeBg, Brush normalFg)
        {
            if (btn == null) return;
            btn.Background = active ? activeBg : Brushes.Transparent;
            btn.Foreground = active ? Brushes.White : normalFg;
            btn.BorderBrush = active ? new SolidColorBrush(Color.FromArgb(110, 147, 197, 253)) : Brushes.Transparent;
        }

        private void DockSolid_Click(object sender, RoutedEventArgs e) => ActivateModuleMode(TeachingModuleMode.SolidGeometry);
        private void DockFunction_Click(object sender, RoutedEventArgs e) => ActivateModuleMode(TeachingModuleMode.FunctionGraph);
        private void DockTutor_Click(object sender, RoutedEventArgs e) => ActivateModuleMode(TeachingModuleMode.AiTutor);

        private void TopPill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && WindowState == WindowState.Normal)
            {
                try { DragMove(); } catch { }
            }
        }

        private void BoardSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (ReferenceEquals(e.OriginalSource, BoardSurface) ||
                ReferenceEquals(e.OriginalSource, CardsLayer) ||
                ReferenceEquals(e.OriginalSource, DotGridLayer))
            {
                SelectCanvasItem(null);
                SolidCandidateBar.Hide();
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;

            if (SolidBoxRecognizeOverlay.Visibility == Visibility.Visible)
            {
                CloseBoxRecognizeMode();
                e.Handled = true;
                return;
            }
            if (SolidSketchOverlay.Visibility == Visibility.Visible)
            {
                CloseSketchOverlay(clearStrokes: true);
                e.Handled = true;
                return;
            }
            if (FunctionWorkspaceOverlay.Visibility == Visibility.Visible)
            {
                FunctionWorkspaceOverlay.Visibility = Visibility.Collapsed;
                _editingFunctionCard = null;
                e.Handled = true;
                return;
            }
            if (SolidCandidateBar.Visibility == Visibility.Visible)
            {
                SolidCandidateBar.Hide();
                e.Handled = true;
                return;
            }

            HideToHost();
            e.Handled = true;
        }

        // ==================== Canvas Selection & Item Lifecycle ====================

        private void SelectCanvasItem(MiniBoardCanvasItem item)
        {
            if (ReferenceEquals(_selectedItem, item))
            {
                if (item != null)
                {
                    Panel.SetZIndex(item, ++_zCounter);
                    if (item.ContentElement is SolidGeometryWorkspace activeSolid)
                        UpdateSolidToolbarPosition(item, activeSolid);
                }
                return;
            }

            if (_selectedItem != null)
            {
                _selectedItem.SetSelected(false);
                if (_selectedItem.ContentElement is SolidGeometryWorkspace prevSolid)
                    prevSolid.ShowSelectionChrome = false;
            }

            _selectedItem = item;

            if (_selectedItem != null)
            {
                _selectedItem.SetSelected(true);
                Panel.SetZIndex(_selectedItem, ++_zCounter);
                if (_selectedItem.ContentElement is SolidGeometryWorkspace solid)
                {
                    solid.ShowSelectionChrome = true;
                    UpdateSolidToolbarPosition(_selectedItem, solid);
                }
            }
        }

        private void UpdateSolidToolbarPosition(MiniBoardCanvasItem item, SolidGeometryWorkspace workspace)
        {
            if (item == null || workspace == null) return;
            double surfaceW = BoardSurface.ActualWidth > 200 ? BoardSurface.ActualWidth : ActualWidth;
            double surfaceH = BoardSurface.ActualHeight > 200 ? BoardSurface.ActualHeight : ActualHeight;
            double left = Canvas.GetLeft(item);
            double top = Canvas.GetTop(item);
            if (double.IsNaN(left)) left = 0;
            if (double.IsNaN(top)) top = 0;

            // Leave clearance for the floating toolbar (66px) + bottom obsidian dock (82px)
            bool placeBelow = (top + item.Height + 66) <= (surfaceH - 82);
            workspace.SetToolbarBelowBox(placeBelow, 1.0, left, item.Width, surfaceW);
        }

        private void RegisterCanvasItem(MiniBoardCanvasItem item, Rect? preferredBounds = null)
        {
            double surfaceW = BoardSurface.ActualWidth > 200 ? BoardSurface.ActualWidth : ActualWidth;
            double surfaceH = BoardSurface.ActualHeight > 200 ? BoardSurface.ActualHeight : ActualHeight;

            double left;
            double top;
            if (preferredBounds.HasValue)
            {
                left = Math.Max(16, Math.Min(Math.Max(16, surfaceW - item.Width - 16), preferredBounds.Value.Left));
                top = Math.Max(78, Math.Min(Math.Max(78, surfaceH - item.Height - 156), preferredBounds.Value.Top));
            }
            else
            {
                if (TryFindZeroOverlapSlot(item.Width, item.Height, surfaceW, surfaceH, out Point zeroSlot))
                {
                    left = zeroSlot.X;
                    top = zeroSlot.Y;
                }
                else
                {
                    // No zero-overlap slot at current size -> add item first, then cleanly reflow all non-card items into a non-overlapping grid
                    Canvas.SetLeft(item, 24);
                    Canvas.SetTop(item, 82);
                    Panel.SetZIndex(item, ++_zCounter);
                    item.Selected += SelectCanvasItem;
                    item.BringToFrontRequested += i => Panel.SetZIndex(i, ++_zCounter);
                    item.DeleteRequested += RemoveCanvasItem;
                    _canvasItems.Add(item);
                    CardsLayer.Children.Add(item);
                    ReflowCanvasItemsToNonOverlappingGrid(surfaceW, surfaceH);
                    UpdateEmptyBoardHintVisibility();
                    return;
                }
            }

            Canvas.SetLeft(item, left);
            Canvas.SetTop(item, top);
            Panel.SetZIndex(item, ++_zCounter);

            item.Selected += SelectCanvasItem;
            item.BringToFrontRequested += i => Panel.SetZIndex(i, ++_zCounter);
            item.DeleteRequested += RemoveCanvasItem;

            _canvasItems.Add(item);
            CardsLayer.Children.Add(item);
            UpdateEmptyBoardHintVisibility();
        }

        private bool TryFindZeroOverlapSlot(double itemW, double itemH, double surfaceW, double surfaceH, out Point slot)
        {
            double minX = 24;
            double maxX = Math.Max(minX, surfaceW - itemW - 24);
            double minY = 82;
            double maxY = Math.Max(minY, surfaceH - itemH - 156);

            var occupied = new List<Rect>();
            foreach (MiniBoardCanvasItem existing in _canvasItems)
            {
                double ex = Canvas.GetLeft(existing);
                double ey = Canvas.GetTop(existing);
                if (double.IsNaN(ex) || double.IsNaN(ey)) continue;
                var r = new Rect(ex, ey, existing.Width, existing.Height);
                r.Inflate(14, 14);
                occupied.Add(r);
            }
            foreach (MiniBoardCard card in _cards)
            {
                double cx = Canvas.GetLeft(card);
                double cy = Canvas.GetTop(card);
                if (double.IsNaN(cx) || double.IsNaN(cy)) continue;
                var r = new Rect(cx, cy, card.Width, card.Height);
                r.Inflate(14, 14);
                occupied.Add(r);
            }

            if (occupied.Count == 0)
            {
                slot = new Point((minX + maxX) * 0.5, Math.Max(minY, Math.Min(maxY, (minY + maxY) * 0.5)));
                return true;
            }

            var candidates = new List<Point>();

            // Priority 1: clean side-by-side slots next to selected or most recent item
            MiniBoardCanvasItem anchor = _selectedItem ?? _canvasItems.LastOrDefault();
            if (anchor != null)
            {
                double ax = Canvas.GetLeft(anchor);
                double ay = Canvas.GetTop(anchor);
                if (!double.IsNaN(ax) && !double.IsNaN(ay))
                {
                    candidates.Add(new Point(ax + anchor.Width + 20, ay));
                    candidates.Add(new Point(ax - itemW - 20, ay));
                    candidates.Add(new Point(ax, ay + anchor.Height + 24));
                    candidates.Add(new Point(ax, ay - itemH - 24));
                }
            }

            // Priority 2: fine row-major scan across the usable canvas
            double stepX = 28;
            double stepY = 28;
            for (double y = minY; y <= maxY + 0.5; y += stepY)
            {
                double cy = Math.Min(y, maxY);
                for (double x = minX; x <= maxX + 0.5; x += stepX)
                {
                    candidates.Add(new Point(Math.Min(x, maxX), cy));
                }
            }

            foreach (Point raw in candidates)
            {
                if (raw.X < minX - 1 || raw.X > maxX + 1 || raw.Y < minY - 1 || raw.Y > maxY + 1)
                    continue;
                double cx = Math.Max(minX, Math.Min(maxX, raw.X));
                double cy = Math.Max(minY, Math.Min(maxY, raw.Y));
                var testRect = new Rect(cx, cy, itemW, itemH);

                bool overlaps = false;
                foreach (Rect occ in occupied)
                {
                    if (testRect.IntersectsWith(occ))
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (!overlaps)
                {
                    slot = new Point(cx, cy);
                    return true;
                }
            }

            slot = new Point(minX, minY);
            return false;
        }

        private void ReflowCanvasItemsToNonOverlappingGrid(double surfaceW, double surfaceH)
        {
            int count = _canvasItems.Count;
            if (count == 0) return;

            const double padX = 24;
            const double topY = 82;
            const double bottomReserve = 156;
            const double gapX = 20;
            const double gapY = 24;

            double usableW = Math.Max(320, surfaceW - padX * 2);
            double usableH = Math.Max(260, surfaceH - topY - bottomReserve);

            int cols = count <= 3 ? count : (int)Math.Ceiling(Math.Sqrt(count * (usableW / usableH)));
            cols = Math.Max(1, Math.Min(count, cols));
            int rows = (int)Math.Ceiling((double)count / cols);

            double cellW = Math.Floor((usableW - gapX * (cols - 1)) / cols);
            double cellH = Math.Floor((usableH - gapY * (rows - 1)) / rows);
            double itemW = Math.Max(240, Math.Min(430, cellW));
            double itemH = Math.Max(210, Math.Min(370, cellH));

            double totalGridW = cols * itemW + (cols - 1) * gapX;
            double totalGridH = rows * itemH + (rows - 1) * gapY;
            double startX = padX + Math.Max(0, (usableW - totalGridW) * 0.5);
            double startY = topY + Math.Max(0, (usableH - totalGridH) * 0.5);

            for (int i = 0; i < count; i++)
            {
                int r = i / cols;
                int c = i % cols;
                MiniBoardCanvasItem item = _canvasItems[i];
                item.MinItemWidth = Math.Min(item.MinItemWidth, itemW);
                item.MinItemHeight = Math.Min(item.MinItemHeight, itemH);
                item.Width = itemW;
                item.Height = itemH;
                Canvas.SetLeft(item, startX + c * (itemW + gapX));
                Canvas.SetTop(item, startY + r * (itemH + gapY));

                if (item.ContentElement is SolidGeometryWorkspace solid)
                    UpdateSolidToolbarPosition(item, solid);
            }
        }

        private void RemoveCanvasItem(MiniBoardCanvasItem item)
        {
            if (item == null) return;
            if (ReferenceEquals(_selectedItem, item))
                _selectedItem = null;
            if (ReferenceEquals(_lastRecognizedItem, item))
            {
                _lastRecognizedItem = null;
                SolidCandidateBar.Hide();
            }

            if (item.ContentElement is SolidGeometryWorkspace solid)
            {
                solid.ShowSelectionChrome = false;
                _solidWorkspaces.Remove(solid);
            }
            else if (item.ContentElement is MiniBoardFunctionCard fnCard)
            {
                if (ReferenceEquals(_editingFunctionCard, fnCard))
                    _editingFunctionCard = null;
                _functionCards.Remove(fnCard);
            }

            _canvasItems.Remove(item);
            CardsLayer.Children.Remove(item);
            UpdateEmptyBoardHintVisibility();
        }

        private void UpdateEmptyBoardHintVisibility()
        {
            bool hasContent = _cards.Count > 0 || _canvasItems.Count > 0;
            EmptyBoardHint.Visibility = hasContent ? Visibility.Collapsed : Visibility.Visible;
        }

        // ==================== Solid Geometry Module ====================

        private void CancelSketchOverlayRecognition()
        {
            CancellationTokenSource cts = _sketchOverlayRecognizeCts;
            _sketchOverlayRecognizeCts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }
        }

        private void CloseSketchOverlay(bool clearStrokes = true)
        {
            CancelSketchOverlayRecognition();
            SolidSketchOverlay.Visibility = Visibility.Collapsed;
            if (clearStrokes)
                SolidSketchOverlay.ClearStrokes();
        }

        private void WireSketchOverlay()
        {
            SolidSketchOverlay.StrokesSubmitted += async (s, strokes) =>
            {
                try
                {
                    await HandleSketchOverlayStrokesAsync(strokes);
                }
                catch (Exception ex)
                {
                    ApplicationLog.Error("MiniBoard sketch overlay handling failed.", ex);
                    if (!_hostClosed && SolidSketchOverlay.Visibility == Visibility.Visible)
                        SolidSketchOverlay.SetStatus("识别处理出现异常，已保留笔迹，可继续补画或重试");
                }
            };
            SolidSketchOverlay.SketchRecognized += (s, e) =>
            {
                CloseSketchOverlay(clearStrokes: true);
                if (e?.RecognizedState != null)
                {
                    MiniBoardCanvasItem created = InsertSolidGeometryItem(e.RecognizedState.Clone());
                    StatusHintText.Text = $"已识别立体几何：{SolidSketchRecognizer.GetKindDisplayName(e.RecognizedState.Kind)}";

                    if (e.Candidates != null && e.Candidates.Count > 0)
                    {
                        _lastRecognizedItem = created;
                        _lastRecognizedOriginalStrokes = null;
                        _lastUnifiedRecognitionResult = null;
                        var items = e.Candidates
                            .Select(c => (c.Kind.ToString(), string.IsNullOrWhiteSpace(c.DisplayName)
                                ? SolidSketchRecognizer.GetKindDisplayName(c.Kind)
                                : c.DisplayName))
                            .ToList();
                        string bestName = SolidSketchRecognizer.GetKindDisplayName(e.RecognizedState.Kind);
                        SolidCandidateBar.ShowUnified(bestName, e.RecognizedState.Kind.ToString(), items);
                    }
                }
            };
            SolidSketchOverlay.InsertPresetRequested += (s, kind) =>
            {
                CloseSketchOverlay(clearStrokes: true);
                InsertSolidGeometryItem(SolidGeometryState.CreateDefault(kind));
            };
            SolidSketchOverlay.ExitRequested += (s, e) =>
            {
                CloseSketchOverlay(clearStrokes: true);
            };
        }

        private async Task HandleSketchOverlayStrokesAsync(IReadOnlyList<SketchStroke2D> strokes)
        {
            if (_hostClosed || strokes == null || strokes.Count == 0) return;

            CancellationTokenSource previousCts = _sketchOverlayRecognizeCts;
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            _sketchOverlayRecognizeCts = cts;
            if (previousCts != null)
            {
                try { previousCts.Cancel(); } catch { }
            }
            CancellationToken token = cts.Token;

            SolidSketchOverlay.SetStatus("正在识别手绘图形...");
            UnifiedSketchRecognitionResult unified;
            bool isStillActive;
            bool timedOut = false;
            bool canceled = false;
            try
            {
                OnnxSketchShapeClassifier classifier = GetOnnxSketchClassifier();
                unified = await Task.Run(() => ClassifySketchWithGeometricRescue(classifier, strokes, token), token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                timedOut = ReferenceEquals(_sketchOverlayRecognizeCts, cts) && !_hostClosed;
                canceled = !timedOut;
                unified = null;
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("MiniBoard sketch overlay recognition failed.", ex);
                if (!_hostClosed && ReferenceEquals(_sketchOverlayRecognizeCts, cts))
                    SolidSketchOverlay.SetStatus("识别出现异常，已保留笔迹，可继续补画或重试");
                return;
            }
            finally
            {
                isStillActive = ReferenceEquals(_sketchOverlayRecognizeCts, cts);
                if (isStillActive)
                    _sketchOverlayRecognizeCts = null;
                try { cts.Dispose(); } catch { }
            }

            if (_hostClosed || timedOut || canceled || !isStillActive || SolidSketchOverlay.Visibility != Visibility.Visible)
            {
                if (timedOut && isStillActive && !_hostClosed && SolidSketchOverlay.Visibility == Visibility.Visible)
                    SolidSketchOverlay.SetStatus("识别超时，已保留笔迹，可继续补画或重试");
                return;
            }

            if (unified == null || !unified.IsRecognized || unified.Best == null)
            {
                SolidSketchOverlay.SetStatus("暂未识别为标准图形，已保留笔迹：可继续补画几笔、点击【立即识别】或【清空】");
                StatusHintText.Text = "暂未识别为标准图形，可继续补画后点击【立即识别】";
                return;
            }

            Rect fallbackRect = (unified.BoundingBox.Width > 10 && unified.BoundingBox.Height > 10)
                ? new Rect(unified.BoundingBox.X, unified.BoundingBox.Y, unified.BoundingBox.Width, unified.BoundingBox.Height)
                : new Rect(180, 120, 320, 280);

            SolidSketchOverlay.Visibility = Visibility.Collapsed;
            SolidSketchOverlay.ClearStrokes();
            ApplyCanvasTool(CanvasToolMode.Select);

            Color strokeColor = _activeInkColor;
            MiniBoardCanvasItem created = CreateCanvasItemFromCandidate(unified.Best, unified, fallbackRect, strokeColor);
            if (created == null) return;

            var originalInkStrokes = new List<Stroke>();
            foreach (SketchStroke2D sk in strokes)
            {
                if (sk?.Points == null || sk.Points.Count < 2) continue;
                var spc = new StylusPointCollection(sk.Points.Select(p => new StylusPoint(p.X, p.Y)));
                var inkStroke = new Stroke(spc)
                {
                    DrawingAttributes = new DrawingAttributes
                    {
                        Color = strokeColor,
                        Width = 3.2,
                        Height = 3.2,
                        FitToCurve = true
                    }
                };
                originalInkStrokes.Add(inkStroke);
            }

            _lastRecognizedItem = created;
            _lastRecognizedOriginalStrokes = originalInkStrokes;
            _lastUnifiedRecognitionResult = unified;
            _lastRecognizedCanvasRect = fallbackRect;

            var candidateItems = unified.Candidates
                .Select(c => (c.Key, c.DisplayName))
                .ToList();
            SolidCandidateBar.ShowUnified(unified.Best.DisplayName, unified.Best.Key, candidateItems);
            StatusHintText.Text = $"已识别为：{unified.Best.DisplayName}（可在上方候选栏一键切换或还原笔迹）";
        }

        private static UnifiedSketchRecognitionResult ClassifySketchWithGeometricRescue(
            OnnxSketchShapeClassifier classifier,
            IReadOnlyList<SketchStroke2D> strokes,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            UnifiedSketchRecognitionResult unified = classifier.Classify(strokes, cancellationToken);
            if (unified != null && unified.IsRecognized && unified.Best != null)
                return unified;

            var allPts = strokes.Where(s => s?.Points != null).SelectMany(s => s.Points).ToList();
            if (allPts.Count < 2) return unified;
            double minX = allPts.Min(p => p.X);
            double maxX = allPts.Max(p => p.X);
            double minY = allPts.Min(p => p.Y);
            double maxY = allPts.Max(p => p.Y);
            var bounds = new Rect2D(minX, minY, Math.Max(4.0, maxX - minX), Math.Max(4.0, maxY - minY));

            // Rescue 1: deterministic 3D solid recognizer
            SolidRecognitionResult r3d = SolidSketchRecognizer.Recognize(strokes, cancellationToken: cancellationToken);
            if (r3d.IsRecognized)
            {
                var rescued = new UnifiedSketchRecognitionResult
                {
                    IsRecognized = true,
                    BoundingBox = r3d.BoundingBox.Width > 1 ? r3d.BoundingBox : bounds
                };
                foreach (SolidRecognitionCandidate c in r3d.Candidates.Take(4))
                {
                    rescued.Candidates.Add(new UnifiedSketchCandidate
                    {
                        Key = c.Kind.ToString(),
                        DisplayName = c.DisplayName,
                        Is3D = true,
                        SolidKind = c.Kind,
                        Confidence = c.Confidence
                    });
                }
                rescued.Best = rescued.Candidates[0];
                return rescued;
            }

            // Rescue 2: deterministic 2D plane shape recognizer (Square, Rectangle, Circle, Triangle, etc.)
            PlaneShape2DResult r2d = SolidSketchRecognizer.Recognize2DPlaneShape(strokes, cancellationToken);
            if (r2d.IsRecognized)
            {
                var cand = new UnifiedSketchCandidate
                {
                    Key = r2d.Kind.ToString(),
                    DisplayName = r2d.DisplayName,
                    Is3D = false,
                    PlaneKind = r2d.Kind,
                    Confidence = r2d.Confidence
                };
                var rescued = new UnifiedSketchRecognitionResult
                {
                    IsRecognized = true,
                    Best = cand,
                    BoundingBox = r2d.BoundingBox.Width > 1 ? r2d.BoundingBox : bounds,
                    LineStart = r2d.LineStart,
                    LineEnd = r2d.LineEnd
                };
                rescued.Candidates.Add(cand);
                if (unified?.Candidates != null)
                {
                    foreach (UnifiedSketchCandidate extra in unified.Candidates)
                    {
                        if (!string.Equals(extra.Key, cand.Key, StringComparison.OrdinalIgnoreCase) && rescued.Candidates.Count < 4)
                            rescued.Candidates.Add(extra);
                    }
                }
                return rescued;
            }

            return unified;
        }

        private void AddSolidPreset_Click(object sender, RoutedEventArgs e)
        {
            ApplyCanvasTool(CanvasToolMode.Select);
            SolidGeometryKind kind = SolidGeometryKind.Cube;
            if (sender is Button btn && btn.Tag is string tag && Enum.TryParse(tag, out SolidGeometryKind parsed))
                kind = parsed;
            InsertSolidGeometryItem(SolidGeometryState.CreateDefault(kind));
        }

        private void SketchSolidButton_Click(object sender, RoutedEventArgs e)
        {
            GetOnnxSketchClassifier().WarmUpInBackground();
            CancelSketchOverlayRecognition();
            ApplyCanvasTool(CanvasToolMode.Select);
            CloseBoxRecognizeMode();
            SelectCanvasItem(null);
            SolidCandidateBar.Hide();
            SolidSketchOverlay.ClearStrokes();
            SolidSketchOverlay.Visibility = Visibility.Visible;
            StatusHintText.Text = "在画布上手绘立体图形或平面图形（正方体/圆柱/圆锥/球体/正方形/圆形/三角形等）";
        }

        private MiniBoardCanvasItem InsertSolidGeometryItem(SolidGeometryState state, Rect? preferredBounds = null)
        {
            SolidGeometryState effectiveState = (state ?? SolidGeometryState.CreateDefault(SolidGeometryKind.Cube)).Clone();
            var workspace = new SolidGeometryWorkspace(effectiveState, interactive: true)
            {
                IsDarkBackground = _isDarkBoard,
                ShowSelectionChrome = true
            };

            double surfaceW = BoardSurface.ActualWidth > 200 ? BoardSurface.ActualWidth : ActualWidth;
            double surfaceH = BoardSurface.ActualHeight > 200 ? BoardSurface.ActualHeight : ActualHeight;
            double responsiveW = Math.Max(320, Math.Min(420, Math.Floor((surfaceW - 48 - 40) / 3.0)));
            double responsiveH = Math.Max(280, Math.Min(360, Math.Floor(surfaceH - 82 - 156)));
            double width = preferredBounds.HasValue ? Math.Max(320, preferredBounds.Value.Width) : responsiveW;
            double height = preferredBounds.HasValue ? Math.Max(260, preferredBounds.Value.Height) : responsiveH;

            var item = new MiniBoardCanvasItem(workspace, width, height, showBuiltInActionBar: false, dragLabel: "拖动移动立体")
            {
                MinItemWidth = 240,
                MinItemHeight = 210
            };

            _solidWorkspaces.Add(workspace);
            RegisterCanvasItem(item, preferredBounds);

            workspace.BringToFrontRequested += (s, e) => SelectCanvasItem(item);
            workspace.CloneRequested += (s, e) => InsertSolidGeometryItem(workspace.State.Clone());
            workspace.DeleteRequested += (s, e) => RemoveCanvasItem(item);
            workspace.SnapshotRequested += (s, snap) =>
            {
                if (snap?.Snapshot != null)
                    InsertBitmapSnapshotCard(snap.Snapshot, string.IsNullOrWhiteSpace(snap.SuggestedTitle) ? "立体几何定格" : snap.SuggestedTitle);
            };
            item.BoundsChanged += i => UpdateSolidToolbarPosition(i, workspace);

            SelectCanvasItem(item);
            Dispatcher.BeginInvoke(new Action(() => UpdateSolidToolbarPosition(item, workspace)));
            return item;
        }

        // ==================== AI Box Recognition (3D Solids + 2D Shapes) ====================

        private OnnxSketchShapeClassifier GetOnnxSketchClassifier()
        {
            if (_onnxSketchClassifier == null)
                _onnxSketchClassifier = new OnnxSketchShapeClassifier();
            return _onnxSketchClassifier;
        }

        private void OpenBoxRecognizeButton_Click(object sender, RoutedEventArgs e)
        {
            OpenBoxRecognizeMode();
        }

        private void OpenBoxRecognizeMode()
        {
            GetOnnxSketchClassifier().WarmUpInBackground();
            ApplyCanvasTool(CanvasToolMode.Select);
            CloseSketchOverlay(clearStrokes: true);
            FunctionWorkspaceOverlay.Visibility = Visibility.Collapsed;
            _editingFunctionCard = null;
            SelectCanvasItem(null);
            SolidCandidateBar.Hide();
            SolidBoxRecognizeOverlay.Reset();
            SolidBoxRecognizeOverlay.Visibility = Visibility.Visible;
            StatusHintText.Text = "在画布上拖动框选手绘笔迹，AI 将自动识别为标准平面图形或 3D 立体图形";
        }

        private void CloseBoxRecognizeMode()
        {
            CancellationTokenSource cts = _boxRecognizeCts;
            _boxRecognizeCts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }
            SolidBoxRecognizeOverlay.Reset();
            SolidBoxRecognizeOverlay.Visibility = Visibility.Collapsed;
        }

        private void SolidBoxRecognizeOverlay_ExitRequested(object sender, EventArgs e)
        {
            CloseBoxRecognizeMode();
        }

        private async void SolidBoxRecognizeOverlay_BoxSelected(object sender, Rect overlayRect)
        {
            try
            {
                Point topLeft = SolidBoxRecognizeOverlay.TranslatePoint(overlayRect.TopLeft, AnnotationInkCanvas);
                Point bottomRight = SolidBoxRecognizeOverlay.TranslatePoint(overlayRect.BottomRight, AnnotationInkCanvas);
                var canvasRect = new Rect(topLeft, bottomRight);
                await RecognizeBoxedInkStrokesAsync(canvasRect);
            }
            catch (Exception ex)
            {
                if (_hostClosed || SolidBoxRecognizeOverlay.Visibility != Visibility.Visible) return;
                ApplicationLog.Error("MiniBoard box sketch recognition failed.", ex);
                SolidBoxRecognizeOverlay.SetBusy(false);
                SolidBoxRecognizeOverlay.SetStatus("图形识别出现异常，请重新框选重试", isWarning: true);
            }
        }

        private async Task RecognizeBoxedInkStrokesAsync(Rect canvasRect)
        {
            if (_hostClosed || SolidBoxRecognizeOverlay.Visibility != Visibility.Visible) return;
            List<Stroke> matchedStrokes = FindInkStrokesInRect(AnnotationInkCanvas.Strokes, canvasRect, margin: 6.0);
            if (matchedStrokes.Count == 0)
            {
                SolidBoxRecognizeOverlay.SetBusy(false);
                SolidBoxRecognizeOverlay.SetStatus("框选区域内未找到手绘笔迹，请先用画笔绘出图形再框选", isWarning: true);
                return;
            }

            var sketchStrokes = new List<SketchStroke2D>();
            foreach (Stroke stroke in matchedStrokes)
            {
                if (stroke?.StylusPoints == null || stroke.StylusPoints.Count < 2) continue;
                var pts = new List<Vec2>(stroke.StylusPoints.Count);
                foreach (StylusPoint sp in stroke.StylusPoints)
                    pts.Add(new Vec2(sp.X, sp.Y));
                sketchStrokes.Add(new SketchStroke2D(pts));
            }

            if (sketchStrokes.Count == 0)
            {
                SolidBoxRecognizeOverlay.SetBusy(false);
                SolidBoxRecognizeOverlay.SetStatus("框选笔迹点数过少，请重新框选完整图形", isWarning: true);
                return;
            }

            CancellationTokenSource previousCts = _boxRecognizeCts;
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            _boxRecognizeCts = cts;
            if (previousCts != null)
            {
                try { previousCts.Cancel(); } catch { }
            }
            CancellationToken token = cts.Token;

            SolidBoxRecognizeOverlay.SetBusy(true, $"正在识别框选的 {matchedStrokes.Count} 条笔迹...");

            UnifiedSketchRecognitionResult unified;
            bool isStillActive;
            bool timedOut = false;
            bool canceled = false;
            try
            {
                OnnxSketchShapeClassifier classifier = GetOnnxSketchClassifier();
                unified = await Task.Run(() => ClassifySketchWithGeometricRescue(classifier, sketchStrokes, token), token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                timedOut = ReferenceEquals(_boxRecognizeCts, cts) && !_hostClosed;
                canceled = !timedOut;
                unified = null;
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("MiniBoard ONNX sketch classification failed.", ex);
                if (!_hostClosed && ReferenceEquals(_boxRecognizeCts, cts) &&
                    SolidBoxRecognizeOverlay.Visibility == Visibility.Visible)
                {
                    SolidBoxRecognizeOverlay.SetBusy(false);
                    SolidBoxRecognizeOverlay.SetStatus("图形识别出现异常，请重新框选重试", isWarning: true);
                }
                return;
            }
            finally
            {
                isStillActive = ReferenceEquals(_boxRecognizeCts, cts);
                if (isStillActive)
                    _boxRecognizeCts = null;
                try { cts.Dispose(); } catch { }
            }

            if (_hostClosed || timedOut || canceled || !isStillActive ||
                SolidBoxRecognizeOverlay.Visibility != Visibility.Visible)
            {
                if (timedOut && isStillActive && !_hostClosed &&
                    SolidBoxRecognizeOverlay.Visibility == Visibility.Visible)
                {
                    SolidBoxRecognizeOverlay.SetBusy(false);
                    SolidBoxRecognizeOverlay.SetStatus("识别超时，请重新框选重试", isWarning: true);
                }
                return;
            }

            SolidBoxRecognizeOverlay.SetBusy(false);

            if (!matchedStrokes.All(s => AnnotationInkCanvas.Strokes.Contains(s)))
            {
                SolidBoxRecognizeOverlay.SetStatus("识别期间笔迹已变更，请重新框选", isWarning: true);
                return;
            }

            if (unified == null || !unified.IsRecognized || unified.Best == null)
            {
                SolidBoxRecognizeOverlay.SetStatus("未能识别为标准平面或立体图形，可补画几笔或扩大框选区域重试", isWarning: true);
                return;
            }

            // Determine ink color from first matched stroke for 2D shape stroke styling
            Color strokeColor = matchedStrokes[0].DrawingAttributes?.Color ?? _activeInkColor;

            // Record undo snapshot before removing hand-drawn strokes
            PushInkUndoSnapshot();

            // Remove matched hand-drawn strokes (keep reference for revert-to-ink)
            foreach (Stroke s in matchedStrokes)
                AnnotationInkCanvas.Strokes.Remove(s);

            CloseBoxRecognizeMode();
            ApplyCanvasTool(CanvasToolMode.Select);

            MiniBoardCanvasItem created = CreateCanvasItemFromCandidate(unified.Best, unified, canvasRect, strokeColor);
            if (created == null)
            {
                foreach (Stroke s in matchedStrokes)
                    AnnotationInkCanvas.Strokes.Add(s);
                return;
            }

            _lastRecognizedItem = created;
            _lastRecognizedOriginalStrokes = matchedStrokes;
            _lastUnifiedRecognitionResult = unified;
            _lastRecognizedCanvasRect = canvasRect;

            var candidateItems = unified.Candidates
                .Select(c => (c.Key, c.DisplayName))
                .ToList();
            SolidCandidateBar.ShowUnified(unified.Best.DisplayName, unified.Best.Key, candidateItems);
            StatusHintText.Text = $"AI 已识别为：{unified.Best.DisplayName}（可在上方候选栏一键切换或还原笔迹）";
        }

        private MiniBoardCanvasItem CreateCanvasItemFromCandidate(
            UnifiedSketchCandidate candidate,
            UnifiedSketchRecognitionResult context,
            Rect fallbackRect,
            Color strokeColor)
        {
            if (candidate == null) return null;

            Rect strokeBounds = (context != null && context.BoundingBox.Width > 10 && context.BoundingBox.Height > 10)
                ? new Rect(context.BoundingBox.X, context.BoundingBox.Y, context.BoundingBox.Width, context.BoundingBox.Height)
                : fallbackRect;

            if (candidate.Is3D)
            {
                double surfaceW = BoardSurface.ActualWidth > 200 ? BoardSurface.ActualWidth : ActualWidth;
                double surfaceH = BoardSurface.ActualHeight > 200 ? BoardSurface.ActualHeight : ActualHeight;
                double w = Math.Max(400, Math.Min(surfaceW - 48, strokeBounds.Width + 130));
                double h = Math.Max(360, Math.Min(surfaceH - 180, strokeBounds.Height + 120));
                double left = strokeBounds.Left + (strokeBounds.Width - w) * 0.5;
                double top = strokeBounds.Top + (strokeBounds.Height - h) * 0.5;
                return InsertSolidGeometryItem(SolidGeometryState.CreateDefault(candidate.SolidKind), new Rect(left, top, w, h));
            }

            return InsertRecognized2DShapeItem(candidate.PlaneKind, strokeBounds, context, strokeColor);
        }

        private MiniBoardCanvasItem InsertRecognized2DShapeItem(
            PlaneShape2DKind kind,
            Rect bounds,
            UnifiedSketchRecognitionResult context,
            Color strokeColor)
        {
            double w = Math.Max(80, bounds.Width);
            double h = Math.Max(80, bounds.Height);
            if (kind == PlaneShape2DKind.Circle || kind == PlaneShape2DKind.Square)
            {
                double side = Math.Max(80, (w + h) * 0.5);
                w = side;
                h = side;
            }
            double left = bounds.Left + (bounds.Width - w) * 0.5;
            double top = bounds.Top + (bounds.Height - h) * 0.5;

            var strokeBrush = new SolidColorBrush(strokeColor);
            var fillBrush = new SolidColorBrush(Color.FromArgb(24, strokeColor.R, strokeColor.G, strokeColor.B));

            UIElement shapeVisual = Build2DPlaneShapeVisual(kind, w, h, context, strokeBrush, fillBrush);
            var hostBorder = new Grid
            {
                Background = Brushes.Transparent,
                Children = { shapeVisual }
            };

            string displayName = SolidSketchRecognizer.GetPlane2DDisplayName(kind);
            var item = new MiniBoardCanvasItem(hostBorder, w, h, showBuiltInActionBar: true, dragLabel: displayName)
            {
                MinItemWidth = 60,
                MinItemHeight = 60
            };
            item.EnableBodyDrag();
            item.CloneRequested += src =>
            {
                double curL = Canvas.GetLeft(src);
                double curT = Canvas.GetTop(src);
                if (double.IsNaN(curL)) curL = left;
                if (double.IsNaN(curT)) curT = top;
                InsertRecognized2DShapeItem(kind, new Rect(curL + 24, curT + 24, src.Width, src.Height), context, strokeColor);
            };

            RegisterCanvasItem(item, new Rect(left, top, w, h));
            SelectCanvasItem(item);
            return item;
        }

        private static UIElement Build2DPlaneShapeVisual(
            PlaneShape2DKind kind,
            double width,
            double height,
            UnifiedSketchRecognitionResult context,
            Brush strokeBrush,
            Brush fillBrush)
        {
            const double thickness = 3.0;
            switch (kind)
            {
                case PlaneShape2DKind.Circle:
                case PlaneShape2DKind.Ellipse:
                    return new Ellipse
                    {
                        Stroke = strokeBrush,
                        StrokeThickness = thickness,
                        Fill = fillBrush,
                        Margin = new Thickness(4)
                    };

                case PlaneShape2DKind.Square:
                case PlaneShape2DKind.Rectangle:
                    return new Rectangle
                    {
                        Stroke = strokeBrush,
                        StrokeThickness = thickness,
                        Fill = fillBrush,
                        Margin = new Thickness(4)
                    };

                case PlaneShape2DKind.Line:
                    bool topLeftToBottomRight = true;
                    if (context != null)
                    {
                        double dx = context.LineEnd.X - context.LineStart.X;
                        double dy = context.LineEnd.Y - context.LineStart.Y;
                        topLeftToBottomRight = (dx * dy) >= 0;
                    }
                    return new Polyline
                    {
                        Stroke = strokeBrush,
                        StrokeThickness = thickness,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round,
                        Stretch = Stretch.Fill,
                        Margin = new Thickness(6),
                        Points = topLeftToBottomRight
                            ? new PointCollection { new Point(0, 0), new Point(100, 100) }
                            : new PointCollection { new Point(0, 100), new Point(100, 0) }
                    };

                case PlaneShape2DKind.Triangle:
                    return MakePolygon(strokeBrush, fillBrush, thickness,
                        new Point(50, 0), new Point(100, 100), new Point(0, 100));

                case PlaneShape2DKind.Diamond:
                    return MakePolygon(strokeBrush, fillBrush, thickness,
                        new Point(50, 0), new Point(100, 50), new Point(50, 100), new Point(0, 50));

                case PlaneShape2DKind.Parallelogram:
                    return MakePolygon(strokeBrush, fillBrush, thickness,
                        new Point(22, 0), new Point(100, 0), new Point(78, 100), new Point(0, 100));

                case PlaneShape2DKind.Trapezoid:
                    return MakePolygon(strokeBrush, fillBrush, thickness,
                        new Point(22, 0), new Point(78, 0), new Point(100, 100), new Point(0, 100));

                case PlaneShape2DKind.Pentagon:
                    return MakeRegularPolygon(5, strokeBrush, fillBrush, thickness);

                case PlaneShape2DKind.Hexagon:
                    return MakeRegularPolygon(6, strokeBrush, fillBrush, thickness);

                default:
                    return new Rectangle
                    {
                        Stroke = strokeBrush,
                        StrokeThickness = thickness,
                        Fill = fillBrush,
                        Margin = new Thickness(4)
                    };
            }
        }

        private static Polygon MakePolygon(Brush stroke, Brush fill, double thickness, params Point[] pts)
        {
            var collection = new PointCollection();
            foreach (Point p in pts) collection.Add(p);
            return new Polygon
            {
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = fill,
                Stretch = Stretch.Fill,
                Margin = new Thickness(4),
                Points = collection
            };
        }

        private static Polygon MakeRegularPolygon(int sides, Brush stroke, Brush fill, double thickness)
        {
            var collection = new PointCollection();
            for (int i = 0; i < sides; i++)
            {
                double angle = -Math.PI / 2.0 + 2.0 * Math.PI * i / sides;
                collection.Add(new Point(50 + 50 * Math.Cos(angle), 50 + 50 * Math.Sin(angle)));
            }
            return new Polygon
            {
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = fill,
                Stretch = Stretch.Fill,
                Margin = new Thickness(4),
                Points = collection
            };
        }

        private static List<Stroke> FindInkStrokesInRect(StrokeCollection strokes, Rect rect, double margin)
        {
            var result = new List<Stroke>();
            if (strokes == null || strokes.Count == 0) return result;
            Rect expanded = rect;
            expanded.Inflate(margin, margin);

            foreach (Stroke stroke in strokes)
            {
                if (stroke == null || stroke.StylusPoints == null || stroke.StylusPoints.Count == 0) continue;
                Rect sb = stroke.GetBounds();
                if (!expanded.IntersectsWith(sb)) continue;

                int inside = 0;
                foreach (StylusPoint sp in stroke.StylusPoints)
                {
                    if (expanded.Contains(new Point(sp.X, sp.Y)))
                        inside++;
                }
                if (inside >= Math.Max(1, stroke.StylusPoints.Count / 4))
                    result.Add(stroke);
            }
            return result;
        }

        private void SolidCandidateBar_CandidateSelected(object sender, SolidGeometryKind newKind)
        {
            SwitchLastRecognizedCandidate(newKind.ToString());
        }

        private void SolidCandidateBar_UnifiedCandidateSelected(object sender, string newKey)
        {
            SwitchLastRecognizedCandidate(newKey);
        }

        private void SwitchLastRecognizedCandidate(string newKey)
        {
            if (string.IsNullOrWhiteSpace(newKey)) return;
            if (!OnnxSketchShapeClassifier.TryBuildCandidateFromKey(newKey, 1.0, out UnifiedSketchCandidate target))
                return;

            MiniBoardCanvasItem oldItem = _lastRecognizedItem;
            Rect fallbackRect = _lastRecognizedCanvasRect;
            if (oldItem != null)
            {
                double l = Canvas.GetLeft(oldItem);
                double t = Canvas.GetTop(oldItem);
                if (!double.IsNaN(l) && !double.IsNaN(t))
                    fallbackRect = new Rect(l, t, oldItem.Width, oldItem.Height);

                // Fast path: 3D -> 3D updates kind in place on the existing SolidGeometryWorkspace
                if (target.Is3D && oldItem.ContentElement is SolidGeometryWorkspace existingSolid)
                {
                    SolidGeometryState nextState = SolidGeometryState.CreateDefault(target.SolidKind);
                    existingSolid.SetState(nextState);
                    SelectCanvasItem(oldItem);
                    StatusHintText.Text = $"已切换为：{target.DisplayName}";
                    return;
                }

                // Clear reference before removing so RemoveCanvasItem doesn't hide SolidCandidateBar
                _lastRecognizedItem = null;
                RemoveCanvasItem(oldItem);
            }

            Color strokeColor = (_lastRecognizedOriginalStrokes != null && _lastRecognizedOriginalStrokes.Count > 0)
                ? (_lastRecognizedOriginalStrokes[0].DrawingAttributes?.Color ?? _activeInkColor)
                : _activeInkColor;

            MiniBoardCanvasItem replacement = CreateCanvasItemFromCandidate(
                target, _lastUnifiedRecognitionResult, fallbackRect, strokeColor);
            _lastRecognizedItem = replacement;
            StatusHintText.Text = $"已切换为：{target.DisplayName}";
        }

        private void SolidCandidateBar_RevertToInkRequested(object sender, EventArgs e)
        {
            if (_lastRecognizedItem != null)
            {
                MiniBoardCanvasItem item = _lastRecognizedItem;
                _lastRecognizedItem = null;
                RemoveCanvasItem(item);
            }

            if (_lastRecognizedOriginalStrokes != null && _lastRecognizedOriginalStrokes.Count > 0)
            {
                foreach (Stroke s in _lastRecognizedOriginalStrokes)
                {
                    if (!AnnotationInkCanvas.Strokes.Contains(s))
                        AnnotationInkCanvas.Strokes.Add(s);
                }
                _lastRecognizedOriginalStrokes = null;
            }

            SolidCandidateBar.Hide();
            StatusHintText.Text = "已还原为原始手绘笔迹";
        }

        // ==================== Function Graph Module (Embedded + Offline ONNX MFR) ====================

        private void EnsureOnnxMathFormulaRecognizerRegistered()
        {
            try
            {
                if (_onnxMathFormulaRecognizer == null)
                    _onnxMathFormulaRecognizer = new OnnxMathFormulaRecognizer();
                if (_onnxMathFormulaRecognizer.IsModelAvailable)
                {
                    WindowsInkMathRecognizer.CustomFormulaRecognizer = _onnxMathFormulaRecognizer.RecognizeStrokes;
                    _onnxMathFormulaRecognizer.WarmUpInBackground();
                }
            }
            catch (Exception ex)
            {
                ApplicationLog.Warn($"MiniBoard failed to register OnnxMathFormulaRecognizer: {ex.Message}");
            }
        }

        private void WireEmbeddedFunctionWorkspace()
        {
            EmbeddedFunctionWorkspace.InsertCurveToBoardRequested += curve =>
            {
                if (curve != null)
                {
                    FunctionViewportState workspaceViewport = EmbeddedFunctionWorkspace.PlotCanvas?.Viewport;
                    if (_editingFunctionCard != null)
                    {
                        _editingFunctionCard.UpdateCurve(curve, workspaceViewport);
                        _editingFunctionCard = null;
                        StatusHintText.Text = "已更新函数图像与参数";
                    }
                    else
                    {
                        InsertFunctionCurveItem(curve, workspaceViewport);
                    }
                    FunctionWorkspaceOverlay.Visibility = Visibility.Collapsed;
                }
            };
            EmbeddedFunctionWorkspace.SnapshotToBoardRequested += (png, title) =>
            {
                if (png != null && png.Length > 0)
                {
                    InsertPngSnapshotCard(png, string.IsNullOrWhiteSpace(title) ? "函数图像" : title);
                    _editingFunctionCard = null;
                    FunctionWorkspaceOverlay.Visibility = Visibility.Collapsed;
                }
            };
            EmbeddedFunctionWorkspace.CloseRequested += () =>
            {
                _editingFunctionCard = null;
                FunctionWorkspaceOverlay.Visibility = Visibility.Collapsed;
            };
        }

        private void OpenFunctionToolButton_Click(object sender, RoutedEventArgs e)
        {
            OpenEmbeddedFunctionWorkspace();
        }

        private void CloseFunctionWorkspace_Click(object sender, RoutedEventArgs e)
        {
            _editingFunctionCard = null;
            FunctionWorkspaceOverlay.Visibility = Visibility.Collapsed;
        }

        private void OpenEmbeddedFunctionWorkspace(FunctionCurveState initialCurve = null, FunctionViewportState initialViewport = null, MiniBoardFunctionCard editingCard = null)
        {
            ApplyCanvasTool(CanvasToolMode.Select);
            _editingFunctionCard = editingCard;
            CloseBoxRecognizeMode();
            CloseSketchOverlay(clearStrokes: false);
            EnsureOnnxMathFormulaRecognizerRegistered();

            if (initialCurve != null)
                EmbeddedFunctionWorkspace.LoadCurveState(initialCurve, initialViewport);
            FunctionWorkspaceOverlay.Visibility = Visibility.Visible;
        }

        private void InsertFunctionCurveItem(FunctionCurveState curve, FunctionViewportState viewport = null, Rect? preferredBounds = null)
        {
            var fnCard = new MiniBoardFunctionCard(curve, viewport, _isDarkBoard);
            var item = new MiniBoardCanvasItem(fnCard, 600, 380, showBuiltInActionBar: true, dragLabel: "拖动移动函数")
            {
                MinItemWidth = 420,
                MinItemHeight = 280
            };

            item.AddActionButton("调参", "在函数工作台中重新编辑表达式与参数", () =>
            {
                OpenEmbeddedFunctionWorkspace(fnCard.Curve, fnCard.Viewport, editingCard: fnCard);
            }, isPrimary: true, insertFirst: true);

            item.CloneRequested += src =>
            {
                double curL = Canvas.GetLeft(src);
                double curT = Canvas.GetTop(src);
                Rect cloneBounds = (!double.IsNaN(curL) && !double.IsNaN(curT))
                    ? new Rect(curL + 28, curT + 28, src.Width, src.Height)
                    : new Rect(80, 80, src.Width, src.Height);
                InsertFunctionCurveItem(fnCard.Curve, fnCard.Viewport, cloneBounds);
            };

            _functionCards.Add(fnCard);
            RegisterCanvasItem(item, preferredBounds);
            SelectCanvasItem(item);
            StatusHintText.Text = "已插入交互函数卡片，右侧滑块可直接实时调参";
        }

        // ==================== AI Tutor Module ====================

        private void OpenTutorButton_Click(object sender, RoutedEventArgs e)
        {
            OpenTutorWindow(dockRight: true);
        }

        private void AiTutorFloatingOrb_Click(object sender, RoutedEventArgs e)
        {
            AiTutorFloatingOrb.Visibility = Visibility.Collapsed;
            OpenTutorWindow(dockRight: true);
        }

        private void OpenTutorWindow(bool dockRight)
        {
            _tutorWasMinimizedToOrb = false;
            AiTutorFloatingOrb.Visibility = Visibility.Collapsed;

            if (_tutorWindow != null)
            {
                _tutorWindow.UpdateClassroomTopic(_currentTopic);
                if (!_tutorWindow.IsVisible) _tutorWindow.Show();
                SetTutorUiConsumerActive(true);
                if (_tutorWindow.WindowState == WindowState.Minimized)
                    _tutorWindow.WindowState = WindowState.Normal;
                if (dockRight)
                    _tutorWindow.SetDockMode(CompanionDockMode.DockedRight);
                _tutorWindow.Activate();
                return;
            }

            if (_tutorInitializationTask != null)
            {
                StatusHintText.Text = "AI 外教正在准备，请稍候...";
                return;
            }

            try
            {
                if (_tutorFactory == null)
                    _tutorFactory = new StandaloneTutorServiceFactory(_customModelsDir);

                StandaloneTutorServiceFactory factory = _tutorFactory;
                string classroomTopic = _currentTopic;
                var uiDispatcher = Dispatcher;
                Task<TutorWindowServices> initializationTask = RunOnStaThread(() => factory.CreateServices(
                    classroomTopic: classroomTopic,
                    hasActiveUiConsumer: () => _tutorUiConsumerActive,
                    insertSummaryToBoard: doc => uiDispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_hostClosed) return;
                        InsertTutorSummaryCard(doc);
                    })),
                    insertWordFlashcardToBoard: data => uiDispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_hostClosed) return;
                        InsertWordFlashcardCard(data);
                    })),
                    onMinimizedToOrb: () => uiDispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_hostClosed) return;
                        _tutorWasMinimizedToOrb = true;
                        if (_currentMode == TeachingModuleMode.AiTutor)
                        {
                            AiTutorFloatingOrb.Visibility = Visibility.Visible;
                            StatusHintText.Text = "AI 外教已最小化到右侧悬浮球，点击随时恢复";
                        }
                    }))));

                _tutorInitializationTask = initializationTask;
                StatusHintText.Text = "AI 外教正在准备，请稍候...";
                _ = FinishTutorInitializationAsync(initializationTask, dockRight);
            }
            catch (Exception ex)
            {
                _tutorInitializationTask = null;
                StatusHintText.Text = "AI 外教启动失败：" + ex.Message;
                MessageBox.Show(this, "AI 英语外教暂时无法启动，请检查本地模型目录与音频设备。\n\n" + ex.Message,
                    "AI 外教", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async Task FinishTutorInitializationAsync(Task<TutorWindowServices> initializationTask, bool dockRight)
        {
            TutorWindowServices services = null;
            TutorWindow tutor = null;
            try
            {
                TutorWindowServices prepared = await initializationTask;
                // Closing the host transfers cleanup of the outstanding initialization to Window_Closed.
                if (!ReferenceEquals(_tutorInitializationTask, initializationTask)) return;
                _tutorInitializationTask = null;
                services = prepared;

                // The user may have switched away while services were loading. Keep the
                // prepared factory for the next visit, but do not unexpectedly open a
                // window over another active module.
                if (_hostClosed || !IsVisible || _currentMode != TeachingModuleMode.AiTutor)
                    return;

                tutor = new TutorWindow(services);
                services = null; // The window disposes its services when closed.
                tutor.UpdateClassroomTopic(_currentTopic);
                tutor.Owner = this;
                _tutorWindow = tutor;
                tutor.Closed += (s, e) =>
                {
                    if (ReferenceEquals(_tutorWindow, tutor))
                        _tutorWindow = null;
                    SetTutorUiConsumerActive(false);
                    _tutorWasMinimizedToOrb = false;
                    AiTutorFloatingOrb.Visibility = Visibility.Collapsed;
                };
                if (dockRight)
                    tutor.SetDockMode(CompanionDockMode.DockedRight);
                SetTutorUiConsumerActive(true);
                tutor.Show();
                StatusHintText.Text = "右侧外教实时互动，单词闪卡与课堂总结直接贴板";
            }
            catch (Exception ex)
            {
                if (tutor != null)
                {
                    if (ReferenceEquals(_tutorWindow, tutor))
                        _tutorWindow = null;
                    SetTutorUiConsumerActive(false);
                    _tutorWasMinimizedToOrb = false;
                    AiTutorFloatingOrb.Visibility = Visibility.Collapsed;
                    try { tutor.Close(); }
                    catch (Exception closeError) { ClassroomAiLog.Error("Unable to close the failed tutor window.", closeError); }
                    TrackTutorWindowCleanupTask(tutor.ShutdownCleanupTask);
                }
                if (ReferenceEquals(_tutorInitializationTask, initializationTask))
                    _tutorInitializationTask = null;
                if (_hostClosed || !IsVisible || _currentMode != TeachingModuleMode.AiTutor) return;

                StatusHintText.Text = "AI 外教启动失败：" + ex.Message;
                MessageBox.Show(this, "AI 英语外教暂时无法启动，请检查本地模型目录与音频设备。\n\n" + ex.Message,
                    "AI 外教", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                if (services != null)
                {
                    Task disposeTask = DisposeUnusedTutorServicesAsync(services);
                    _activeUnusedTutorDisposeTasks.Add(disposeTask);
                    try { await disposeTask; }
                    finally { _activeUnusedTutorDisposeTasks.Remove(disposeTask); }
                }
            }
        }

        private void SetTutorUiConsumerActive(bool active)
        {
            if (_tutorUiConsumerActive == active) return;
            _tutorUiConsumerActive = active;
            _tutorFactory?.NotifyUiConsumersChanged();
        }

        private void TrackTutorWindowCleanupTask(Task cleanupTask)
        {
            if (cleanupTask == null || cleanupTask.IsCompleted) return;
            _activeUnusedTutorDisposeTasks.Add(cleanupTask);
            cleanupTask.ContinueWith(_ =>
            {
                try
                {
                    Dispatcher.BeginInvoke(new Action(() => _activeUnusedTutorDisposeTasks.Remove(cleanupTask)));
                }
                catch (InvalidOperationException) { }
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        private static async Task DisposeUnusedTutorServicesAsync(TutorWindowServices services)
        {
            try { await services.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) { ClassroomAiLog.Error("Unable to release unused tutor services.", ex); }
        }

        private static async Task DisposeTutorResourcesOnShutdownAsync(
            Task<TutorWindowServices> initializationTask,
            Task tutorWindowCleanupTask,
            Task[] unusedServicesDisposeTasks,
            StandaloneTutorServiceFactory factory)
        {
            DateTime shutdownStartUtc = DateTime.UtcNow;
            DateTime cleanupDeadlineUtc = shutdownStartUtc.AddSeconds(3);
            DateTime finalWaitDeadlineUtc = shutdownStartUtc.AddSeconds(4);
            Task initializationServicesCleanupTask = null;
            try
            {
                if (initializationTask != null)
                {
                    try
                    {
                        if (await WaitForShutdownTaskAsync(initializationTask, cleanupDeadlineUtc).ConfigureAwait(false))
                        {
                            TutorWindowServices services = await initializationTask.ConfigureAwait(false);
                            if (services != null)
                            {
                                // Disposal may block before it returns a Task, so start it off the shutdown path.
                                initializationServicesCleanupTask = Task.Run(() => DisposeUnusedTutorServicesAsync(services));
                                if (await WaitForShutdownTaskAsync(initializationServicesCleanupTask, cleanupDeadlineUtc).ConfigureAwait(false))
                                    await initializationServicesCleanupTask.ConfigureAwait(false);
                                else
                                    ClassroomAiLog.Error("Initialized tutor service cleanup exceeded the host shutdown deadline.",
                                        new TimeoutException("Initialized tutor service cleanup shutdown wait timed out."));
                            }
                        }
                        else
                        {
                            ClassroomAiLog.Error("Tutor initialization did not finish before the host shutdown deadline.",
                                new TimeoutException("Tutor initialization shutdown wait timed out."));
                            initializationServicesCleanupTask =
                                DisposeServicesWhenInitializationCompletesAsync(initializationTask);
                        }
                    }
                    catch (Exception ex) { ClassroomAiLog.Error("Tutor initialization failed while closing the host.", ex); }
                }

                if (tutorWindowCleanupTask != null)
                {
                    try
                    {
                        if (await WaitForShutdownTaskAsync(tutorWindowCleanupTask, cleanupDeadlineUtc).ConfigureAwait(false))
                            await tutorWindowCleanupTask.ConfigureAwait(false);
                        else
                            ClassroomAiLog.Error("Tutor window cleanup exceeded the host shutdown deadline.",
                                new TimeoutException("Tutor window cleanup shutdown wait timed out."));
                    }
                    catch (Exception ex) { ClassroomAiLog.Error("Tutor window cleanup failed while closing the host.", ex); }
                }

                if (unusedServicesDisposeTasks != null && unusedServicesDisposeTasks.Length > 0)
                {
                    try
                    {
                        Task allUnusedServices = Task.WhenAll(unusedServicesDisposeTasks);
                        if (await WaitForShutdownTaskAsync(allUnusedServices, cleanupDeadlineUtc).ConfigureAwait(false))
                            await allUnusedServices.ConfigureAwait(false);
                        else
                            ClassroomAiLog.Error("Unused tutor service cleanup exceeded the host shutdown deadline.",
                                new TimeoutException("Unused tutor cleanup shutdown wait timed out."));
                    }
                    catch (Exception ex) { ClassroomAiLog.Error("Unused tutor services cleanup failed while closing the host.", ex); }
                }
            }
            finally
            {
                // Keep the finally wait bounded to the 4-second shutdown budget so factory.Dispose()
                // always runs before App.Application_Exit's 5-second timeout expires.
                Task[] pendingCleanupTasks = (unusedServicesDisposeTasks ?? Array.Empty<Task>())
                    .Concat(new[] { initializationTask, tutorWindowCleanupTask, initializationServicesCleanupTask })
                    .Where(task => task != null && !task.IsCompleted)
                    .ToArray();
                if (pendingCleanupTasks.Length > 0)
                {
                    Task allPending = Task.WhenAll(pendingCleanupTasks);
                    try
                    {
                        if (await WaitForShutdownTaskAsync(allPending, finalWaitDeadlineUtc).ConfigureAwait(false))
                        {
                            await allPending.ConfigureAwait(false);
                        }
                        else
                        {
                            ClassroomAiLog.Error("Tutor cleanup tasks exceeded the 4-second shutdown budget; proceeding to factory disposal.",
                                new TimeoutException("Tutor shutdown finally wait timed out."));
                            _ = allPending.ContinueWith(t =>
                            {
                                if (t.IsFaulted && t.Exception != null)
                                    ClassroomAiLog.Error("Late tutor cleanup task failed after host shutdown budget elapsed.", t.Exception);
                            }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                        }
                    }
                    catch (Exception ex) { ClassroomAiLog.Error("Tutor cleanup tasks failed while closing the host.", ex); }
                }

                if (factory != null)
                {
                    try { await Task.Run(() => factory.Dispose()).ConfigureAwait(false); }
                    catch (Exception ex) { ClassroomAiLog.Error("Unable to dispose tutor service factory while closing the host.", ex); }
                }
            }
        }

        private static async Task<bool> WaitForShutdownTaskAsync(Task task, DateTime deadlineUtc)
        {
            if (task == null || task.IsCompleted) return true;
            TimeSpan remaining = deadlineUtc - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) return false;
            Task completed = await Task.WhenAny(task, Task.Delay(remaining)).ConfigureAwait(false);
            return ReferenceEquals(completed, task);
        }

        private static Task DisposeServicesWhenInitializationCompletesAsync(Task<TutorWindowServices> initializationTask)
        {
            if (initializationTask == null) return Task.CompletedTask;
            return initializationTask.ContinueWith(async completed =>
            {
                if (completed.Status == TaskStatus.RanToCompletion && completed.Result != null)
                    await DisposeUnusedTutorServicesAsync(completed.Result).ConfigureAwait(false);
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).Unwrap();
        }

        private static Task<T> RunOnStaThread<T>(Func<T> work)
        {
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try
                {
                    completion.SetResult(work());
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
            })
            {
                IsBackground = true,
                Name = "TeachingBoard.AiTutor.Initialization"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return completion.Task;
        }
        private void InsertWordFlashcardCard(WordFlashcardData data)
        {
            if (data == null || string.IsNullOrWhiteSpace(data.Word)) return;
            WordFlashcardData cardData = data.Clone();
            bool showingBack = cardData.ShowingBack;

            var contentBorder = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(18),
                Background = new SolidColorBrush(Color.FromRgb(255, 251, 235)),
                Cursor = Cursors.Hand
            };

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var wordText = new TextBlock
            {
                Text = cardData.Word,
                FontSize = 28,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            var phoneticText = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(cardData.Phonetic) ? string.Empty : $"/{cardData.Phonetic.Trim('/')}/",
                FontSize = 15,
                Foreground = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 4, 0, 8)
            };
            var backPanel = new StackPanel { Visibility = showingBack ? Visibility.Visible : Visibility.Collapsed };
            backPanel.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(cardData.Translation) ? "（点击翻面查看释义）" : cardData.Translation,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(5, 150, 105)),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
            if (!string.IsNullOrWhiteSpace(cardData.ExampleSentence))
            {
                backPanel.Children.Add(new TextBlock
                {
                    Text = cardData.ExampleSentence,
                    FontSize = 13,
                    Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 8, 0, 0)
                });
            }

            var hintText = new TextBlock
            {
                Text = "点击卡片翻面",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0)
            };

            stack.Children.Add(wordText);
            if (!string.IsNullOrWhiteSpace(phoneticText.Text)) stack.Children.Add(phoneticText);
            stack.Children.Add(backPanel);
            stack.Children.Add(hintText);
            contentBorder.Child = stack;

            contentBorder.MouseLeftButtonUp += (s, e) =>
            {
                showingBack = !showingBack;
                backPanel.Visibility = showingBack ? Visibility.Visible : Visibility.Collapsed;
                contentBorder.Background = showingBack
                    ? new SolidColorBrush(Color.FromRgb(236, 253, 245))
                    : new SolidColorBrush(Color.FromRgb(255, 251, 235));
            };

            AddCardToCanvas("单词闪卡 · " + cardData.Word, contentBorder, 360, 230);
            StatusHintText.Text = "已将单词闪卡贴到画布：" + cardData.Word;
        }

        private void InsertTutorSummaryCard(TutorTranscriptDocument doc)
        {
            if (doc == null) return;
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(doc.ScenarioLabel))
                sb.AppendLine($"场景：{doc.ScenarioLabel}  |  难度：{doc.DifficultyLabel}");
            sb.AppendLine($"对话轮次：{doc.Turns?.Count ?? 0}");
            sb.AppendLine();

            if (doc.Turns != null)
            {
                foreach (TutorTranscriptTurn turn in doc.Turns.Take(10))
                {
                    string role = string.Equals(turn.Role, "Tutor", StringComparison.OrdinalIgnoreCase) ? "外教" : "学生";
                    sb.AppendLine($"[{role}] {turn.Text}");
                    if (!string.IsNullOrWhiteSpace(turn.Translation))
                        sb.AppendLine($"   译：{turn.Translation}");
                }
            }

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(14),
                Background = Brushes.White
            };
            scroll.Content = new TextBlock
            {
                Text = sb.ToString().Trim(),
                FontSize = 14,
                LineHeight = 22,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59))
            };

            AddCardToCanvas("AI 外教课堂总结", scroll, 520, 380);
            StatusHintText.Text = "已将 AI 外教课堂总结贴到画布";
        }

        // ==================== Shared Canvas Cards & Ink Annotation ====================

        private void InsertBitmapSnapshotCard(BitmapSource bitmap, string title)
        {
            if (bitmap == null) return;
            var img = new Image
            {
                Source = bitmap,
                Stretch = Stretch.Uniform
            };
            AddCardToCanvas(title, img, 480, 360);
            StatusHintText.Text = "已插入高清图像卡片：" + title;
        }

        private void InsertPngSnapshotCard(byte[] pngBytes, string title)
        {
            try
            {
                var bitmap = new BitmapImage();
                using (var ms = new MemoryStream(pngBytes))
                {
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = ms;
                    bitmap.EndInit();
                }
                bitmap.Freeze();
                InsertBitmapSnapshotCard(bitmap, title);
            }
            catch (Exception ex)
            {
                StatusHintText.Text = "插图失败：" + ex.Message;
            }
        }

        private MiniBoardCard AddCardToCanvas(string title, UIElement content, double width, double height)
        {
            var card = new MiniBoardCard(title, content, width, height);
            card.SetDarkTheme(_isDarkBoard);

            double surfaceW = BoardSurface.ActualWidth > 200 ? BoardSurface.ActualWidth : ActualWidth;
            double surfaceH = BoardSurface.ActualHeight > 200 ? BoardSurface.ActualHeight : ActualHeight;
            double baseLeft = Math.Max(36, (surfaceW - width) * 0.5);
            double baseTop = Math.Max(72, (surfaceH - height - 40) * 0.5);
            int step = _cascadeIndex++ % 5;
            double offset = step == 0 ? 0 : (step - 2) * 28;

            Canvas.SetLeft(card, Math.Max(24, baseLeft + offset));
            Canvas.SetTop(card, Math.Max(68, baseTop + offset));
            Panel.SetZIndex(card, ++_zCounter);

            card.BringToFrontRequested += c => Panel.SetZIndex(c, ++_zCounter);
            card.DeleteRequested += RemoveCard;

            _cards.Add(card);
            CardsLayer.Children.Add(card);
            UpdateEmptyBoardHintVisibility();
            return card;
        }

        private void RemoveCard(MiniBoardCard card)
        {
            if (card == null) return;
            _cards.Remove(card);
            CardsLayer.Children.Remove(card);
            UpdateEmptyBoardHintVisibility();
        }

        private void DockSelect_Click(object sender, RoutedEventArgs e) => ApplyCanvasTool(CanvasToolMode.Select);
        private void DockPen_Click(object sender, RoutedEventArgs e) => ApplyCanvasTool(CanvasToolMode.Pen);
        private void DockHighlighter_Click(object sender, RoutedEventArgs e) => ApplyCanvasTool(CanvasToolMode.Highlighter);

        private void DockEraser_Click(object sender, RoutedEventArgs e)
        {
            if (!_dockEraserPopupHooked && DockEraserPopup != null)
            {
                _dockEraserPopupHooked = true;
                DockEraserPopup.Closed += (s, args) => _dockEraserPopupClosedUtc = DateTime.UtcNow;
                DockEraserPopup.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
                {
                    double x = (targetSize.Width - popupSize.Width) * 0.5;
                    double y = -popupSize.Height - 10;
                    return new[]
                    {
                        new CustomPopupPlacement(new Point(x, y), PopupPrimaryAxis.Horizontal)
                    };
                };
            }

            if (_currentTool == CanvasToolMode.Eraser)
            {
                if (DockEraserPopup.IsOpen || (DateTime.UtcNow - _dockEraserPopupClosedUtc).TotalMilliseconds < 220)
                {
                    DockEraserPopup.IsOpen = false;
                    return;
                }
                DockSlideToClear.Reset();
                DockEraserPopup.PlacementTarget = DockEraserButton;
                DockEraserPopup.IsOpen = true;
                return;
            }

            if (DockEraserPopup != null) DockEraserPopup.IsOpen = false;
            ApplyCanvasTool(CanvasToolMode.Eraser);
        }

        private void DockSlideToClear_Cleared(object sender, EventArgs e)
        {
            if (DockEraserPopup != null) DockEraserPopup.IsOpen = false;
            if (AnnotationInkCanvas.Strokes.Count > 0)
            {
                PushInkUndoSnapshot();
                AnnotationInkCanvas.Strokes.Clear();
            }
            StatusHintText.Text = $"已清空「{ActiveModuleBadgeText.Text}」板书笔迹";
        }

        private void ApplyCanvasTool(CanvasToolMode tool)
        {
            if (SolidBoxRecognizeOverlay.Visibility == Visibility.Visible)
                CloseBoxRecognizeMode();
            if (SolidSketchOverlay.Visibility == Visibility.Visible)
                CloseSketchOverlay(clearStrokes: true);
            if (FunctionWorkspaceOverlay.Visibility == Visibility.Visible)
            {
                FunctionWorkspaceOverlay.Visibility = Visibility.Collapsed;
                _editingFunctionCard = null;
            }
            if (tool != CanvasToolMode.Eraser && DockEraserPopup != null)
                DockEraserPopup.IsOpen = false;

            _currentTool = tool;
            UpdateDockToolVisuals();

            switch (tool)
            {
                case CanvasToolMode.Select:
                    AnnotationInkCanvas.IsHitTestVisible = false;
                    AnnotationInkCanvas.EditingMode = InkCanvasEditingMode.None;
                    break;

                case CanvasToolMode.Pen:
                    SelectCanvasItem(null);
                    AnnotationInkCanvas.IsHitTestVisible = true;
                    AnnotationInkCanvas.EditingMode = InkCanvasEditingMode.Ink;
                    ApplyInkColor(_activeInkColor, isHighlighter: false);
                    break;

                case CanvasToolMode.Highlighter:
                    SelectCanvasItem(null);
                    AnnotationInkCanvas.IsHitTestVisible = true;
                    AnnotationInkCanvas.EditingMode = InkCanvasEditingMode.Ink;
                    ApplyInkColor(Color.FromRgb(250, 204, 21), isHighlighter: true);
                    break;

                case CanvasToolMode.Eraser:
                    SelectCanvasItem(null);
                    AnnotationInkCanvas.IsHitTestVisible = true;
                    AnnotationInkCanvas.EraserShape = new EllipseStylusShape(28, 28);
                    AnnotationInkCanvas.EditingMode = InkCanvasEditingMode.EraseByPoint;
                    break;
            }
        }

        private void InkColor_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button btn) || !(btn.Tag is string hex)) return;
            try
            {
                Color color = (Color)ColorConverter.ConvertFromString(hex);
                if (_isDarkBoard && color == Color.FromRgb(15, 23, 42))
                    color = Colors.White;
                _activeInkColor = color;
                ApplyCanvasTool(CanvasToolMode.Pen);
            }
            catch { }
        }

        private void ApplyInkColor(Color color, bool isHighlighter = false)
        {
            var attrs = new DrawingAttributes
            {
                Color = color,
                Width = isHighlighter ? 18 : 3.2,
                Height = isHighlighter ? 18 : 3.2,
                IsHighlighter = isHighlighter,
                FitToCurve = true,
                StylusTip = isHighlighter ? StylusTip.Rectangle : StylusTip.Ellipse
            };
            AnnotationInkCanvas.DefaultDrawingAttributes = attrs;
        }

        private void PushInkUndoSnapshot()
        {
            var snapshot = new StrokeCollection();
            foreach (Stroke st in AnnotationInkCanvas.Strokes)
                snapshot.Add(st.Clone());
            _inkHistory.AddLast(snapshot);
            while (_inkHistory.Count > MaxInkUndoSteps)
                _inkHistory.RemoveFirst();
        }

        private void UndoInkButton_Click(object sender, RoutedEventArgs e)
        {
            if (_inkHistory.Count == 0) return;
            StrokeCollection prev = _inkHistory.Last.Value;
            _inkHistory.RemoveLast();
            AnnotationInkCanvas.Strokes.Clear();
            foreach (Stroke st in prev)
                AnnotationInkCanvas.Strokes.Add(st);
        }

        private void ClearInkButton_Click(object sender, RoutedEventArgs e)
        {
            if (AnnotationInkCanvas.Strokes.Count > 0)
            {
                PushInkUndoSnapshot();
                AnnotationInkCanvas.Strokes.Clear();
            }
        }

        private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
        {
            _isDarkBoard = !_isDarkBoard;
            if (_isDarkBoard)
            {
                BoardSurface.Background = (Brush)FindResource("ChalkboardBrush");
                DotGridLayer.Visibility = Visibility.Collapsed;
                DockThemeButton.Content = "白板";
                if (_activeInkColor == Color.FromRgb(15, 23, 42))
                    _activeInkColor = Colors.White;
            }
            else
            {
                BoardSurface.Background = Brushes.White;
                DotGridLayer.Visibility = Visibility.Visible;
                DockThemeButton.Content = "黑板";
                if (_activeInkColor == Colors.White)
                    _activeInkColor = Color.FromRgb(15, 23, 42);
            }

            if (_currentTool == CanvasToolMode.Pen)
                ApplyInkColor(_activeInkColor, isHighlighter: false);

            foreach (ModuleBoardState state in _boardStates.Values)
            {
                foreach (MiniBoardCard card in state.Cards)
                    card.SetDarkTheme(_isDarkBoard);
                foreach (SolidGeometryWorkspace sg in state.SolidWorkspaces)
                    sg.IsDarkBackground = _isDarkBoard;
                foreach (MiniBoardFunctionCard fn in state.FunctionCards)
                    fn.ApplyTheme(_isDarkBoard);
            }
        }

        private void ClearBoardButton_Click(object sender, RoutedEventArgs e)
        {
            SelectCanvasItem(null);
            SolidCandidateBar.Hide();
            _lastRecognizedItem = null;
            _lastRecognizedOriginalStrokes = null;
            _editingFunctionCard = null;

            CardsLayer.Children.Clear();
            _cards.Clear();
            _canvasItems.Clear();
            _solidWorkspaces.Clear();
            _functionCards.Clear();
            AnnotationInkCanvas.Strokes.Clear();
            _inkHistory.Clear();
            UpdateEmptyBoardHintVisibility();
            StatusHintText.Text = $"已清空「{ActiveModuleBadgeText.Text}」画布";
        }

        private void HideToHostButton_Click(object sender, RoutedEventArgs e)
        {
            HideToHost();
        }

        private void HideToHost()
        {
            if (DockEraserPopup != null) DockEraserPopup.IsOpen = false;
            FunctionWorkspaceOverlay.Visibility = Visibility.Collapsed;
            CloseSketchOverlay(clearStrokes: false);
            CloseBoxRecognizeMode();
            SolidCandidateBar.Hide();
            SetTutorUiConsumerActive(false);
            if (_tutorWindow != null && _tutorWindow.IsVisible)
            {
                _tutorWindow.Hide();
            }
            Hide();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            _hostClosed = true;
            StopExternalOwnerWatchdog();
            SetTutorUiConsumerActive(false);
            try { CloseSketchOverlay(clearStrokes: false); } catch { }
            try { CloseBoxRecognizeMode(); } catch { }
            try
            {
                if (_onnxMathFormulaRecognizer != null &&
                    WindowsInkMathRecognizer.CustomFormulaRecognizer == _onnxMathFormulaRecognizer.RecognizeStrokes)
                {
                    WindowsInkMathRecognizer.CustomFormulaRecognizer = null;
                }
                _onnxMathFormulaRecognizer?.Dispose();
            }
            catch { }
            try { _onnxSketchClassifier?.Dispose(); } catch { }
            TutorWindow tutorWindow = _tutorWindow;
            _tutorWindow = null;
            try { tutorWindow?.Close(); } catch { }
            Task tutorWindowCleanupTask = tutorWindow?.ShutdownCleanupTask;
            Task<TutorWindowServices> initializationTask = _tutorInitializationTask;
            _tutorInitializationTask = null;
            Task[] unusedServicesDisposeTasks = _activeUnusedTutorDisposeTasks.Count > 0
                ? _activeUnusedTutorDisposeTasks.ToArray()
                : null;
            _activeUnusedTutorDisposeTasks.Clear();
            StandaloneTutorServiceFactory factory = _tutorFactory;
            _tutorFactory = null;
            if (initializationTask != null || tutorWindowCleanupTask != null ||
                (unusedServicesDisposeTasks != null && unusedServicesDisposeTasks.Length > 0) ||
                factory != null)
            {
                _pendingShutdownCleanupTask = DisposeTutorResourcesOnShutdownAsync(
                    initializationTask, tutorWindowCleanupTask, unusedServicesDisposeTasks, factory);
            }
        }
    }
}
