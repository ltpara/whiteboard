using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;
using ShapePath = System.Windows.Shapes.Path;

namespace Whiteboard.App
{
    public partial class MainWindow : Window
    {
        private const string HighlighterColor = "#80FFD84A";
        private const double HighlighterThickness = 18;
        private const long MaximumPdfPagePixels = 40000000;
        private const int TeachingNavigationPageCapacity = 12;
        private readonly BoardDocumentStore _documentStore = new BoardDocumentStore();
        private RecoveryStore _recoveryStore;
        private readonly Func<MessageBoxResult> _showSavePrompt;
        private readonly Func<SaveFileDialog, bool, bool> _chooseSavePath;
        private readonly Action<string> _showSaveError;
        private readonly RecentDocumentStore _recentDocumentStore;
        private CommandHistory _history;
        private readonly DispatcherTimer _autoSaveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(30)
        };
        private readonly Dictionary<string, RichTextBox> _textVisuals = new Dictionary<string, RichTextBox>();
        private readonly Dictionary<string, RichTextBox> _thumbnailTextVisuals = new Dictionary<string, RichTextBox>();
        private readonly Dictionary<string, Button> _pageButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, string> _pagePreviewKeys = new Dictionary<string, string>();
        private readonly Dictionary<string, BitmapImage> _imageSources = new Dictionary<string, BitmapImage>();
        private readonly Dictionary<string, ShapePath> _strokeVisuals = new Dictionary<string, ShapePath>();
        private readonly HashSet<string> _selectedElementIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _selectedStrokeIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, Point> _dragStartPositions = new Dictionary<string, Point>(StringComparer.Ordinal);
        private readonly Dictionary<string, FrameworkElement> _draggingVisuals = new Dictionary<string, FrameworkElement>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<BoardStrokePoint>> _dragStartStrokePoints =
            new Dictionary<string, List<BoardStrokePoint>>(StringComparer.Ordinal);
        private readonly Dictionary<string, ShapePath> _draggingStrokeVisuals =
            new Dictionary<string, ShapePath>(StringComparer.Ordinal);

        private BoardDocument _document;
        private string _documentPath;
        private string _activePageId;
        private List<BoardAnimation> _clipboardAnimations = new List<BoardAnimation>();
        private string _clipboardPageId;
        private List<BoardElement> _clipboardElements = new List<BoardElement>();
        private List<BoardStroke> _clipboardStrokes = new List<BoardStroke>();
        private Dictionary<string, BoardAsset> _clipboardAssets = new Dictionary<string, BoardAsset>(StringComparer.Ordinal);
        private int _pasteSequence;
        private int _teachingNavigationStartIndex;
        private BoardPage _pageTitleEditPage;
        private string _pageTitleEditOriginal;
        private string _selectedElementId;
        private string _selectedStrokeId;
        private string _textEditOriginal;
        private BoardPage _textEditPage;
        private string _textEditElementId;
        private RichTextBox _canvasTextEditor;
        private BoardRichText _textEditRichOriginal;
        private double _textEditOriginalWidth;
        private double _textEditOriginalHeight;
        private Border _canvasTextHost;
        private UIElement _canvasTextDisplay;
        private bool _isDirty;
        private long _editRevision;
        private Task _recoveryWriteTask;
        private int _recoveryGeneration;
        private bool _synchronizingProperties;
        private bool _resettingHistory;
        private bool _suppressHistoryRender;
        private string _pageDragSourceId;
        private Point _pageDragStart;
        private FrameworkElement _draggingElement;
        private ShapePath _draggingStrokeVisual;
        private BoardPage _strokeDragPage;
        private Point _strokeDragStartPointer;
        private Rect _strokeSelectionBounds;
        private Point _marqueeSelectionStart;
        private Border _marqueeSelectionVisual;
        private bool _isMarqueeSelecting;
        private bool _marqueeSelectionMoved;
        private Canvas _selectionAdorner;
        private Border _selectionFrame;
        private Line _rotationHandleLine;
        private readonly Dictionary<TransformHandleKind, Ellipse> _transformHandles =
            new Dictionary<TransformHandleKind, Ellipse>();
        private bool _isTransformingElement;
        private TransformHandleKind _activeTransformHandle;
        private BoardPage _transformPage;
        private string _transformElementId;
        private Point _transformStartPointer;
        private double _transformStartLeft;
        private double _transformStartTop;
        private double _transformStartWidth;
        private double _transformStartHeight;
        private double _transformStartRotation;
        private double _transformStartAngle;
        private Point _dragStartPointer;
        private double _zoom = 1.0;
        private double _fitScale = 1.0;
        private bool _touchManipulationMoved;
        private BoardTool _activeTool = BoardTool.Select;
        private BoardPage _gesturePage;
        private BoardStroke _activeStroke;
        private Polyline _activeStrokeVisual;
        private List<ErasedStrokeRecord> _erasedStrokes;
        private Dictionary<string, int> _gestureStrokeIndices;
        private Point _lastInputPoint;
        private double _currentInputPressure = 1;
        private bool _inputGesture;
        private bool _inputGestureFromStylus;
        private TabletDeviceType _inputGestureDeviceType;
        private Point _lineGestureStartPoint;
        private BoardElement _activeLineElement;
        private Border _activeLineVisual;
        private int _strokePointBudget;
        private bool _strokeCapacityNotified;
        private string _activePenColor = "#FF202733";
        private double _activePenThickness = 3;
        private double _activeLineThickness = 2;
        private bool _isRecoveredDocument;
        private DateTime? _lastAutoSaveTime;
        private bool _isTeachingMode;
        private bool _isPreviewMode;
        private bool _skipCloseConfirmation;
        private HomeWindow _homeWindow;
        private WindowStyle _previousWindowStyle;
        private ResizeMode _previousResizeMode;
        private WindowState _previousWindowState;
        private GridLength[] _previousRootRows;
        private GridLength[] _previousWorkspaceColumns;
        private GridLength _previousBoardFooterRow;
        private Thickness _previousBoardLayoutMargin;
        private Thickness _previousBoardPadding;
        private CornerRadius _previousViewportCornerRadius;

        public MainWindow()
            : this(null, null, null, null)
        {
        }

        internal MainWindow(HomeWindow homeWindow, BoardDocument document, string documentPath,
            RecentDocumentStore recentDocumentStore, RecoveryStore recoveryStore = null,
            Func<MessageBoxResult> showSavePrompt = null)
            : this(homeWindow, document, documentPath, recentDocumentStore, recoveryStore,
                showSavePrompt, false)
        {
        }

        internal MainWindow(HomeWindow homeWindow, BoardDocument document, string documentPath,
            RecentDocumentStore recentDocumentStore, RecoveryStore recoveryStore,
            Func<MessageBoxResult> showSavePrompt, bool recoveredDocument)
        {
            _recoveryStore = recoveryStore ?? new RecoveryStore();
            _isRecoveredDocument = recoveredDocument;
            if (recoveredDocument && _recoveryStore.Exists)
                _lastAutoSaveTime = File.GetLastWriteTime(_recoveryStore.RecoveryPath);
            _chooseSavePath = ChooseSavePath;
            _chooseTeachingExit = ShowTeachingExit;
            _showSaveError = message => MessageBox.Show(this, message, "保存失败", MessageBoxButton.OK, MessageBoxImage.Error);
            _showSavePrompt = showSavePrompt ?? (() => MessageBox.Show(this,
                "当前课件有尚未保存到课件文件的内容。要先保存吗？", "未保存的更改",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Warning));
            InitializeComponent();
            Closed += MainWindow_Closed;
            InitializeAnimationInspector();
            InitializeVectorMenu();
            RotationPivot.ItemsSource = new[] { "中心", "左上角", "上边中点", "右上角", "左边中点", "右边中点", "左下角", "下边中点", "右下角" };
            InitializeMedia();
            InitializeExternalResources();
            CaptureTool.Completed += InsertCapturedImage;
            _gifTimer.Tick += GifTimer_Tick;
            _playbackTimer.Tick += PlaybackTimer_Tick;
            _activeLineThickness = 2;
            foreach (string family in Fonts.SystemFontFamilies.Select(font => font.Source)
                .Where(BoardElement.IsValidFontFamily).Distinct().OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase))
                ElementFontFamilyCombo.Items.Add(family);
            WindowSizing.FitOnFirstShow(this);
            BoardCanvas.ContextMenu = new ContextMenu
            {
                Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint
            };
            BoardCanvas.ContextMenu.Items.Add(new MenuItem
            {
                Header = "画布操作",
                IsEnabled = false
            });
            UpdateCanvasInputMode();
            _homeWindow = homeWindow;
            _recentDocumentStore = recentDocumentStore ?? new RecentDocumentStore();
            _document = document ?? BoardDocument.CreateNew();
            _history = CreateHistory();
            _documentPath = documentPath;
            if (document != null)
            {
                foreach (var pair in LoadDocumentImages(document))
                    _imageSources.Add(pair.Key, pair.Value);
            }
            _activePageId = _document.Pages[0].Id;
            SyncDefaultPenColorForPage(ActivePage);
            RenderAll();
            _autoSaveTimer.Tick += AutoSaveTimer_Tick;
            _autoSaveTimer.Start();
            Loaded += MainWindow_Loaded;
        }

        private BoardPage ActivePage
        {
            get
            {
                var page = _document.Pages.FirstOrDefault(item => item.Id == _activePageId);
                if (page == null)
                {
                    page = _document.Pages[0];
                    _activePageId = page.Id;
                }
                return page;
            }
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            Loaded -= MainWindow_Loaded;
            if (!_isRecoveredDocument)
            {
                foreach (string path in RecoveryStore.FindSnapshots(_recoveryStore.DirectoryPath))
                {
                    RecoveryStore candidate = RecoveryStore.TryClaim(path);
                    if (candidate == null) continue;
                    BoardDocument recovered = null;
                    try
                    {
                        recovered = candidate.Open();
                        var result = MessageBox.Show(this,
                            "发现恢复副本“" + recovered.Title + "”。是否恢复？\n选择“否”删除该副本，选择“取消”保留并稍后处理。",
                            "恢复课件", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                        if (result == MessageBoxResult.Cancel) break;
                        if (result == MessageBoxResult.No)
                        {
                            candidate.Delete();
                            continue;
                        }

                        var imageSources = LoadDocumentImages(recovered);
                        _recoveryStore.Dispose();
                        _recoveryStore = candidate;
                        candidate = null;
                        ReleaseDocumentMedia();
                        _document = recovered;
                        recovered = null;
                        _imageSources.Clear();
                        foreach (var pair in imageSources) _imageSources.Add(pair.Key, pair.Value);
                        _documentPath = null;
                        _activePageId = _document.Pages[0].Id;
                        SyncDefaultPenColorForPage(ActivePage);
                        SelectOnly(null);
                        _isDirty = false;
                        _isRecoveredDocument = true;
                        _lastAutoSaveTime = File.GetLastWriteTime(_recoveryStore.RecoveryPath);
                        ResetHistory();
                        RenderAll();
                        return;
                    }
                    catch (Exception exception)
                    {
                        ApplicationLog.Error("Failed to restore a recovery snapshot.", exception);
                        MessageBox.Show(this, "恢复副本无法读取，已保留在原位置：\n" + path + "\n\n" + exception.Message,
                            "恢复失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    finally { recovered?.Dispose(); candidate?.Dispose(); }
                }
            }
            RememberCurrentDocument();
        }

        private async void AutoSaveTimer_Tick(object sender, EventArgs e)
        {
            await SaveRecoveryAsync();
        }

        private async Task SaveRecoveryAsync()
        {
            if ((!_isDirty && !HasPendingCellInput) || _document == null || _inputGesture || _isTransformingElement || _draggingElement != null ||
                (_recoveryWriteTask != null && !_recoveryWriteTask.IsCompleted)) return;

            if (!_isTeachingMode && _cellEditor == null)
            {
                CommitSelectedTextEdit();
                CommitPageTitleEdit();
                CommitSelectedElementGeometry();
            }
            long revision = _editRevision;
            int generation = _recoveryGeneration;
            Task writeTask = null;
            try
            {
                // A classroom edit must never replace the recovery snapshot of unfinished preparation.
                var snapshot = SnapshotDocument(_teachingSession?.Original ?? _document);
                if (_cellEditor != null) IncludeCellInput(snapshot);
                RecoveryStore recovery = _recoveryStore;
                writeTask = Task.Run(() => recovery.Save(snapshot));
                _recoveryWriteTask = writeTask;
                await writeTask;
                if (generation != _recoveryGeneration) return;
                _isRecoveredDocument = true;

                if (revision == _editRevision && !HasPendingCellInput) _isDirty = false;
                _lastAutoSaveTime = DateTime.Now;
                UpdateHeader();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Automatic save failed.", exception);
                if (generation != _recoveryGeneration) return;
                if (_cellEditor != null) _isDirty = true;
                SaveStateText.Text = "自动保存失败";
                SaveStateText.ToolTip = exception.Message;
                BottomSaveStateText.Text = SaveStateText.Text;
                BottomSaveStateText.ToolTip = SaveStateText.ToolTip;
                UpdateSaveIndicators();
            }
            finally
            {
                if (ReferenceEquals(_recoveryWriteTask, writeTask)) _recoveryWriteTask = null;
            }
        }

        private void CompleteRecoveryWrite()
        {
            // File operations must finish before explicit save, discard, or closing releases the lease.
            _recoveryGeneration++;
            if (_recoveryWriteTask == null) return;
            try
            {
                _recoveryWriteTask.GetAwaiter().GetResult();
                _isRecoveredDocument = true;
            }
            catch (Exception exception) { ApplicationLog.Error("Pending recovery write failed.", exception); }
            _recoveryWriteTask = null;
        }

        private void NewDocument_Click(object sender, RoutedEventArgs e)
        {
            if (!ConfirmCanLeaveCurrentDocument()) return;
            CancelImageOcr();
            CancelAllQuickSpeechPlayback();
            CompleteRecoveryWrite();
            _recoveryStore.Delete();
            ReleaseDocumentMedia();
            _document = BoardDocument.CreateNew();
            _imageSources.Clear();
            _documentPath = null;
            _isRecoveredDocument = false;
            _lastAutoSaveTime = null;
            _activePageId = _document.Pages[0].Id;
            SelectOnly(null);
            ResetHistory();
            _isDirty = false;
            RenderAll();
        }

        private void OpenDocument_Click(object sender, RoutedEventArgs e)
        {
            if (!ConfirmCanLeaveCurrentDocument()) return;

            var dialog = new OpenFileDialog
            {
                Title = "打开课件",
                Filter = "白板课件 (*.wboard)|*.wboard|所有文件 (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };

            if (dialog.ShowDialog(this) != true) return;

            BoardDocument opened = null;
            try
            {
                opened = _documentStore.Open(dialog.FileName);
                var imageSources = LoadDocumentImages(opened);
                CancelImageOcr();
                CancelAllQuickSpeechPlayback();
                CompleteRecoveryWrite();
                _recoveryStore.Delete();
                ReleaseDocumentMedia();
                _document = opened;
                opened = null;
                _imageSources.Clear();
                foreach (var pair in imageSources)
                    _imageSources.Add(pair.Key, pair.Value);
                _documentPath = dialog.FileName;
                _isRecoveredDocument = false;
                _lastAutoSaveTime = null;
                _activePageId = _document.Pages[0].Id;
                SelectOnly(null);
                ResetHistory();
                _isDirty = false;
                RenderAll();
                RememberCurrentDocument();
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to open courseware.", exception);
                MessageBox.Show(this, "无法打开课件。\n\n" + exception.Message, "打开失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally { opened?.Dispose(); }
        }

        private void ImportPowerPoint_Click(object sender, RoutedEventArgs e)
        {
            FileMenuPopup.IsOpen = false;
            if (!ConfirmCanLeaveCurrentDocument()) return;

            var dialog = new OpenFileDialog
            {
                Title = "导入 PowerPoint",
                Filter = "PowerPoint 演示文稿 (*.pptx)|*.pptx",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                PowerPointImportResult imported = PowerPointImporter.Import(dialog.FileName);
                Dictionary<string, BitmapImage> imageSources = LoadDocumentImages(imported.Document);

                CancelImageOcr();
                CancelAllQuickSpeechPlayback();
                CompleteRecoveryWrite();
                _recoveryStore.Delete();
                ReleaseDocumentMedia();
                _document = imported.Document;
                _imageSources.Clear();
                foreach (var pair in imageSources)
                    _imageSources.Add(pair.Key, pair.Value);
                _documentPath = null;
                _isRecoveredDocument = false;
                _lastAutoSaveTime = null;
                _activePageId = _document.Pages[0].Id;
                SelectOnly(null);
                ResetHistory();
                _isDirty = true;
                SetActiveTool(BoardTool.Select);
                RenderAll();
                UpdateHeader();

                string message = "已导入 " + _document.Pages.Count + " 张幻灯片。请将课件保存为 .wboard 文件。";
                if (imported.SkippedItemCount > 0)
                {
                    message += "\n第 " + string.Join("、", imported.SkippedItemPages) + " 页共 " + imported.SkippedItemCount + " 个对象未导入。";
                    if (imported.SkippedItemKinds.Count > 0)
                        message += "\n类型：" + string.Join("、", imported.SkippedItemKinds.Select(pair => pair.Key + " " + pair.Value + " 个")) + "。";
                }
                if (imported.ApproximateLayoutPages.Count > 0)
                    message += "\n第 " + string.Join("、", imported.ApproximateLayoutPages) + " 页有占位符缺少位置，已保留文字，请检查排版。";
                MessageBox.Show(this, message, "PowerPoint 导入完成", MessageBoxButton.OK,
                    imported.SkippedItemCount > 0 || imported.ApproximateLayoutPages.Count > 0 ? MessageBoxImage.Information : MessageBoxImage.None);
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to import PowerPoint.", exception);
                MessageBox.Show(this, "无法导入此 PowerPoint 文件。\n\n" + exception.Message,
                    "导入失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SaveDocument_Click(object sender, RoutedEventArgs e)
        {
            SaveCurrentDocument();
        }

        private void RenameDocument_Click(object sender, RoutedEventArgs e)
        {
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            var dialog = new CoursewareNameDialog(_document.Title) { Owner = this };
            if (dialog.ShowDialog() != true) return;

            string newTitle = (dialog.CoursewareName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(newTitle))
            {
                MessageBox.Show(this, "课件名称不能为空。", "名称无效", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            RenameDocument(newTitle);
        }

        private void RenameDocument(string newTitle)
        {
            string oldTitle = _document.Title;
            if (string.Equals(oldTitle, newTitle, StringComparison.Ordinal)) return;

            _history.Execute(new UndoableCommand("重命名课件",
                () => _document.Title = newTitle,
                () => _document.Title = oldTitle));
        }

        private void ExportPage_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Title = "导出当前页面为 PNG",
                Filter = "PNG 图片 (*.png)|*.png",
                DefaultExt = ".png",
                AddExtension = true,
                FileName = MakeSafeFileName(ActivePage.Title) + ".png"
            };

            if (dialog.ShowDialog(this) != true) return;

            try
            {
                RenderTargetBitmap bitmap = RenderCurrentPageBitmap();

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var stream = new FileStream(dialog.FileName, FileMode.Create, FileAccess.Write, FileShare.None))
                    encoder.Save(stream);
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to export the current page as PNG.", exception);
                MessageBox.Show(this, "导出 PNG 失败。\n\n" + exception.Message, "导出失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportImages_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Title = "批量导出所有页面为 PNG 图片包",
                Filter = "PNG 图片包 (*.zip)|*.zip",
                DefaultExt = ".zip",
                AddExtension = true,
                FileName = MakeSafeFileName(_document.Title) + "-页面图片.zip"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                ExportPagesPng(dialog.FileName);
                MessageBox.Show(this, "已导出 " + _document.Pages.Count + " 张页面图片。", "导出完成",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to export courseware pages as PNG images.", exception);
                MessageBox.Show(this, "批量导出图片失败。\n\n" + exception.Message,
                    "导出失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal void ExportPagesPng(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("必须指定图片包保存位置。", "path");

            string fullPath = System.IO.Path.GetFullPath(path);
            string directory = System.IO.Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(directory)) throw new InvalidOperationException("图片包保存目录无效。");
            Directory.CreateDirectory(directory);
            string temporaryPath = fullPath + ".tmp";
            string originalPageId = _activePageId;
            string originalPrimarySelection = _selectedElementId;
            string[] originalSelection = _selectedElementIds.ToArray();
            string originalPrimaryStrokeSelection = _selectedStrokeId;
            string[] originalStrokeSelection = _selectedStrokeIds.ToArray();

            try
            {
                CommitSelectedTextEdit();
                CommitPageTitleEdit();
                CommitSelectedElementGeometry();
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);

                using (var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create, false))
                {
                    for (int index = 0; index < _document.Pages.Count; index++)
                    {
                        BoardPage page = _document.Pages[index];
                        _activePageId = page.Id;
                        SelectOnly(null);
                        RenderCanvas();

                        int width = (int)Math.Ceiling(_document.CanvasWidth);
                        int height = (int)Math.Ceiling(_document.CanvasHeight);
                        if (width < 1 || height < 1 || width > 20000 || height > 20000 ||
                            (long)width * height > MaximumPdfPagePixels)
                            throw new InvalidOperationException("页面像素尺寸过大，无法安全导出为 PNG。");

                        var pageSize = new Size(_document.CanvasWidth, _document.CanvasHeight);
                        BoardCanvas.Measure(pageSize);
                        BoardCanvas.Arrange(new Rect(pageSize));
                        BoardCanvas.UpdateLayout();
                        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(BoardCanvas);

                        string entryName = (index + 1).ToString("D3", CultureInfo.InvariantCulture) + "-" +
                            MakeSafeFileName(page.Title) + ".png";
                        ZipArchiveEntry entry = archive.CreateEntry(entryName, CompressionLevel.NoCompression);
                        byte[] pngData;
                        using (var image = new MemoryStream())
                        {
                            var encoder = new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(bitmap));
                            encoder.Save(image);
                            pngData = image.ToArray();
                        }
                        using (Stream output = entry.Open()) output.Write(pngData, 0, pngData.Length);
                    }
                }

                if (File.Exists(fullPath)) File.Replace(temporaryPath, fullPath, null);
                else File.Move(temporaryPath, fullPath);
            }
            finally
            {
                _activePageId = originalPageId;
                if (originalStrokeSelection.Length > 0)
                    SelectStrokes(ActivePage.Strokes.Where(item => originalStrokeSelection.Contains(item.Id)),
                        originalPrimaryStrokeSelection);
                else
                    SelectMany(ActivePage.Elements.Where(item => originalSelection.Contains(item.Id)),
                        originalPrimarySelection);
                RenderAll();
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }

        private RenderTargetBitmap RenderCurrentPageBitmap()
        {
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();
            string originalPrimarySelection = _selectedElementId;
            string[] originalSelection = _selectedElementIds.ToArray();
            string originalPrimaryStrokeSelection = _selectedStrokeId;
            string[] originalStrokeSelection = _selectedStrokeIds.ToArray();
            try
            {
                SelectOnly(null);
                RenderCanvas();
                var pageSize = new Size(_document.CanvasWidth, _document.CanvasHeight);
                BoardCanvas.Measure(pageSize);
                BoardCanvas.Arrange(new Rect(pageSize));
                BoardCanvas.UpdateLayout();
                int width = (int)Math.Ceiling(_document.CanvasWidth);
                int height = (int)Math.Ceiling(_document.CanvasHeight);
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(BoardCanvas);
                return bitmap;
            }
            finally
            {
                if (originalStrokeSelection.Length > 0)
                    SelectStrokes(ActivePage.Strokes.Where(item => originalStrokeSelection.Contains(item.Id)),
                        originalPrimaryStrokeSelection);
                else
                    SelectMany(ActivePage.Elements.Where(item => originalSelection.Contains(item.Id)),
                        originalPrimarySelection);
                BoardPageFrame.InvalidateMeasure();
                RenderAll();
            }
        }

        private void ExportPdf_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Title = "导出全部页面为 PDF",
                Filter = "PDF 文件 (*.pdf)|*.pdf",
                DefaultExt = ".pdf",
                AddExtension = true,
                FileName = MakeSafeFileName(_document.Title) + ".pdf"
            };

            if (dialog.ShowDialog(this) != true) return;

            string originalPageId = _activePageId;
            string originalPrimarySelection = _selectedElementId;
            string[] originalSelection = _selectedElementIds.ToArray();
            string originalPrimaryStrokeSelection = _selectedStrokeId;
            string[] originalStrokeSelection = _selectedStrokeIds.ToArray();
            try
            {
                CommitSelectedTextEdit();
                CommitPageTitleEdit();
                CommitSelectedElementGeometry();

                RasterPdfWriter.Write(dialog.FileName, _document.Pages.Count, pageIndex =>
                {
                    BoardPage page = _document.Pages[pageIndex];
                    _activePageId = page.Id;
                    SelectOnly(null);
                    RenderCanvas();
                    BoardCanvas.UpdateLayout();

                    int width = (int)Math.Ceiling(_document.CanvasWidth);
                    int height = (int)Math.Ceiling(_document.CanvasHeight);
                    if (width < 1 || height < 1 || width > 20000 || height > 20000 ||
                        (long)width * height > MaximumPdfPagePixels)
                        throw new InvalidOperationException("页面像素尺寸过大，无法安全导出为 PDF。");

                    var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(BoardCanvas);

                    var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    byte[] jpegData;
                    using (var memory = new MemoryStream())
                    {
                        encoder.Save(memory);
                        jpegData = memory.ToArray();
                    }

                    return new RasterPdfPage
                    {
                        PixelWidth = width,
                        PixelHeight = height,
                        WidthPoints = _document.CanvasWidth * 0.75,
                        HeightPoints = _document.CanvasHeight * 0.75,
                        JpegData = jpegData
                    };
                });
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to export courseware as PDF.", exception);
                MessageBox.Show(this, "导出 PDF 失败。\n\n" + exception.Message,
                    "导出失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _activePageId = originalPageId;
                if (originalStrokeSelection.Length > 0)
                    SelectStrokes(ActivePage.Strokes.Where(item => originalStrokeSelection.Contains(item.Id)),
                        originalPrimaryStrokeSelection);
                else
                    SelectMany(ActivePage.Elements.Where(item => originalSelection.Contains(item.Id)),
                        originalPrimarySelection);
                RenderAll();
            }
        }

        private void BoardViewport_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateZoomTransform();
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateEditorLayout();
        }

        private void UpdateEditorLayout()
        {
            if (_isTeachingMode || AuthoringToolsScrollViewer == null) return;
            // Clean two-tier studio header (42px slim file/title bar + 66px duotone tool & CTA bar)
            // keeps all 9 duotone tools + 2 hero feature pills completely unclipped at every width >= 1092px.
            Grid.SetRow(AuthoringToolsScrollViewer, 1);
            Grid.SetColumn(AuthoringToolsScrollViewer, 0);
            Grid.SetColumnSpan(AuthoringToolsScrollViewer, 2);
            if (HeaderPrimaryRow != null)
                HeaderPrimaryRow.Height = new GridLength(42);
            RootLayoutGrid.RowDefinitions[0].Height = new GridLength(108);
        }

        private void ToggleTeachingToolbar_Click(object sender, RoutedEventArgs e)
        {
            if (!_isTeachingMode || _isPreviewMode) return;
            bool collapse = TeachingToolbar.Visibility == Visibility.Visible;
            TeachingMenuPopup.IsOpen = false;
            TeachingPenOptionsPopup.IsOpen = false;
            TeachingEraserPopup.IsOpen = false;
            TeachingPageNavigationPopup.IsOpen = false;
            TeachingToolsPopup.IsOpen = false;
            TeachingToolbar.Visibility = collapse ? Visibility.Collapsed : Visibility.Visible;
            RestoreTeachingToolbarButton.Visibility = collapse ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ZoomOut_Click(object sender, RoutedEventArgs e)
        {
            SetZoom(_zoom / 1.2);
        }

        private void ZoomIn_Click(object sender, RoutedEventArgs e)
        {
            SetZoom(_zoom * 1.2);
        }

        private void ZoomToFit_Click(object sender, RoutedEventArgs e)
        {
            SetZoom(1.0);
            BoardScrollViewer.ScrollToHome();
        }

        private void TogglePagePanel_Click(object sender, RoutedEventArgs e)
        {
            bool collapse = PagePanelContent.Visibility == Visibility.Visible;
            PagePanelContent.Visibility = collapse ? Visibility.Collapsed : Visibility.Visible;
            CollapsedPagePanel.Visibility = collapse ? Visibility.Visible : Visibility.Collapsed;
            PagePanelColumn.Width = new GridLength(collapse ? 44 : 196);
            if (!collapse) ScrollToActivePage();
        }

        private void TogglePropertiesPanel_Click(object sender, RoutedEventArgs e)
        {
            bool collapse = PropertiesPanelContent.Visibility == Visibility.Visible;
            PropertiesPanelContent.Visibility = collapse ? Visibility.Collapsed : Visibility.Visible;
            CollapsedPropertiesPanel.Visibility = collapse ? Visibility.Visible : Visibility.Collapsed;
            PropertiesPanelColumn.Width = new GridLength(collapse ? 44 : 260);
        }

        private void ShowFileMenu_Click(object sender, RoutedEventArgs e)
        {
            ShapeMenuPopup.IsOpen = false;
            ClassroomActivityPopup.IsOpen = false;
            SubjectToolsPopup.IsOpen = false;
            if (MediaMenuPopup != null) MediaMenuPopup.IsOpen = false;
            FileMenuPopup.PlacementTarget = FileMenuButton;
            FileMenuPopup.IsOpen = !FileMenuPopup.IsOpen;
        }

        private void ShowMediaMenu_Click(object sender, RoutedEventArgs e)
        {
            FileMenuPopup.IsOpen = false;
            ShapeMenuPopup.IsOpen = false;
            ClassroomActivityPopup.IsOpen = false;
            SubjectToolsPopup.IsOpen = false;
            if (MediaMenuPopup == null) return;
            MediaMenuPopup.PlacementTarget = MediaMenuButton;
            MediaMenuPopup.IsOpen = !MediaMenuPopup.IsOpen;
        }

        private void AddImageFromMediaMenu_Click(object sender, RoutedEventArgs e)
        {
            if (MediaMenuPopup != null) MediaMenuPopup.IsOpen = false;
            AddImage_Click(sender, e);
        }

        private void QuickPanelTimer_Click(object sender, RoutedEventArgs e)
        {
            if (_isPreviewMode) return;
            LessonClock.Visibility = LessonClock.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void QuickPanelNames_Click(object sender, RoutedEventArgs e)
        {
            if (_isPreviewMode) return;
            Roster.Visibility = Roster.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void BoardThemeSwatch_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button btn) || !(btn.Tag is string hex) || string.IsNullOrWhiteSpace(hex))
                return;
            ApplyBoardThemeSwatch(hex);
        }

        internal void ApplyBoardThemeSwatch(string newColor)
        {
            if (_document == null || string.IsNullOrWhiteSpace(newColor)) return;
            CommitPageTitleEdit();
            BoardPage page = ActivePage;
            string oldColor = page.BackgroundColor;
            string oldAssetId = page.BackgroundAssetId;
            if (string.Equals(newColor, oldColor, StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(oldAssetId))
            {
                UpdateBoardThemeSwatchHighlights();
                return;
            }

            BoardAsset oldAsset = FindAsset(oldAssetId);
            BitmapImage oldSource = oldAsset == null ? null : GetImageSource(oldAsset.Id);
            _history.Execute(new UndoableCommand("更改页面背景",
                () => ApplyPageBackground(page, newColor, null, null, null),
                () => ApplyPageBackground(page, oldColor, oldAssetId, oldAsset, oldSource)));

            // Auto-adapt default black/white pen contrast to dark vs light board background
            SyncDefaultPenColorForPage(page);
            UpdateBoardThemeSwatchHighlights();
        }

        private void SyncDefaultPenColorForPage(BoardPage page)
        {
            if (page == null) return;
            bool isDarkBoard = SolidGeometryView.IsDarkColorHex(page.BackgroundColor);
            if (isDarkBoard && IsDarkNeutralPenColor(_activePenColor))
            {
                _activePenColor = "#FFFFFFFF";
                UpdateTeachingPenPaletteState();
            }
            else if (!isDarkBoard && IsLightNeutralPenColor(_activePenColor))
            {
                _activePenColor = "#FF202733";
                UpdateTeachingPenPaletteState();
            }
        }

        private static bool IsDarkNeutralPenColor(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return true;
            try
            {
                object obj = ColorConverter.ConvertFromString(hex.Trim());
                if (obj is Color c)
                {
                    int max = Math.Max(c.R, Math.Max(c.G, c.B));
                    int min = Math.Min(c.R, Math.Min(c.G, c.B));
                    double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                    return lum < 75.0 && (max - min) <= 45;
                }
            }
            catch { }
            return false;
        }

        private static bool IsLightNeutralPenColor(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return false;
            try
            {
                object obj = ColorConverter.ConvertFromString(hex.Trim());
                if (obj is Color c)
                {
                    int max = Math.Max(c.R, Math.Max(c.G, c.B));
                    int min = Math.Min(c.R, Math.Min(c.G, c.B));
                    double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                    return lum > 225.0 && (max - min) <= 25;
                }
            }
            catch { }
            return false;
        }

        private void UpdateBoardThemeSwatchHighlights()
        {
            if (ThemeSwatchWhite == null || ActivePage == null) return;
            string current = (ActivePage.BackgroundColor ?? "#FFFFFFFF").Trim();
            var swatches = new[]
            {
                ThemeSwatchWhite, ThemeSwatchChalkboard, ThemeSwatchWarm,
                ThemeSwatchSky, ThemeSwatchGray, ThemeSwatchNight
            };
            Brush accent = (Brush)FindResource("AccentBrush");
            foreach (Button swatch in swatches)
            {
                if (swatch == null) continue;
                bool active = string.IsNullOrWhiteSpace(ActivePage.BackgroundAssetId) &&
                              string.Equals(swatch.Tag as string, current, StringComparison.OrdinalIgnoreCase);
                swatch.BorderBrush = active ? accent : Brushes.Transparent;
                swatch.Background = active ? (Brush)FindResource("AccentSoftBrush") : Brushes.Transparent;
            }
        }

        private void ShowShapeMenu_Click(object sender, RoutedEventArgs e)
        {
            FileMenuPopup.IsOpen = false;
            ClassroomActivityPopup.IsOpen = false;
            SubjectToolsPopup.IsOpen = false;
            ShapeMenuPopup.PlacementTarget = ShapeMenuButton;
            ShapeMenuPopup.IsOpen = !ShapeMenuPopup.IsOpen;
        }

        private void OpenDocumentFromMenu_Click(object sender, RoutedEventArgs e)
        {
            FileMenuPopup.IsOpen = false;
            OpenDocument_Click(sender, e);
        }

        private void ImportPowerPointFromMenu_Click(object sender, RoutedEventArgs e)
        {
            FileMenuPopup.IsOpen = false;
            ImportPowerPoint_Click(sender, e);
        }

        private void SaveDocumentFromMenu_Click(object sender, RoutedEventArgs e)
        {
            FileMenuPopup.IsOpen = false;
            SaveDocument_Click(sender, e);
        }

        private void SaveAsFromMenu_Click(object sender, RoutedEventArgs e)
        {
            FileMenuPopup.IsOpen = false;
            SaveDocument(true);
        }

        private void ExportPngFromMenu_Click(object sender, RoutedEventArgs e)
        {
            FileMenuPopup.IsOpen = false;
            ExportPage_Click(sender, e);
        }

        private void ExportImagesFromMenu_Click(object sender, RoutedEventArgs e)
        {
            FileMenuPopup.IsOpen = false;
            ExportImages_Click(sender, e);
        }

        private void ExportPdfFromMenu_Click(object sender, RoutedEventArgs e)
        {
            FileMenuPopup.IsOpen = false;
            ExportPdf_Click(sender, e);
        }

        private void PageSettingsFromMenu_Click(object sender, RoutedEventArgs e)
        {
            FileMenuPopup.IsOpen = false;
            PageSettings_Click(sender, e);
        }

        private void AddRectangleFromMenu_Click(object sender, RoutedEventArgs e)
        {
            ShapeMenuPopup.IsOpen = false;
            AddRectangle_Click(sender, e);
        }

        private void AddEllipseFromMenu_Click(object sender, RoutedEventArgs e)
        {
            ShapeMenuPopup.IsOpen = false;
            AddEllipse_Click(sender, e);
        }

        private void AddLineFromMenu_Click(object sender, RoutedEventArgs e)
        {
            ShapeMenuPopup.IsOpen = false;
            AddLine_Click(sender, e);
        }

        private void AddArrowFromMenu_Click(object sender, RoutedEventArgs e)
        {
            ShapeMenuPopup.IsOpen = false;
            AddArrow_Click(sender, e);
        }

        private void PageSettings_Click(object sender, RoutedEventArgs e)
        {
            if (_document == null || _isTeachingMode) return;

            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();
            if (PropertiesPanelContent.Visibility != Visibility.Visible)
                TogglePropertiesPanel_Click(null, null);

            SelectOnly(null);
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
            ShowInspector(PropertiesTab);
            PageBackgroundCombo.Focus();
        }

        private void StartTeaching_Click(object sender, RoutedEventArgs e)
        {
            EnterTeachingMode();
        }

        private void Preview_Click(object sender, RoutedEventArgs e)
        {
            if (_isTeachingMode) return;
            _isPreviewMode = true;
            EnterTeachingMode();
        }

        private void EndTeaching_Click(object sender, RoutedEventArgs e)
        {
            TeachingMenuPopup.IsOpen = false;
            ExitTeachingMode();
        }

        private void EnterTeachingMode()
        {
            CancelFormatPainter();
            if (_isTeachingMode) return;
            FileMenuPopup.IsOpen = false;
            ShapeMenuPopup.IsOpen = false;
            TeachingPenOptionsPopup.IsOpen = false;
            TeachingEraserPopup.IsOpen = false;
            TeachingMenuPopup.IsOpen = false;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            FinishCanvasInteraction();
            CommitSelectedElementGeometry();
            SetActiveTool(BoardTool.Select);
            if (_previewingAnimation) EndAnimationPreview();
            CloseMediaPlayer();
            CancelResourceRequest();
            BeginTeachingSession();
            SelectOnly(null);

            _previousWindowStyle = WindowStyle;
            _previousResizeMode = ResizeMode;
            _previousWindowState = WindowState;
            _previousRootRows = RootLayoutGrid.RowDefinitions.Select(row => row.Height).ToArray();
            _previousWorkspaceColumns = WorkspaceGrid.ColumnDefinitions.Select(column => column.Width).ToArray();
            _previousBoardFooterRow = BoardLayoutGrid.RowDefinitions[1].Height;
            _previousBoardLayoutMargin = BoardLayoutGrid.Margin;
            _previousBoardPadding = BoardScrollViewer.Padding;
            _previousViewportCornerRadius = BoardViewportFrame.CornerRadius;

            _isTeachingMode = true;
            OpenPlaybackPage();
            StartPageMedia();
            _textMaskReveals.Clear();
            _textMaskSession++;
            RenderCanvas();
            UpdateCanvasInputMode();
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            EditorHeader.Visibility = Visibility.Collapsed;
            EditorToolbar.Visibility = Visibility.Collapsed;
            EditorStatusBar.Visibility = Visibility.Collapsed;
            RootLayoutGrid.RowDefinitions[0].Height = new GridLength(0);
            RootLayoutGrid.RowDefinitions[1].Height = new GridLength(0);
            RootLayoutGrid.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
            RootLayoutGrid.RowDefinitions[3].Height = new GridLength(0);
            WorkspaceGrid.ColumnDefinitions[0].Width = new GridLength(0);
            WorkspaceGrid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
            WorkspaceGrid.ColumnDefinitions[2].Width = new GridLength(0);
            BoardLayoutGrid.Margin = new Thickness(0);
            BoardLayoutGrid.RowDefinitions[1].Height = GridLength.Auto;
            ZoomControlsPanel.Visibility = Visibility.Collapsed;
            BoardScrollViewer.Padding = new Thickness(0);
            BoardViewportFrame.CornerRadius = new CornerRadius(0);
            UpdateTeachingStageBackdrop(ActivePage);
            BoardCanvas.IsHitTestVisible = !_isPreviewMode;
            TeachingToolbar.Visibility = _isPreviewMode ? Visibility.Collapsed : Visibility.Visible;
            PreviewToolbar.Visibility = _isPreviewMode ? Visibility.Visible : Visibility.Collapsed;
            RestoreTeachingToolbarButton.Visibility = Visibility.Collapsed;
            UpdateTeachingToolbarState();
            UpdateZoomTransform();
        }

        private bool ExitTeachingMode()
        {
            if (!_isTeachingMode) return true;
            TeachingPenOptionsPopup.IsOpen = false;
            TeachingEraserPopup.IsOpen = false;
            TeachingMenuPopup.IsOpen = false;
            TeachingPageNavigationPopup.IsOpen = false;
            TeachingToolsPopup.IsOpen = false;
            FinishCanvasInteraction();
            if (!TryEndTeachingSession()) return false;
            RestoreTeachingToolbarButton.Visibility = Visibility.Collapsed;
            TeachingToolbar.Visibility = Visibility.Collapsed;
            PreviewToolbar.Visibility = Visibility.Collapsed;
            BoardCanvas.IsHitTestVisible = true;
            ZoomControlsPanel.Visibility = Visibility.Visible;
            EditorHeader.Visibility = Visibility.Visible;
            EditorToolbar.Visibility = Visibility.Visible;
            EditorStatusBar.Visibility = Visibility.Visible;
            for (int i = 0; i < _previousRootRows.Length; i++)
                RootLayoutGrid.RowDefinitions[i].Height = _previousRootRows[i];
            for (int i = 0; i < _previousWorkspaceColumns.Length; i++)
                WorkspaceGrid.ColumnDefinitions[i].Width = _previousWorkspaceColumns[i];
            BoardLayoutGrid.RowDefinitions[1].Height = _previousBoardFooterRow;
            BoardLayoutGrid.Margin = _previousBoardLayoutMargin;
            BoardScrollViewer.Padding = _previousBoardPadding;
            BoardViewportFrame.CornerRadius = _previousViewportCornerRadius;
            WindowState = WindowState.Normal;
            WindowStyle = _previousWindowStyle;
            ResizeMode = _previousResizeMode;
            WindowState = _previousWindowState;
            _isTeachingMode = false;
            _isPreviewMode = false;
            RestoreEditorStageBackdrop();
            UpdateEditorLayout();
            RenderAll();
            return true;
        }

        private void TeachingPrevious_Click(object sender, RoutedEventArgs e)
        {
            NavigateTeachingPage(-1);
        }

        private void TeachingNext_Click(object sender, RoutedEventArgs e)
        {
            NavigateTeachingPage(1);
        }

        private void NavigateTeachingPage(int direction)
        {
            if (!_isTeachingMode || _inputGesture || _draggingElement != null || _isTransformingElement || _pressedLink != null) return;
            if (direction > 0 && AdvancePlayback()) return;
            int index = _document.Pages.FindIndex(page => page.Id == _activePageId);
            int nextIndex = index + direction;
            if (nextIndex < 0 || nextIndex >= _document.Pages.Count) return;
            SelectPage(_document.Pages[nextIndex].Id);
        }

        private void TeachingPageNavigation_Click(object sender, RoutedEventArgs e)
        {
            if (!_isTeachingMode || _document == null) return;
            TeachingMenuPopup.IsOpen = false;
            TeachingPenOptionsPopup.IsOpen = false;

            if (TeachingPageNavigationPopup.IsOpen)
            {
                TeachingPageNavigationPopup.IsOpen = false;
                return;
            }

            int currentIndex = _document.Pages.FindIndex(page => page.Id == _activePageId);
            _teachingNavigationStartIndex = Math.Max(0,
                currentIndex / TeachingNavigationPageCapacity * TeachingNavigationPageCapacity);
            RenderTeachingPageNavigation();
            TeachingPageNavigationPopup.PlacementTarget = _isPreviewMode ? PreviewPageText : TeachingPageText;
            TeachingPageNavigationPopup.IsOpen = true;
        }

        private void TeachingPageNavigationPrevious_Click(object sender, RoutedEventArgs e)
        {
            if (_teachingNavigationStartIndex <= 0) return;
            _teachingNavigationStartIndex = Math.Max(0,
                _teachingNavigationStartIndex - TeachingNavigationPageCapacity);
            RenderTeachingPageNavigation();
        }

        private void TeachingPageNavigationNext_Click(object sender, RoutedEventArgs e)
        {
            if (_teachingNavigationStartIndex + TeachingNavigationPageCapacity >= _document.Pages.Count) return;
            _teachingNavigationStartIndex += TeachingNavigationPageCapacity;
            RenderTeachingPageNavigation();
        }

        private void RenderTeachingPageNavigation()
        {
            TeachingPageNavigationGrid.Children.Clear();
            if (_document == null || _document.Pages == null || _document.Pages.Count == 0) return;

            int endIndex = Math.Min(_document.Pages.Count,
                _teachingNavigationStartIndex + TeachingNavigationPageCapacity);
            double previewScale = Math.Min(148.0 / _document.CanvasWidth, 83.0 / _document.CanvasHeight);
            int previewWidth = Math.Max(1, (int)Math.Round(_document.CanvasWidth * previewScale));
            int previewHeight = Math.Max(1, (int)Math.Round(_document.CanvasHeight * previewScale));

            for (int index = _teachingNavigationStartIndex; index < endIndex; index++)
            {
                BoardPage page = _document.Pages[index];
                var preview = new Image
                {
                    Source = CoursewareThumbnailRenderer.Render(_document, NavigationPreview(page), previewWidth, previewHeight),
                    Width = previewWidth,
                    Height = previewHeight,
                    Stretch = Stretch.Fill,
                    SnapsToDevicePixels = true
                };
                var content = new StackPanel { Margin = new Thickness(4) };
                content.Children.Add(preview);
                content.Children.Add(new TextBlock
                {
                    Text = (index + 1) + ". " + (string.IsNullOrWhiteSpace(page.Title) ? "未命名页面" : page.Title),
                    FontSize = 12,
                    Foreground = (Brush)FindResource("PrimaryTextBrush"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(2, 5, 2, 0)
                });

                var button = new Button
                {
                    Tag = page.Id,
                    Content = content,
                    Padding = new Thickness(4),
                    Margin = new Thickness(3),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Stretch,
                    Background = page.Id == _activePageId
                        ? new SolidColorBrush(Color.FromRgb(234, 242, 252)) : Brushes.White,
                    BorderBrush = page.Id == _activePageId
                        ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("DividerBrush"),
                    BorderThickness = new Thickness(page.Id == _activePageId ? 2 : 1),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = "跳转到第 " + (index + 1) + " 页：" + page.Title
                };
                button.Click += TeachingPageNavigationItem_Click;
                TeachingPageNavigationGrid.Children.Add(button);
            }

            TeachingPageNavigationStatusText.Text = "第 " + (_teachingNavigationStartIndex + 1) + "–" + endIndex +
                " 页，共 " + _document.Pages.Count + " 页";
            TeachingPageNavigationPreviousButton.IsEnabled = _teachingNavigationStartIndex > 0;
            TeachingPageNavigationNextButton.IsEnabled = endIndex < _document.Pages.Count;
        }

        private void TeachingPageNavigationItem_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            string pageId = button == null ? null : button.Tag as string;
            if (string.IsNullOrWhiteSpace(pageId)) return;

            TeachingPageNavigationPopup.IsOpen = false;
            SelectPage(pageId);
        }

        private void TeachingSelect_Click(object sender, RoutedEventArgs e)
        {
            SetActiveTool(BoardTool.Select);
        }

        private void TeachingPen_Click(object sender, RoutedEventArgs e)
        {
            bool wasPen = _activeTool == BoardTool.Pen;
            SetActiveTool(BoardTool.Pen);
            if (wasPen)
            {
                TeachingPenOptionsPopup.IsOpen = !TeachingPenOptionsPopup.IsOpen;
                TeachingMenuPopup.IsOpen = false;
            }
        }

        private void TeachingPenSettings_Click(object sender, RoutedEventArgs e)
        {
            if (_activeTool != BoardTool.Pen)
                SetActiveTool(BoardTool.Pen);
            TeachingPenOptionsPopup.PlacementTarget = TeachingPenButton;
            TeachingPenOptionsPopup.IsOpen = !TeachingPenOptionsPopup.IsOpen;
            TeachingMenuPopup.IsOpen = false;
        }

        private void TeachingHighlighter_Click(object sender, RoutedEventArgs e)
        {
            SetActiveTool(BoardTool.Highlighter);
        }

        private void ToggleTeachingMenu_Click(object sender, RoutedEventArgs e)
        {
            TeachingPenOptionsPopup.IsOpen = false;
            TeachingMenuPopup.IsOpen = !TeachingMenuPopup.IsOpen;
        }

        private void MinimizeTeaching_Click(object sender, RoutedEventArgs e)
        {
            TeachingMenuPopup.IsOpen = false;
            TeachingPenOptionsPopup.IsOpen = false;
            WindowState = WindowState.Minimized;
        }

        private void TeachingPenColor_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var item = TeachingPenColorCombo.SelectedItem as ComboBoxItem;
            string color = item == null ? null : item.Tag as string;
            if (!string.IsNullOrWhiteSpace(color)) _activePenColor = color;
            UpdateTeachingPenPaletteState();
        }

        private void TeachingPenThickness_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var item = TeachingPenThicknessCombo.SelectedItem as ComboBoxItem;
            double thickness;
            if (item != null && double.TryParse(item.Tag as string, NumberStyles.Float,
                CultureInfo.InvariantCulture, out thickness) && thickness > 0)
            {
                _activePenThickness = thickness;
                _activeLineThickness = thickness;
            }
            UpdateTeachingPenPaletteState();
        }

        private void TeachingPenColorSwatch_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            string color = button == null ? null : button.Tag as string;
            if (string.IsNullOrWhiteSpace(color)) return;

            foreach (ComboBoxItem item in TeachingPenColorCombo.Items.OfType<ComboBoxItem>())
            {
                if (!string.Equals(item.Tag as string, color, StringComparison.OrdinalIgnoreCase)) continue;
                TeachingPenColorCombo.SelectedItem = item;
                break;
            }
            if (_activeTool != BoardTool.Pen)
                SetActiveTool(BoardTool.Pen);
            UpdateTeachingPenPaletteState();
        }

        private void TeachingPenThicknessSwatch_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            string thicknessText = button == null ? null : button.Tag as string;
            if (string.IsNullOrWhiteSpace(thicknessText)) return;

            foreach (ComboBoxItem item in TeachingPenThicknessCombo.Items.OfType<ComboBoxItem>())
            {
                if (!string.Equals(item.Tag as string, thicknessText, StringComparison.Ordinal)) continue;
                TeachingPenThicknessCombo.SelectedItem = item;
                break;
            }
            if (_activeTool != BoardTool.Pen)
                SetActiveTool(BoardTool.Pen);
            UpdateTeachingPenPaletteState();
        }

        private void UpdateTeachingPenPaletteState()
        {
            if (TeachingPenRedButton == null) return;

            Brush selectedBorder = new SolidColorBrush(Color.FromRgb(25, 184, 132));
            Brush normalBorder = new SolidColorBrush(Color.FromRgb(221, 228, 238));
            var colorButtons = new[]
            {
                TeachingPenRedButton, TeachingPenBlackButton, TeachingPenOrangeButton,
                TeachingPenYellowButton, TeachingPenIndigoButton, TeachingPenBlueButton,
                TeachingPenGreenButton, TeachingPenLightGreenButton, TeachingPenPinkButton,
                TeachingPenCyanButton, TeachingPenBrownButton, TeachingPenWhiteButton
            };
            foreach (Button button in colorButtons)
            {
                bool selected = string.Equals(button.Tag as string, _activePenColor,
                    StringComparison.OrdinalIgnoreCase);
                button.BorderBrush = selected ? selectedBorder : normalBorder;
                button.BorderThickness = new Thickness(selected ? 3 : 1);
            }

            // Also highlight active 1-tap quick ink dot on the Obsidian Teaching Dock
            var quickDots = new[]
            {
                TeachingQuickInkWhite, TeachingQuickInkYellow, TeachingQuickInkRed, TeachingQuickInkBlue
            };
            foreach (Button dot in quickDots)
            {
                if (dot == null) continue;
                bool activeDot = string.Equals(dot.Tag as string, _activePenColor, StringComparison.OrdinalIgnoreCase);
                dot.BorderBrush = activeDot ? Brushes.White : new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
                dot.BorderThickness = new Thickness(activeDot ? 3 : 1.5);
            }

            var thicknessButtons = new[]
            {
                new { Button = TeachingPenThinButton, Value = 1.0 },
                new { Button = TeachingPenStandardButton, Value = 3.0 },
                new { Button = TeachingPenBoldButton, Value = 6.0 }
            };
            foreach (var option in thicknessButtons)
            {
                bool selected = Math.Abs(option.Value - _activePenThickness) < 0.01;
                option.Button.BorderBrush = selected ? selectedBorder : Brushes.Transparent;
                option.Button.BorderThickness = new Thickness(selected ? 2 : 1);
                option.Button.Background = selected
                    ? new SolidColorBrush(Color.FromRgb(233, 248, 243)) : Brushes.Transparent;
            }
        }

        private DateTime _teachingEraserPopupClosedUtc;
        private DateTime _prepEraserPopupClosedUtc;
        private bool _teachingEraserPopupHooked;
        private bool _prepEraserPopupHooked;
        internal bool LastTeachingEraserClearPopupRequested { get; private set; }

        private void TeachingEraser_Click(object sender, RoutedEventArgs e)
        {
            if (!_teachingEraserPopupHooked && TeachingEraserPopup != null)
            {
                _teachingEraserPopupHooked = true;
                TeachingEraserPopup.Closed += (s, args) => _teachingEraserPopupClosedUtc = DateTime.UtcNow;
                TeachingEraserPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
                TeachingEraserPopup.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
                {
                    double x = (targetSize.Width - popupSize.Width) * 0.5;
                    double y = -popupSize.Height - 10;
                    return new[]
                    {
                        new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(x, y), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)
                    };
                };
            }
            if (_activeTool == BoardTool.PartialEraser)
            {
                TeachingMenuPopup.IsOpen = false;
                TeachingToolsPopup.IsOpen = false;
                TeachingPenOptionsPopup.IsOpen = false;
                if (TeachingEraserPopup.IsOpen || (DateTime.UtcNow - _teachingEraserPopupClosedUtc).TotalMilliseconds < 220)
                {
                    TeachingEraserPopup.IsOpen = false;
                    LastTeachingEraserClearPopupRequested = false;
                    return;
                }
                TeachingSlideToClear.Reset();
                TeachingEraserPopup.PlacementTarget = TeachingEraserButton;
                LastTeachingEraserClearPopupRequested = true;
                TeachingEraserPopup.IsOpen = true;
                return;
            }
            LastTeachingEraserClearPopupRequested = false;
            TeachingEraserPopup.IsOpen = false;
            SetActiveTool(BoardTool.PartialEraser);
        }

        private void UpdateTeachingStageBackdrop(BoardPage page)
        {
            if (!_isTeachingMode) return;
            if (ViewportDotGrid != null) ViewportDotGrid.Visibility = Visibility.Collapsed;
            Brush pageBrush = page != null ? CreatePageBackgroundBrush(page) : (Brush)FindResource("CanvasBackBrush");
            BoardViewportFrame.Background = pageBrush;
            TeachingToolbar.Background = pageBrush;
            PreviewToolbar.Background = pageBrush;
            BoardPageFrame.BorderThickness = new Thickness(0);
            BoardPageFrame.CornerRadius = new CornerRadius(0);
            BoardPageFrame.Effect = null;
            if (BoardPageShadowBackdrop != null)
                BoardPageShadowBackdrop.Visibility = Visibility.Collapsed;
        }

        private void RestoreEditorStageBackdrop()
        {
            if (ViewportDotGrid != null) ViewportDotGrid.Visibility = Visibility.Visible;
            Brush editorBack = (Brush)FindResource("CanvasBackBrush");
            BoardViewportFrame.Background = editorBack;
            TeachingToolbar.Background = editorBack;
            PreviewToolbar.Background = editorBack;
            BoardPageFrame.BorderThickness = new Thickness(1);
            BoardPageFrame.CornerRadius = new CornerRadius(4);
            BoardPageFrame.Effect = null;
            if (BoardPageShadowBackdrop != null)
                BoardPageShadowBackdrop.Visibility = Visibility.Visible;
        }

        private void UpdateTeachingToolbarState()
        {
            if (!_isTeachingMode) return;
            int pageIndex = _document.Pages.FindIndex(page => page.Id == _activePageId);
            bool running = _playback?.IsRunning == true;
            bool hasStep = running || _playback?.HasNext == true;
            Button next = _isPreviewMode ? PreviewNextButton : TeachingNextButton;
            next.Content = running ? "完成本步" : hasStep ? "下一步" : "下一页";
            next.IsEnabled = hasStep || (pageIndex >= 0 && pageIndex < _document.Pages.Count - 1);
            if (_isPreviewMode)
            {
                PreviewPageText.Content = (pageIndex + 1) + " / " + _document.Pages.Count;
                PreviewPreviousButton.IsEnabled = pageIndex > 0;
                return;
            }
            TeachingExercises.Visibility = ActivePage.Exercises?.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            TeachingDictationButton.Visibility = ActivePage.PoemPractice?.DictationWords?.Count > 0
                ? Visibility.Visible : Visibility.Collapsed;
            TeachingEnglishPracticeButton.Visibility = ActivePage.EnglishPractice?.Words?.Count > 0
                ? Visibility.Visible : Visibility.Collapsed;
            TeachingMatchActivityButton.Visibility = ActivePage.MatchActivity == null
                ? Visibility.Collapsed : Visibility.Visible;
            TeachingChoiceActivityButton.Visibility = ActivePage.ChoiceActivity == null
                ? Visibility.Collapsed : Visibility.Visible;
            TeachingPageText.Content = (pageIndex + 1) + " / " + _document.Pages.Count;
            TeachingPreviousButton.IsEnabled = pageIndex > 0;
            TeachingUndoButton.IsEnabled = _history.CanUndo;
            TeachingRedoButton.IsEnabled = _history.CanRedo;
            TeachingClearInk.IsEnabled = _teachingSession != null && ActivePage.Strokes.Any(s => !_teachingSession.PreparedStrokeIds.Contains(s.Id));
            TeachingBlankPage.IsEnabled = _document.Pages.Count < DocumentCapacity.MaximumPages;

            Brush selected = new SolidColorBrush(Color.FromRgb(16, 185, 129));
            Brush inactive = Brushes.Transparent;
            Brush activeForeground = Brushes.White;
            Brush inactiveForeground = new SolidColorBrush(Color.FromRgb(203, 213, 225));
            TeachingSelectButton.Background = _activeTool == BoardTool.Select ? selected : inactive;
            TeachingPenButton.Background = _activeTool == BoardTool.Pen ? selected : inactive;
            TeachingHighlighterButton.Background = _activeTool == BoardTool.Highlighter ? selected : inactive;
            bool eraserActive = _activeTool == BoardTool.PartialEraser || _activeTool == BoardTool.Eraser;
            TeachingEraserButton.Content = "橡皮";
            TeachingEraserButton.ToolTip = "局部橡皮擦；再次点击弹出「滑动清屏」";
            TeachingEraserButton.Background = eraserActive ? selected : inactive;
            TeachingSelectButton.Foreground = _activeTool == BoardTool.Select ? activeForeground : inactiveForeground;
            TeachingPenButton.Foreground = _activeTool == BoardTool.Pen ? activeForeground : inactiveForeground;
            TeachingHighlighterButton.Foreground = _activeTool == BoardTool.Highlighter ? activeForeground : inactiveForeground;
            TeachingEraserButton.Foreground = eraserActive ? activeForeground : inactiveForeground;
            UpdateTeachingPenPaletteState();
        }

        private void SetZoom(double zoom)
        {
            _zoom = Math.Max(0.4, Math.Min(2.4, zoom));
            UpdateZoomTransform();
        }

        private void SetZoomAt(double zoom, Point anchor)
        {
            double newZoom = Math.Max(0.4, Math.Min(2.4, zoom));
            if (Math.Abs(newZoom - _zoom) < 0.0001) return;

            BoardScrollViewer.UpdateLayout();
            Point oldOrigin = BoardPageFrame.TransformToAncestor(BoardViewportFrame).Transform(new Point(0, 0));
            double oldScale = Math.Max(0.0001, _fitScale * _zoom);
            double logicalX = (anchor.X - oldOrigin.X) / oldScale;
            double logicalY = (anchor.Y - oldOrigin.Y) / oldScale;

            SetZoom(newZoom);
            BoardScrollViewer.UpdateLayout();
            Point newOrigin = BoardPageFrame.TransformToAncestor(BoardViewportFrame).Transform(new Point(0, 0));
            double newScale = _fitScale * _zoom;
            double newAnchorX = newOrigin.X + logicalX * newScale;
            double newAnchorY = newOrigin.Y + logicalY * newScale;
            BoardScrollViewer.ScrollToHorizontalOffset(
                BoardScrollViewer.HorizontalOffset + newAnchorX - anchor.X);
            BoardScrollViewer.ScrollToVerticalOffset(
                BoardScrollViewer.VerticalOffset + newAnchorY - anchor.Y);
        }

        private void BoardViewport_ManipulationStarting(object sender, ManipulationStartingEventArgs e)
        {
            DependencyObject source = e.OriginalSource as DependencyObject;
            if (_activeTool != BoardTool.Select || IsInSelectionAdorner(source) || IsElementVisualSource(source) ||
                (_isPreviewMode && TouchesOver.Any(t => PlaybackLinkAt(t.GetTouchPoint(BoardCanvas).Position) != null)))
            {
                e.Cancel();
                return;
            }

            _touchManipulationMoved = false;
            e.ManipulationContainer = BoardViewportFrame;
            e.Mode = ManipulationModes.Scale | ManipulationModes.Translate;
            e.Handled = true;
        }

        private void BoardViewport_ManipulationDelta(object sender, ManipulationDeltaEventArgs e)
        {
            Vector translation = e.DeltaManipulation.Translation;
            Vector scale = e.DeltaManipulation.Scale;
            double zoomFactor = scale.X > 0 && scale.Y > 0
                ? Math.Sqrt(scale.X * scale.Y) : 1;
            Point origin = e.ManipulationOrigin;
            if (Math.Abs(zoomFactor - 1) > 0.0001)
            {
                _touchManipulationMoved = true;
                SetZoomAt(_zoom * zoomFactor, origin);
            }

            if (Math.Abs(translation.X) > 0.01 || Math.Abs(translation.Y) > 0.01)
            {
                _touchManipulationMoved = true;
                BoardScrollViewer.ScrollToHorizontalOffset(BoardScrollViewer.HorizontalOffset - translation.X);
                BoardScrollViewer.ScrollToVerticalOffset(BoardScrollViewer.VerticalOffset - translation.Y);
            }
            e.Handled = true;
        }

        private void BoardViewport_ManipulationCompleted(object sender, ManipulationCompletedEventArgs e)
        {
            if (!_touchManipulationMoved && !_isPreviewMode)
            {
                CommitSelectedTextEdit();
                SelectOnly(null);
                UpdateSelectionPanel();
                UpdateElementSelectionVisuals();
            }
            _touchManipulationMoved = false;
            e.Handled = true;
        }

        private bool IsElementVisualSource(DependencyObject source)
        {
            while (source != null && !ReferenceEquals(source, BoardViewportFrame))
            {
                var visual = source as FrameworkElement;
                if (visual != null && FindElement(visual.Tag as string) != null) return true;
                source = VisualTreeHelper.GetParent(source);
            }
            return false;
        }

        private void UpdateZoomTransform()
        {
            if (_document == null || BoardScrollViewer.ActualWidth <= 0 || BoardScrollViewer.ActualHeight <= 0)
                return;

            double availableWidth = Math.Max(1, BoardScrollViewer.ActualWidth -
                BoardScrollViewer.Padding.Left - BoardScrollViewer.Padding.Right);
            double availableHeight = Math.Max(1, BoardScrollViewer.ActualHeight -
                BoardScrollViewer.Padding.Top - BoardScrollViewer.Padding.Bottom);
            double fitScale = Math.Min(availableWidth / _document.CanvasWidth,
                availableHeight / _document.CanvasHeight);
            if (double.IsNaN(fitScale) || double.IsInfinity(fitScale) || fitScale <= 0)
                return;

            _fitScale = fitScale;
            BoardPageFrame.Width = _document.CanvasWidth;
            BoardPageFrame.Height = _document.CanvasHeight;
            BoardPageFrame.LayoutTransform = new ScaleTransform(fitScale * _zoom, fitScale * _zoom);
            double effectiveCanvasScale = fitScale * _zoom;
            foreach (FrameworkElement child in BoardCanvas.Children)
            {
                if (child is Border b && b.Child is SolidGeometryControl solidCtrl)
                {
                    var el = FindElement(b.Tag as string);
                    if (el != null)
                    {
                        double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
                        double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
                        double neededBelow = 68.0 / Math.Max(1.0, effectiveCanvasScale);
                        bool placeBelow = el.Top + el.Height + neededBelow <= canvasH;
                        solidCtrl.Workspace.SetToolbarBelowBox(placeBelow, effectiveCanvasScale, el.Left, el.Width, canvasW);
                    }
                    else
                    {
                        solidCtrl.SetCanvasScale(effectiveCanvasScale);
                    }
                }
                else if (child is Border fgBorder && fgBorder.Child is FunctionGraphControl fgCtrl)
                {
                    var el = FindElement(fgBorder.Tag as string);
                    if (el != null)
                    {
                        double neededBelow = 68.0 / Math.Max(1.0, effectiveCanvasScale);
                        bool placeBelow = el.Top + el.Height + neededBelow <= (_document?.CanvasHeight > 100 ? _document.CanvasHeight : 540);
                        fgCtrl.SetSelectionChrome(fgCtrl.IsActionToolbarVisible, placeBelow, effectiveCanvasScale);
                    }
                    else
                    {
                        fgCtrl.SetCanvasScale(effectiveCanvasScale);
                    }
                }
            }
            ZoomLevelText.Text = Math.Round(_zoom * 100).ToString("0") + "%";
            UpdateStatusBar();
        }

        private bool SaveCurrentDocument()
        {
            return SaveDocument(false);
        }

        private bool ChooseSavePath(SaveFileDialog dialog, bool legacy)
        {
            if (legacy && MessageBox.Show(this,
                "此课件使用旧版格式。新版课件可能无法用原来的程序打开。\n\n将保留原件，另存为新版副本。是否继续？",
                "保留旧版课件", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK)
                return false;
            return dialog.ShowDialog(this) == true;
        }

        private bool IsLegacyFile(string path)
        {
            return File.Exists(path) && _documentStore.ReadSummary(path).SchemaVersion < BoardDocument.CurrentSchemaVersion;
        }

        private bool SaveDocument(bool saveAs)
        {
            if (_isTeachingMode) return !_isPreviewMode && SaveTeachingCopy();
            CompleteRecoveryWrite();
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            try
            {
                string target = _documentPath;
                // Save As must also work when the source is no longer accessible.
                bool legacy = !string.IsNullOrWhiteSpace(target) &&
                    (_document.SourceSchemaVersion < BoardDocument.CurrentSchemaVersion || (!saveAs && IsLegacyFile(target)));
                if (saveAs || legacy || string.IsNullOrWhiteSpace(target))
                {
                    string directory = string.IsNullOrWhiteSpace(target) ? null : System.IO.Path.GetDirectoryName(target);
                    string name = string.IsNullOrWhiteSpace(target) ? MakeSafeFileName(_document.Title)
                        : System.IO.Path.GetFileNameWithoutExtension(target) + (legacy ? " - 新版" : " - 副本");
                    var dialog = new SaveFileDialog
                    {
                        Title = legacy ? "另存为新版副本" : saveAs ? "课件另存为" : "保存课件",
                        Filter = "白板课件 (*.wboard)|*.wboard",
                        DefaultExt = ".wboard",
                        AddExtension = true,
                        OverwritePrompt = true,
                        InitialDirectory = Directory.Exists(directory) ? directory : _recentDocumentStore.LibraryDirectory,
                        FileName = name + ".wboard"
                    };
                    if (!_chooseSavePath(dialog, legacy)) return false;
                    target = dialog.FileName;
                    if ((legacy && string.Equals(System.IO.Path.GetFullPath(_documentPath), System.IO.Path.GetFullPath(target),
                            StringComparison.OrdinalIgnoreCase)) || IsLegacyFile(target))
                    {
                        _showSaveError("为保留旧版课件，不能覆盖此文件。请另选文件名。");
                        return false;
                    }
                }

                CompleteRecoveryWrite();
                _documentStore.SaveFromEditor(target, _document);
                _documentPath = target;
                try { _recoveryStore.Delete(); }
                catch (Exception exception) { ApplicationLog.Error("Failed to remove the saved draft.", exception); }
                _isDirty = false;
                _isRecoveredDocument = false;
                _lastAutoSaveTime = null;
                UpdateHeader();
                RememberCurrentDocument();
                return true;
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to save courseware.", exception);
                _showSaveError("保存课件失败。\n\n" + exception.Message);
                return false;
            }
        }

        private bool ConfirmCanLeaveCurrentDocument()
        {
            if (_isTeachingMode && !ExitTeachingMode()) return false;
            CompleteRecoveryWrite();
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            if (!_isDirty && !_isRecoveredDocument) return true;

            var result = _showSavePrompt();
            if (result == MessageBoxResult.Cancel) return false;
            if (result == MessageBoxResult.No)
            {
                // The caller deletes the snapshot only once it actually switches or closes.
                // Opening a file dialog may still be canceled or fail.
                return true;
            }
            return SaveCurrentDocument();
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (!_skipCloseConfirmation && !ConfirmCanLeaveCurrentDocument())
            {
                e.Cancel = true;
                return;
            }

            _isWindowClosing = true;
            CancelImageOcr();
            CancelAllQuickSpeechPlayback();
            Task teachingToolsCleanup = ResetTeachingTools();
            if (Application.Current is App app)
                app.RegisterShutdownCleanup(teachingToolsCleanup);
            ResetPlayback();
            _autoSaveTimer.Stop();
            CompleteRecoveryWrite();
            try { _recoveryStore.Delete(); }
            catch (Exception exception) { ApplicationLog.Error("Failed to clean up the closed draft.", exception); }
            _recoveryStore.Dispose();
            ReleaseDocumentMedia();
            if (_homeWindow != null)
            {
                _homeWindow.RefreshDocuments();
                _homeWindow.Show();
                _homeWindow.Activate();
            }
        }

        private void ReturnHome_Click(object sender, RoutedEventArgs e)
        {
            if (!ConfirmCanLeaveCurrentDocument()) return;
            _skipCloseConfirmation = true;
            Close();
        }

        private void AddPage_Click(object sender, RoutedEventArgs e)
        {
            CommitPageTitleEdit();
            if (_document.Pages.Count >= DocumentCapacity.MaximumPages)
            {
                CapacityRejected("课件最多支持 500 页，请另建一份课件。");
                return;
            }
            var page = BoardPage.Create("页面 " + (_document.Pages.Count + 1));
            int index = _document.Pages.Count;
            _history.Execute(new UndoableCommand("新建页面",
                () => _document.Pages.Insert(index, page),
                () => _document.Pages.RemoveAll(item => item.Id == page.Id)));
            _activePageId = page.Id;
            SelectOnly(null);
            RenderAll();
        }

        private void DuplicatePage(string pageId)
        {
            CommitPageTitleEdit();
            if (_document.Pages.Count >= DocumentCapacity.MaximumPages)
            {
                CapacityRejected("课件最多支持 500 页，请另建一份课件。");
                return;
            }
            var source = _document.Pages.FirstOrDefault(item => item.Id == pageId);
            if (source == null) return;

            int sourceIndex = _document.Pages.IndexOf(source);
            int insertIndex = sourceIndex + 1;
            var duplicate = ClonePage(source, source.Title + " 副本");
            _history.Execute(new UndoableCommand("复制页面",
                () => _document.Pages.Insert(insertIndex, duplicate),
                () => _document.Pages.RemoveAll(item => item.Id == duplicate.Id)));
            _activePageId = duplicate.Id;
            SelectOnly(null);
            RenderAll();
        }

        private void DeletePage(string pageId)
        {
            CommitPageTitleEdit();
            if (_document.Pages.Count <= 1)
            {
                MessageBox.Show(this, "课件至少需要保留一个页面。", "无法删除", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var page = _document.Pages.FirstOrDefault(item => item.Id == pageId);
            if (page == null) return;
            int index = _document.Pages.IndexOf(page);
            string fallbackId = _document.Pages[index == 0 ? 1 : index - 1].Id;

            var media = ReferencedMedia(page.Elements);
            var covers = ReferencedPictures(page.Elements, page.BackgroundAssetId);
            _history.Execute(new UndoableCommand("删除页面",
                () =>
                {
                    _document.Pages.RemoveAll(item => item.Id == page.Id);
                    foreach (var clip in media) ReleaseUnusedMedia(clip);
                    foreach (var cover in covers) RemoveAssetIfUnused(cover.Id);
                    if (_activePageId == page.Id) _activePageId = fallbackId;
                },
                () =>
                {
                    foreach (var clip in media) RestoreMedia(clip);
                    foreach (var cover in covers) RestorePicture(cover);
                    _document.Pages.Insert(Math.Min(index, _document.Pages.Count), page);
                }));

            SelectOnly(null);
            RenderAll();
        }

        private void RenamePage(string pageId)
        {
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            BoardPage page = _document.Pages.FirstOrDefault(item => item.Id == pageId);
            if (page == null) return;

            var dialog = new CoursewareNameDialog(page.Title, "重命名页面", "页面名称") { Owner = this };
            if (dialog.ShowDialog() != true) return;

            string newTitle = (dialog.CoursewareName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(newTitle))
            {
                MessageBox.Show(this, "页面名称不能为空。", "名称无效", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string oldTitle = page.Title;
            if (string.Equals(oldTitle, newTitle, StringComparison.Ordinal)) return;

            _history.Execute(new UndoableCommand("重命名页面",
                () => page.Title = newTitle,
                () => page.Title = oldTitle));
        }

        private void PageTitleTextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            CommitPageTitleEdit();
        }

        private void PageTitleTextBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            _pageTitleEditPage = ActivePage;
            _pageTitleEditOriginal = _pageTitleEditPage.Title ?? string.Empty;
        }

        private void PageTitleTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            if (_pageTitleEditPage == null)
            {
                _pageTitleEditPage = ActivePage;
                _pageTitleEditOriginal = _pageTitleEditPage.Title ?? string.Empty;
            }

            _pageTitleEditPage.Title = PageTitleTextBox.Text;
            _editRevision++;
            _isDirty = true;
            UpdateHeader();
        }

        private void PageTitleTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            CommitPageTitleEdit();
            e.Handled = true;
        }

        private void CommitPageTitleEdit()
        {
            if (_synchronizingProperties || _pageTitleEditPage == null) return;
            var page = _pageTitleEditPage;
            string oldTitle = _pageTitleEditOriginal ?? string.Empty;
            string newTitle = (PageTitleTextBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(newTitle)) newTitle = oldTitle;

            page.Title = newTitle;
            _pageTitleEditPage = null;
            _pageTitleEditOriginal = null;
            if (newTitle == oldTitle)
            {
                _synchronizingProperties = true;
                PageTitleTextBox.Text = newTitle;
                _synchronizingProperties = false;
                return;
            }

            _history.RecordApplied(new UndoableCommand("重命名页面",
                () => page.Title = newTitle,
                () => page.Title = oldTitle));
        }

        private void PageBackgroundCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            var item = PageBackgroundCombo.SelectedItem as ComboBoxItem;
            string newColor = item == null ? null : item.Tag as string;
            CommitPageTitleEdit();
            var page = ActivePage;
            string oldColor = page.BackgroundColor;
            string oldAssetId = page.BackgroundAssetId;
            if (string.IsNullOrWhiteSpace(newColor) || (newColor == oldColor && string.IsNullOrWhiteSpace(oldAssetId))) return;

            BoardAsset oldAsset = FindAsset(oldAssetId);
            BitmapImage oldSource = oldAsset == null ? null : GetImageSource(oldAsset.Id);
            _history.Execute(new UndoableCommand("更改页面背景",
                () => ApplyPageBackground(page, newColor, null, null, null),
                () => ApplyPageBackground(page, oldColor, oldAssetId, oldAsset, oldSource)));
        }

        private void PageBackgroundImage_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "选择页面背景图片",
                Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|所有文件 (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                var file = new FileInfo(dialog.FileName);
                if (file.Length < 1 || file.Length > BoardAsset.MaximumContentLength)
                    throw new InvalidDataException("背景图片文件必须小于 20 MB。");

                byte[] data = File.ReadAllBytes(file.FullName);
                BitmapImage source = DecodeImage(data);
                var asset = new BoardAsset
                {
                    Id = Guid.NewGuid().ToString("N"),
                    FileName = System.IO.Path.GetFileName(file.Name),
                    ContentType = GetImageContentType(file.Extension),
                    Data = data
                };

                CommitSelectedTextEdit();
                CommitPageTitleEdit();
                CommitSelectedElementGeometry();
                BoardPage page = ActivePage;
                string oldAssetId = page.BackgroundAssetId;
                BoardAsset oldAsset = FindAsset(oldAssetId);
                BitmapImage oldSource = oldAsset == null ? null : GetImageSource(oldAsset.Id);
                string oldColor = page.BackgroundColor;
                _history.Execute(new UndoableCommand("设置页面背景图片",
                    () => ApplyPageBackground(page, oldColor, asset.Id, asset, source),
                    () => ApplyPageBackground(page, oldColor, oldAssetId, oldAsset, oldSource)));
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to set the page background image.", exception);
                MessageBox.Show(this, "无法设置页面背景图片。\n\n" + exception.Message,
                    "背景设置失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ClearPageBackgroundImage_Click(object sender, RoutedEventArgs e)
        {
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();
            BoardPage page = ActivePage;
            string oldAssetId = page.BackgroundAssetId;
            if (string.IsNullOrWhiteSpace(oldAssetId)) return;

            BoardAsset oldAsset = FindAsset(oldAssetId);
            BitmapImage oldSource = oldAsset == null ? null : GetImageSource(oldAssetId);
            string oldColor = page.BackgroundColor;
            _history.Execute(new UndoableCommand("移除页面背景图片",
                () => ApplyPageBackground(page, oldColor, null, null, null),
                () => ApplyPageBackground(page, oldColor, oldAssetId, oldAsset, oldSource)));
        }

        private BoardAsset FindAsset(string assetId)
        {
            return string.IsNullOrWhiteSpace(assetId)
                ? null : _document.Assets.FirstOrDefault(item => item.Id == assetId);
        }

        private void ApplyPageBackground(BoardPage page, string backgroundColor, string assetId,
            BoardAsset asset, BitmapImage source)
        {
            string previousAssetId = page.BackgroundAssetId;
            if (!string.IsNullOrWhiteSpace(assetId))
            {
                BoardAsset resolvedAsset = asset ?? FindAsset(assetId);
                if (resolvedAsset == null)
                    throw new InvalidOperationException("页面背景图片资源不存在。");
                if (_document.Assets.All(item => item.Id != resolvedAsset.Id))
                    _document.Assets.Add(resolvedAsset);
                _imageSources[resolvedAsset.Id] = source ?? GetImageSource(resolvedAsset.Id);
            }

            page.BackgroundColor = backgroundColor;
            page.BackgroundAssetId = assetId;
            if (!string.Equals(previousAssetId, assetId, StringComparison.Ordinal))
                RemoveAssetIfUnused(previousAssetId);
            if (_document != null && ReferenceEquals(page, ActivePage))
                SyncDefaultPenColorForPage(page);
        }

        private bool IsAssetUsed(string assetId)
        {
            if (string.IsNullOrWhiteSpace(assetId)) return false;
            return _document.Pages.Any(page => page.BackgroundAssetId == assetId ||
                page.Elements.Any(element => element.ImageAssetIds.Contains(assetId)));
        }

        private void RemoveAssetIfUnused(string assetId)
        {
            if (string.IsNullOrWhiteSpace(assetId) || IsAssetUsed(assetId)) return;
            _document.Assets.RemoveAll(item => item.Id == assetId);
            _imageSources.Remove(assetId);
        }

        private void PageAspectCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            var item = PageAspectCombo.SelectedItem as ComboBoxItem;
            string aspect = item == null ? null : item.Tag as string;
            double width = 960;
            double height;
            if (aspect == "16:9") height = 540;
            else if (aspect == "4:3") height = 720;
            else if (aspect == "1:1") height = 960;
            else return;

            if (Math.Abs(_document.CanvasWidth - width) < 0.01 &&
                Math.Abs(_document.CanvasHeight - height) < 0.01) return;
            CommitPageTitleEdit();
            double oldWidth = _document.CanvasWidth;
            double oldHeight = _document.CanvasHeight;
            _history.Execute(new UndoableCommand("更改页面比例",
                () => SetDocumentCanvasSize(width, height),
                () => SetDocumentCanvasSize(oldWidth, oldHeight)));
        }

        private void SetDocumentCanvasSize(double width, double height)
        {
            _document.CanvasWidth = width;
            _document.CanvasHeight = height;
        }

        private string GetPageAspectTag()
        {
            double ratio = _document.CanvasWidth / _document.CanvasHeight;
            if (Math.Abs(ratio - 16.0 / 9.0) < 0.01) return "16:9";
            if (Math.Abs(ratio - 4.0 / 3.0) < 0.01) return "4:3";
            if (Math.Abs(ratio - 1.0) < 0.01) return "1:1";
            return null;
        }

        private void ElementFillColor_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            List<BoardStroke> strokes = GetSelectedStrokes();
            if (strokes.Count > 0)
            {
                ComboBoxItem strokeItem = ElementFillColorCombo.SelectedItem as ComboBoxItem;
                string strokeColor = strokeItem == null ? null : strokeItem.Tag as string;
                if (string.IsNullOrWhiteSpace(strokeColor) || strokes.All(item =>
                    string.Equals(item.Color, strokeColor, StringComparison.OrdinalIgnoreCase))) return;
                BoardPage strokePage = ActivePage;
                string[] strokeIds = strokes.Select(item => item.Id).ToArray();
                var oldColors = strokes.ToDictionary(item => item.Id, item => item.Color, StringComparer.Ordinal);
                var newColors = strokeIds.ToDictionary(id => id, id => strokeColor, StringComparer.Ordinal);
                _history.Execute(new UndoableCommand(strokes.Count == 1 ? "更改笔迹颜色" : "更改多条笔迹颜色",
                    () => SetStrokeColors(strokePage, newColors),
                    () => SetStrokeColors(strokePage, oldColors)));
                return;
            }

            List<BoardElement> elements = GetSelectedElements();
            if (elements.Count > 1)
            {
                bool allLines = elements.All(IsLineElement);
                bool allShapes = elements.All(item => item.IsShape);
                ComboBoxItem selectedItem = ElementFillColorCombo.SelectedItem as ComboBoxItem;
                string color = selectedItem?.Tag as string;
                if ((!allLines && !allShapes) || string.IsNullOrWhiteSpace(color) ||
                    elements.All(item => string.Equals(item.FillColor, color, StringComparison.OrdinalIgnoreCase))) return;
                BoardPage selectedPage = ActivePage;
                var oldColors = elements.ToDictionary(item => item.Id, item => item.FillColor, StringComparer.Ordinal);
                var newColors = elements.ToDictionary(item => item.Id, item => color, StringComparer.Ordinal);
                _history.Execute(new UndoableCommand(allLines ? "更改多条线颜色" : "更改多个对象填充颜色",
                    () => SetElementFillColors(selectedPage, newColors),
                    () => SetElementFillColors(selectedPage, oldColors)));
                return;
            }

            var element = FindElement(_selectedElementId);
            var item = ElementFillColorCombo.SelectedItem as ComboBoxItem;
            string newColor = item == null ? null : item.Tag as string;
            if (element == null || string.IsNullOrWhiteSpace(newColor) ||
                string.Equals(element.FillColor, newColor, StringComparison.OrdinalIgnoreCase)) return;

            BoardPage page = ActivePage;
            string elementId = element.Id;
            string oldColor = element.FillColor;
            string commandName = element.Type == BoardElementType.Line || element.Type == BoardElementType.Arrow
                ? "更改线条颜色" : "更改填充颜色";
            _history.Execute(new UndoableCommand(commandName,
                () => SetElementFillColor(page, elementId, newColor),
                () => SetElementFillColor(page, elementId, oldColor)));
        }

        private void ElementLineWidth_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            ComboBoxItem item = ElementLineWidthCombo.SelectedItem as ComboBoxItem;
            double newThickness;
            if (item == null || !double.TryParse(item.Tag as string, NumberStyles.Float,
                CultureInfo.InvariantCulture, out newThickness) || newThickness <= 0) return;

            List<BoardStroke> strokes = GetSelectedStrokes();
            if (strokes.Count > 0)
            {
                if (strokes.All(stroke => Math.Abs(stroke.Thickness - newThickness) < 0.01)) return;
                BoardPage strokePage = ActivePage;
                string[] strokeIds = strokes.Select(stroke => stroke.Id).ToArray();
                var oldThicknesses = strokes.ToDictionary(stroke => stroke.Id,
                    stroke => stroke.Thickness, StringComparer.Ordinal);
                var newThicknesses = strokeIds.ToDictionary(id => id, id => newThickness, StringComparer.Ordinal);
                _history.Execute(new UndoableCommand(strokes.Count == 1 ? "更改笔迹粗细" : "更改多条笔迹粗细",
                    () => SetStrokeThicknesses(strokePage, newThicknesses),
                    () => SetStrokeThicknesses(strokePage, oldThicknesses)));
                return;
            }

            List<BoardElement> selectedElements = GetSelectedElements();
            if (selectedElements.Count > 1)
            {
                if (!selectedElements.All(IsLineElement) || selectedElements.All(item =>
                    Math.Abs(item.StrokeThickness - newThickness) < 0.01)) return;
                BoardPage selectedPage = ActivePage;
                var oldThicknesses = selectedElements.ToDictionary(item => item.Id,
                    item => item.StrokeThickness, StringComparer.Ordinal);
                var newThicknesses = selectedElements.ToDictionary(item => item.Id,
                    item => newThickness, StringComparer.Ordinal);
                _history.Execute(new UndoableCommand("更改多条线粗细",
                    () => SetElementStrokeThicknesses(selectedPage, newThicknesses),
                    () => SetElementStrokeThicknesses(selectedPage, oldThicknesses)));
                return;
            }

            BoardElement element = FindElement(_selectedElementId);
            if (element == null || (!IsLineElement(element) && element.Vector?.IsOpen != true) ||
                Math.Abs(element.StrokeThickness - newThickness) < 0.01) return;

            BoardPage page = ActivePage;
            string elementId = element.Id;
            double oldThickness = element.StrokeThickness;
            _history.Execute(new UndoableCommand("更改线条粗细",
                () => SetElementStrokeThickness(page, elementId, newThickness),
                () => SetElementStrokeThickness(page, elementId, oldThickness)));
        }

        private void ElementLineDash_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            BoardElement element = FindElement(_selectedElementId);
            ComboBoxItem item = ElementLineDashCombo.SelectedItem as ComboBoxItem;
            BoardLineDashStyle newStyle;
            if (!IsLineElement(element) || item == null ||
                !Enum.TryParse(item.Tag as string, out newStyle) || element.LineDashStyle == newStyle) return;

            BoardPage page = ActivePage;
            string elementId = element.Id;
            BoardLineDashStyle oldStyle = element.LineDashStyle;
            _history.Execute(new UndoableCommand("更改线条样式",
                () => SetElementLineDashStyle(page, elementId, newStyle),
                () => SetElementLineDashStyle(page, elementId, oldStyle)));
        }

        private void ElementLineStartHead_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            BoardElement element = FindElement(_selectedElementId);
            ComboBoxItem item = ElementLineStartHeadCombo.SelectedItem as ComboBoxItem;
            BoardLineHeadStyle newStyle;
            if (!IsLineElement(element) || item == null ||
                !Enum.TryParse(item.Tag as string, out newStyle) || element.LineStartHead == newStyle) return;

            BoardPage page = ActivePage;
            string elementId = element.Id;
            BoardLineHeadStyle oldStyle = element.LineStartHead;
            _history.Execute(new UndoableCommand("更改线条起点样式",
                () => SetElementLineStartHead(page, elementId, newStyle),
                () => SetElementLineStartHead(page, elementId, oldStyle)));
        }

        private void ElementLineEndHead_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            BoardElement element = FindElement(_selectedElementId);
            ComboBoxItem item = ElementLineEndHeadCombo.SelectedItem as ComboBoxItem;
            BoardLineHeadStyle newStyle;
            if (!IsLineElement(element) || item == null ||
                !Enum.TryParse(item.Tag as string, out newStyle) || element.LineEndHead == newStyle) return;

            BoardPage page = ActivePage;
            string elementId = element.Id;
            BoardLineHeadStyle oldStyle = element.LineEndHead;
            _history.Execute(new UndoableCommand("更改线条终点样式",
                () => SetElementLineEndHead(page, elementId, newStyle),
                () => SetElementLineEndHead(page, elementId, oldStyle)));
        }

        private void ElementOpacity_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            CommitSelectedElementOpacity();
        }

        private void ElementOpacity_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            CommitSelectedElementOpacity();
            e.Handled = true;
        }

        private void CommitSelectedElementOpacity()
        {
            if (_synchronizingProperties || _document == null) return;
            List<BoardElement> selection = GetSelectedElements();
            if (selection.Count == 0 || !selection.All(IsElementOpacityEditable)) return;

            double percentage;
            if (!TryReadGeometryValue(ElementOpacityTextBox.Text, out percentage) ||
                percentage < 0 || percentage > 100)
            {
                UpdateSelectionPanel();
                return;
            }

            double opacity = percentage / 100;
            if (selection.All(item => Math.Abs(item.Opacity - opacity) < 0.0001)) return;

            BoardPage page = ActivePage;
            var oldValues = selection.ToDictionary(item => item.Id, item => item.Opacity, StringComparer.Ordinal);
            var newValues = selection.ToDictionary(item => item.Id, item => opacity, StringComparer.Ordinal);
            _history.Execute(new UndoableCommand(selection.Count == 1 ? "更改对象透明度" : "更改多个对象透明度",
                () => SetElementOpacities(page, newValues),
                () => SetElementOpacities(page, oldValues)));
        }

        private void ElementRotation_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            CommitSelectedElementRotation();
        }

        private void ElementRotation_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            CommitSelectedElementRotation();
            e.Handled = true;
        }

        private void CommitSelectedElementRotation()
        {
            if (_synchronizingProperties || _document == null) return;
            BoardElement element = FindElement(_selectedElementId);
            if (element == null || element.IsLocked || _isTeachingMode) return;

            double degrees;
            if (!TryReadGeometryValue(ElementRotationTextBox.Text, out degrees))
            {
                UpdateSelectionPanel();
                return;
            }

            double rotation = NormalizeAngle(degrees);
            if (Math.Abs(element.Rotation - rotation) < 0.01)
            {
                ElementRotationTextBox.Text = rotation.ToString("0.##", CultureInfo.CurrentCulture);
                return;
            }

            BoardPage page = ActivePage;
            string elementId = element.Id;
            double oldRotation = element.Rotation;
            _history.Execute(new UndoableCommand("设置对象旋转角度",
                () => SetElementRotation(page, elementId, rotation),
                () => SetElementRotation(page, elementId, oldRotation)));
        }

        private void ElementTextColor_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            var element = FindElement(_selectedElementId);
            var item = ElementTextColorCombo.SelectedItem as ComboBoxItem;
            string newColor = item == null ? null : item.Tag as string;
            if (element == null || string.IsNullOrWhiteSpace(newColor)) return;
            if (element.Type == BoardElementType.Text)
            {
                ApplySelectedTextColor(newColor);
                return;
            }
            if (string.Equals(element.TextColor, newColor, StringComparison.OrdinalIgnoreCase)) return;

            CommitSelectedTextEdit();
            BoardPage page = ActivePage;
            string elementId = element.Id;
            string oldColor = element.TextColor;
            _history.Execute(new UndoableCommand("更改文字颜色",
                () => SetElementTextColor(page, elementId, newColor),
                () => SetElementTextColor(page, elementId, oldColor)));
        }

        private void ElementFontSize_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            var element = FindElement(_selectedElementId);
            var item = ElementFontSizeCombo.SelectedItem as ComboBoxItem;
            double newSize;
            if (element == null || item == null ||
                !double.TryParse(item.Tag as string, NumberStyles.Float, CultureInfo.InvariantCulture, out newSize) ||
                newSize < 1 || newSize > 1000) return;
            ApplyFontSize(newSize);
        }

        private void ApplyFontSize(double newSize)
        {
            var element = FindElement(_selectedElementId);
            if (element == null || element.IsLocked || _isTeachingMode || _isPreviewMode) return;
            if (element.Type == BoardElementType.Text)
            {
                ApplyTextStyle(style => style.FontSize = newSize, target => target.FontSize = newSize);
                return;
            }
            if (element.Type != BoardElementType.Table && !element.IsClosedShape &&
                element.Type != BoardElementType.Formula) return;
            if (Math.Abs(element.FontSize - newSize) < 0.01) return;

            CommitSelectedTextEdit();
            BoardPage page = ActivePage;
            string elementId = element.Id;
            double oldSize = element.FontSize;
            _history.Execute(new UndoableCommand("更改字号",
                () => SetElementFontSize(page, elementId, newSize),
                () => SetElementFontSize(page, elementId, oldSize)));
        }

        private void ElementTextAppearance_Changed(object sender, RoutedEventArgs e)
        {
            if (_synchronizingProperties || _document == null) return;
            if (ReferenceEquals(sender, ElementFontFamilyCombo))
            {
                string family = ElementFontFamilyCombo.SelectedItem as string;
                if (BoardElement.IsValidFontFamily(family))
                    ApplyTextStyle(style => style.FontFamily = family, element => element.FontFamily = family);
            }
            else if (ReferenceEquals(sender, ElementBoldCheckBox))
            {
                bool value = ElementBoldCheckBox.IsChecked == true;
                ApplyTextStyle(style => style.Bold = value, element => element.IsBold = value);
            }
            else if (ReferenceEquals(sender, ElementItalicCheckBox))
            {
                bool value = ElementItalicCheckBox.IsChecked == true;
                ApplyTextStyle(style => style.Italic = value, element => element.IsItalic = value);
            }
        }

        private void ReorderPage(string pageId, int insertionIndex)
        {
            var page = _document.Pages.FirstOrDefault(item => item.Id == pageId);
            if (page == null) return;

            int oldIndex = _document.Pages.IndexOf(page);
            insertionIndex = Math.Max(0, Math.Min(_document.Pages.Count, insertionIndex));
            if (insertionIndex > oldIndex) insertionIndex--;
            int newIndex = Math.Max(0, Math.Min(_document.Pages.Count - 1, insertionIndex));
            if (newIndex == oldIndex) return;

            _history.Execute(new UndoableCommand("调整页面顺序",
                () => MovePageToIndex(page, newIndex),
                () => MovePageToIndex(page, oldIndex)));
        }

        private void MovePageToIndex(BoardPage page, int index)
        {
            int currentIndex = _document.Pages.IndexOf(page);
            if (currentIndex < 0) return;
            _document.Pages.RemoveAt(currentIndex);
            _document.Pages.Insert(Math.Max(0, Math.Min(_document.Pages.Count, index)), page);
        }

        private void AddText_Click(object sender, RoutedEventArgs e)
        {
            SetActiveTool(BoardTool.Select);
            AddElement(BoardElement.CreateText(100, 90), "添加文字");
        }

        private void AddRectangle_Click(object sender, RoutedEventArgs e)
        {
            SetActiveTool(BoardTool.Select);
            AddElement(BoardElement.CreateShape(BoardElementType.Rectangle, 180, 150), "添加矩形");
        }

        private void AddEllipse_Click(object sender, RoutedEventArgs e)
        {
            SetActiveTool(BoardTool.Select);
            AddElement(BoardElement.CreateShape(BoardElementType.Ellipse, 240, 190), "添加椭圆");
        }

        private void AddLine_Click(object sender, RoutedEventArgs e)
        {
            ShapeMenuPopup.IsOpen = false;
            SetActiveTool(BoardTool.Line);
        }

        private void AddArrow_Click(object sender, RoutedEventArgs e)
        {
            ShapeMenuPopup.IsOpen = false;
            SetActiveTool(BoardTool.Arrow);
        }

        private void AddTable_Click(object sender, RoutedEventArgs e)
        {
            SetActiveTool(BoardTool.Select);
            AddElement(BoardElement.CreateTable(160, 120), "添加表格");
        }

        private void ConfigureMatchActivity_Click(object sender, RoutedEventArgs e)
        {
            ClassroomActivityPopup.IsOpen = false;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            BoardPage page = ActivePage;
            var dialog = new MatchActivityEditorWindow(page.MatchActivity) { Owner = this };
            if (dialog.ShowDialog() != true) return;

            BoardMatchActivity oldActivity = page.MatchActivity == null ? null : page.MatchActivity.Clone();
            BoardMatchActivity newActivity = dialog.RemoveActivityRequested || dialog.ResultActivity == null
                ? null : dialog.ResultActivity.Clone();
            if (MatchActivitiesEqual(oldActivity, newActivity)) return;

            _history.Execute(new UndoableCommand(newActivity == null ? "移除配对活动" : "设置配对活动",
                () => page.MatchActivity = newActivity == null ? null : newActivity.Clone(),
                () => page.MatchActivity = oldActivity == null ? null : oldActivity.Clone()));
            RenderAll();
        }

        private void AddMindMap_Click(object sender, RoutedEventArgs e)
        {
            MindMenu.IsOpen = false;
            SetActiveTool(BoardTool.Select);
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            BoardPage page = ActivePage;
            string groupId = Guid.NewGuid().ToString("N");
            var elements = new List<BoardElement>();

            BoardElement root = CreateMindMapNode("中心主题", 300, 205, 220, 84, "#FFE7F2FF", groupId);
            elements.Add(root);
            string[] labels = { "分支一", "分支二", "分支三", "分支四" };
            double[] tops = { 80, 180, 280, 380 };
            for (int index = 0; index < labels.Length; index++)
            {
                BoardElement branch = CreateMindMapNode(labels[index], 620, tops[index], 180, 64,
                    index % 2 == 0 ? "#FFF0F8EE" : "#FFFFF5DF", groupId);
                elements.Add(branch);

                BoardElement connector = BoardElement.CreateShape(BoardElementType.Arrow,
                    490, tops[index] - 10);
                connector.Width = 130;
                connector.Height = Math.Max(36, 120 - Math.Abs(tops[index] - 205) * 0.35);
                connector.FillColor = "#FF7A8FA8";
                connector.StrokeThickness = 2;
                connector.GroupId = groupId;
                elements.Insert(elements.Count - 1, connector);
            }

            _history.Execute(new UndoableCommand("插入思维导图",
                () => page.Elements.AddRange(elements),
                () => elements.ForEach(element => page.Elements.Remove(element))));
            SelectMany(elements, root.Id);
            RenderAll();
        }

        private void ShowSubjectTools_Click(object sender, RoutedEventArgs e)
        {
            ShapeMenuPopup.IsOpen = false;
            FileMenuPopup.IsOpen = false;
            ClassroomActivityPopup.IsOpen = false;
            SubjectToolsPopup.PlacementTarget = SubjectToolsButton;
            SubjectToolsPopup.IsOpen = !SubjectToolsPopup.IsOpen;
        }

        private void ShowClassroomActivityMenu_Click(object sender, RoutedEventArgs e)
        {
            ShapeMenuPopup.IsOpen = false;
            FileMenuPopup.IsOpen = false;
            SubjectToolsPopup.IsOpen = false;
            BuildExerciseButtons();
            ClassroomActivityPopup.PlacementTarget = ClassroomActivityButton;
            ClassroomActivityPopup.IsOpen = !ClassroomActivityPopup.IsOpen;
        }

        private void AddCoordinateGrid_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            var elements = new List<BoardElement>();
            const string gridColor = "#FFE0E5EB";
            const string axisColor = "#FF33445A";
            string toolGroupId = Guid.NewGuid().ToString("N");

            for (int index = -5; index <= 5; index++)
            {
                double offset = index * 36;
                if (index != 0)
                {
                    elements.Add(CreateSubjectLine(480 + offset, 90, 1, 360, gridColor, toolGroupId));
                    elements.Add(CreateSubjectLine(300, 270 - offset, 360, 1, gridColor, toolGroupId));
                    elements.Add(CreateSubjectLabel(index.ToString(CultureInfo.InvariantCulture),
                        480 + offset - 13, 280, 28, toolGroupId));
                    if (index > 0)
                        elements.Add(CreateSubjectLabel(index.ToString(CultureInfo.InvariantCulture),
                            448, 270 - offset - 10, 28, toolGroupId));
                }
            }

            BoardElement xAxis = CreateSubjectLine(300, 270, 360, 1, axisColor, toolGroupId,
                BoardElementType.Arrow);
            BoardElement yAxis = CreateSubjectLine(480, 90, 1, 360, axisColor, toolGroupId,
                BoardElementType.Arrow);
            elements.Add(xAxis);
            elements.Add(yAxis);
            elements.Add(CreateSubjectLabel("x", 665, 265, 30, toolGroupId));
            elements.Add(CreateSubjectLabel("y", 486, 73, 30, toolGroupId));
            elements.Add(CreateSubjectLabel("O", 454, 280, 28, toolGroupId));
            AddSubjectToolElements(elements, "插入坐标系");
        }

        private void AddNumberLine_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            var elements = new List<BoardElement>();
            string groupId = Guid.NewGuid().ToString("N");
            elements.Add(CreateSubjectLine(170, 270, 620, 1, "#FF33445A", groupId,
                BoardElementType.Arrow));
            for (int value = -5; value <= 5; value++)
            {
                double x = 480 + value * 58;
                elements.Add(CreateSubjectLine(x, 258, 1, 24, "#FF52647A", groupId));
                elements.Add(CreateSubjectLabel(value.ToString(CultureInfo.InvariantCulture),
                    x - 14, 286, 30, groupId));
            }
            AddSubjectToolElements(elements, "插入数轴");
        }

        private static BoardElement CreateSubjectLine(double left, double top, double width,
            double height, string color, string groupId, BoardElementType type = BoardElementType.Line)
        {
            BoardElement element = BoardElement.CreateShape(type, left, top);
            element.Width = width;
            element.Height = height;
            element.FillColor = color;
            element.StrokeThickness = type == BoardElementType.Arrow ? 2.5 : 1;
            element.GroupId = groupId;
            return element;
        }

        private static BoardElement CreateSubjectLabel(string text, double left, double top,
            double width, string groupId)
        {
            BoardElement element = BoardElement.CreateText(left, top);
            element.Content = text;
            element.Width = width;
            element.Height = 26;
            element.FontFamily = "Cambria Math";
            element.FontSize = 16;
            element.TextColor = "#FF33445A";
            element.GroupId = groupId;
            return element;
        }

        private void AddSubjectToolElements(IList<BoardElement> elements, string commandName)
        {
            if (elements == null || elements.Count == 0) return;
            SetActiveTool(BoardTool.Select);
            BoardPage page = ActivePage;
            _history.Execute(new UndoableCommand(commandName,
                () => page.Elements.AddRange(elements),
                () =>
                {
                    foreach (BoardElement element in elements)
                        page.Elements.Remove(element);
                }));
            SelectMany(elements, elements.Last().Id);
            RenderAll();
        }

        private static BoardElement CreateMindMapNode(string text, double left, double top,
            double width, double height, string fillColor, string groupId)
        {
            BoardElement node = BoardElement.CreateText(left, top);
            node.Width = width;
            node.Height = height;
            node.Content = text;
            node.FillColor = fillColor;
            node.TextColor = "#FF202733";
            node.FontSize = 22;
            node.IsBold = true;
            node.GroupId = groupId;
            node.RichText = null;
            return node;
        }

        private void RunMatchActivity_Click(object sender, RoutedEventArgs e)
        {
            if (ActivePage.MatchActivity == null) return;
            var window = new MatchActivityWindow(ActivePage.MatchActivity.Clone()) { Owner = this };
            window.ShowDialog();
        }

        private void ConfigureChoiceActivity_Click(object sender, RoutedEventArgs e)
        {
            ClassroomActivityPopup.IsOpen = false;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            BoardPage page = ActivePage;
            var dialog = new ChoiceActivityEditorWindow(page.ChoiceActivity) { Owner = this };
            if (dialog.ShowDialog() != true) return;

            BoardChoiceActivity oldActivity = page.ChoiceActivity?.Clone();
            BoardChoiceActivity newActivity = dialog.RemoveActivityRequested || dialog.ResultActivity == null
                ? null : dialog.ResultActivity.Clone();
            if (ChoiceActivitiesEqual(oldActivity, newActivity)) return;

            _history.Execute(new UndoableCommand(newActivity == null ? "移除选择题活动" : "设置选择题活动",
                () => page.ChoiceActivity = newActivity?.Clone(),
                () => page.ChoiceActivity = oldActivity?.Clone()));
            RenderAll();
        }

        private void RunChoiceActivity_Click(object sender, RoutedEventArgs e)
        {
            if (ActivePage.ChoiceActivity == null) return;
            var window = new ChoiceActivityWindow(ActivePage.ChoiceActivity.Clone()) { Owner = this };
            window.ShowDialog();
        }

        private static bool ChoiceActivitiesEqual(BoardChoiceActivity first, BoardChoiceActivity second)
        {
            if (ReferenceEquals(first, second)) return true;
            if (first == null || second == null || first.Theme != second.Theme || first.ShowTime != second.ShowTime ||
                first.Questions == null || second.Questions == null || first.Questions.Count != second.Questions.Count) return false;
            for (int questionIndex = 0; questionIndex < first.Questions.Count; questionIndex++)
            {
                BoardChoiceQuestion left = first.Questions[questionIndex];
                BoardChoiceQuestion right = second.Questions[questionIndex];
                if (left == null || right == null || left.Id != right.Id || left.Prompt != right.Prompt ||
                    left.CorrectOptionId != right.CorrectOptionId || left.Options == null || right.Options == null ||
                    left.Options.Count != right.Options.Count) return false;
                for (int optionIndex = 0; optionIndex < left.Options.Count; optionIndex++)
                    if (left.Options[optionIndex] == null || right.Options[optionIndex] == null ||
                        left.Options[optionIndex].Id != right.Options[optionIndex].Id ||
                        left.Options[optionIndex].Text != right.Options[optionIndex].Text) return false;
            }
            return true;
        }

        private static bool MatchActivitiesEqual(BoardMatchActivity first, BoardMatchActivity second)
        {
            if (ReferenceEquals(first, second)) return true;
            if (first == null || second == null || first.Theme != second.Theme || first.ShowTime != second.ShowTime ||
                first.Pairs == null || second.Pairs == null || first.Pairs.Count != second.Pairs.Count) return false;
            for (int index = 0; index < first.Pairs.Count; index++)
            {
                BoardMatchPair left = first.Pairs[index];
                BoardMatchPair right = second.Pairs[index];
                if (left == null || right == null || left.Id != right.Id ||
                    left.Prompt != right.Prompt || left.Answer != right.Answer) return false;
            }
            return true;
        }

        private void SelectTool_Click(object sender, RoutedEventArgs e)
        {
            SetActiveTool(BoardTool.Select);
        }

        private void PenTool_Click(object sender, RoutedEventArgs e)
        {
            SetActiveTool(BoardTool.Pen);
        }

        private void EraserTool_Click(object sender, RoutedEventArgs e)
        {
            if (!_prepEraserPopupHooked && PrepEraserPopup != null)
            {
                _prepEraserPopupHooked = true;
                PrepEraserPopup.Closed += (s, args) => _prepEraserPopupClosedUtc = DateTime.UtcNow;
                PrepEraserPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
                PrepEraserPopup.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
                {
                    double x = (targetSize.Width - popupSize.Width) * 0.5;
                    double y = targetSize.Height + 8;
                    return new[]
                    {
                        new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(x, y), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)
                    };
                };
            }
            if (_activeTool == BoardTool.PartialEraser)
            {
                if (PrepEraserPopup.IsOpen || (DateTime.UtcNow - _prepEraserPopupClosedUtc).TotalMilliseconds < 220)
                {
                    PrepEraserPopup.IsOpen = false;
                    return;
                }
                PrepSlideToClear.Reset();
                PrepEraserPopup.PlacementTarget = EraserToolButton;
                PrepEraserPopup.IsOpen = true;
                return;
            }
            PrepEraserPopup.IsOpen = false;
            SetActiveTool(BoardTool.PartialEraser);
        }

        private void SetActiveTool(BoardTool tool)
        {
            FocusTool.Dismiss();
            if (tool != BoardTool.Select) CancelFormatPainter();
            EndCanvasTextEdit();
            if (_inputGesture) FinishInputGesture();
            if (tool != BoardTool.Pen)
                TeachingPenOptionsPopup.IsOpen = false;
            if (tool != BoardTool.PartialEraser && tool != BoardTool.Eraser)
            {
                if (PrepEraserPopup != null) PrepEraserPopup.IsOpen = false;
                if (TeachingEraserPopup != null) TeachingEraserPopup.IsOpen = false;
            }
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();
            _activeTool = tool;
            UpdateRulerInteractionMode(tool);
            UpdateCanvasInputMode();
            if (tool != BoardTool.Select)
            {
                SelectOnly(null);
                UpdateSelectionPanel();
                UpdateElementSelectionVisuals();
            }

            Brush inactiveForeground = (Brush)FindResource("PrimaryTextBrush");
            SelectToolButton.Background = tool == BoardTool.Select ? new SolidColorBrush(Color.FromRgb(234, 242, 252)) : Brushes.Transparent;
            SelectToolButton.Foreground = tool == BoardTool.Select ? (Brush)FindResource("AccentBrush") : inactiveForeground;
            PenToolButton.Background = tool == BoardTool.Pen ? new SolidColorBrush(Color.FromRgb(234, 242, 252)) : Brushes.Transparent;
            PenToolButton.Foreground = tool == BoardTool.Pen ? (Brush)FindResource("AccentBrush") : inactiveForeground;
            bool eraserActive = tool == BoardTool.PartialEraser || tool == BoardTool.Eraser;
            EraserToolButton.Background = eraserActive ? new SolidColorBrush(Color.FromRgb(234, 242, 252)) : Brushes.Transparent;
            EraserToolButton.Foreground = eraserActive ? (Brush)FindResource("AccentBrush") : inactiveForeground;
            ShapeMenuButton.Background = IsLineTool(tool)
                ? new SolidColorBrush(Color.FromRgb(234, 242, 252)) : Brushes.Transparent;
            ShapeMenuButton.Foreground = IsLineTool(tool)
                ? (Brush)FindResource("AccentBrush") : inactiveForeground;
            ShapeMenuButton.ToolTip = tool == BoardTool.Line ? "直线绘制中：按住并拖动设置起点和终点"
                : tool == BoardTool.Arrow ? "箭头绘制中：按住并拖动，抬笔处为箭头尖端"
                : "选择形状、线条、流程图或数学图形";
            UpdateTeachingToolbarState();
        }

        private void UpdateCanvasInputMode()
        {
            bool allowContextMenu = !_isTeachingMode && _activeTool == BoardTool.Select;
            SetPressAndHoldEnabledRecursively(BoardCanvas, allowContextMenu);
            if (_playback != null)
                foreach (var pair in _playbackVisuals)
                    pair.Value.Cursor = _activeTool == BoardTool.Select && IsPlaybackButton(_playbackObjects[pair.Key]) ? Cursors.Hand : null;
            BoardCanvas.Cursor = _activeTool == BoardTool.Pen || _activeTool == BoardTool.Highlighter
                ? Cursors.Pen
                : _activeTool == BoardTool.Eraser || _activeTool == BoardTool.PartialEraser || _activeTool == BoardTool.Line || _activeTool == BoardTool.Arrow
                    ? Cursors.Cross : Cursors.Arrow;
        }

        private static void SetPressAndHoldEnabledRecursively(DependencyObject element, bool enabled)
        {
            Stylus.SetIsPressAndHoldEnabled(element, enabled);
            int childCount = VisualTreeHelper.GetChildrenCount(element);
            for (int index = 0; index < childCount; index++)
                SetPressAndHoldEnabledRecursively(VisualTreeHelper.GetChild(element, index), enabled);
        }

        private void AddImage_Click(object sender, RoutedEventArgs e)
        {
            if (_isPreviewMode) return;
            var dialog = new OpenFileDialog
            {
                Title = "插入图片",
                Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|所有文件 (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };

            if (dialog.ShowDialog(this) != true) return;

            try { InsertImageFile(dialog.FileName); }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to insert an image.", exception);
                ResourceMessage("无法插入此图片。" + exception.Message);
            }
        }

        private void InsertImageFile(string path)
        {
            if (_isPreviewMode) return;
            InsertPicture(ReadPicture(path));
        }

        private void InsertPicture(BoardAsset asset)
        {
            var source = DecodeImage(asset.Data);
            double scale = Math.Min(1.0, Math.Min(420.0 / source.PixelWidth, 300.0 / source.PixelHeight));
            double width = source.PixelWidth * scale;
            double height = source.PixelHeight * scale;
            var element = BoardElement.CreateImage(asset.Id, 100, 90, width, height);
            AddImageElement(asset, element, source);
        }

        private void AddImageElement(BoardAsset asset, BoardElement element, BitmapImage source)
        {
            SetActiveTool(BoardTool.Select);
            var page = ActivePage;
            if (!_history.Execute(new UndoableCommand("插入图片",
                () =>
                {
                    if (_document.Assets.All(item => item.Id != asset.Id))
                        _document.Assets.Add(asset);
                    page.Elements.Add(element);
                    _imageSources[asset.Id] = source;
                },
                () =>
                {
                    page.Elements.RemoveAll(item => item.Id == element.Id);
                    RemoveAssetIfUnused(asset.Id);
                }))) return;
            SelectOnly(element.Id);
            RenderAll();
        }

        private static string GetImageContentType(string extension)
        {
            switch ((extension ?? string.Empty).ToLowerInvariant())
            {
                case ".png": return "image/png";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".bmp": return "image/bmp";
                case ".gif": return "image/gif";
                default: throw new InvalidDataException("仅支持 PNG、JPEG、BMP 和 GIF 图片。");
            }
        }

        private static BitmapImage DecodeImage(byte[] data)
        {
            var image = new BitmapImage();
            using (var stream = new MemoryStream(data, false))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
            }

            if (image.PixelWidth < 1 || image.PixelHeight < 1 ||
                (long)image.PixelWidth * image.PixelHeight > 25000000)
                throw new InvalidDataException("图片尺寸无效或超过 2500 万像素。");

            image.Freeze();
            return image;
        }

        private static Dictionary<string, BitmapImage> LoadDocumentImages(BoardDocument document)
        {
            var images = new Dictionary<string, BitmapImage>(StringComparer.Ordinal);
            foreach (var asset in document.Assets)
                images.Add(asset.Id, DecodeImage(asset.Data));
            return images;
        }

        private void AddElement(BoardElement element, string commandName)
        {
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            var page = ActivePage;
            if (!_history.Execute(new UndoableCommand(commandName,
                () => page.Elements.Add(element),
                () => page.Elements.RemoveAll(item => item.Id == element.Id)))) return;
            SelectOnly(element.Id);
            RenderAll();
            if (element.Type == BoardElementType.Text)
                BeginCanvasTextEdit(element);

        }

        private void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            DeleteSelectedElement();
        }

        private void DeleteSelectedElement()
        {
            List<BoardStroke> strokes = GetSelectedStrokes();
            if (strokes.Count > 0)
            {
                DeleteSelectedStrokes(strokes);
                return;
            }

            List<BoardElement> elements = GetSelectedElements();
            if (elements.Count == 0 && !string.IsNullOrWhiteSpace(_selectedElementId))
            {
                BoardElement primary = FindElement(_selectedElementId);
                if (primary != null) elements.Add(primary);
            }
            if (elements.Count == 0) return;
            CommitSelectedTextEdit();
            var page = ActivePage;
            var indexedElements = elements
                .Select(element => new { Element = element, Index = page.Elements.IndexOf(element) })
                .Where(item => item.Index >= 0)
                .OrderBy(item => item.Index)
                .ToList();
            if (indexedElements.Count == 0) return;
            var media = ReferencedMedia(elements);
            var covers = ReferencedPictures(elements);
            string[] deletedIds = indexedElements.Select(item => item.Element.Id).ToArray();
            string previousPrimaryId = _selectedElementId;
            var previousGroupIds = page.Elements.ToDictionary(item => item.Id, item => item.GroupId, StringComparer.Ordinal);

            _history.Execute(new UndoableCommand(indexedElements.Count == 1 ? "删除对象" : "删除多个对象",
                () =>
                {
                    page.Elements.RemoveAll(item => deletedIds.Contains(item.Id));
                    foreach (var clip in media) ReleaseUnusedMedia(clip);
                    foreach (var cover in covers) RemoveAssetIfUnused(cover.Id);
                    NormalizeElementGroups(page);
                    SelectOnly(null);
                },
                () =>
                {
                    foreach (var clip in media) RestoreMedia(clip);
                    foreach (var cover in covers) RestorePicture(cover);
                    foreach (var item in indexedElements)
                        page.Elements.Insert(Math.Min(item.Index, page.Elements.Count), item.Element);
                    SetElementGroupIds(page, previousGroupIds.Keys, previousGroupIds);
                    SelectMany(indexedElements.Select(item => item.Element), previousPrimaryId);
                }));
            RenderAll();
        }

        private void DeleteSelectedStrokes(List<BoardStroke> strokes)
        {
            BoardPage page = ActivePage;
            var indexedStrokes = strokes
                .Select(stroke => new { Stroke = stroke, Index = page.Strokes.IndexOf(stroke) })
                .Where(item => item.Index >= 0)
                .OrderBy(item => item.Index)
                .ToList();
            if (indexedStrokes.Count == 0) return;

            string[] deletedIds = indexedStrokes.Select(item => item.Stroke.Id).ToArray();
            string previousPrimaryId = _selectedStrokeId;
            _history.Execute(new UndoableCommand(indexedStrokes.Count == 1 ? "删除笔迹" : "删除多条笔迹",
                () =>
                {
                    page.Strokes.RemoveAll(item => deletedIds.Contains(item.Id));
                    ClearSelectedStrokes();
                },
                () =>
                {
                    foreach (var item in indexedStrokes)
                        page.Strokes.Insert(Math.Min(item.Index, page.Strokes.Count), item.Stroke);
                    SelectStrokes(indexedStrokes.Select(item => item.Stroke), previousPrimaryId);
                }));
            RenderAll();
        }

        private void CopySelected_Click(object sender, RoutedEventArgs e)
        {
            CopySelectedElement();
        }

        private void PasteElement_Click(object sender, RoutedEventArgs e)
        {
            PasteSelectionOrPicture();
        }

        private void CopySelectedElement()
        {
            if (_isTeachingMode) return;
            CommitSelectedTextEdit();
            CommitSelectedElementGeometry();

            List<BoardStroke> selectedStrokes = GetSelectedStrokes();
            if (selectedStrokes.Count > 0)
            {
                _copySequence = GetClipboardSequenceNumber();
                _clipboardStrokes = selectedStrokes.Select(stroke => CloneStroke(stroke, stroke.Id)).ToList();
                _clipboardElements.Clear();
                _clipboardAnimations.Clear();
                _clipboardAssets.Clear();
                _clipboardMedia.Clear();
                _pasteSequence = 0;
                PasteElementButton.IsEnabled = true;
                return;
            }

            List<BoardElement> sources = GetSelectedElements();
            if (sources.Count == 0)
            {
                BoardElement source = FindElement(_selectedElementId);
                if (source != null) sources.Add(source);
            }
            if (sources.Count == 0) return;

            var assets = new Dictionary<string, BoardAsset>(StringComparer.Ordinal);
            foreach (string imageId in sources.SelectMany(e => e.ImageAssetIds))
            {
                if (assets.ContainsKey(imageId)) continue;
                BoardAsset sourceAsset = _document.Assets.FirstOrDefault(item => item.Id == imageId);
                if (sourceAsset == null || sourceAsset.Data == null) return;
                assets.Add(sourceAsset.Id, CloneAsset(sourceAsset));
            }

            _clipboardMedia.Clear();
            foreach (var clip in ReferencedMedia(sources)) _clipboardMedia.Add(clip.Id, clip);
            _clipboardPageId = ActivePage.Id;
            var ids = new HashSet<string>(sources.Select(item => item.Id));
            _clipboardAnimations = ActivePage.Animations.Where(a => ids.Contains(a.TargetId)).Select(a => a.Clone()).ToList();
            _copySequence = GetClipboardSequenceNumber();
            _clipboardElements = sources.Select(item => CloneElement(item, item.Id)).ToList();
            _clipboardStrokes.Clear();
            _clipboardAssets = assets;
            _pasteSequence = 0;
            PasteElementButton.IsEnabled = true;
        }

        private void PasteClipboardElement()
        {
            if (_isTeachingMode || _document == null ||
                (_clipboardElements.Count == 0 && _clipboardStrokes.Count == 0)) return;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();
            SetActiveTool(BoardTool.Select);

            if (_clipboardStrokes.Count > 0)
            {
                PasteClipboardStrokes();
                return;
            }

            BoardPage page = ActivePage;
            int cascade = (_pasteSequence % 8) + 1;
            double offset = cascade * 20.0;
            var pastedElements = new List<BoardElement>();
            var pastedMedia = _clipboardMedia.Values.ToList();
            var missingMedia = pastedMedia.Where(clip => _document.Media.Find(clip.Id) == null).ToList();
            if (_document.Media.TotalBytes + missingMedia.Sum(clip => clip.Length) > DocumentCapacity.MaximumMediaBytes ||
                _document.Media.Items.Count + missingMedia.Count > DocumentCapacity.MaximumMediaFiles)
            {
                CapacityRejected("粘贴后媒体资源将超过课件容量。");
                return;
            }
            var assetsToAdd = new Dictionary<string, BoardAsset>(StringComparer.Ordinal);
            var pastedImages = new Dictionary<string, BitmapImage>(StringComparer.Ordinal);
            var assetIdMap = new Dictionary<string, string>(StringComparer.Ordinal);
            var groupIdMap = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (BoardElement source in _clipboardElements)
            {
                BoardElement element = CloneElement(source, Guid.NewGuid().ToString("N"));
                element.Left = Clamp(source.Left + offset, 0, _document.CanvasWidth - element.Width);
                element.Top = Clamp(source.Top + offset, 0, _document.CanvasHeight - element.Height);
                if (!string.IsNullOrWhiteSpace(source.GroupId))
                {
                    if (_clipboardElements.Count(item => item.GroupId == source.GroupId) < 2)
                    {
                        element.GroupId = null;
                    }
                    else
                    {
                        string copiedGroupId;
                        if (!groupIdMap.TryGetValue(source.GroupId, out copiedGroupId))
                        {
                            copiedGroupId = Guid.NewGuid().ToString("N");
                            groupIdMap.Add(source.GroupId, copiedGroupId);
                        }
                        element.GroupId = copiedGroupId;
                    }
                }
                foreach (string imageId in source.ImageAssetIds)
                {
                    string mappedAssetId;
                    if (!assetIdMap.TryGetValue(imageId, out mappedAssetId))
                    {
                        BoardAsset clipboardAsset;
                        if (!_clipboardAssets.TryGetValue(imageId ?? string.Empty, out clipboardAsset))
                            return;
                        BoardAsset existing = _document.Assets.FirstOrDefault(item =>
                            item.Id == clipboardAsset.Id && AssetsMatch(item, clipboardAsset));
                        if (existing != null)
                        {
                            mappedAssetId = existing.Id;
                        }
                        else
                        {
                            BoardAsset assetToAdd = CloneAsset(clipboardAsset);
                            if (_document.Assets.Any(item => item.Id == assetToAdd.Id) ||
                                assetsToAdd.ContainsKey(assetToAdd.Id))
                                assetToAdd.Id = Guid.NewGuid().ToString("N");
                            assetsToAdd.Add(assetToAdd.Id, assetToAdd);
                            pastedImages.Add(assetToAdd.Id, DecodeImage(assetToAdd.Data));
                            mappedAssetId = assetToAdd.Id;
                        }
                        assetIdMap.Add(imageId, mappedAssetId);
                    }
                }
                if (element.MindMap != null)
                {
                    foreach (var node in element.MindMap.Nodes.Where(n => n.PictureId != null)) node.PictureId = assetIdMap[node.PictureId];
                }
                else if (source.ImageAssetId != null)
                {
                    if (element.Type == BoardElementType.Video) element.MediaSettings.CoverAssetId = assetIdMap[source.ImageAssetId];
                    else element.AssetId = assetIdMap[source.ImageAssetId];
                }
                if (element.MediaSettings != null) element.MediaSettings.AutoPlay = false;
                pastedElements.Add(element);
            }
            var idMap = _clipboardElements.Select((item, index) => new { item.Id, NewId = pastedElements[index].Id })
                .ToDictionary(pair => pair.Id, pair => pair.NewId);
            foreach (var item in pastedElements) item.Interaction?.Remap(idMap, _clipboardPageId, page.Id);
            var pastedAnimations = _clipboardAnimations.Select(a => a.Clone(idMap)).ToList();
            _pasteSequence++;

            string previousPrimaryId = _selectedElementId;
            string[] previousSelectionIds = _selectedElementIds.ToArray();
            string pastedPrimaryId = pastedElements[pastedElements.Count - 1].Id;

            _history.Execute(new UndoableCommand(pastedElements.Count == 1 ? "粘贴对象" : "粘贴多个对象",
                () =>
                {
                    foreach (var pair in assetsToAdd)
                    {
                        if (_document.Assets.All(item => item.Id != pair.Key))
                            _document.Assets.Add(pair.Value);
                        _imageSources[pair.Key] = pastedImages[pair.Key];
                    }
                    foreach (var clip in pastedMedia) RestoreMedia(clip);
                    page.Elements.AddRange(pastedElements);
                    page.Animations.AddRange(pastedAnimations);
                    SelectMany(pastedElements, pastedPrimaryId);
                },
                () =>
                {
                    var pastedIds = new HashSet<string>(pastedElements.Select(item => item.Id), StringComparer.Ordinal);
                    page.Elements.RemoveAll(item => pastedIds.Contains(item.Id));
                    foreach (var clip in pastedMedia) ReleaseUnusedMedia(clip);
                    page.Animations.RemoveAll(a => pastedIds.Contains(a.TargetId));
                    SelectMany(page.Elements.Where(item => previousSelectionIds.Contains(item.Id)), previousPrimaryId);
                    foreach (BoardAsset asset in assetsToAdd.Values)
                    {
                        RemoveAssetIfUnused(asset.Id);
                    }
                }));

            RenderAll();
        }

        private void PasteClipboardStrokes()
        {
            BoardPage page = ActivePage;
            int cascade = (_pasteSequence % 8) + 1;
            double requestedOffset = cascade * 20.0;
            List<BoardStroke> pastedStrokes = _clipboardStrokes
                .Select(stroke => CloneStroke(stroke, Guid.NewGuid().ToString("N")))
                .ToList();
            Rect sourceBounds = GetStrokeBounds(pastedStrokes);
            double deltaX = Clamp(requestedOffset, -sourceBounds.Left,
                _document.CanvasWidth - sourceBounds.Right);
            double deltaY = Clamp(requestedOffset, -sourceBounds.Top,
                _document.CanvasHeight - sourceBounds.Bottom);
            foreach (BoardStroke stroke in pastedStrokes)
                stroke.Points = OffsetStrokePoints(stroke.Points, deltaX, deltaY);

            string previousPrimaryId = _selectedStrokeId;
            string[] previousSelectionIds = _selectedStrokeIds.ToArray();
            string previousElementPrimaryId = _selectedElementId;
            string[] previousElementSelectionIds = _selectedElementIds.ToArray();
            string pastedPrimaryId = pastedStrokes[pastedStrokes.Count - 1].Id;
            bool applied = _history.Execute(new UndoableCommand(
                pastedStrokes.Count == 1 ? "粘贴笔迹" : "粘贴多条笔迹",
                () =>
                {
                    page.Strokes.AddRange(pastedStrokes);
                    SelectStrokes(pastedStrokes, pastedPrimaryId);
                },
                () =>
                {
                    var pastedIds = new HashSet<string>(pastedStrokes.Select(stroke => stroke.Id), StringComparer.Ordinal);
                    page.Strokes.RemoveAll(stroke => pastedIds.Contains(stroke.Id));
                    if (previousElementSelectionIds.Length > 0)
                        SelectMany(page.Elements.Where(element => previousElementSelectionIds.Contains(element.Id)),
                            previousElementPrimaryId);
                    else
                        SelectStrokes(page.Strokes.Where(stroke => previousSelectionIds.Contains(stroke.Id)),
                            previousPrimaryId);
                }));
            if (applied) _pasteSequence++;
        }

        private void MoveLayerForward_Click(object sender, RoutedEventArgs e)
        {
            MoveSelectedElementLayer(1, false, "对象上移一层");
        }

        private void MoveLayerToFront_Click(object sender, RoutedEventArgs e)
        {
            MoveSelectedElementLayer(1, true, "对象置于顶层");
        }

        private void MoveLayerBackward_Click(object sender, RoutedEventArgs e)
        {
            MoveSelectedElementLayer(-1, false, "对象下移一层");
        }

        private void MoveLayerToBack_Click(object sender, RoutedEventArgs e)
        {
            MoveSelectedElementLayer(-1, true, "对象置于底层");
        }

        private void MoveSelectedElementLayer(int direction, bool toEnd, string commandName)
        {
            if (_isTeachingMode || GetSelectedElements().Count != 1) return;
            CommitSelectedTextEdit();
            CommitSelectedElementGeometry();

            BoardPage page = ActivePage;
            BoardElement element = FindElement(_selectedElementId);
            if (element == null) return;

            int oldIndex = page.Elements.IndexOf(element);
            int newIndex = toEnd
                ? direction > 0 ? page.Elements.Count - 1 : 0
                : Math.Max(0, Math.Min(page.Elements.Count - 1, oldIndex + direction));
            if (oldIndex < 0 || oldIndex == newIndex) return;

            string elementId = element.Id;
            _history.Execute(new UndoableCommand(commandName,
                () => page.MoveElementToIndex(elementId, newIndex),
                () => page.MoveElementToIndex(elementId, oldIndex)));
            RenderAll();
        }

        private void ToggleGrouping_Click(object sender, RoutedEventArgs e)
        {
            List<BoardElement> selection = GetSelectedElements();
            if (selection.Count < 2 || _isTeachingMode) return;

            BoardPage page = ActivePage;
            bool ungroup = IsCompleteGroup(page, selection);
            string[] selectedIds = selection.Select(item => item.Id).ToArray();
            var oldGroupIds = page.Elements.ToDictionary(item => item.Id, item => item.GroupId, StringComparer.Ordinal);
            string newGroupId = ungroup ? null : Guid.NewGuid().ToString("N");
            _history.Execute(new UndoableCommand(ungroup ? "取消组合" : "组合对象",
                () =>
                {
                    SetElementGroupIds(page, selectedIds, newGroupId);
                    NormalizeElementGroups(page);
                },
                () => SetElementGroupIds(page, oldGroupIds.Keys, oldGroupIds)));
            RenderAll();
        }

        private static bool IsCompleteGroup(BoardPage page, IList<BoardElement> selection)
        {
            if (page == null || selection == null || selection.Count < 2) return false;
            string groupId = selection[0].GroupId;
            if (string.IsNullOrWhiteSpace(groupId) || selection.Any(item => item.GroupId != groupId)) return false;
            return page.Elements.Count(item => item.GroupId == groupId) == selection.Count;
        }

        private static void SetElementGroupIds(BoardPage page, IEnumerable<string> elementIds, string groupId)
        {
            var ids = new HashSet<string>(elementIds ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            foreach (BoardElement element in page.Elements)
                if (ids.Contains(element.Id)) element.GroupId = groupId;
        }

        private static void SetElementGroupIds(BoardPage page, IEnumerable<string> elementIds,
            IDictionary<string, string> groupIds)
        {
            var ids = new HashSet<string>(elementIds ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            foreach (BoardElement element in page.Elements)
            {
                if (!ids.Contains(element.Id)) continue;
                string groupId;
                if (groupIds.TryGetValue(element.Id, out groupId)) element.GroupId = groupId;
            }
        }

        private static void NormalizeElementGroups(BoardPage page)
        {
            var counts = page.Elements.Where(item => !string.IsNullOrWhiteSpace(item.GroupId))
                .GroupBy(item => item.GroupId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
            foreach (BoardElement element in page.Elements)
            {
                if (string.IsNullOrWhiteSpace(element.GroupId)) continue;
                if (counts[element.GroupId] < 2) element.GroupId = null;
            }
        }

        private void AlignLeft_Click(object sender, RoutedEventArgs e)
        {
            ArrangeSelectedElements(BoardElementLayoutOperation.AlignLeft, "对象左对齐");
        }

        private void AlignCenterHorizontal_Click(object sender, RoutedEventArgs e)
        {
            ArrangeSelectedElements(BoardElementLayoutOperation.AlignCenterHorizontally, "对象水平居中");
        }

        private void AlignRight_Click(object sender, RoutedEventArgs e)
        {
            ArrangeSelectedElements(BoardElementLayoutOperation.AlignRight, "对象右对齐");
        }

        private void AlignTop_Click(object sender, RoutedEventArgs e)
        {
            ArrangeSelectedElements(BoardElementLayoutOperation.AlignTop, "对象顶端对齐");
        }

        private void AlignCenterVertical_Click(object sender, RoutedEventArgs e)
        {
            ArrangeSelectedElements(BoardElementLayoutOperation.AlignCenterVertically, "对象垂直居中");
        }

        private void AlignBottom_Click(object sender, RoutedEventArgs e)
        {
            ArrangeSelectedElements(BoardElementLayoutOperation.AlignBottom, "对象底端对齐");
        }

        private void DistributeHorizontal_Click(object sender, RoutedEventArgs e)
        {
            ArrangeSelectedElements(BoardElementLayoutOperation.DistributeHorizontally, "对象水平等距");
        }

        private void DistributeVertical_Click(object sender, RoutedEventArgs e)
        {
            ArrangeSelectedElements(BoardElementLayoutOperation.DistributeVertically, "对象垂直等距");
        }

        private void ArrangeSelectedElements(BoardElementLayoutOperation operation, string commandName)
        {
            List<BoardElement> selection = GetSelectedElements();
            int minimumCount = operation == BoardElementLayoutOperation.DistributeHorizontally ||
                operation == BoardElementLayoutOperation.DistributeVertically ? 3 : 2;
            if (_isTeachingMode || selection.Count < minimumCount || selection.Any(item => item.IsLocked)) return;

            CommitSelectedTextEdit();
            CommitSelectedElementGeometry();
            BoardPage page = ActivePage;
            var oldPositions = selection.ToDictionary(item => item.Id,
                item => new Point(item.Left, item.Top), StringComparer.Ordinal);
            var newPositions = BoardElementLayout.Calculate(selection, operation).ToDictionary(item => item.ElementId,
                item => new Point(item.Left, item.Top), StringComparer.Ordinal);
            bool changed = newPositions.Any(pair =>
            {
                Point oldPosition = oldPositions[pair.Key];
                return Math.Abs(pair.Value.X - oldPosition.X) >= 0.01 ||
                    Math.Abs(pair.Value.Y - oldPosition.Y) >= 0.01;
            });
            if (!changed) return;

            _history.Execute(new UndoableCommand(commandName,
                () => SetElementPositions(page, newPositions),
                () => SetElementPositions(page, oldPositions)));
            RenderAll();
        }

        private ContextMenu CreateElementContextMenu()
        {
            var menu = new ContextMenu();
            menu.Items.Add(CreateContextMenuItem("🌐 一键中英互译", "translate", TranslateSelectedElement_Click));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateContextMenuItem("复制", "copy", (sender, args) => CopySelectedElement()));
            menu.Items.Add(CreateContextMenuItem("粘贴", "paste", (sender, args) => PasteSelectionOrPicture()));
            menu.Items.Add(CreateContextMenuItem("组合对象", "group", (sender, args) => ToggleGrouping_Click(sender, args)));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateContextMenuItem("锁定对象", "lock", (sender, args) => ToggleElementLock_Click(sender, args)));
            menu.Items.Add(CreateContextMenuItem("上移一层", "forward", (sender, args) => MoveLayerForward_Click(sender, args)));
            menu.Items.Add(CreateContextMenuItem("置于顶层", "front", (sender, args) => MoveLayerToFront_Click(sender, args)));
            menu.Items.Add(CreateContextMenuItem("下移一层", "backward", (sender, args) => MoveLayerBackward_Click(sender, args)));
            menu.Items.Add(CreateContextMenuItem("置于底层", "bottom", (sender, args) => MoveLayerToBack_Click(sender, args)));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateContextMenuItem("删除对象", "delete", (sender, args) => DeleteSelectedElement()));
            menu.Opened += ElementContextMenu_Opened;
            return menu;
        }

        private static MenuItem CreateContextMenuItem(string label, string action, RoutedEventHandler handler)
        {
            var item = new MenuItem { Header = label, Tag = action };
            item.Click += handler;
            return item;
        }

        private void ElementContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            var menu = sender as ContextMenu;
            var visual = menu == null ? null : menu.PlacementTarget as FrameworkElement;
            BoardElement element = visual == null ? null : FindElement(visual.Tag as string);
            if (element == null) return;

            if (!_selectedElementIds.Contains(element.Id) || _selectedElementId != element.Id)
            {
                CommitSelectedTextEdit();
                CommitSelectedElementGeometry();
                if (!_selectedElementIds.Contains(element.Id))
                {
                    if (!string.IsNullOrWhiteSpace(element.GroupId))
                        SelectMany(ActivePage.Elements.Where(item => item.GroupId == element.GroupId), element.Id);
                    else
                        SelectOnly(element.Id);
                }
                else _selectedElementId = element.Id;
                UpdateSelectionPanel();
                UpdateElementSelectionVisuals();
            }

            int index = ActivePage.Elements.IndexOf(element);
            foreach (MenuItem item in menu.Items.OfType<MenuItem>())
            {
                string action = item.Tag as string;
                if (action == "translate")
                {
                    bool canTranslate = GetSelectedElements().Count == 1 && CanTranslateElement(element);
                    item.Visibility = canTranslate ? Visibility.Visible : Visibility.Collapsed;
                    item.IsEnabled = canTranslate;
                }
                else if (action == "paste") item.IsEnabled = !_isTeachingMode;
                else if (action == "group")
                {
                    IList<BoardElement> selection = GetSelectedElements();
                    item.IsEnabled = selection.Count > 1;
                    item.Header = IsCompleteGroup(ActivePage, selection) ? "取消组合" : "组合对象";
                }
                else if (action == "lock")
                {
                    item.Header = element.IsLocked ? "解锁对象" : "锁定对象";
                    item.IsEnabled = GetSelectedElements().Count == 1;
                }
                else if (action == "forward" || action == "front")
                    item.IsEnabled = GetSelectedElements().Count == 1 && index >= 0 && index < ActivePage.Elements.Count - 1;
                else if (action == "backward" || action == "bottom")
                    item.IsEnabled = GetSelectedElements().Count == 1 && index > 0;
            }
        }

        private void ToggleElementLock_Click(object sender, RoutedEventArgs e)
        {
            if (GetSelectedElements().Count != 1) return;
            CommitSelectedTextEdit();
            CommitSelectedElementGeometry();
            BoardElement element = FindElement(_selectedElementId);
            if (element == null) return;

            BoardPage page = ActivePage;
            string elementId = element.Id;
            bool oldValue = element.IsLocked;
            bool newValue = !oldValue;
            _history.Execute(new UndoableCommand(newValue ? "锁定对象" : "解锁对象",
                () => SetElementLocked(page, elementId, newValue),
                () => SetElementLocked(page, elementId, oldValue)));
            RenderAll();
        }

        private static void SetElementLocked(BoardPage page, string elementId, bool isLocked)
        {
            BoardElement element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element != null) element.IsLocked = isLocked;
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (HandleCellKey(e)) return;
            if (_movingMap != null && e.Key == Key.Escape) { EndNodeDrag(false); e.Handled = true; return; }
            if (_resizingTable != null && e.Key == Key.Escape) { EndDivider(false); e.Handled = true; return; }
            if (CaptureTool.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape) CaptureTool.Dismiss();
                if (e.Key != Key.Tab && e.Key != Key.Space && e.Key != Key.Enter) e.Handled = true;
                return;
            }
            if (HandleVideoKey(e)) return;
            if (QuickTranslateCard.Visibility == Visibility.Visible && e.Key == Key.Escape)
            {
                DismissQuickTranslateCard();
                e.Handled = true;
                return;
            }
            if (FocusTool.Visibility == Visibility.Visible && e.Key == Key.Escape)
            {
                FocusTool.Dismiss();
                e.Handled = true;
                return;
            }
            if (FocusTool.IsKeyboardFocusWithin && (e.Key == Key.Space || e.Key == Key.Left || e.Key == Key.Right)) return;
            if (Roster.Visibility == Visibility.Visible && e.Key == Key.Escape)
            {
                Roster.Visibility = Visibility.Collapsed;
                e.Handled = true;
                return;
            }
            if (LessonClock.Visibility == Visibility.Visible && e.Key == Key.Escape)
            {
                LessonClock.CloseTimer();
                e.Handled = true;
                return;
            }
            if ((LessonClock.IsKeyboardFocusWithin || Roster.IsKeyboardFocusWithin || Scratch.IsKeyboardFocusWithin) &&
                (e.Key == Key.Space || e.Key == Key.Left || e.Key == Key.Right || IsTextInputFocused())) return;
            if (Scratch.Visibility == Visibility.Visible && e.Key == Key.Escape)
            {
                Scratch.FoldBoard();
                e.Handled = true;
                return;
            }
            if (SolidSketchOverlay.Visibility == Visibility.Visible && e.Key == Key.Escape)
            {
                CloseSolidGeometrySketchMode();
                e.Handled = true;
                return;
            }
            if (SolidBoxRecognizeOverlay.Visibility == Visibility.Visible && e.Key == Key.Escape)
            {
                CloseSolidBoxRecognizeMode();
                e.Handled = true;
                return;
            }
            if (Scratch.IsKeyboardFocusWithin && Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.Z || e.Key == Key.Y))
            {
                if (e.Key == Key.Z && Scratch.Undo.IsEnabled) Scratch.Undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                e.Handled = true;
                return;
            }
            if (_previewingAnimation)
            {
                if (e.Key == Key.Escape || e.Key == Key.Space || e.Key == Key.Enter) EndAnimationPreview();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && _formatPainterActive)
            {
                CancelFormatPainter();
                e.Handled = true;
                return;
            }
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && e.Key == Key.S)
            {
                SaveDocument((Keyboard.Modifiers & ModifierKeys.Shift) != 0);
                e.Handled = true;
                return;
            }
            if (!_isTeachingMode && e.Key == Key.F5)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                {
                    _isPreviewMode = true;
                    EnterTeachingMode();
                }
                else
                {
                    EnterTeachingMode();
                }
                e.Handled = true;
                return;
            }
            if (_isTeachingMode)
            {
                bool forward = e.Key == Key.PageDown || e.Key == Key.Right || e.Key == Key.Space;
                bool backward = e.Key == Key.PageUp || e.Key == Key.Left;
                if (e.Key == Key.Escape || forward || backward)
                {
                    if (e.Key == Key.Escape) ExitTeachingMode();
                    else if (!e.IsRepeat) NavigateTeachingPage(forward ? 1 : -1);
                    e.Handled = true;
                    return;
                }
                if (_isPreviewMode) return;
                if (e.Key == Key.Delete && !IsTextInputFocused() && IsTeachingClone(SingleTarget))
                {
                    DeleteTeachingClone(SingleTarget);
                    e.Handled = true;
                    return;
                }
            }
            if (IsTextInputFocused()) return;
            if (BoardCanvas.IsKeyboardFocused && Keyboard.Modifiers == ModifierKeys.None && HandleMindKey(e.Key))
            {
                e.Handled = true;
                return;
            }

            if (!_isTeachingMode && e.Key == Key.F2)
            {
                BeginCanvasTextEdit(FindElement(_selectedElementId));
                e.Handled = true;
                return;
            }
            bool control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (!_isTeachingMode && control && e.Key == Key.A)
            {
                CommitSelectedTextEdit();
                List<BoardElement> elements = ActivePage.Elements;
                if (elements.Count > 0)
                    SelectMany(elements, elements.LastOrDefault()?.Id);
                else
                    SelectStrokes(ActivePage.Strokes, ActivePage.Strokes.LastOrDefault()?.Id);
                UpdateSelectionPanel();
                UpdateElementSelectionVisuals();
                e.Handled = true;
                return;
            }
            if (!_isTeachingMode && control && e.Key == Key.G)
            {
                ToggleGrouping_Click(null, null);
                e.Handled = true;
                return;
            }
            if (!_isTeachingMode && !control &&
                (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down) &&
                (GetSelectedElements().Count > 0 || GetSelectedStrokes().Count > 0))
            {
                double distance = shift ? 10 : 1;
                double deltaX = e.Key == Key.Left ? -distance : e.Key == Key.Right ? distance : 0;
                double deltaY = e.Key == Key.Up ? -distance : e.Key == Key.Down ? distance : 0;
                if (GetSelectedStrokes().Count > 0)
                    NudgeSelectedStrokes(deltaX, deltaY);
                else
                    NudgeSelectedElements(deltaX, deltaY);
                e.Handled = true;
                return;
            }
            if (!_isTeachingMode && control && e.Key == Key.C &&
                (GetSelectedElements().Count > 0 || GetSelectedStrokes().Count > 0))
            {
                CopySelectedElement();
                e.Handled = true;
                return;
            }
            else if (!_isTeachingMode && control && e.Key == Key.V)
            {
                PasteSelectionOrPicture();
                e.Handled = true;
                return;
            }
            if (control && e.Key == Key.Z)
            {
                if (shift) Redo_Click(sender, e);
                else Undo_Click(sender, e);
                e.Handled = true;
            }
            else if (control && e.Key == Key.Y)
            {
                Redo_Click(sender, e);
                e.Handled = true;
            }
            else if (!_isTeachingMode && e.Key == Key.Delete &&
                (GetSelectedElements().Count > 0 || GetSelectedStrokes().Count > 0))
            {
                DeleteSelectedElement();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape &&
                (!string.IsNullOrWhiteSpace(_selectedElementId) || _selectedStrokeIds.Count > 0))
            {
                SelectOnly(null);
                UpdateSelectionPanel();
                UpdateElementSelectionVisuals();
                e.Handled = true;
            }
        }

        private bool IsTextInputFocused()
        {
            return Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase ||
                (_canvasTextEditor != null && _canvasTextEditor.IsKeyboardFocusWithin) ||
                SelectedTextBox.IsKeyboardFocusWithin || PageTitleTextBox.IsKeyboardFocusWithin ||
                ElementXTextBox.IsKeyboardFocusWithin || ElementYTextBox.IsKeyboardFocusWithin ||
                ElementWidthTextBox.IsKeyboardFocusWithin || ElementHeightTextBox.IsKeyboardFocusWithin;
        }

        private void Undo_Click(object sender, RoutedEventArgs e)
        {
            if (_canvasTextEditor != null) { UndoCanvasText(); return; }
            EndCanvasTextEdit();
            CommitSelectedTextEdit();
            _history.Undo();
        }

        private void Redo_Click(object sender, RoutedEventArgs e)
        {
            if (_canvasTextEditor != null) { RedoCanvasText(); return; }
            EndCanvasTextEdit();
            CommitSelectedTextEdit();
            _history.Redo();
        }

        private void History_Changed(object sender, EventArgs e)
        {
            if (_resettingHistory) return;
            CancelResourceRequest();
            if (!_isTeachingMode)
            {
                CloseMediaPlayer();
                _editRevision++;
                _isDirty = true;
            }
            if (_suppressHistoryRender)
            {
                UpdateTextUndoButtons();
                UpdateHeader();
                UpdateTeachingToolbarState();
                return;
            }
            RenderAll();
        }

        private void CapacityRejected(string message)
        {
            // Show a persistent non-modal notice so pen input never opens a blocking dialog.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                RenderAll();
                if (_isTeachingMode) ResourceMessage(message);
                SaveStateText.Text = "此次编辑未应用：" + message;
                SaveStateText.ToolTip = message;
                BottomSaveStateText.Text = SaveStateText.Text;
                BottomSaveStateText.ToolTip = message;
                UpdateSaveIndicators();
            }));
        }

        private void BoardCanvas_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsAnnotatingVideo && _videoInk.IsMouseOver) return;
            if (_cellEditor != null && _cellEditor.IsMouseOver) return;
            EndCellEdit(true);
            if (_canvasTextEditor != null && _canvasTextEditor.IsMouseOver) return;
            EndCanvasTextEdit();
            if (IsInSelectionAdorner(e.OriginalSource as DependencyObject)) return;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();
            if (_inputGesture && _inputGestureFromStylus)
            {
                e.Handled = true;
                return;
            }
            if (_activeTool == BoardTool.Select)
            {
                if (_isTeachingMode)
                {
                    if (e.OriginalSource == BoardCanvas && _selectedElementIds.Count > 0)
                    {
                        SelectOnly(null);
                        UpdateSelectionPanel();
                        UpdateElementSelectionVisuals();
                    }
                    return;
                }
                if (e.OriginalSource != BoardCanvas) return;
                _marqueeSelectionStart = e.GetPosition(BoardCanvas);
                _marqueeSelectionMoved = false;
                _isMarqueeSelecting = true;
                BoardCanvas.CaptureMouse();
                e.Handled = true;
                return;
            }

            if (IsLineTool(_activeTool))
            {
                StartLineGesture(e.GetPosition(BoardCanvas), false);
                if (_inputGesture) BoardCanvas.CaptureMouse();
                e.Handled = true;
                return;
            }

            _currentInputPressure = 1;
            StartInputGesture(e.GetPosition(BoardCanvas), false);
            if (_inputGesture) BoardCanvas.CaptureMouse();
            e.Handled = true;
        }

        private void BoardCanvas_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_isMarqueeSelecting && e.LeftButton == MouseButtonState.Pressed)
            {
                UpdateMarqueeSelection(e.GetPosition(BoardCanvas));
                e.Handled = true;
                return;
            }
            if (!_inputGesture) return;
            if (_inputGestureFromStylus)
            {
                e.Handled = true;
                return;
            }
            if (IsLineTool(_activeTool) && e.LeftButton == MouseButtonState.Pressed)
                UpdateLineGesture(e.GetPosition(BoardCanvas));
            else if (e.LeftButton == MouseButtonState.Pressed)
                ProcessInputPoint(e.GetPosition(BoardCanvas));
        }

        private void BoardCanvas_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isMarqueeSelecting)
            {
                FinishMarqueeSelection(e.GetPosition(BoardCanvas));
                e.Handled = true;
                return;
            }
            if (!_inputGesture) return;
            if (!_inputGestureFromStylus)
            {
                if (_activeLineElement != null) FinishLineGesture();
                else FinishInputGesture();
            }
            e.Handled = true;
        }

        private void BoardCanvas_PreviewStylusDown(object sender, StylusDownEventArgs e)
        {
            if (IsAnnotatingVideo && _videoInk.IsStylusOver) return;
            TabletDeviceType deviceType = e.StylusDevice.TabletDevice.Type;
            if (ShouldIgnoreTouchForCanvasDrawing(deviceType, _activeTool))
            {
                e.Handled = true;
                return;
            }
            if (_activeTool == BoardTool.Select) return;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();
            if (IsLineTool(_activeTool))
            {
                StartLineGesture(e.GetPosition(BoardCanvas), true);
                _inputGestureDeviceType = deviceType;
                if (_inputGesture) BoardCanvas.CaptureStylus();
                e.Handled = true;
                return;
            }
            StylusPointCollection points = e.GetStylusPoints(BoardCanvas);
            _currentInputPressure = points.Count == 0 ? 1 : points[0].PressureFactor;
            StartInputGesture(e.GetPosition(BoardCanvas), true);
            _inputGestureDeviceType = deviceType;
            if (_inputGesture) BoardCanvas.CaptureStylus();
            e.Handled = true;
        }

        private static bool ShouldIgnoreTouchForCanvasDrawing(TabletDeviceType deviceType, BoardTool activeTool)
        {
            return deviceType == TabletDeviceType.Touch && activeTool != BoardTool.Select;
        }

        private static bool ShouldIgnoreTouchForActivePen(TabletDeviceType eventDeviceType,
            TabletDeviceType gestureDeviceType, bool gestureActive)
        {
            return gestureActive && gestureDeviceType == TabletDeviceType.Stylus && eventDeviceType == TabletDeviceType.Touch;
        }

        private static bool IsLineTool(BoardTool tool) => tool == BoardTool.Line || tool == BoardTool.Arrow;

        private void StartLineGesture(Point point, bool fromStylus)
        {
            Point lineStart = ClampToCanvas(point);
            _lineGestureSnapRuler = null;
            _lineGestureSnapEdge = -1;
            if (TrySnapToRuler(lineStart, 18, out RulerOverlayControl lineRuler, out int lineEdge, out Point snappedStart))
            {
                _lineGestureSnapRuler = lineRuler;
                _lineGestureSnapEdge = lineEdge;
                lineStart = snappedStart;
            }
            _lineGestureStartPoint = lineStart;
            _gesturePage = ActivePage;
            _inputGesture = true;
            _inputGestureFromStylus = fromStylus;
            _inputGestureDeviceType = fromStylus ? TabletDeviceType.Stylus : TabletDeviceType.Touch;
            _activeLineElement = BoardElement.CreateShape(
                _activeTool == BoardTool.Arrow ? BoardElementType.Arrow : BoardElementType.Line,
                _lineGestureStartPoint.X, _lineGestureStartPoint.Y);
            _activeLineElement.Width = 1;
            _activeLineElement.Height = 1;
            _activeLineElement.FillColor = _activePenColor;
            _activeLineElement.StrokeThickness = Math.Max(1, _activeLineThickness);
            UpdateLineGesture(_lineGestureStartPoint);
            _activeLineVisual = new Border
            {
                Width = _activeLineElement.Width,
                Height = _activeLineElement.Height,
                Background = Brushes.Transparent,
                Child = CreateLineDrawing(_activeLineElement, 1)
            };
            _activeLineVisual.Tag = _activeLineElement.Id;
            Canvas.SetLeft(_activeLineVisual, _activeLineElement.Left);
            Canvas.SetTop(_activeLineVisual, _activeLineElement.Top);
            Panel.SetZIndex(_activeLineVisual, int.MaxValue);
            BoardCanvas.Children.Add(_activeLineVisual);
        }

        private void UpdateLineGesture(Point point)
        {
            if (_activeLineElement == null) return;
            Point end = ClampToCanvas(point);
            end = SnapToGestureRuler(end, _lineGestureSnapRuler, _lineGestureSnapEdge);
            double left = Math.Min(_lineGestureStartPoint.X, end.X);
            double top = Math.Min(_lineGestureStartPoint.Y, end.Y);
            double width = Math.Max(1, Math.Abs(end.X - _lineGestureStartPoint.X));
            double height = Math.Max(1, Math.Abs(end.Y - _lineGestureStartPoint.Y));
            _activeLineElement.Left = left;
            _activeLineElement.Top = top;
            _activeLineElement.Width = width;
            _activeLineElement.Height = height;
            _activeLineElement.LineStartX = Math.Abs(end.X - _lineGestureStartPoint.X) < 0.001
                ? 0.5 : (_lineGestureStartPoint.X - left) / width;
            _activeLineElement.LineStartY = Math.Abs(end.Y - _lineGestureStartPoint.Y) < 0.001
                ? 0.5 : (_lineGestureStartPoint.Y - top) / height;
            _activeLineElement.LineEndX = Math.Abs(end.X - _lineGestureStartPoint.X) < 0.001
                ? 0.5 : (end.X - left) / width;
            _activeLineElement.LineEndY = Math.Abs(end.Y - _lineGestureStartPoint.Y) < 0.001
                ? 0.5 : (end.Y - top) / height;

            if (_activeLineVisual == null) return;
            UpdateElementVisualSize(_activeLineElement, _activeLineVisual);
            Canvas.SetLeft(_activeLineVisual, left);
            Canvas.SetTop(_activeLineVisual, top);
        }

        private void FinishLineGesture()
        {
            if (!_inputGesture || _activeLineElement == null) return;
            BoardPage page = _gesturePage;
            BoardElement line = _activeLineElement;
            double startX = line.Left + line.Width * line.LineStartX;
            double startY = line.Top + line.Height * line.LineStartY;
            double endX = line.Left + line.Width * line.LineEndX;
            double endY = line.Top + line.Height * line.LineEndY;
            bool hasLength = Math.Abs(endX - startX) + Math.Abs(endY - startY) >= 2;

            _inputGesture = false;
            _inputGestureFromStylus = false;
            _gesturePage = null;
            _activeLineElement = null;
            _lineGestureSnapRuler = null;
            _lineGestureSnapEdge = -1;
            if (_activeLineVisual != null) BoardCanvas.Children.Remove(_activeLineVisual);
            _activeLineVisual = null;
            if (BoardCanvas.IsMouseCaptured) BoardCanvas.ReleaseMouseCapture();
            if (BoardCanvas.IsStylusCaptured) BoardCanvas.ReleaseStylusCapture();
            if (!hasLength) return;

            _history.Execute(new UndoableCommand(line.Type == BoardElementType.Arrow ? "绘制箭头" : "绘制直线",
                () => page.Elements.Add(line),
                () => page.Elements.RemoveAll(element => element.Id == line.Id)));
            SelectOnly(line.Id);
            RenderAll();
        }

        private void BoardCanvas_PreviewStylusMove(object sender, StylusEventArgs e)
        {
            if (ShouldIgnoreTouchForActivePen(e.StylusDevice.TabletDevice.Type, _inputGestureDeviceType, _inputGesture))
            {
                e.Handled = true;
                return;
            }
            if (!_inputGesture || !_inputGestureFromStylus) return;
            if (_activeLineElement != null)
            {
                UpdateLineGesture(e.GetPosition(BoardCanvas));
                e.Handled = true;
                return;
            }
            StylusPointCollection points = e.GetStylusPoints(BoardCanvas);
            if (points.Count == 0)
                ProcessInputPoint(e.GetPosition(BoardCanvas));
            else
                foreach (StylusPoint point in points)
                {
                    _currentInputPressure = point.PressureFactor;
                    ProcessInputPoint(new Point(point.X, point.Y));
                }
            e.Handled = true;
        }

        private void BoardCanvas_PreviewStylusUp(object sender, StylusEventArgs e)
        {
            if (ShouldIgnoreTouchForActivePen(e.StylusDevice.TabletDevice.Type, _inputGestureDeviceType, _inputGesture))
            {
                e.Handled = true;
                return;
            }
            if (!_inputGesture || !_inputGestureFromStylus) return;
            if (_activeLineElement != null) FinishLineGesture();
            else FinishInputGesture();
            e.Handled = true;
        }

        private void BoardCanvas_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_inputGesture && !_inputGestureFromStylus)
                FinishInputGesture();
        }

        private void BoardCanvas_LostStylusCapture(object sender, StylusEventArgs e)
        {
            if (_inputGesture && _inputGestureFromStylus)
                FinishInputGesture();
        }

        private void StartInputGesture(Point point, bool fromStylus)
        {
            if (_inputGesture) FinishInputGesture();
            if (_activeTool == BoardTool.Pen || _activeTool == BoardTool.Highlighter)
            {
                long remainingBytes = DocumentCapacity.MaximumPageBytes - DocumentCapacity.EstimatePageBytes(ActivePage) - 512;
                long remainingPoints = DocumentCapacity.MaximumPointsPerPage - ActivePage.Strokes.Sum(stroke => (long)stroke.Points.Count);
                _strokePointBudget = (int)Math.Max(0, Math.Min(DocumentCapacity.MaximumPointsPerStroke,
                    Math.Min(remainingPoints, remainingBytes / 64)));
                if (_strokePointBudget == 0 || ActivePage.Strokes.Count >= DocumentCapacity.MaximumStrokesPerPage)
                {
                    CapacityRejected("本页笔迹已达到容量上限，请在新页面继续书写。");
                    return;
                }
                _strokeCapacityNotified = false;
            }
            _gesturePage = ActivePage;
            _inputGesture = true;
            _inputGestureFromStylus = fromStylus;
            _inputGestureDeviceType = fromStylus ? TabletDeviceType.Stylus : TabletDeviceType.Touch;
            _lastInputPoint = ClampToCanvas(point);
            _strokeGestureSnapRuler = null;
            _strokeGestureSnapEdge = -1;
            if ((_activeTool == BoardTool.Pen || _activeTool == BoardTool.Highlighter) &&
                TrySnapToRuler(_lastInputPoint, 18, out RulerOverlayControl strokeRuler, out int strokeEdge, out Point snappedPoint))
            {
                _strokeGestureSnapRuler = strokeRuler;
                _strokeGestureSnapEdge = strokeEdge;
                _lastInputPoint = snappedPoint;
            }

            if (_activeTool == BoardTool.Pen || _activeTool == BoardTool.Highlighter)
            {
                bool isHighlighter = _activeTool == BoardTool.Highlighter;
                _activeStroke = BoardStroke.Create(
                    isHighlighter ? HighlighterColor : _activePenColor,
                    isHighlighter ? HighlighterThickness : _activePenThickness);
                _activeStroke.PressureSensitive = fromStylus && !isHighlighter;
                AddStrokePoint(_lastInputPoint);
                _activeStrokeVisual = CreateActiveStrokeVisual(_activeStroke);
                Panel.SetZIndex(_activeStrokeVisual, int.MaxValue);
                BoardCanvas.Children.Add(_activeStrokeVisual);
            }
            else if (_activeTool == BoardTool.PartialEraser)
            {
                _beforePartialErase = null;
                _gestureMaskBefore = new Dictionary<string, Geometry>();
                EraseAlongSegment(_lastInputPoint, _lastInputPoint);
            }
            else if (_activeTool == BoardTool.Eraser)
            {
                _gestureMaskBefore = new Dictionary<string, Geometry>();
                _erasedStrokes = new List<ErasedStrokeRecord>();
                _gestureStrokeIndices = _gesturePage.Strokes
                    .Select((stroke, index) => new { stroke.Id, index })
                    .ToDictionary(item => item.Id, item => item.index, StringComparer.Ordinal);
                EraseAlongSegment(_lastInputPoint, _lastInputPoint);
            }
        }

        private void ProcessInputPoint(Point point)
        {
            if (!_inputGesture) return;
            Point current = ClampToCanvas(point);
            if (_activeTool == BoardTool.Pen || _activeTool == BoardTool.Highlighter)
            {
                current = SnapToGestureRuler(current, _strokeGestureSnapRuler, _strokeGestureSnapEdge);
                AddStrokePoint(current);
            }
            else if (_activeTool == BoardTool.Eraser || _activeTool == BoardTool.PartialEraser)
            {
                EraseAlongSegment(_lastInputPoint, current);
            }
            _lastInputPoint = current;
        }

        private void AddStrokePoint(Point point)
        {
            if (_activeStroke.Points.Count >= _strokePointBudget)
            {
                if (!_strokeCapacityNotified)
                {
                    _strokeCapacityNotified = true;
                    SaveStateText.Text = "本笔迹已达容量上限，请抬笔后在新页面继续书写。";
                    BottomSaveStateText.Text = SaveStateText.Text;
                }
                return;
            }
            double pressure = !_activeStroke.PressureSensitive || double.IsNaN(_currentInputPressure) ||
                double.IsInfinity(_currentInputPressure)
                ? 1 : Math.Max(0, Math.Min(1, _currentInputPressure));
            if (_activeStroke.Points.Count > 0)
            {
                BoardStrokePoint previous = _activeStroke.Points[_activeStroke.Points.Count - 1];
                double dx = point.X - previous.X;
                double dy = point.Y - previous.Y;
                if (dx * dx + dy * dy < 0.25 &&
                    Math.Abs(pressure - previous.Pressure) < 0.02) return;
            }

            _activeStroke.Points.Add(new BoardStrokePoint
            {
                X = point.X,
                Y = point.Y,
                Pressure = pressure
            });
            if (_activeStrokeVisual != null)
            {
                _activeStrokeVisual.Points.Add(point);
                if (_activeStroke.PressureSensitive)
                    _activeStrokeVisual.StrokeThickness = _activeStroke.Thickness *
                        StrokeGeometryBuilder.GetPressureWidthFactor(pressure);
            }
        }

        private void EraseAlongSegment(Point start, Point end)
        {
            const double eraserRadius = 12;
            double radius = eraserRadius + 0.5;
            EraseTextMasks(start, end, radius);
            for (int i = _gesturePage.Strokes.Count - 1; i >= 0; i--)
            {
                BoardStroke stroke = _gesturePage.Strokes[i];
                if (_teachingSession != null && _teachingSession.PreparedStrokeIds.Contains(stroke.Id)) continue;
                double strokeThickness = stroke.Thickness;
                if (stroke.PressureSensitive)
                    strokeThickness *= StrokeGeometryBuilder.GetPressureWidthFactor(
                        stroke.Points.Max(point => point.Pressure));
                if (!StrokeTouchesEraser(stroke, start, end, radius + strokeThickness / 2)) continue;

                if (_activeTool == BoardTool.PartialEraser)
                {
                    ErasePortion(i, stroke, start, end, radius + strokeThickness / 2);
                    continue;
                }
                int originalIndex = _gestureStrokeIndices[stroke.Id];
                _erasedStrokes.Add(new ErasedStrokeRecord(stroke, originalIndex));
                _gesturePage.Strokes.RemoveAt(i);
                ShapePath visual;
                if (_strokeVisuals.TryGetValue(stroke.Id, out visual))
                {
                    BoardCanvas.Children.Remove(visual);
                    _strokeVisuals.Remove(stroke.Id);
                }
            }
        }

        private void FinishInputGesture()
        {
            if (!_inputGesture) return;
            if (_activeLineElement != null)
            {
                FinishLineGesture();
                return;
            }
            BoardPage page = _gesturePage;
            BoardStroke stroke = _activeStroke;
            List<ErasedStrokeRecord> erased = _erasedStrokes;
            Dictionary<string, Geometry> masksBefore = _gestureMaskBefore;
            Dictionary<string, Geometry> masksAfter = masksBefore?.Keys.ToDictionary(id => id, id => _textMaskReveals[id]);
            int maskSession = _textMaskSession;

            _inputGesture = false;
            _inputGestureFromStylus = false;
            _gesturePage = null;
            _activeStroke = null;
            _activeStrokeVisual = null;
            _strokeGestureSnapRuler = null;
            _strokeGestureSnapEdge = -1;
            _erasedStrokes = null;
            _gestureStrokeIndices = null;
            _gestureMaskBefore = null;
            _currentInputPressure = 1;

            if (BoardCanvas.IsMouseCaptured) BoardCanvas.ReleaseMouseCapture();
            if (BoardCanvas.IsStylusCaptured) BoardCanvas.ReleaseStylusCapture();

            if (stroke != null && stroke.Points.Count > 0)
            {
                string commandName = _activeTool == BoardTool.Highlighter ? "荧光笔标注" : "书写笔迹";
                _history.Execute(new UndoableCommand(commandName,
                    () => page.Strokes.Add(stroke),
                    () => page.Strokes.RemoveAll(item => item.Id == stroke.Id)));
            }
            else if (_beforePartialErase != null)
            {
                var before = _beforePartialErase;
                _beforePartialErase = null;
                var after = page.Strokes.ToArray();
                _history.RecordApplied(new UndoableCommand("局部擦除",
                    () => { RestoreTextMasks(masksAfter, maskSession); page.Strokes.Clear(); page.Strokes.AddRange(after); },
                    () => { RestoreTextMasks(masksBefore, maskSession); page.Strokes.Clear(); page.Strokes.AddRange(before); }));
            }
            else if (erased?.Count > 0 || masksBefore?.Count > 0)
            {
                if (erased == null) erased = new List<ErasedStrokeRecord>();
                _history.RecordApplied(new UndoableCommand("橡皮擦除",
                    () =>
                    {
                        RestoreTextMasks(masksAfter, maskSession);
                        foreach (ErasedStrokeRecord item in erased)
                            page.Strokes.RemoveAll(strokeItem => strokeItem.Id == item.Stroke.Id);
                    },
                    () =>
                    {
                        RestoreTextMasks(masksBefore, maskSession);
                        foreach (ErasedStrokeRecord item in erased.OrderBy(item => item.Index))
                            page.Strokes.Insert(Math.Min(item.Index, page.Strokes.Count), item.Stroke);
                    }));
            }
        }

        private Point ClampToCanvas(Point point)
        {
            return new Point(
                Math.Max(0, Math.Min(BoardCanvas.Width, point.X)),
                Math.Max(0, Math.Min(BoardCanvas.Height, point.Y)));
        }

        private static bool StrokeTouchesEraser(BoardStroke stroke, Point eraserStart, Point eraserEnd, double radius)
        {
            double radiusSquared = radius * radius;
            if (stroke.Points.Count == 1)
            {
                BoardStrokePoint point = stroke.Points[0];
                return DistanceToSegmentSquared(new Point(point.X, point.Y), eraserStart, eraserEnd) <= radiusSquared;
            }

            for (int i = 1; i < stroke.Points.Count; i++)
            {
                BoardStrokePoint first = stroke.Points[i - 1];
                BoardStrokePoint second = stroke.Points[i];
                if (DistanceBetweenSegmentsSquared(new Point(first.X, first.Y), new Point(second.X, second.Y),
                    eraserStart, eraserEnd) <= radiusSquared)
                    return true;
            }
            return false;
        }

        private static double DistanceBetweenSegmentsSquared(Point a, Point b, Point c, Point d)
        {
            if (SegmentsIntersect(a, b, c, d)) return 0;
            return Math.Min(
                Math.Min(DistanceToSegmentSquared(a, c, d), DistanceToSegmentSquared(b, c, d)),
                Math.Min(DistanceToSegmentSquared(c, a, b), DistanceToSegmentSquared(d, a, b)));
        }

        private static double DistanceToSegmentSquared(Point point, Point start, Point end)
        {
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double lengthSquared = dx * dx + dy * dy;
            if (lengthSquared < 0.000001)
            {
                dx = point.X - start.X;
                dy = point.Y - start.Y;
                return dx * dx + dy * dy;
            }

            double position = ((point.X - start.X) * dx + (point.Y - start.Y) * dy) / lengthSquared;
            position = Math.Max(0, Math.Min(1, position));
            double nearestX = start.X + position * dx;
            double nearestY = start.Y + position * dy;
            dx = point.X - nearestX;
            dy = point.Y - nearestY;
            return dx * dx + dy * dy;
        }

        private static bool SegmentsIntersect(Point a, Point b, Point c, Point d)
        {
            double first = Orientation(a, b, c);
            double second = Orientation(a, b, d);
            double third = Orientation(c, d, a);
            double fourth = Orientation(c, d, b);
            if (((first > 0 && second < 0) || (first < 0 && second > 0)) &&
                ((third > 0 && fourth < 0) || (third < 0 && fourth > 0))) return true;
            return (Math.Abs(first) < 0.000001 && IsBetween(a, b, c)) ||
                   (Math.Abs(second) < 0.000001 && IsBetween(a, b, d)) ||
                   (Math.Abs(third) < 0.000001 && IsBetween(c, d, a)) ||
                   (Math.Abs(fourth) < 0.000001 && IsBetween(c, d, b));
        }

        private static double Orientation(Point a, Point b, Point c)
        {
            return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }

        private static bool IsBetween(Point start, Point end, Point point)
        {
            return point.X >= Math.Min(start.X, end.X) - 0.000001 &&
                   point.X <= Math.Max(start.X, end.X) + 0.000001 &&
                   point.Y >= Math.Min(start.Y, end.Y) - 0.000001 &&
                   point.Y <= Math.Max(start.Y, end.Y) + 0.000001;
        }

        private static ShapePath CreateStrokeVisual(BoardStroke stroke, double coordinateScale = 1)
        {
            return new ShapePath
            {
                Data = StrokeGeometryBuilder.Create(stroke, coordinateScale),
                Fill = ToBrush(stroke.Color, Brushes.Black),
                IsHitTestVisible = true,
                Tag = stroke.Id
            };
        }

        private static Polyline CreateActiveStrokeVisual(BoardStroke stroke)
        {
            return new Polyline
            {
                Stroke = ToBrush(stroke.Color, Brushes.Black),
                StrokeThickness = stroke.Thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeDashCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                IsHitTestVisible = false,
                Tag = stroke.Id
            };
        }

        private void ResetHistory()
        {
            _pageButtons.Clear();
            _pagePreviewKeys.Clear();
            _thumbnailTextVisuals.Clear();
            _resettingHistory = true;
            _history.Clear();
            _resettingHistory = false;
        }

        private void BoardCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource == BoardCanvas)
            {
                SelectOnly(null);
                UpdateSelectionPanel();
                UpdateElementSelectionVisuals();
            }
        }

        private void UpdateMarqueeSelection(Point current)
        {
            if (Math.Abs(current.X - _marqueeSelectionStart.X) < 3 &&
                Math.Abs(current.Y - _marqueeSelectionStart.Y) < 3) return;

            _marqueeSelectionMoved = true;
            Rect bounds = CreateMarqueeBounds(_marqueeSelectionStart, current);
            if (_marqueeSelectionVisual == null)
            {
                _marqueeSelectionVisual = new Border
                {
                    BorderBrush = (Brush)FindResource("AccentBrush"),
                    BorderThickness = new Thickness(1),
                    Background = new SolidColorBrush(Color.FromArgb(32, 49, 130, 206)),
                    IsHitTestVisible = false
                };
                Panel.SetZIndex(_marqueeSelectionVisual, int.MaxValue);
                BoardCanvas.Children.Add(_marqueeSelectionVisual);
            }

            _marqueeSelectionVisual.Width = Math.Max(1, bounds.Width);
            _marqueeSelectionVisual.Height = Math.Max(1, bounds.Height);
            Canvas.SetLeft(_marqueeSelectionVisual, bounds.Left);
            Canvas.SetTop(_marqueeSelectionVisual, bounds.Top);
        }

        private void FinishMarqueeSelection(Point current)
        {
            UpdateMarqueeSelection(current);
            bool moved = _marqueeSelectionMoved;
            Rect bounds = CreateMarqueeBounds(_marqueeSelectionStart, current);
            _isMarqueeSelecting = false;
            _marqueeSelectionMoved = false;
            if (BoardCanvas.IsMouseCaptured) BoardCanvas.ReleaseMouseCapture();
            if (_marqueeSelectionVisual != null)
            {
                BoardCanvas.Children.Remove(_marqueeSelectionVisual);
                _marqueeSelectionVisual = null;
            }

            if (moved) SelectMarqueeContents(bounds);
            else SelectOnly(null);
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
        }

        private void SelectMarqueeContents(Rect bounds)
        {
            List<BoardElement> elements = ActivePage.Elements
                .Where(element => bounds.IntersectsWith(GetElementMarqueeBounds(element))).ToList();
            if (elements.Count > 0)
            {
                SelectMany(elements, elements.Last().Id);
                return;
            }

            List<BoardStroke> strokes = ActivePage.Strokes
                .Where(stroke => bounds.IntersectsWith(GetStrokeBounds(new[] { stroke }))).ToList();
            if (strokes.Count > 0)
                SelectStrokes(strokes, strokes.Last().Id);
            else
                SelectOnly(null);
        }

        private static Rect CreateMarqueeBounds(Point start, Point end)
        {
            return new Rect(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y),
                Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));
        }

        private static Rect GetElementMarqueeBounds(BoardElement element)
        {
            var bounds = new Rect(element.Left, element.Top, element.Width, element.Height);
            return Math.Abs(element.Rotation) < 0.01
                ? bounds
                : new RotateTransform(element.Rotation,
                    element.Left + element.Width * element.PivotX, element.Top + element.Height * element.PivotY).TransformBounds(bounds);
        }

        private void Stroke_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var visual = sender as ShapePath;
            if (visual == null || _isTeachingMode || _activeTool != BoardTool.Select) return;
            BoardStroke stroke = ActivePage.Strokes.FirstOrDefault(item => item.Id == visual.Tag as string);
            if (stroke == null) return;

            bool control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (control)
            {
                List<BoardStroke> selection = GetSelectedStrokes();
                if (_selectedStrokeIds.Contains(stroke.Id))
                {
                    selection.RemoveAll(item => item.Id == stroke.Id);
                    SelectStrokes(selection, _selectedStrokeId == stroke.Id ? null : _selectedStrokeId);
                }
                else
                {
                    selection.Add(stroke);
                    SelectStrokes(selection, stroke.Id);
                }
                UpdateSelectionPanel();
                UpdateElementSelectionVisuals();
                e.Handled = true;
                return;
            }

            if (!_selectedStrokeIds.Contains(stroke.Id))
                SelectStrokes(new[] { stroke }, stroke.Id);
            else
                _selectedStrokeId = stroke.Id;
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();

            _draggingStrokeVisual = visual;
            _strokeDragPage = ActivePage;
            _strokeDragStartPointer = e.GetPosition(BoardCanvas);
            _dragStartStrokePoints.Clear();
            _draggingStrokeVisuals.Clear();
            foreach (BoardStroke selected in GetSelectedStrokes())
            {
                ShapePath selectedVisual;
                if (!_strokeVisuals.TryGetValue(selected.Id, out selectedVisual)) continue;
                _dragStartStrokePoints.Add(selected.Id, CloneStrokePoints(selected.Points));
                _draggingStrokeVisuals.Add(selected.Id, selectedVisual);
            }
            if (_draggingStrokeVisuals.Count == 0)
            {
                _draggingStrokeVisual = null;
                _strokeDragPage = null;
                e.Handled = true;
                return;
            }

            visual.CaptureMouse();
            e.Handled = true;
        }

        private void Stroke_MouseMove(object sender, MouseEventArgs e)
        {
            if (_draggingStrokeVisual == null || e.LeftButton != MouseButtonState.Pressed) return;
            Point delta = GetStrokeDragOffset(e.GetPosition(BoardCanvas));
            foreach (ShapePath visual in _draggingStrokeVisuals.Values)
                visual.RenderTransform = new TranslateTransform(delta.X, delta.Y);
            if (_selectionAdorner != null)
            {
                Canvas.SetLeft(_selectionAdorner, _strokeSelectionBounds.Left + delta.X);
                Canvas.SetTop(_selectionAdorner, _strokeSelectionBounds.Top + delta.Y);
            }
        }

        private void Stroke_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_draggingStrokeVisual == null) return;
            Point delta = GetStrokeDragOffset(e.GetPosition(BoardCanvas));
            ShapePath capturedVisual = _draggingStrokeVisual;
            BoardPage page = _strokeDragPage;
            var oldPoints = _dragStartStrokePoints.ToDictionary(pair => pair.Key,
                pair => CloneStrokePoints(pair.Value), StringComparer.Ordinal);
            var newPoints = oldPoints.ToDictionary(pair => pair.Key,
                pair => OffsetStrokePoints(pair.Value, delta.X, delta.Y), StringComparer.Ordinal);
            bool changed = Math.Abs(delta.X) >= 0.5 || Math.Abs(delta.Y) >= 0.5;

            _draggingStrokeVisual = null;
            _strokeDragPage = null;
            foreach (ShapePath visual in _draggingStrokeVisuals.Values)
                visual.RenderTransform = Transform.Identity;
            _dragStartStrokePoints.Clear();
            _draggingStrokeVisuals.Clear();
            capturedVisual.ReleaseMouseCapture();
            if (changed)
            {
                _history.Execute(new UndoableCommand(newPoints.Count == 1 ? "移动笔迹" : "移动多条笔迹",
                    () => SetStrokePoints(page, newPoints),
                    () => SetStrokePoints(page, oldPoints)));
            }
            else
            {
                UpdateElementSelectionVisuals();
            }
            e.Handled = true;
        }

        private void Stroke_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_draggingStrokeVisual == null) return;
            foreach (ShapePath visual in _draggingStrokeVisuals.Values)
                visual.RenderTransform = Transform.Identity;
            _draggingStrokeVisual = null;
            _strokeDragPage = null;
            _dragStartStrokePoints.Clear();
            _draggingStrokeVisuals.Clear();
            UpdateElementSelectionVisuals();
        }

        private Point GetStrokeDragOffset(Point pointer)
        {
            double deltaX = pointer.X - _strokeDragStartPointer.X;
            double deltaY = pointer.Y - _strokeDragStartPointer.Y;
            Rect bounds = Rect.Empty;
            foreach (ShapePath visual in _draggingStrokeVisuals.Values)
                bounds.Union(visual.Data.Bounds);
            if (!bounds.IsEmpty)
            {
                deltaX = Clamp(deltaX, -bounds.Left, BoardCanvas.Width - bounds.Right);
                deltaY = Clamp(deltaY, -bounds.Top, BoardCanvas.Height - bounds.Bottom);
            }
            return new Point(deltaX, deltaY);
        }

        private void NudgeSelectedStrokes(double deltaX, double deltaY)
        {
            List<BoardStroke> strokes = GetSelectedStrokes();
            if (strokes.Count == 0) return;
            Rect bounds = GetStrokeBounds(strokes);
            deltaX = Clamp(deltaX, -bounds.Left, _document.CanvasWidth - bounds.Right);
            deltaY = Clamp(deltaY, -bounds.Top, _document.CanvasHeight - bounds.Bottom);
            if (Math.Abs(deltaX) < 0.001 && Math.Abs(deltaY) < 0.001) return;

            var oldPoints = strokes.ToDictionary(stroke => stroke.Id,
                stroke => CloneStrokePoints(stroke.Points), StringComparer.Ordinal);
            var newPoints = oldPoints.ToDictionary(pair => pair.Key,
                pair => OffsetStrokePoints(pair.Value, deltaX, deltaY), StringComparer.Ordinal);
            BoardPage page = ActivePage;
            _history.Execute(new UndoableCommand(strokes.Count == 1 ? "微移笔迹" : "微移多条笔迹",
                () => SetStrokePoints(page, newPoints),
                () => SetStrokePoints(page, oldPoints)));
        }

        private static void SetStrokePoints(BoardPage page,
            IDictionary<string, List<BoardStrokePoint>> pointSets)
        {
            foreach (var pair in pointSets)
            {
                BoardStroke stroke = page.Strokes.FirstOrDefault(item => item.Id == pair.Key);
                if (stroke != null) stroke.Points = CloneStrokePoints(pair.Value);
            }
        }

        private static List<BoardStrokePoint> OffsetStrokePoints(IEnumerable<BoardStrokePoint> points,
            double deltaX, double deltaY)
        {
            return points.Select(point => new BoardStrokePoint
            {
                X = point.X + deltaX,
                Y = point.Y + deltaY,
                Pressure = point.Pressure
            }).ToList();
        }

        private static List<BoardStrokePoint> CloneStrokePoints(IEnumerable<BoardStrokePoint> points)
        {
            return (points ?? Enumerable.Empty<BoardStrokePoint>()).Select(point => new BoardStrokePoint
            {
                X = point.X,
                Y = point.Y,
                Pressure = point.Pressure
            }).ToList();
        }

        private static BoardStroke CloneStroke(BoardStroke source, string id)
        {
            return new BoardStroke
            {
                Id = id,
                Color = source.Color,
                Thickness = source.Thickness,
                PressureSensitive = source.PressureSensitive,
                Points = CloneStrokePoints(source.Points)
            };
        }

        private static Rect GetStrokeBounds(IEnumerable<BoardStroke> strokes)
        {
            Rect bounds = Rect.Empty;
            foreach (BoardStroke stroke in strokes ?? Enumerable.Empty<BoardStroke>())
            {
                if (stroke?.Points == null || stroke.Points.Count == 0) continue;
                Rect strokeBounds = StrokeGeometryBuilder.Create(stroke).Bounds;
                bounds.Union(strokeBounds);
            }
            return bounds.IsEmpty ? new Rect(0, 0, 0, 0) : bounds;
        }

        private void BoardCanvas_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (_isTeachingMode || _activeTool != BoardTool.Select || _document == null)
            {
                e.Handled = true;
                return;
            }

            ContextMenu menu = BoardCanvas.ContextMenu;
            if (menu == null) return;

            BoardStroke contextStroke = FindStrokeFromSource(e.OriginalSource as DependencyObject);
            if (contextStroke != null && !_selectedStrokeIds.Contains(contextStroke.Id))
            {
                SelectStrokes(new[] { contextStroke }, contextStroke.Id);
                UpdateSelectionPanel();
                UpdateElementSelectionVisuals();
            }

            menu.Items.Clear();
            List<BoardElement> selection = GetSelectedElements();
            List<BoardStroke> strokeSelection = GetSelectedStrokes();
            BoardElement selectedElement = selection.Count == 1 ? selection[0] : null;
            int selectedIndex = selectedElement == null ? -1 : ActivePage.Elements.IndexOf(selectedElement);

            if (selection.Count > 0 || strokeSelection.Count > 0)
            {
                menu.Items.Add(CreateContextMenuItem(strokeSelection.Count > 0 ? "复制笔迹" : "复制对象", "copy",
                    (clickSender, args) => CopySelectedElement()));
                menu.Items.Add(CreateContextMenuItem(strokeSelection.Count > 0 ? "删除笔迹" : "删除对象", "delete",
                    (clickSender, args) => DeleteSelectedElement()));
            }
            if (selection.Count > 0)
            {
                menu.Items.Add(CreateContextMenuItem("组合对象", "group",
                    (clickSender, args) => ToggleGrouping_Click(clickSender, args)));
                menu.Items.Add(CreateContextMenuItem(selectedElement != null && selectedElement.IsLocked
                        ? "解锁对象" : "锁定对象", "lock",
                    (clickSender, args) => ToggleElementLock_Click(clickSender, args)));
                menu.Items.Add(CreateContextMenuItem("置于顶层", "front",
                    (clickSender, args) => MoveLayerToFront_Click(clickSender, args)));
                menu.Items.Add(CreateContextMenuItem("置于底层", "bottom",
                    (clickSender, args) => MoveLayerToBack_Click(clickSender, args)));
                menu.Items.Add(new Separator());
            }

            menu.Items.Add(CreateContextMenuItem("粘贴对象或图片", "paste",
                (clickSender, args) => PasteSelectionOrPicture()));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateContextMenuItem("插入文字", "insert-text",
                (clickSender, args) => AddText_Click(clickSender, args)));
            menu.Items.Add(CreateContextMenuItem("插入矩形", "insert-rectangle",
                (clickSender, args) => AddRectangle_Click(clickSender, args)));
            menu.Items.Add(CreateContextMenuItem("插入椭圆", "insert-ellipse",
                (clickSender, args) => AddEllipse_Click(clickSender, args)));
            menu.Items.Add(CreateContextMenuItem("插入直线", "insert-line",
                (clickSender, args) => AddLine_Click(clickSender, args)));
            menu.Items.Add(CreateContextMenuItem("插入箭头", "insert-arrow",
                (clickSender, args) => AddArrow_Click(clickSender, args)));
            menu.Items.Add(CreateContextMenuItem("插入表格", "insert-table",
                (clickSender, args) => AddTable_Click(clickSender, args)));
            menu.Items.Add(CreateContextMenuItem("插入图片", "insert-image",
                (clickSender, args) => AddImage_Click(clickSender, args)));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateContextMenuItem("页面设置", "page-settings",
                (clickSender, args) => PageSettings_Click(clickSender, args)));

            foreach (MenuItem item in menu.Items.OfType<MenuItem>())
            {
                string action = item.Tag as string;
                if (action == "copy" || action == "delete")
                    item.IsEnabled = selection.Count > 0 || strokeSelection.Count > 0;
                else if (action == "group")
                {
                    item.IsEnabled = selection.Count > 1;
                    item.Header = IsCompleteGroup(ActivePage, selection) ? "取消组合" : "组合对象";
                }
                else if (action == "lock") item.IsEnabled = selectedElement != null;
                else if (action == "front")
                    item.IsEnabled = selectedElement != null && selectedIndex >= 0 &&
                        selectedIndex < ActivePage.Elements.Count - 1;
                else if (action == "bottom") item.IsEnabled = selectedElement != null && selectedIndex > 0;
                else if (action == "paste")
                    item.IsEnabled = !_isTeachingMode;
            }
        }

        private BoardStroke FindStrokeFromSource(DependencyObject source)
        {
            while (source != null && !ReferenceEquals(source, BoardCanvas))
            {
                FrameworkElement visual = source as FrameworkElement;
                string strokeId = visual?.Tag as string;
                if (!string.IsNullOrWhiteSpace(strokeId))
                {
                    BoardStroke stroke = ActivePage.Strokes.FirstOrDefault(item => item.Id == strokeId);
                    if (stroke != null) return stroke;
                }
                source = VisualTreeHelper.GetParent(source);
            }
            return null;
        }

        private void Element_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var visual = sender as FrameworkElement;
            if (visual == null) return;
            var element = FindElement(visual.Tag as string);
            if (element == null) return;

            if (visual is MindMapView map && HandleMindDown(map, element, e)) { e.Handled = true; return; }
            if (visual is TableSurface table && HandleTableDown(table, element, e)) { e.Handled = true; return; }
            if (_formatPainterActive && element.Type == BoardElementType.Text && !element.IsLocked)
            {
                SelectOnly(element.Id);
                PasteTextFormat_Click(sender, e);
                e.Handled = true;
                return;
            }

            if (!_isTeachingMode && _activeTool == BoardTool.Select && element.IsClosedShape && !element.IsLocked && e.ClickCount == 2)
            {
                SelectOnly(element.Id);
                PropertiesTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                UpdateSelectionPanel();
                UpdateElementSelectionVisuals();
                SelectedTextBox.Focus();
                SelectedTextBox.SelectAll();
                e.Handled = true;
                return;
            }
            if (!_isTeachingMode && _activeTool == BoardTool.Select &&
                element.Type == BoardElementType.Chart && e.ClickCount == 2)
            {
                EditChart(element);
                e.Handled = true;
                return;
            }
            if (_activeTool == BoardTool.Select &&
                element.Type == BoardElementType.FunctionGraph && e.ClickCount == 2)
            {
                EditFunctionGraph(element);
                e.Handled = true;
                return;
            }
            if (!_isTeachingMode && _activeTool == BoardTool.Select &&
                element.Type == BoardElementType.Formula && e.ClickCount == 2)
            {
                EditFormula(element);
                e.Handled = true;
                return;
            }
            if (!_isTeachingMode && _activeTool == BoardTool.Select &&
                element.Type == BoardElementType.Text && e.ClickCount == 2)
            {
                BeginCanvasTextEdit(element);
                e.Handled = true;
                return;
            }

            bool control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (control)
            {
                if (_selectedElementIds.Contains(element.Id))
                {
                    _selectedElementIds.Remove(element.Id);
                    if (_selectedElementId == element.Id)
                        _selectedElementId = ActivePage.Elements.LastOrDefault(item =>
                            _selectedElementIds.Contains(item.Id))?.Id;
                }
                else
                {
                    _selectedElementIds.Add(element.Id);
                    _selectedElementId = element.Id;
                }
                if (_selectedElementIds.Count == 0) _selectedElementId = null;
                UpdateSelectionPanel();
                UpdateElementSelectionVisuals();
                e.Handled = true;
                return;
            }

            if (!_selectedElementIds.Contains(element.Id))
            {
                if (!string.IsNullOrWhiteSpace(element.GroupId))
                    SelectMany(ActivePage.Elements.Where(item => item.GroupId == element.GroupId), element.Id);
                else
                    SelectOnly(element.Id);
            }
            else
                _selectedElementId = element.Id;
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();

            List<BoardElement> selectedElements = GetSelectedElements();
            if (element.IsLocked || selectedElements.Any(item => item.IsLocked))
            {
                e.Handled = true;
                return;
            }

            _draggingElement = visual;
            _dragStartPointer = e.GetPosition(BoardCanvas);
            _dragStartPositions.Clear();
            _draggingVisuals.Clear();
            foreach (BoardElement selected in selectedElements)
            {
                FrameworkElement selectedVisual = BoardCanvas.Children.OfType<FrameworkElement>()
                    .FirstOrDefault(item => item.Tag as string == selected.Id);
                if (selectedVisual != null)
                {
                    _dragStartPositions.Add(selected.Id, new Point(selected.Left, selected.Top));
                    _draggingVisuals.Add(selected.Id, selectedVisual);
                }
            }
            if (_draggingVisuals.Count == 0)
            {
                _draggingElement = null;
                e.Handled = true;
                return;
            }
            visual.CaptureMouse();
            e.Handled = true;
        }

        private void Element_MouseMove(object sender, MouseEventArgs e)
        {
            if (_movingMap != null)
            {
                if (e.LeftButton == MouseButtonState.Pressed) MoveNodeDrag(e.GetPosition(_movingMap));
                else EndNodeDrag(false);
                e.Handled = true;
                return;
            }
            if (_resizingTable != null)
            {
                MoveDivider(e.GetPosition(_resizingTable));
                e.Handled = true;
                return;
            }
            if (sender is TableSurface table && SelectedTable != null && !SelectedTable.IsLocked && _draggingElement == null)
            {
                var point = e.GetPosition(table);
                double tolerance = 4 / Math.Max(.1, _fitScale * _zoom);
                table.Cursor = table.Divider(point, false, tolerance) >= 0 ? Cursors.SizeWE :
                    table.Divider(point, true, tolerance) >= 0 ? Cursors.SizeNS : null;
            }
            if (_draggingElement == null || e.LeftButton != MouseButtonState.Pressed) return;
            MoveSelectionTo(e.GetPosition(BoardCanvas), (Keyboard.Modifiers & ModifierKeys.Alt) != 0);
            e.Handled = true;
        }

        internal void MoveSelectionTo(Point current, bool bypass)
        {
            if (_draggingElement == null || _draggingVisuals.Count == 0) return;
            double deltaX = current.X - _dragStartPointer.X;
            double deltaY = current.Y - _dragStartPointer.Y;
            double minLeft = _draggingVisuals.Keys.Min(id => _dragStartPositions[id].X);
            double minTop = _draggingVisuals.Keys.Min(id => _dragStartPositions[id].Y);
            double maxRight = _draggingVisuals.Max(pair => _dragStartPositions[pair.Key].X + pair.Value.Width);
            double maxBottom = _draggingVisuals.Max(pair => _dragStartPositions[pair.Key].Y + pair.Value.Height);
            deltaX = Math.Max(-minLeft, Math.Min(deltaX, BoardCanvas.Width - maxRight));
            deltaY = Math.Max(-minTop, Math.Min(deltaY, BoardCanvas.Height - maxBottom));
            HideGuides();
            if (!_isTeachingMode && !bypass && SnapObjects.IsChecked == true && (current - _dragStartPointer).Length >= 2)
                AlignDrag(ref deltaX, ref deltaY, -minLeft, -minTop, BoardCanvas.Width - maxRight, BoardCanvas.Height - maxBottom);
            foreach (var pair in _draggingVisuals)
            {
                Point start = _dragStartPositions[pair.Key];
                FrameworkElement draggedVisual = pair.Value;
                Canvas.SetLeft(draggedVisual, start.X + deltaX);
                Canvas.SetTop(draggedVisual, start.Y + deltaY);
            }
            if (_selectionAdorner != null && _draggingVisuals.Count == 1)
                Canvas.SetLeft(_selectionAdorner, Canvas.GetLeft(_draggingElement));
            if (_selectionAdorner != null && _draggingVisuals.Count == 1)
                Canvas.SetTop(_selectionAdorner, Canvas.GetTop(_draggingElement));
        }

        private void Element_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_movingMap != null) { EndNodeDrag(true); e.Handled = true; return; }
            if (_resizingTable != null) { EndDivider(true); e.Handled = true; return; }
            if (_draggingElement == null) return;
            FinishElementDrag();
            e.Handled = true;
        }

        private void FinishElementDrag()
        {
            if (_draggingElement == null) return;
            FrameworkElement capturedVisual = _draggingElement;
            _draggingElement = null;
            HideGuides();
            capturedVisual.ReleaseMouseCapture();

            BoardPage page = ActivePage;
            var oldPositions = new Dictionary<string, Point>(_dragStartPositions, StringComparer.Ordinal);
            var newPositions = _draggingVisuals.ToDictionary(pair => pair.Key,
                pair => new Point(Canvas.GetLeft(pair.Value), Canvas.GetTop(pair.Value)), StringComparer.Ordinal);
            bool changed = newPositions.Any(pair =>
            {
                Point oldPosition = oldPositions[pair.Key];
                return Math.Abs(pair.Value.X - oldPosition.X) >= 0.5 || Math.Abs(pair.Value.Y - oldPosition.Y) >= 0.5;
            });
            _dragStartPositions.Clear();
            _draggingVisuals.Clear();
            if (!changed)
                return;

            _history.Execute(new UndoableCommand(newPositions.Count == 1 ? "移动对象" : "移动多个对象",
                () => SetElementPositions(page, newPositions),
                () => SetElementPositions(page, oldPositions)));
        }

        private static void SetElementPositions(BoardPage page, IDictionary<string, Point> positions)
        {
            foreach (var pair in positions)
            {
                BoardElement element = page.Elements.FirstOrDefault(item => item.Id == pair.Key);
                if (element == null) continue;
                element.Left = pair.Value.X;
                element.Top = pair.Value.Y;
            }
        }

        private void NudgeSelectedElements(double deltaX, double deltaY)
        {
            List<BoardElement> elements = GetSelectedElements();
            if (elements.Count == 0 || elements.Any(item => item.IsLocked)) return;

            double minLeft = elements.Min(item => item.Left);
            double minTop = elements.Min(item => item.Top);
            double maxRight = elements.Max(item => item.Left + item.Width);
            double maxBottom = elements.Max(item => item.Top + item.Height);
            deltaX = Math.Max(-minLeft, Math.Min(deltaX, _document.CanvasWidth - maxRight));
            deltaY = Math.Max(-minTop, Math.Min(deltaY, _document.CanvasHeight - maxBottom));
            if (Math.Abs(deltaX) < 0.001 && Math.Abs(deltaY) < 0.001) return;

            BoardPage page = ActivePage;
            var oldPositions = elements.ToDictionary(item => item.Id,
                item => new Point(item.Left, item.Top), StringComparer.Ordinal);
            var newPositions = elements.ToDictionary(item => item.Id,
                item => new Point(item.Left + deltaX, item.Top + deltaY), StringComparer.Ordinal);
            _history.Execute(new UndoableCommand(elements.Count == 1 ? "微移对象" : "微移多个对象",
                () => SetElementPositions(page, newPositions),
                () => SetElementPositions(page, oldPositions)));
        }

        private bool IsInSelectionAdorner(DependencyObject source)
        {
            while (source != null)
            {
                if (ReferenceEquals(source, _selectionAdorner)) return true;
                source = VisualTreeHelper.GetParent(source);
            }
            return false;
        }

        private void TransformHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var sourceHandle = sender as Ellipse;
            if (sourceHandle == null || _activeTool != BoardTool.Select) return;

            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            var kind = sourceHandle.Tag is TransformHandleKind
                ? (TransformHandleKind)sourceHandle.Tag : TransformHandleKind.None;
            if (kind == TransformHandleKind.None) return;
            CommitSelectedElementGeometry();

            var element = FindElement(_selectedElementId);
            Ellipse handle;
            if (element == null || !_transformHandles.TryGetValue(kind, out handle)) return;

            _transformPage = ActivePage;
            _transformElementId = element.Id;
            _activeTransformHandle = kind;
            _transformStartPointer = e.GetPosition(BoardCanvas);
            _transformStartLeft = element.Left;
            _transformStartTop = element.Top;
            _transformStartWidth = element.Width;
            _transformStartHeight = element.Height;
            _transformStartRotation = element.Rotation;
            if (kind == TransformHandleKind.Rotate)
            {
                double centerX = element.Left + element.Width * element.PivotX;
                double centerY = element.Top + element.Height * element.PivotY;
                _transformStartAngle = Math.Atan2(_transformStartPointer.Y - centerY,
                    _transformStartPointer.X - centerX);
            }

            _isTransformingElement = true;
            handle.CaptureMouse();
            e.Handled = true;
        }

        private void TransformHandle_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isTransformingElement || e.LeftButton != MouseButtonState.Pressed) return;
            var element = _transformPage == null ? null : _transformPage.Elements
                .FirstOrDefault(item => item.Id == _transformElementId);
            if (element == null) return;

            Point current = e.GetPosition(BoardCanvas);
            if (_activeTransformHandle == TransformHandleKind.Rotate)
            {
                double centerX = _transformStartLeft + _transformStartWidth * element.PivotX;
                double centerY = _transformStartTop + _transformStartHeight * element.PivotY;
                double angle = Math.Atan2(current.Y - centerY, current.X - centerX);
                double delta = NormalizeAngle((angle - _transformStartAngle) * 180 / Math.PI);
                element.Rotation = NormalizeAngle(_transformStartRotation + delta);
            }
            else
            {
                double radians = -_transformStartRotation * Math.PI / 180;
                double dx = current.X - _transformStartPointer.X;
                double dy = current.Y - _transformStartPointer.Y;
                double localX = Math.Cos(radians) * dx - Math.Sin(radians) * dy;
                double localY = Math.Sin(radians) * dx + Math.Cos(radians) * dy;
                ResizeElement(element, localX, localY);
            }

            UpdateTransformedElementVisual(element);
            UpdateSelectionAdorner(element);
            e.Handled = true;
        }

        private void TransformHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isTransformingElement) return;
            FinishElementTransform();
            e.Handled = true;
        }

        private void TransformHandle_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_isTransformingElement) FinishElementTransform();
        }

        private void ResizeElement(BoardElement element, double dx, double dy)
        {
            double minWidth = element.Type == BoardElementType.SolidGeometry
                ? BoardSolidGeometry.MinimumWidth : 24;
            double minHeight = element.Type == BoardElementType.SolidGeometry
                ? BoardSolidGeometry.MinimumHeight : 24;
            double left = _transformStartLeft;
            double top = _transformStartTop;
            double width = _transformStartWidth;
            double height = _transformStartHeight;
            bool west = _activeTransformHandle == TransformHandleKind.NorthWest ||
                _activeTransformHandle == TransformHandleKind.West ||
                _activeTransformHandle == TransformHandleKind.SouthWest;
            bool east = _activeTransformHandle == TransformHandleKind.NorthEast ||
                _activeTransformHandle == TransformHandleKind.East ||
                _activeTransformHandle == TransformHandleKind.SouthEast;
            bool north = _activeTransformHandle == TransformHandleKind.NorthWest ||
                _activeTransformHandle == TransformHandleKind.North ||
                _activeTransformHandle == TransformHandleKind.NorthEast;
            bool south = _activeTransformHandle == TransformHandleKind.SouthWest ||
                _activeTransformHandle == TransformHandleKind.South ||
                _activeTransformHandle == TransformHandleKind.SouthEast;

            if (west)
            {
                left = Math.Max(0, Math.Min(_transformStartLeft + _transformStartWidth - minWidth,
                    _transformStartLeft + dx));
                width = _transformStartLeft + _transformStartWidth - left;
            }
            else if (east)
            {
                width = Math.Max(minWidth, Math.Min(_document.CanvasWidth - _transformStartLeft,
                    _transformStartWidth + dx));
            }

            if (north)
            {
                top = Math.Max(0, Math.Min(_transformStartTop + _transformStartHeight - minHeight,
                    _transformStartTop + dy));
                height = _transformStartTop + _transformStartHeight - top;
            }
            else if (south)
            {
                height = Math.Max(minHeight, Math.Min(_document.CanvasHeight - _transformStartTop,
                    _transformStartHeight + dy));
            }

            if (element.Picture?.LockAspect == true && _transformStartWidth > 0 && _transformStartHeight > 0)
            {
                double sx = width / _transformStartWidth, sy = height / _transformStartHeight;
                double factor = Math.Abs(sx - 1) >= Math.Abs(sy - 1) ? sx : sy;
                double right = _transformStartLeft + _transformStartWidth, bottom = _transformStartTop + _transformStartHeight;
                double maxWidth = west ? right : _document.CanvasWidth - _transformStartLeft;
                double maxHeight = north ? bottom : _document.CanvasHeight - _transformStartTop;
                factor = Math.Min(factor, Math.Min(maxWidth / _transformStartWidth, maxHeight / _transformStartHeight));
                if (factor <= 0) return;
                width = _transformStartWidth * factor;
                height = _transformStartHeight * factor;
                if (west) left = right - width;
                if (north) top = bottom - height;
            }
            element.Left = left;
            element.Top = top;
            element.Width = width;
            element.Height = height;
        }

        private void UpdateTransformedElementVisual(BoardElement element)
        {
            var visual = BoardCanvas.Children.OfType<FrameworkElement>()
                .FirstOrDefault(item => item.Tag as string == element.Id);
            if (visual == null) return;
            UpdateElementVisualSize(element, visual);
            Canvas.SetLeft(visual, element.Left);
            Canvas.SetTop(visual, element.Top);
            if (element.Type == BoardElementType.SolidGeometry && visual is Border solidBorder &&
                solidBorder.Child is SolidGeometryControl solidCtrl)
            {
                double effectiveScale = Math.Max(0.25, _fitScale * _zoom);
                double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
                double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
                double neededBelow = 68.0 / Math.Max(1.0, effectiveScale);
                bool placeBelow = element.Top + element.Height + neededBelow <= canvasH;
                solidCtrl.Workspace.SetToolbarBelowBox(placeBelow, effectiveScale, element.Left, element.Width, canvasW);
            }
            if (element.Type == BoardElementType.FunctionGraph && visual is Border fgBorder &&
                fgBorder.Child is FunctionGraphControl fgCtrl)
            {
                double effectiveScale = Math.Max(0.25, _fitScale * _zoom);
                double neededBelow = 68.0 / Math.Max(1.0, effectiveScale);
                bool placeBelow = element.Top + element.Height + neededBelow <= (_document?.CanvasHeight > 100 ? _document.CanvasHeight : 540);
                fgCtrl.SetSelectionChrome(fgCtrl.IsActionToolbarVisible, placeBelow, effectiveScale);
            }
            visual.RenderTransform = Math.Abs(element.Rotation) < 0.01
                ? Transform.Identity : new RotateTransform(element.Rotation);
            visual.RenderTransformOrigin = PivotPoint(element);
        }

        private static void UpdateElementVisualSize(BoardElement element, FrameworkElement visual)
        {
            visual.Width = element.Width;
            visual.Height = element.Height;
            if (visual is ObjectMaskView masked) visual = masked.Content;
            if (element.Type == BoardElementType.Text && visual is Border textHost && textHost.Child is TextPresentationView presentation)
                presentation.Refresh();
            if (element.Type == BoardElementType.Chart && visual is BoardChartView chartView)
            {
                chartView.Width = Math.Max(1, element.Width);
                chartView.Height = Math.Max(1, element.Height);
            }
            if (element.Type == BoardElementType.FunctionGraph && visual is Border graphHost && graphHost.Child is FunctionGraphControl graph)
            {
                graph.Width = Math.Max(1, element.Width);
                graph.Height = Math.Max(1, element.Height);
            }
            if (element.Type == BoardElementType.SolidGeometry && visual is Border solidHost && solidHost.Child is SolidGeometryControl solidControl)
            {
                solidControl.Width = Math.Max(BoardSolidGeometry.MinimumWidth, element.Width);
                solidControl.Height = Math.Max(BoardSolidGeometry.MinimumHeight, element.Height);
            }
            if (element.Type == BoardElementType.Line || element.Type == BoardElementType.Arrow)
            {
                var border = visual as Border;
                if (border != null) border.Child = CreateLineDrawing(element, 1);
            }
        }

        private void UpdateSelectionAdorner(BoardElement element)
        {
            if (_selectionAdorner == null || _selectionFrame == null) return;
            _selectionAdorner.Width = element.Width;
            _selectionAdorner.Height = element.Height;
            Canvas.SetLeft(_selectionAdorner, element.Left);
            Canvas.SetTop(_selectionAdorner, element.Top);
            _selectionAdorner.RenderTransform = Math.Abs(element.Rotation) < 0.01
                ? Transform.Identity : new RotateTransform(element.Rotation);
            _selectionFrame.Width = element.Width;
            _selectionFrame.Height = element.Height;
            if (_rotationHandleLine != null)
            {
                _rotationHandleLine.X1 = element.Width / 2;
                _rotationHandleLine.X2 = element.Width / 2;
            }
            PositionTransformHandles(element.Width, element.Height);
        }

        private void FinishElementTransform()
        {
            if (!_isTransformingElement) return;
            _isTransformingElement = false;
            Ellipse activeHandle;
            if (_transformHandles.TryGetValue(_activeTransformHandle, out activeHandle) && activeHandle.IsMouseCaptured)
                activeHandle.ReleaseMouseCapture();

            BoardPage page = _transformPage;
            string elementId = _transformElementId;
            BoardElement element = page == null ? null : page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element != null &&
                (Math.Abs(element.Left - _transformStartLeft) > 0.01 ||
                 Math.Abs(element.Top - _transformStartTop) > 0.01 ||
                 Math.Abs(element.Width - _transformStartWidth) > 0.01 ||
                 Math.Abs(element.Height - _transformStartHeight) > 0.01 ||
                 Math.Abs(element.Rotation - _transformStartRotation) > 0.01))
            {
                double newLeft = element.Left;
                double newTop = element.Top;
                double newWidth = element.Width;
                double newHeight = element.Height;
                double newRotation = element.Rotation;
                double oldLeft = _transformStartLeft;
                double oldTop = _transformStartTop;
                double oldWidth = _transformStartWidth;
                double oldHeight = _transformStartHeight;
                double oldRotation = _transformStartRotation;
                _history.RecordApplied(new UndoableCommand(
                    _activeTransformHandle == TransformHandleKind.Rotate ? "旋转对象" : "调整对象尺寸",
                    () => SetElementTransform(page, elementId, newLeft, newTop, newWidth, newHeight, newRotation),
                    () => SetElementTransform(page, elementId, oldLeft, oldTop, oldWidth, oldHeight, oldRotation)));
            }

            _transformPage = null;
            _transformElementId = null;
            _activeTransformHandle = TransformHandleKind.None;
        }

        private static void SetElementTransform(BoardPage page, string elementId,
            double left, double top, double width, double height, double rotation)
        {
            var element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element == null) return;
            element.Left = left;
            element.Top = top;
            element.Width = width;
            element.Height = height;
            element.Rotation = rotation;
        }

        private static double NormalizeAngle(double angle)
        {
            while (angle > 180) angle -= 360;
            while (angle < -180) angle += 360;
            return angle;
        }

        private void PositionTransformHandles(double width, double height)
        {
            PositionTransformHandle(TransformHandleKind.NorthWest, 0, 0);
            PositionTransformHandle(TransformHandleKind.North, width / 2, 0);
            PositionTransformHandle(TransformHandleKind.NorthEast, width, 0);
            PositionTransformHandle(TransformHandleKind.East, width, height / 2);
            PositionTransformHandle(TransformHandleKind.SouthEast, width, height);
            PositionTransformHandle(TransformHandleKind.South, width / 2, height);
            PositionTransformHandle(TransformHandleKind.SouthWest, 0, height);
            PositionTransformHandle(TransformHandleKind.West, 0, height / 2);
            PositionTransformHandle(TransformHandleKind.Rotate, width / 2, -26);
        }

        private void PositionTransformHandle(TransformHandleKind kind, double centerX, double centerY)
        {
            Ellipse handle;
            if (!_transformHandles.TryGetValue(kind, out handle)) return;
            Canvas.SetLeft(handle, centerX - handle.Width / 2);
            Canvas.SetTop(handle, centerY - handle.Height / 2);
        }

        private void SelectedTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_synchronizingProperties) return;
            var input = sender as TextBox;
            if (input == null) return;
            var element = FindElement(_selectedElementId);
            if (element == null || element.IsLocked || _isTeachingMode || (element.Type != BoardElementType.Text && !element.IsClosedShape)) return;

            string oldContent = element.Content;
            if (oldContent == input.Text) return;
            element.Content = input.Text;
            string capacityError = DocumentCapacity.GetPageError(ActivePage);
            if (capacityError != null)
            {
                element.Content = oldContent;
                _synchronizingProperties = true;
                input.Text = oldContent;
                _synchronizingProperties = false;
                CapacityRejected(capacityError);
                return;
            }
            _synchronizingProperties = true;
            try
            {
                if (!ReferenceEquals(input, SelectedTextBox)) SelectedTextBox.Text = element.Content;
                if (element.Type == BoardElementType.Text) element.RichText = null;
            }
            finally { _synchronizingProperties = false; }
            // Live edits update cached visuals in place, so their old content key is no longer valid.
            _pagePreviewKeys.Remove(ActivePage.Id);
            if (element.IsClosedShape)
            {
                var visual = BoardCanvas.Children.OfType<FrameworkElement>().FirstOrDefault(v => v.Tag as string == element.Id);
                (visual is ObjectMaskView mask ? mask.Content : visual)?.InvalidateVisual();
                RenderPageList();
            }
            else
            {
                RefreshTextViews(element);
            }
            _isDirty = true;
            _editRevision++;
            TranslateSelectedTextButton.IsEnabled = CanTranslateElement(element);
            UpdateHeader();
        }

        private void SelectedTextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            CommitSelectedTextEdit();
        }

        private void EditCanvasText_Click(object sender, RoutedEventArgs e)
        {
            BoardElement selected = FindElement(_selectedElementId);
            if (selected?.Type == BoardElementType.Formula) EditFormula(selected);
            else if (selected?.Type == BoardElementType.FunctionGraph) EditFunctionGraph(selected);
            else BeginCanvasTextEdit(selected);
        }

        private void CommitSelectedTextEdit()
        {
            EndCellEdit(true);
            if (_textEditOriginal == null || _textEditPage == null || string.IsNullOrWhiteSpace(_textEditElementId))
                return;

            var element = _textEditPage.Elements.FirstOrDefault(item => item.Id == _textEditElementId);
            if (element == null)
            {
                _textEditOriginal = null;
                _textEditPage = null;
                _textEditElementId = null;
                return;
            }

            string oldText = _textEditOriginal;
            string newText = element.Content ?? string.Empty;
            BoardRichText oldRich = _textEditRichOriginal?.Clone();
            BoardRichText newRich = element.RichText?.Clone();
            double oldWidth = _textEditOriginalWidth;
            double oldHeight = _textEditOriginalHeight;
            double newWidth = element.Width;
            double newHeight = element.Height;
            _textEditOriginal = newText;
            _textEditRichOriginal = newRich?.Clone();
            _textEditOriginalWidth = newWidth;
            _textEditOriginalHeight = newHeight;
            if (oldText == newText && BoardRichText.AreEqual(oldRich, newRich)) return;

            string elementId = element.Id;
            BoardPage page = _textEditPage;
            bool wasSuppressingHistoryRender = _suppressHistoryRender;
            _suppressHistoryRender = true;
            try
            {
                _history.RecordApplied(new UndoableCommand(element.Type == BoardElementType.Table ? "编辑表格" : "编辑文字",
                    () => SetElementText(page, elementId, newText, newRich, newWidth, newHeight),
                    () => SetElementText(page, elementId, oldText, oldRich, oldWidth, oldHeight)));
            }
            finally
            {
                _suppressHistoryRender = wasSuppressingHistoryRender;
            }
        }

        private void ElementGeometry_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            CommitSelectedElementGeometry();
        }

        private void ElementGeometry_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            CommitSelectedElementGeometry();
            e.Handled = true;
        }

        private void CommitSelectedElementGeometry()
        {
            if (_isTeachingMode) return;
            var element = FindElement(_selectedElementId);
            if (element == null) return;

            double left;
            double top;
            double width;
            double height;
            if (!TryReadGeometryValue(ElementXTextBox.Text, out left) ||
                !TryReadGeometryValue(ElementYTextBox.Text, out top) ||
                !TryReadGeometryValue(ElementWidthTextBox.Text, out width) ||
                !TryReadGeometryValue(ElementHeightTextBox.Text, out height))
            {
                UpdateSelectionPanel();
                return;
            }

            if (Math.Abs(element.Left - left) < 0.01 && Math.Abs(element.Top - top) < 0.01 &&
                Math.Abs(element.Width - width) < 0.01 && Math.Abs(element.Height - height) < 0.01)
                return;

            width = Math.Max(1, Math.Min(_document.CanvasWidth, width));
            height = Math.Max(1, Math.Min(_document.CanvasHeight, height));
            if (element.Picture?.LockAspect == true && element.Width > 0 && element.Height > 0)
            {
                double factor = Math.Abs(element.Width - width) >= .01 ? width / element.Width :
                    Math.Abs(element.Height - height) >= .01 ? height / element.Height : 1;
                factor = Math.Min(factor, Math.Min(_document.CanvasWidth / element.Width, _document.CanvasHeight / element.Height));
                width = element.Width * factor;
                height = element.Height * factor;
            }
            left = Math.Max(0, Math.Min(_document.CanvasWidth - width, left));
            top = Math.Max(0, Math.Min(_document.CanvasHeight - height, top));

            if (Math.Abs(element.Left - left) < 0.01 && Math.Abs(element.Top - top) < 0.01 &&
                Math.Abs(element.Width - width) < 0.01 && Math.Abs(element.Height - height) < 0.01)
            {
                UpdateSelectionPanel();
                return;
            }

            var page = ActivePage;
            string elementId = element.Id;
            double oldLeft = element.Left;
            double oldTop = element.Top;
            double oldWidth = element.Width;
            double oldHeight = element.Height;
            _suppressHistoryRender = true;
            try
            {
                _history.Execute(new UndoableCommand("调整对象位置与尺寸",
                    () => SetElementGeometry(page, elementId, left, top, width, height),
                    () => SetElementGeometry(page, elementId, oldLeft, oldTop, oldWidth, oldHeight)));
            }
            finally
            {
                _suppressHistoryRender = false;
            }

            var visual = BoardCanvas.Children.OfType<FrameworkElement>()
                .FirstOrDefault(item => item.Tag as string == elementId);
            if (visual != null)
            {
                UpdateElementVisualSize(element, visual);
                Canvas.SetLeft(visual, element.Left);
                Canvas.SetTop(visual, element.Top);
            }
            RenderPageList();
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
        }

        private static bool TryReadGeometryValue(string text, out double value)
        {
            return double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static void SetElementGeometry(BoardPage page, string elementId,
            double left, double top, double width, double height)
        {
            var element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element == null) return;
            element.Left = left;
            element.Top = top;
            element.Width = width;
            element.Height = height;
        }

        private static void SetElementFillColor(BoardPage page, string elementId, string color)
        {
            var element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element != null) element.FillColor = color;
        }

        private static void SetElementFillColors(BoardPage page, IDictionary<string, string> colors)
        {
            foreach (var pair in colors)
            {
                BoardElement element = page.Elements.FirstOrDefault(item => item.Id == pair.Key);
                if (element != null) element.FillColor = pair.Value;
            }
        }

        private static void SetElementStrokeThickness(BoardPage page, string elementId, double thickness)
        {
            var element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element != null) element.StrokeThickness = thickness;
        }

        private static void SetElementStrokeThicknesses(BoardPage page, IDictionary<string, double> thicknesses)
        {
            foreach (var pair in thicknesses)
            {
                BoardElement element = page.Elements.FirstOrDefault(item => item.Id == pair.Key);
                if (element != null) element.StrokeThickness = pair.Value;
            }
        }

        private static void SetElementOpacities(BoardPage page, IDictionary<string, double> opacities)
        {
            foreach (var pair in opacities)
            {
                BoardElement element = page.Elements.FirstOrDefault(item => item.Id == pair.Key);
                if (element != null) element.Opacity = pair.Value;
            }
        }

        private static void SetElementRotation(BoardPage page, string elementId, double rotation)
        {
            BoardElement element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element != null) element.Rotation = rotation;
        }

        private static void SetStrokeColors(BoardPage page, IDictionary<string, string> colors)
        {
            foreach (var pair in colors)
            {
                BoardStroke stroke = page.Strokes.FirstOrDefault(item => item.Id == pair.Key);
                if (stroke != null) stroke.Color = pair.Value;
            }
        }

        private static void SetStrokeThicknesses(BoardPage page, IDictionary<string, double> thicknesses)
        {
            foreach (var pair in thicknesses)
            {
                BoardStroke stroke = page.Strokes.FirstOrDefault(item => item.Id == pair.Key);
                if (stroke != null) stroke.Thickness = pair.Value;
            }
        }

        private static string GetCommonStrokeColor(IEnumerable<BoardStroke> strokes)
        {
            string[] colors = strokes.Select(stroke => stroke.Color)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return colors.Length == 1 ? colors[0] : null;
        }

        private static double? GetCommonStrokeThickness(IEnumerable<BoardStroke> strokes)
        {
            double[] thicknesses = strokes.Select(stroke => stroke.Thickness).Distinct().ToArray();
            return thicknesses.Length == 1 ? (double?)thicknesses[0] : null;
        }

        private static double? GetCommonElementDouble(IEnumerable<BoardElement> elements,
            Func<BoardElement, double> valueSelector)
        {
            double[] values = elements.Select(valueSelector).ToArray();
            if (values.Length == 0 || values.Any(value => Math.Abs(value - values[0]) >= 0.0001)) return null;
            return values[0];
        }

        private static bool IsElementOpacityEditable(BoardElement element)
        {
            return element != null && (element.IsShape || element.Type == BoardElementType.Image ||
                element.Type == BoardElementType.Formula || element.Type == BoardElementType.FunctionGraph ||
                element.Type == BoardElementType.DynamicGeometry || element.Type == BoardElementType.SolidGeometry ||
                IsLineElement(element));
        }

        private static bool IsLineElement(BoardElement element)
        {
            return element != null &&
                (element.Type == BoardElementType.Line || element.Type == BoardElementType.Arrow);
        }

        private static void SetElementLineDashStyle(BoardPage page, string elementId, BoardLineDashStyle style)
        {
            var element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element != null) element.LineDashStyle = style;
        }

        private static void SetElementLineStartHead(BoardPage page, string elementId, BoardLineHeadStyle style)
        {
            var element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element != null) element.LineStartHead = style;
        }

        private static void SetElementLineEndHead(BoardPage page, string elementId, BoardLineHeadStyle style)
        {
            var element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element != null) element.LineEndHead = style;
        }

        private static void SetElementTextColor(BoardPage page, string elementId, string color)
        {
            var element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element != null) element.TextColor = color;
        }

        private static void SetElementFontSize(BoardPage page, string elementId, double fontSize)
        {
            var element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element != null) element.FontSize = fontSize;
        }

        private void SetElementText(BoardPage page, string elementId, string text, BoardRichText rich = null,
            double width = double.NaN, double height = double.NaN)
        {
            var element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element == null) return;
            element.Content = text;
            element.RichText = rich?.Clone();
            if (!double.IsNaN(width)) element.Width = width;
            if (!double.IsNaN(height)) element.Height = height;
            if (_textEditPage == page && _textEditElementId == elementId)
            {
                _textEditOriginal = text;
                _textEditRichOriginal = rich?.Clone();
                _textEditOriginalWidth = element.Width;
                _textEditOriginalHeight = element.Height;
            }
        }

        private void SelectPage(string pageId)
        {
            if (_isTeachingMode) FinishCanvasInteraction();
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            BoardPage target = _document.Pages.FirstOrDefault(item => item.Id == pageId);
            if (target == null) return;
            CancelImageOcr();
            CancelResourceRequest();
            if (_isTeachingMode)
            {
                if (pageId == _activePageId) return;
                CancelPlaybackPress();
                FocusTool.Dismiss();
                PrepareTransition(target.Transition);
            }
            _activePageId = pageId;
            SyncDefaultPenColorForPage(target);
            if (_isTeachingMode)
            {
                OpenPlaybackPage();
                StartPageMedia();
            }
            else CloseMediaPlayer();
            SelectOnly(null);
            RenderAll();
        }

        private void RenderAll()
        {
            if (_document == null || _document.Pages == null || _document.Pages.Count == 0) return;
            RenderPageList();
            RenderCanvas();
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
            UpdateTextUndoButtons();
            UpdateHeader();

            UpdateTeachingToolbarState();
            UpdateCanvasInputMode();
        }

        private void RenderPageList()
        {
            // The hidden preparation rail keeps its own thumbnails. Teaching navigation renders live pages.
            if (_isTeachingMode) return;
            var pageIds = new HashSet<string>(_document.Pages.Select(page => page.Id));
            if (!pageIds.Contains(_activePageId)) _activePageId = _document.Pages[0].Id;
            foreach (string id in _pageButtons.Keys.Where(id => !pageIds.Contains(id)).ToArray())
            {
                _pageButtons.Remove(id);
                _pagePreviewKeys.Remove(id);
            }
            PageListPanel.Children.Clear();
            if (PageCountBadge != null) PageCountBadge.Text = _document.Pages.Count.ToString();
            var elementIds = new HashSet<string>(_document.Pages.SelectMany(page => page.Elements).Select(element => element.Id));
            foreach (string id in _thumbnailTextVisuals.Keys.Where(id => !elementIds.Contains(id)).ToArray())
                _thumbnailTextVisuals.Remove(id);
            for (int index = 0; index < _document.Pages.Count; index++)
            {
                BoardPage page = _document.Pages[index];
                string previewKey = GetPagePreviewKey(page);
                if (!_pageButtons.TryGetValue(page.Id, out Button button) ||
                    !_pagePreviewKeys.TryGetValue(page.Id, out string cachedKey) || cachedKey != previewKey)
                {
                    button = CreatePageCard(page).Selection;
                    _pageButtons[page.Id] = button;
                    _pagePreviewKeys[page.Id] = previewKey;
                }

                var card = (PageCard)button.Parent;
                bool active = page.Id == _activePageId;
                string title = string.IsNullOrWhiteSpace(page.Title) ? "未命名页面" : page.Title;
                string label = "第 " + (index + 1) + " 页，" + title;
                card.Frame.BorderBrush = (Brush)FindResource(active ? "AccentBrush" : "DividerBrush");
                card.Frame.BorderThickness = new Thickness(active ? 2 : 1);
                card.Frame.Background = active ? new SolidColorBrush(Color.FromRgb(243, 248, 255)) : Brushes.White;
                card.Badge.Background = (Brush)FindResource(active ? "AccentBrush" : "HoverBrush");
                card.Number.Foreground = active ? Brushes.White : (Brush)FindResource("SecondaryTextBrush");
                card.Number.Text = (index + 1).ToString(CultureInfo.CurrentCulture);
                card.Title.Text = title;
                card.Title.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                button.ToolTip = label + "。点击切换，按住拖动可排序。";
                System.Windows.Automation.AutomationProperties.SetName(button, label);
                System.Windows.Automation.AutomationProperties.SetName(card.More, label + "，页面操作");
                button.ContextMenu = card.More.ContextMenu = CreatePageContextMenu(page.Id, index);
                PageListPanel.Children.Add(card);
            }
            ScrollToActivePage();
        }

        private void ScrollToActivePage()
        {
            if (!_isTeachingMode && PagePanelContent.IsVisible && _pageButtons.TryGetValue(_activePageId, out Button active))
                active.BringIntoView();
        }

        private sealed class PageCard : Grid
        {
            public readonly Button Selection = new Button();
            public readonly Button More = new Button();
            public readonly Border Frame = new Border { CornerRadius = new CornerRadius(11), Padding = new Thickness(7) };
            public readonly Border Badge = new Border { MinWidth = 24, Height = 24, CornerRadius = new CornerRadius(7) };
            public readonly TextBlock Number = new TextBlock
            {
                FontSize = 11.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            public readonly TextBlock Title = new TextBlock
            {
                FontSize = 12.5, Margin = new Thickness(7, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private PageCard CreatePageCard(BoardPage page)
        {
            var card = new PageCard { Margin = new Thickness(0, 0, 0, 10) };
            var pageButton = card.Selection;
            pageButton.Style = (Style)FindResource("ToolbarButton");
            pageButton.Padding = pageButton.Margin = new Thickness(0);
            pageButton.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            pageButton.AllowDrop = true;
            pageButton.Tag = page.Id;
            var content = new StackPanel();
            var header = new DockPanel { Height = 28, Margin = new Thickness(0, 0, 32, 6) };
            card.Badge.Child = card.Number;
            header.Children.Add(card.Badge);
            header.Children.Add(card.Title);
            content.Children.Add(header);
            double previewScale = Math.Min(156.0 / _document.CanvasWidth, 88.0 / _document.CanvasHeight);
            var preview = new Canvas
            {
                Width = _document.CanvasWidth * previewScale,
                Height = _document.CanvasHeight * previewScale,
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = CreatePageBackgroundBrush(page),
                ClipToBounds = true
            };
            AddThumbnailElements(preview, page, previewScale);
            content.Children.Add(new Border
            {
                Background = Brushes.White,
                BorderBrush = (Brush)FindResource("DividerBrush"),
                BorderThickness = new Thickness(0.5),
                CornerRadius = new CornerRadius(5),
                ClipToBounds = true,
                Child = preview
            });
            if (page.MatchActivity != null)
            {
                content.Children.Add(new TextBlock
                {
                    Text = "配对活动 · " + page.MatchActivity.Pairs.Count + " 组",
                    FontSize = 10,
                    Margin = new Thickness(2, 3, 0, 0),
                    Foreground = (Brush)FindResource("AccentBrush")
                });
            }
            if (page.ChoiceActivity != null)
            {
                content.Children.Add(new TextBlock
                {
                    Text = "选择题 · " + page.ChoiceActivity.Questions.Count + " 道",
                    FontSize = 10,
                    Margin = new Thickness(2, 3, 0, 0),
                    Foreground = (Brush)FindResource("AccentBrush")
                });
            }
            if (page.Exercises?.Count > 0)
                content.Children.Add(new TextBlock { Text = "课堂练习 · " + page.Exercises.Count + " 项", FontSize = 10,
                    Margin = new Thickness(2, 3, 0, 0), Foreground = (Brush)FindResource("AccentBrush") });
            card.Frame.Child = content;
            pageButton.Content = card.Frame;
            pageButton.Click += (sender, args) => SelectPage(page.Id);
            pageButton.PreviewMouseLeftButtonDown += PageButton_PreviewMouseLeftButtonDown;
            pageButton.PreviewMouseLeftButtonUp += PageButton_PreviewMouseLeftButtonUp;
            pageButton.PreviewMouseMove += PageButton_PreviewMouseMove;
            pageButton.DragOver += PageButton_DragOver;
            pageButton.Drop += PageButton_Drop;
            card.Children.Add(pageButton);

            // Keep the menu button outside the selection and drag target.
            Button more = card.More;
            more.Style = (Style)FindResource("ToolbarButton");
            more.Content = "⋯";
            more.FontSize = 17;
            more.Width = 32;
            more.Height = 30;
            more.Padding = new Thickness(0);
            more.Margin = new Thickness(0, 8, 8, 0);
            more.HorizontalAlignment = HorizontalAlignment.Right;
            more.VerticalAlignment = VerticalAlignment.Top;
            more.ToolTip = "页面操作：排序、复制、重命名或删除";
            more.Click += (sender, args) =>
            {
                more.ContextMenu.PlacementTarget = more;
                more.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                more.ContextMenu.IsOpen = true;
                args.Handled = true;
            };
            card.Children.Add(more);
            return card;
        }

        private string GetPagePreviewKey(BoardPage page)
        {
            ulong hash = 14695981039346656037UL;
            void Number(double value) { unchecked { hash = (hash ^ (ulong)BitConverter.DoubleToInt64Bits(value)) * 1099511628211UL; } }
            void Text(string value)
            {
                unchecked
                {
                    hash = (hash ^ (ulong)(value?.Length ?? 0)) * 1099511628211UL;
                    if (value != null) foreach (char character in value) hash = (hash ^ character) * 1099511628211UL;
                }
            }
            void Effects(BoardTextEffects fx)
            {
                if (fx == null) { Number(-1); return; }
                Number(fx.Opacity); Text(fx.ShadowColor); Number(fx.ShadowAngle); Number(fx.ShadowBlur);
                Number(fx.ShadowDistance); Number(fx.ShadowOpacity); Number(fx.ReflectionOpacity);
                Number(fx.ReflectionLength); Number(fx.ReflectionDistance); Text(fx.OutlineColor);
                Number(fx.OutlineWidth); Text(fx.GradientColor); Number(fx.Skew); Number(fx.Masked ? 1 : 0);
                Text(fx.HaloColor); Number(fx.HaloRadius); Number(fx.HaloOpacity);
                Number((int)fx.Texture); Text(fx.TextureColor); Text(fx.GradientMiddleColor); Text(fx.FillColor);
                Text(fx.PerspectiveColor); Number(fx.PerspectiveAngle); Number(fx.PerspectiveDepth);
                Number(fx.PerspectiveBlur); Number(fx.PerspectiveOpacity);
            }
            Number(_document.CanvasWidth); Number(_document.CanvasHeight);
            Text(page.Title); Text(page.BackgroundColor); Text(page.BackgroundAssetId);
            foreach (BoardElement element in page.Elements)
            {
                Text(element.Id); Number((int)element.Type); Text(element.Content); Text(element.AssetId); Text(element.ImageAssetId);
                Number(element.ObjectMask ? 1 : 0);
                if (element.MindMap != null)
                {
                    Number((int)element.MindMap.Layout); Number(element.MindMap.Theme);
                    foreach (var node in element.MindMap.Nodes)
                    {
                        Text(node.Id); Text(node.ParentId); Text(node.Text); Text(node.PictureId); Number(node.Collapsed ? 1 : 0);
                    }
                }
                if (element.Table != null)
                {
                    Number(element.Table.Theme); Number(element.Table.Rows); Number(element.Table.Columns);
                    foreach (double h in element.Table.Heights) Number(h);
                    foreach (double w in element.Table.Widths) Number(w);
                    foreach (var cell in element.Table.Cells)
                    {
                        Text(cell.Text); Number(cell.Rows); Number(cell.Columns); Text(cell.Fill); Text(cell.Border); Number(cell.Alignment);
                    }
                }
                if (element.Appearance != null)
                {
                    Text(element.Appearance.Outline); Number(element.Appearance.Thickness);
                    Text(element.Appearance.GradientEnd); Number(element.Appearance.Horizontal ? 1 : 0);
                    Number((int)element.Appearance.GradientKind);
                    Number(element.Appearance.GradientAngle ?? -1);
                    foreach (ShapeGradientStop stop in element.Appearance.GradientStops ?? Enumerable.Empty<ShapeGradientStop>())
                    {
                        Number(stop.Offset); Text(stop.Color);
                    }
                }
                if (element.Vector != null)
                {
                    Number((int)element.Vector.Kind); Number(element.Vector.Sides);
                    if (element.Vector.Points != null)
                        foreach (var point in element.Vector.Points) { Number(point.X); Number(point.Y); }
                }
                if (element.Picture is PictureSettings picture)
                {
                    Number(picture.X); Number(picture.Y); Number(picture.Width); Number(picture.Height);
                    Number(picture.Circle ? 1 : 0); Number(picture.FlipX ? 1 : 0); Number(picture.FlipY ? 1 : 0);
                    Number(picture.BorderWidth); Text(picture.BorderColor); Number(picture.CornerRadius);
                    Number(picture.Shadow ? 1 : 0); Number(picture.Reflection ? 1 : 0);
                    Text(picture.TransparentColor); Number(picture.Tolerance);
                }
                Text(element.FillColor); Text(element.TextColor); Number(element.FontSize);
                Text(element.FontFamily); Number(element.IsBold ? 1 : 0); Number(element.IsItalic ? 1 : 0);
                Number(element.Left); Number(element.Top); Number(element.Width); Number(element.Height);
                Number(element.Rotation); Number((int)element.Pivot); Number(element.StrokeThickness); Number(element.Opacity);
                Number(element.LineStartX); Number(element.LineStartY);
                Number(element.LineEndX); Number(element.LineEndY);
                Number((int)element.LineDashStyle); Number((int)element.LineStartHead);
                Number((int)element.LineEndHead);
                if (element.Chart != null)
                {
                    Text(element.Chart.Title); Number((int)element.Chart.Type);
                    foreach (string category in element.Chart.Categories) Text(category);
                    foreach (var series in element.Chart.Series)
                    {
                        Text(series.Name);
                        foreach (double value in series.Values) Number(value);
                    }
                }
                if (element.SolidGeometry != null)
                {
                    Number((int)element.SolidGeometry.Kind);
                    Number(element.SolidGeometry.YawDegrees); Number(element.SolidGeometry.PitchDegrees);
                    Number(element.SolidGeometry.RollDegrees);
                    if (element.SolidGeometry.OrientationQuaternion != null)
                        foreach (double qv in element.SolidGeometry.OrientationQuaternion) Number(qv);
                    Number(element.SolidGeometry.SectionEnabled ? 1 : 0); Number(element.SolidGeometry.SectionPosition);
                    Number((int)element.SolidGeometry.SectionMode);
                    if (element.SolidGeometry.SectionPlaneNormal == null)
                    {
                        Number(-1);
                    }
                    else
                    {
                        Number(1);
                        Number(element.SolidGeometry.SectionPlaneNormal.Length);
                        foreach (double component in element.SolidGeometry.SectionPlaneNormal) Number(component);
                    }
                    Number(element.SolidGeometry.SectionPlaneBaseOffset);
                    Number(element.SolidGeometry.ShowSectionHandles ? 1 : 0);
                    Number(element.SolidGeometry.SectionNormalOffset); Number(element.SolidGeometry.SectionSplitGap);
                    Text(element.SolidGeometry.SectionColorHex);
                    if (element.SolidGeometry.SectionAnchors != null)
                        foreach (var a in element.SolidGeometry.SectionAnchors) { Number(a.EdgeIndex); Number(a.Parameter); }
                    Number(element.SolidGeometry.StackColumns); Number(element.SolidGeometry.StackRows);
                    Number(element.SolidGeometry.StackLayers);
                    Number((int)element.SolidGeometry.RenderMode); Number(element.SolidGeometry.FillOpacity);
                    Number(element.SolidGeometry.ShowHiddenEdges ? 1 : 0);
                    Text(element.SolidGeometry.BaseColorHex);
                    if (element.SolidGeometry.FaceColors != null)
                        foreach (var fc in element.SolidGeometry.FaceColors) { Number(fc.FaceIndex); Text(fc.ColorHex); }
                    Number(element.SolidGeometry.UnfoldProgress); Number((int)element.SolidGeometry.CubeNetPattern);
                    Number(element.SolidGeometry.ShowThreeViews ? 1 : 0);
                    Number(element.SolidGeometry.ShowVertexLabels ? 1 : 0);
                    Number(element.SolidGeometry.ZoomScale);
                    Number(element.SolidGeometry.OrthographicProjection ? 1 : 0);
                    Number(element.SolidGeometry.HideGroundShadow ? 1 : 0);
                    Number(element.SolidGeometry.ShowSectionCard ? 1 : 0);
                }
                if (element.FunctionGraph != null)
                {
                    Text(element.FunctionGraph.Expression);
                    Number(element.FunctionGraph.XMinimum); Number(element.FunctionGraph.XMaximum);
                    Number(element.FunctionGraph.YMinimum); Number(element.FunctionGraph.YMaximum);
                    Number(element.FunctionGraph.XTick); Number(element.FunctionGraph.YTick);
                    Number(element.FunctionGraph.CoefficientA); Number(element.FunctionGraph.CoefficientB);
                    Number(element.FunctionGraph.CoefficientC);
                    Text(element.FunctionGraph.CurveStateJson);
                    Number(element.FunctionGraph.ShowGrid ? 1 : 0);
                    Number(element.FunctionGraph.ShowAxisTicks ? 1 : 0);
                    Number(element.FunctionGraph.UsePiTicks.HasValue ? (element.FunctionGraph.UsePiTicks.Value ? 1 : 0) : -1);
                }
                Number((int)element.TextVerticalAlignment);
                Number((int)element.TextDirection);
                Effects(element.TextEffects);
                if (element.RichText != null)
                    foreach (var paragraph in element.RichText.Paragraphs)
                    {
                        Number((int)paragraph.Alignment); Number(paragraph.LineSpacing);
                        Number(paragraph.LeftIndent); Number(paragraph.FirstLineIndent); Number((int)paragraph.Marker);
                        foreach (var run in paragraph.Runs)
                        {
                            Text(run.Text); Text(run.FontFamily); Text(run.Color); Number(run.FontSize);
                            Number(run.Bold ? 1 : 0); Number(run.Italic ? 1 : 0);
                            Number(run.Underline ? 1 : 0); Number(run.Strikethrough ? 1 : 0); Number((int)run.Script);
                            Effects(run.Effects);
                        }
                    }
            }
            foreach (BoardStroke stroke in page.Strokes)
            {
                Text(stroke.Id); Text(stroke.Color); Number(stroke.Thickness);
                Number(stroke.PressureSensitive ? 1 : 0); Number(stroke.Points.Count);
                foreach (BoardStrokePoint point in stroke.Points)
                { Number(point.X); Number(point.Y); Number(point.Pressure); }
            }
            Number(page.Exercises?.Count ?? 0);
            if (page.Exercises != null)
                foreach (var exercise in page.Exercises)
                {
                    Number((int)exercise.Kind); Text(exercise.Title); Number(exercise.Theme);
                    foreach (var team in exercise.Teams ?? Enumerable.Empty<string>()) Text(team);
                    foreach (var item in exercise.Items) { Text(item.Prompt); Text(item.Answer); Text(item.Group); }
                    foreach (var word in exercise.Distractors ?? Enumerable.Empty<string>()) Text(word);
                }
            if (page.MatchActivity != null)
                foreach (BoardMatchPair pair in page.MatchActivity.Pairs)
                { Text(pair.Id); Text(pair.Prompt); Text(pair.Answer); }
            if (page.ChoiceActivity != null)
                foreach (BoardChoiceQuestion question in page.ChoiceActivity.Questions)
                {
                    Text(question.Id); Text(question.Prompt); Text(question.CorrectOptionId);
                    foreach (BoardChoiceOption option in question.Options)
                    { Text(option.Id); Text(option.Text); }
                }
            return hash.ToString("X16", CultureInfo.InvariantCulture);
        }

        private void PageButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var pageButton = sender as Button;
            if (pageButton == null) return;
            _pageDragSourceId = pageButton.Tag as string;
            _pageDragStart = e.GetPosition(PageListPanel);
        }

        private void PageButton_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _pageDragSourceId = null;
        }

        private void PageButton_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || string.IsNullOrWhiteSpace(_pageDragSourceId)) return;
            Point current = e.GetPosition(PageListPanel);
            if (Math.Abs(current.X - _pageDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(current.Y - _pageDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            var data = new DataObject("WhiteboardPage", _pageDragSourceId);
            DragDrop.DoDragDrop((DependencyObject)sender, data, DragDropEffects.Move);
            _pageDragSourceId = null;
        }

        private void PageButton_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent("WhiteboardPage") ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        private void PageButton_Drop(object sender, DragEventArgs e)
        {
            var targetButton = sender as Button;
            string sourceId = e.Data.GetData("WhiteboardPage") as string;
            string targetId = targetButton == null ? null : targetButton.Tag as string;
            if (string.IsNullOrWhiteSpace(sourceId) || string.IsNullOrWhiteSpace(targetId)) return;

            var targetPage = _document.Pages.FirstOrDefault(item => item.Id == targetId);
            if (targetPage == null) return;
            int targetIndex = _document.Pages.IndexOf(targetPage);
            bool insertAfter = e.GetPosition(targetButton).Y >= targetButton.ActualHeight / 2;
            ReorderPage(sourceId, targetIndex + (insertAfter ? 1 : 0));
            e.Handled = true;
        }

        private ContextMenu CreatePageContextMenu(string pageId, int pageIndex)
        {
            var menu = new ContextMenu();
            var moveUp = new MenuItem { Header = "上移一页", IsEnabled = pageIndex > 0 };
            moveUp.Click += (sender, args) => ReorderPage(pageId, pageIndex - 1);
            var moveDown = new MenuItem { Header = "下移一页", IsEnabled = pageIndex < _document.Pages.Count - 1 };
            // ReorderPage takes the insertion slot before removing the original page.
            moveDown.Click += (sender, args) => ReorderPage(pageId, pageIndex + 2);
            menu.Items.Add(moveUp);
            menu.Items.Add(moveDown);
            menu.Items.Add(new Separator());
            var duplicate = new MenuItem { Header = "复制页面" };
            duplicate.Click += (sender, args) => DuplicatePage(pageId);
            var rename = new MenuItem { Header = "重命名页面" };
            rename.Click += (sender, args) => RenamePage(pageId);
            var delete = new MenuItem { Header = "删除页面", IsEnabled = _document.Pages.Count > 1 };
            delete.Click += (sender, args) => DeletePage(pageId);
            menu.Items.Add(duplicate);
            menu.Items.Add(rename);
            menu.Items.Add(delete);
            return menu;
        }

        private void AddThumbnailElements(Canvas preview, BoardPage page, double scale)
        {
            foreach (var element in page.Elements)
            {
                FrameworkElement thumbnail;
                if (element.Type == BoardElementType.Video)
                {
                    thumbnail = new Viewbox { Width = element.Width * scale, Height = element.Height * scale, Child = VideoPoster(element) };
                }
                else if (element.Type == BoardElementType.Audio || element.IsExternalResource)
                {
                    thumbnail = new Viewbox { Width = element.Width * scale, Height = element.Height * scale, Child = ResourceVisual(element) };
                }
                else if (element.MindMap != null) thumbnail = new MindMapView(element, GetImageSource, scale);
                else if (element.Type == BoardElementType.Table)
                {
                    thumbnail = new TableSurface(element, scale);
                }
                else if (element.Type == BoardElementType.SolidGeometry)
                {
                    bool thumbDarkBoard = SolidGeometryView.IsDarkColorHex(page.BackgroundColor);
                    thumbnail = new Viewbox
                    {
                        Width = element.Width * scale,
                        Height = element.Height * scale,
                        Child = new SolidGeometryThumbnailView(element.SolidGeometry, element.Width, element.Height, thumbDarkBoard)
                    };
                }
                else if (element.Type == BoardElementType.DynamicGeometry)
                {
                    thumbnail = new Viewbox
                    {
                        Width = element.Width * scale,
                        Height = element.Height * scale,
                        Child = new DynamicGeometryThumbnailView(element.DynamicGeometry)
                    };
                }
                else if (element.Type == BoardElementType.Chart)
                {
                    thumbnail = new Viewbox
                    {
                        Width = element.Width * scale, Height = element.Height * scale,
                        Child = new BoardChartView(element.Chart) { Width = element.Width, Height = element.Height }
                    };
                }
                else if (element.Type == BoardElementType.FunctionGraph)
                {
                    thumbnail = new Viewbox
                    {
                        Width = element.Width * scale, Height = element.Height * scale,
                        Child = FunctionGraphView.ForElement(element)
                    };
                }
                else if (element.Type == BoardElementType.Formula)
                {
                    thumbnail = new Viewbox
                    {
                        Width = element.Width * scale, Height = element.Height * scale,
                        Child = FormulaView.ForElement(element)
                    };
                }
                else if (element.Type == BoardElementType.Text)
                {
                    var textThumbnail = RichTextAdapter.CreateView(element);
                    RichTextAdapter.AlignView(textThumbnail, element);
                    _thumbnailTextVisuals[element.Id] = textThumbnail;
                    thumbnail = new Viewbox
                    {
                        Width = element.Width * scale, Height = element.Height * scale,
                        Child = TextPresentation.Create(element, textThumbnail)
                    };
                }
                else if (element.Type == BoardElementType.Image)
                {
                    thumbnail = new PictureView(GetImageSource(element.AssetId), element.Picture, scale)
                    {
                        Width = element.Width * scale,
                        Height = element.Height * scale
                    };
                }
                else if (element.Type == BoardElementType.Line || element.Type == BoardElementType.Arrow)
                {
                    thumbnail = CreateLineDrawing(element, scale);
                }
                else
                {
                    thumbnail = new VectorView(element, scale);
                }
                if (element.ObjectMask)
                    thumbnail = ObjectMaskView.Placeholder(element.Width * scale, element.Height * scale, element.Rotation);
                thumbnail.RenderTransformOrigin = PivotPoint(element);
                if (Math.Abs(element.Rotation) > .01) thumbnail.RenderTransform = new RotateTransform(element.Rotation);
                Canvas.SetLeft(thumbnail, element.Left * scale);
                Canvas.SetTop(thumbnail, element.Top * scale);
                thumbnail.Opacity = element.Opacity;
                preview.Children.Add(thumbnail);
            }

            foreach (BoardStroke stroke in page.Strokes)
            {
                var thumbnail = CreateStrokeVisual(stroke, scale);
                preview.Children.Add(thumbnail);
            }
        }

        private static Canvas CreateLineDrawing(BoardElement element, double scale)
        {
            double width = Math.Max(1, element.Width * scale);
            double height = Math.Max(1, element.Height * scale);
            var drawing = new Canvas
            {
                Width = width,
                Height = height,
                IsHitTestVisible = false
            };
            Point start = BoardLineGeometryBuilder.GetStart(element, width, height);
            Point end = BoardLineGeometryBuilder.GetEnd(element, width, height);
            var shaft = new Line
            {
                X1 = start.X,
                Y1 = start.Y,
                X2 = end.X,
                Y2 = end.Y,
                Stroke = ToBrush(element.FillColor, Brushes.DarkSlateGray),
                StrokeThickness = Math.Max(0.45, (element.StrokeThickness > 0 ? element.StrokeThickness : 3) * scale),
                StrokeDashArray = GetLineDashArray(element.LineDashStyle),
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                IsHitTestVisible = false
            };
            drawing.Children.Add(shaft);

            AddLineHead(drawing, element, start, end, scale, false, shaft.Stroke, shaft.StrokeThickness);
            AddLineHead(drawing, element, start, end, scale, true, shaft.Stroke, shaft.StrokeThickness);

            return drawing;
        }

        private static DoubleCollection GetLineDashArray(BoardLineDashStyle style)
        {
            return BoardLineGeometryBuilder.GetDashArray(style);
        }

        private static void AddLineHead(Canvas drawing, BoardElement element, Point start, Point end,
            double scale, bool atStart, Brush color, double thickness)
        {
            BoardLineHeadStyle style = atStart ? element.LineStartHead : element.LineEndHead;
            if (style == BoardLineHeadStyle.None) return;
            Geometry geometry = atStart
                ? BoardLineGeometryBuilder.CreateArrowHeadGeometry(end, start, scale, style)
                : BoardLineGeometryBuilder.CreateArrowHeadGeometry(start, end, scale, style);
            if (geometry == Geometry.Empty) return;
            drawing.Children.Add(new ShapePath
            {
                Data = geometry,
                Fill = style == BoardLineHeadStyle.Open ? Brushes.Transparent : color,
                Stroke = color,
                StrokeThickness = Math.Max(0.5, thickness * 0.35),
                StrokeLineJoin = PenLineJoin.Round,
                IsHitTestVisible = false
            });
        }

        private void RenderCanvas()
        {
            EndCellEdit(true);
            EndDivider(false);
            EndCanvasTextEdit();
            var page = ActivePage;
            BoardCanvas.Width = _document.CanvasWidth;
            BoardCanvas.Height = _document.CanvasHeight;
            BoardPageFrame.Width = _document.CanvasWidth;
            BoardPageFrame.Height = _document.CanvasHeight;
            BoardCanvas.Background = CreatePageBackgroundBrush(page);
            if (_isTeachingMode) UpdateTeachingStageBackdrop(page);
            BeginGifRender(page);
            DetachInlineVideo();
            HideGuides();
            BoardCanvas.Children.Clear();
            _playbackVisuals.Clear();
            _playbackObjects.Clear();
            _selectionAdorner = null;
            _selectionFrame = null;
            _rotationHandleLine = null;
            _transformHandles.Clear();
            _textVisuals.Clear();
            _objectMasks.Clear();
            _strokeVisuals.Clear();

            foreach (var element in page.Elements)
            {
                FrameworkElement visual;
                if (element.Type == BoardElementType.Video)
                {
                    visual = VideoVisual(element);
                }
                else if (element.Type == BoardElementType.Audio || element.IsExternalResource)
                {
                    visual = ResourceVisual(element);
                }
                else if (element.Type == BoardElementType.Chart)
                {
                    visual = new BoardChartView(element.Chart) { Width = element.Width, Height = element.Height };
                }
                else if (element.Type == BoardElementType.FunctionGraph)
                {
                    var graphControl = new FunctionGraphControl(element.FunctionGraph, element.Width, element.Height,
                        !element.IsLocked && !_isPreviewMode) { Tag = element.Id };
                    graphControl.ParametersPreviewChanged += FunctionGraphParameters_PreviewChanged;
                    graphControl.ParametersCommitted += FunctionGraphParameters_Committed;
                    graphControl.EditRequested += FunctionGraph_EditRequested;
                    graphControl.BringToFrontRequested += FunctionGraph_BringToFrontRequested;
                    graphControl.CloneRequested += FunctionGraph_CloneRequested;
                    graphControl.DeleteRequested += FunctionGraph_DeleteRequested;
                    visual = new Border
                    {
                        Width = element.Width,
                        Height = element.Height,
                        Background = Brushes.Transparent,
                        BorderBrush = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        ClipToBounds = false,
                        Child = graphControl,
                        Opacity = element.Opacity
                    };
                }
                else if (element.Type == BoardElementType.SolidGeometry)
                {
                    bool isDarkBoard = SolidGeometryView.IsDarkColorHex(ActivePage?.BackgroundColor);
                    var geometryControl = new SolidGeometryControl(element.SolidGeometry,
                        !element.IsLocked && !_isPreviewMode, element.Width, element.Height, isDarkBoard) { Tag = element.Id };
                    geometryControl.RotationStarted += SolidGeometry_RotationStarted;
                    geometryControl.PreviewChanged += SolidGeometry_PreviewChanged;
                    geometryControl.Committed += SolidGeometry_Committed;
                    geometryControl.SnapshotRequested += SolidGeometry_SnapshotRequested;
                    geometryControl.BringToFrontRequested += SolidGeometry_BringToFrontRequested;
                    geometryControl.CloneRequested += SolidGeometry_CloneRequested;
                    geometryControl.DeleteRequested += SolidGeometry_DeleteRequested;
                    bool showChrome = _selectedElementIds.Contains(element.Id) && _activeTool == BoardTool.Select && !_isPreviewMode;
                    double effectiveScale = Math.Max(0.25, _fitScale * _zoom);
                    double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
                    double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
                    double neededBelow = 68.0 / Math.Max(1.0, effectiveScale);
                    bool placeBelow = element.Top + element.Height + neededBelow <= canvasH;
                    geometryControl.SetSelectionChrome(showChrome, placeBelow, effectiveScale, element.Left, element.Width, canvasW);
                    visual = new Border
                    {
                        Width = element.Width,
                        Height = element.Height,
                        Background = Brushes.Transparent,
                        BorderBrush = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        ClipToBounds = false,
                        Child = geometryControl,
                        Opacity = element.Opacity
                    };
                }
                else if (element.Type == BoardElementType.DynamicGeometry)
                {
                    var geometryControl = new DynamicGeometryControl(element.DynamicGeometry,
                        !element.IsLocked && !_isPreviewMode) { Tag = element.Id };
                    geometryControl.PreviewChanged += DynamicGeometry_PreviewChanged;
                    geometryControl.Committed += DynamicGeometry_Committed;
                    visual = new Border
                    {
                        Width = element.Width,
                        Height = element.Height,
                        Background = Brushes.Transparent,
                        BorderBrush = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Child = geometryControl,
                        Opacity = element.Opacity
                    };
                }
                else if (element.Type == BoardElementType.Formula)
                {
                    visual = new Border
                    {
                        Width = element.Width,
                        Height = element.Height,
                        Background = Brushes.Transparent,
                        BorderBrush = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Child = FormulaView.ForElement(element),
                        Opacity = element.Opacity
                    };
                }
                else if (element.Type == BoardElementType.Text)
                {
                    var text = RichTextAdapter.CreateView(element);
                    RichTextAdapter.AlignView(text, element);
                    _textVisuals[element.Id] = text;
                    visual = new Border
                    {
                        Width = element.Width,
                        Height = element.Height,
                        Background = Brushes.Transparent,
                        BorderBrush = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Child = TextPresentation.Create(element, text)
                    };
                    RefreshTextMask(element.Id);
                }
                else if (element.MindMap != null) visual = new MindMapView(element, GetImageSource, 1, MapVisibility(element));
                else if (element.Type == BoardElementType.Table)
                {
                    visual = new TableSurface(element);
                }
                else if (element.Type == BoardElementType.Image)
                {
                    visual = new Border
                    {
                        Width = element.Width,
                        Height = element.Height,
                        Background = Brushes.Transparent,
                        BorderBrush = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Child = new PictureView(GetImageSource(element.AssetId), element.Picture)
                    };
                    BindGif(element, (Border)visual);
                }
                else if (element.Type == BoardElementType.Line || element.Type == BoardElementType.Arrow)
                {
                    visual = new Border
                    {
                        Width = element.Width,
                        Height = element.Height,
                        Background = Brushes.Transparent,
                        BorderBrush = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Child = CreateLineDrawing(element, 1)
                    };
                }
                else visual = new VectorView(element);

                if (element.ObjectMask)
                {
                    var host = new ObjectMaskView(visual, element);
                    _objectMasks[element.Id] = host;
                    RefreshTextMask(element.Id);
                    visual = host;
                }
                visual.Tag = element.Id;
                visual.Opacity = element.Opacity;
                if (Math.Abs(element.Rotation) > 0.01)
                {
                    visual.RenderTransformOrigin = PivotPoint(element);
                    visual.RenderTransform = new RotateTransform(element.Rotation);
                }
                Canvas.SetLeft(visual, element.Left);
                Canvas.SetTop(visual, element.Top);
                Panel.SetZIndex(visual, page.Elements.IndexOf(element));
                visual.MouseLeftButtonDown += Element_MouseLeftButtonDown;
                visual.MouseMove += Element_MouseMove;
                visual.MouseLeftButtonUp += Element_MouseLeftButtonUp;
                visual.LostMouseCapture += Element_LostMouseCapture;
                visual.ContextMenu = CreateElementContextMenu();
                if (_playback != null)
                {
                    _playbackVisuals.Add(element.Id, visual);
                    _playbackObjects.Add(element.Id, element);
                    ApplyPlaybackPose(element, visual, _playback.Pose(element.Id));
                    if (_isTeachingMode && IsPlaybackButton(element)) visual.Cursor = Cursors.Hand;
                }
                BoardCanvas.Children.Add(visual);
            }

            foreach (BoardStroke stroke in page.Strokes)
            {
                ShapePath visual = CreateStrokeVisual(stroke);
                _strokeVisuals[stroke.Id] = visual;
                Panel.SetZIndex(visual, int.MaxValue);
                visual.MouseLeftButtonDown += Stroke_MouseLeftButtonDown;
                visual.MouseMove += Stroke_MouseMove;
                visual.MouseLeftButtonUp += Stroke_MouseLeftButtonUp;
                visual.LostMouseCapture += Stroke_LostMouseCapture;
                visual.ContextMenu = BoardCanvas.ContextMenu;
                BoardCanvas.Children.Add(visual);
            }

            foreach (RulerOverlayControl ruler in _rulerOverlays.ToArray())
            {
                ruler.SetInteractive(_activeTool == BoardTool.Select && !_isPreviewMode);
                ruler.Visibility = _isPreviewMode ? Visibility.Collapsed : Visibility.Visible;
                BoardCanvas.Children.Add(ruler);
                Panel.SetZIndex(ruler, int.MaxValue);
            }
            RenderMathInstrumentOverlays();

            RefreshGifTimer();
            UpdateZoomTransform();
        }

        private void UpdateSelectionPanel()
        {
            CommitSelectedTextEdit();
            var element = FindElement(_selectedElementId);
            List<BoardElement> selectedElements = GetSelectedElements();
            List<BoardStroke> selectedStrokes = GetSelectedStrokes();
            _synchronizingProperties = true;
            var pageBackground = PageBackgroundCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag as string, ActivePage.BackgroundColor, StringComparison.OrdinalIgnoreCase));
            var pageAspect = PageAspectCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag as string, GetPageAspectTag(), StringComparison.Ordinal));
            ElementFillColorLabel.Text = "填充颜色";
            ElementLineWidthRow.Children.OfType<TextBlock>().FirstOrDefault().Text = "线条粗细";
            ElementLineWidthRow.Visibility = Visibility.Collapsed;
            ElementLineDashRow.Visibility = Visibility.Collapsed;
            ElementLineStartHeadRow.Visibility = Visibility.Collapsed;
            ElementLineEndHeadRow.Visibility = Visibility.Collapsed;
            ElementOpacityRow.Visibility = Visibility.Collapsed;
            ElementFontFamilyRow.Visibility = Visibility.Collapsed;
            EditCanvasTextButton.Visibility = Visibility.Collapsed;
            TranslateSelectedTextButton.Visibility = Visibility.Collapsed;
            TextParagraphPanel.Visibility = Visibility.Collapsed;
            ElementLineWidthCombo.SelectedItem = null;
            ElementLineDashCombo.SelectedItem = null;
            ElementLineStartHeadCombo.SelectedItem = null;
            ElementLineEndHeadCombo.SelectedItem = null;
            ElementOpacityTextBox.Text = string.Empty;
            ElementRotationTextBox.Text = string.Empty;
            ElementRotationTextBox.IsEnabled = false;
            PageTitleTextBox.Text = ActivePage.Title ?? string.Empty;
            PageBackgroundCombo.SelectedItem = pageBackground;
            bool hasBackgroundImage = !string.IsNullOrWhiteSpace(ActivePage.BackgroundAssetId);
            PageBackgroundImageButton.Content = hasBackgroundImage ? "更换背景图片" : "添加背景图片";
            ClearPageBackgroundImageButton.IsEnabled = hasBackgroundImage;
            PageAspectCombo.SelectedItem = pageAspect;
            UpdatePicturePanel();
            UpdateShapePanel();
            UpdateTablePanel();
            UpdateMindPanel();
            UpdateChartPanel();
            RotationPivot.SelectedIndex = SingleTarget == null ? -1 : (int)SingleTarget.Pivot;
            RotationPivot.IsEnabled = !_isTeachingMode && SingleTarget?.IsLocked == false;
            ObjectMaskCheckBox.Visibility = !_isTeachingMode && SingleTarget?.SupportsObjectMask == true ? Visibility.Visible : Visibility.Collapsed;
            ObjectMaskCheckBox.IsChecked = SingleTarget?.ObjectMask == true;
            ObjectMaskCheckBox.IsEnabled = SingleTarget?.IsLocked == false;
            if (selectedStrokes.Count > 0)
            {
                PagePropertiesPanel.IsEnabled = false;
                PagePropertiesCard.Visibility = Visibility.Collapsed;
                if (SelectionTypeBanner != null) SelectionTypeBanner.Visibility = Visibility.Visible;
                ElementContentCard.Visibility = Visibility.Visible;
                SelectedTextSectionPanel.Visibility = Visibility.Collapsed;
                SelectedTextBox.Text = string.Empty;
                SelectedTextBox.IsEnabled = false;
                ElementGeometryCard.Visibility = Visibility.Collapsed;
                ElementArrangeCard.Visibility = Visibility.Visible;
                ToggleElementLockButton.Visibility = Visibility.Collapsed;
                SelectedElementTypeText.Text = selectedStrokes.Count == 1
                    ? "笔迹" : selectedStrokes.Count + " 条笔迹已选中";
                ElementAppearancePanel.Visibility = Visibility.Visible;
                ElementFillColorLabel.Text = "笔迹颜色";
                ElementFillColorRow.Visibility = Visibility.Visible;
                ElementLineWidthRow.Visibility = Visibility.Visible;
                ElementLineWidthRow.Children.OfType<TextBlock>().FirstOrDefault().Text = "笔迹粗细";
                ElementLineDashRow.Visibility = Visibility.Collapsed;
                ElementLineStartHeadRow.Visibility = Visibility.Collapsed;
                ElementLineEndHeadRow.Visibility = Visibility.Collapsed;
                ElementFontFamilyRow.Visibility = Visibility.Collapsed;
                ElementTextColorRow.Visibility = Visibility.Collapsed;
                ElementFontSizeRow.Visibility = Visibility.Collapsed;
                TextParagraphPanel.Visibility = Visibility.Collapsed;
                EditCanvasTextButton.Visibility = Visibility.Collapsed;
                TranslateSelectedTextButton.Visibility = Visibility.Collapsed;
                string commonStrokeColor = GetCommonStrokeColor(selectedStrokes);
                ElementFillColorCombo.SelectedItem = commonStrokeColor != null
                    ? ElementFillColorCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(item =>
                        string.Equals(item.Tag as string, commonStrokeColor, StringComparison.OrdinalIgnoreCase))
                    : null;
                double? commonThickness = GetCommonStrokeThickness(selectedStrokes);
                ElementLineWidthCombo.SelectedItem = commonThickness.HasValue
                    ? ElementLineWidthCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(item =>
                        string.Equals(item.Tag as string,
                            commonThickness.Value.ToString("0.##", CultureInfo.InvariantCulture),
                            StringComparison.OrdinalIgnoreCase))
                    : null;
                GroupingSection.Visibility = Visibility.Collapsed;
                AlignmentSection.Visibility = Visibility.Collapsed;
                DistributionSection.Visibility = Visibility.Collapsed;
                LayerSection.Visibility = Visibility.Collapsed;
                ObjectActionsSection.Visibility = Visibility.Visible;
                DeleteSelectedButton.IsEnabled = true;
                DeleteSelectedButton.Content = "删除笔迹";
                ElementGeometryPanel.IsEnabled = false;
                ToggleElementLockButton.IsEnabled = false;
                ElementXTextBox.Text = string.Empty;
                ElementYTextBox.Text = string.Empty;
                ElementWidthTextBox.Text = string.Empty;
                ElementHeightTextBox.Text = string.Empty;
                _textEditOriginal = null;
                _textEditPage = null;
                _textEditElementId = null;
            }
            else if (selectedElements.Count > 1)
            {
                PagePropertiesPanel.IsEnabled = false;
                PagePropertiesCard.Visibility = Visibility.Collapsed;
                if (SelectionTypeBanner != null) SelectionTypeBanner.Visibility = Visibility.Visible;
                ElementGeometryCard.Visibility = Visibility.Collapsed;
                ElementArrangeCard.Visibility = Visibility.Visible;
                ToggleElementLockButton.Visibility = Visibility.Collapsed;
                SelectedElementTypeText.Text = selectedElements.Count + " 个对象已选中";
                SelectedTextLabel.Text = "多选对象";
                SelectedTextSectionPanel.Visibility = Visibility.Collapsed;
                SelectedTextBox.Text = string.Empty;
                SelectedTextBox.IsEnabled = false;
                ElementGeometryPanel.IsEnabled = false;
                bool isLineSelection = selectedElements.All(IsLineElement);
                bool isShapeSelection = selectedElements.All(item => item.IsShape);
                bool supportsFillSelection = isLineSelection || isShapeSelection;
                bool supportsOpacitySelection = selectedElements.All(IsElementOpacityEditable);
                ElementContentCard.Visibility = supportsFillSelection || supportsOpacitySelection
                    ? Visibility.Visible : Visibility.Collapsed;
                ElementAppearancePanel.Visibility = supportsFillSelection || supportsOpacitySelection
                    ? Visibility.Visible : Visibility.Collapsed;
                ElementFillColorLabel.Text = isLineSelection ? "线条颜色" : "填充颜色";
                ElementFillColorRow.Visibility = supportsFillSelection ? Visibility.Visible : Visibility.Collapsed;
                ElementLineWidthRow.Visibility = isLineSelection ? Visibility.Visible : Visibility.Collapsed;
                ElementLineWidthRow.Children.OfType<TextBlock>().FirstOrDefault().Text = "线条粗细";
                ElementLineDashRow.Visibility = isLineSelection ? Visibility.Visible : Visibility.Collapsed;
                ElementLineStartHeadRow.Visibility = isLineSelection ? Visibility.Visible : Visibility.Collapsed;
                ElementLineEndHeadRow.Visibility = isLineSelection ? Visibility.Visible : Visibility.Collapsed;
                ElementTextColorRow.Visibility = Visibility.Collapsed;
                ElementFontSizeRow.Visibility = Visibility.Collapsed;
                TextParagraphPanel.Visibility = Visibility.Collapsed;
                EditCanvasTextButton.Visibility = Visibility.Collapsed;
                TranslateSelectedTextButton.Visibility = Visibility.Collapsed;
                ElementOpacityRow.Visibility = supportsOpacitySelection ? Visibility.Visible : Visibility.Collapsed;
                ElementOpacityTextBox.IsEnabled = !_isTeachingMode;
                string[] commonFillColors = selectedElements.Select(item => item.FillColor)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                ElementFillColorCombo.SelectedItem = supportsFillSelection && commonFillColors.Length == 1
                    ? ElementFillColorCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(item =>
                        string.Equals(item.Tag as string, commonFillColors[0], StringComparison.OrdinalIgnoreCase))
                    : null;
                double? commonElementThickness = GetCommonElementDouble(selectedElements,
                    item => item.StrokeThickness);
                ElementLineWidthCombo.SelectedItem = isLineSelection && commonElementThickness.HasValue
                    ? ElementLineWidthCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(item =>
                        string.Equals(item.Tag as string,
                            commonElementThickness.Value.ToString("0.##", CultureInfo.InvariantCulture),
                            StringComparison.OrdinalIgnoreCase))
                    : null;
                BoardLineDashStyle[] commonDashStyles = selectedElements.Select(item => item.LineDashStyle)
                    .Distinct().ToArray();
                ElementLineDashCombo.SelectedItem = isLineSelection && commonDashStyles.Length == 1
                    ? ElementLineDashCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(item =>
                        string.Equals(item.Tag as string, commonDashStyles[0].ToString(), StringComparison.OrdinalIgnoreCase))
                    : null;
                BoardLineHeadStyle[] commonStartHeads = selectedElements.Select(item => item.LineStartHead)
                    .Distinct().ToArray();
                ElementLineStartHeadCombo.SelectedItem = isLineSelection && commonStartHeads.Length == 1
                    ? ElementLineStartHeadCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(item =>
                        string.Equals(item.Tag as string, commonStartHeads[0].ToString(), StringComparison.OrdinalIgnoreCase))
                    : null;
                BoardLineHeadStyle[] commonEndHeads = selectedElements.Select(item => item.LineEndHead)
                    .Distinct().ToArray();
                ElementLineEndHeadCombo.SelectedItem = isLineSelection && commonEndHeads.Length == 1
                    ? ElementLineEndHeadCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(item =>
                        string.Equals(item.Tag as string, commonEndHeads[0].ToString(), StringComparison.OrdinalIgnoreCase))
                    : null;
                double? commonOpacity = GetCommonElementDouble(selectedElements, item => item.Opacity);
                ElementOpacityTextBox.Text = supportsOpacitySelection && commonOpacity.HasValue
                    ? (commonOpacity.Value * 100).ToString("0.##", CultureInfo.CurrentCulture)
                    : string.Empty;
                ElementTextColorCombo.SelectedItem = null;
                ElementFontSizeCombo.SelectedItem = null;
                ToggleElementLockButton.IsEnabled = false;
                ElementXTextBox.Text = string.Empty;
                ElementYTextBox.Text = string.Empty;
                ElementWidthTextBox.Text = string.Empty;
                ElementHeightTextBox.Text = string.Empty;
                ElementRotationTextBox.Text = string.Empty;
                ElementRotationTextBox.IsEnabled = false;
                DeleteSelectedButton.IsEnabled = true;
                DeleteSelectedButton.Content = "删除对象";
                _textEditOriginal = null;
                _textEditPage = null;
                _textEditElementId = null;
            }
            else if (element == null)
            {
                PagePropertiesPanel.IsEnabled = true;
                PagePropertiesCard.Visibility = Visibility.Visible;
                if (SelectionTypeBanner != null) SelectionTypeBanner.Visibility = Visibility.Collapsed;
                UpdateBoardThemeSwatchHighlights();
                ElementContentCard.Visibility = Visibility.Collapsed;
                ElementGeometryCard.Visibility = Visibility.Collapsed;
                ElementArrangeCard.Visibility = Visibility.Collapsed;
                ToggleElementLockButton.Visibility = Visibility.Collapsed;
                SelectedElementTypeText.Text = "页面属性";
                SelectedTextLabel.Text = "文本内容";
                SelectedTextBox.Text = string.Empty;
                SelectedTextBox.IsEnabled = false;
                ElementGeometryPanel.IsEnabled = false;
                ToggleElementLockButton.IsEnabled = false;
                ToggleElementLockButton.Content = "锁定对象";
                ElementXTextBox.Text = string.Empty;
                ElementYTextBox.Text = string.Empty;
                ElementWidthTextBox.Text = string.Empty;
                ElementHeightTextBox.Text = string.Empty;
                DeleteSelectedButton.IsEnabled = false;
                DeleteSelectedButton.Content = "删除对象";
                ElementAppearancePanel.Visibility = Visibility.Collapsed;
                ElementFillColorCombo.SelectedItem = null;
                ElementTextColorCombo.SelectedItem = null;
                ElementFontSizeCombo.SelectedItem = null;
                _textEditOriginal = null;
                _textEditPage = null;
                _textEditElementId = null;
            }
            else
            {
                PagePropertiesPanel.IsEnabled = false;
                PagePropertiesCard.Visibility = Visibility.Collapsed;
                if (SelectionTypeBanner != null) SelectionTypeBanner.Visibility = Visibility.Visible;
                ElementContentCard.Visibility = Visibility.Visible;
                ElementGeometryCard.Visibility = Visibility.Visible;
                ElementArrangeCard.Visibility = Visibility.Visible;
                ToggleElementLockButton.Visibility = Visibility.Visible;
                string elementType = element.Type == BoardElementType.Text
                    ? "文字对象"
                    : element.Type == BoardElementType.FunctionGraph ? "函数图像"
                    : element.Type == BoardElementType.Chart ? "统计图表"
                    : element.Type == BoardElementType.DynamicGeometry ? "动态几何"
                    : element.Type == BoardElementType.SolidGeometry ? "立体几何"
                    : element.Type == BoardElementType.Formula ? "公式对象"
                    : element.MindMap != null ? "树形思维导图"
                    : element.Type == BoardElementType.Table ? "表格对象"
                    : element.Type == BoardElementType.Image ? "图片对象"
                    : element.Type == BoardElementType.Audio ? "音频对象"
                    : element.Type == BoardElementType.Video ? "视频对象"
                    : element.Type == BoardElementType.Attachment ? "课件附件"
                    : element.Type == BoardElementType.WebLink ? "网页链接"
                    : element.Type == BoardElementType.Vector ? VectorNames[(int)element.Vector.Kind]
                    : element.Type == BoardElementType.Ellipse ? "椭圆对象"
                    : element.Type == BoardElementType.Line ? "直线对象"
                    : element.Type == BoardElementType.Arrow ? "箭头对象" : "矩形对象";
                SelectedElementTypeText.Text = elementType + (element.IsLocked ? "（已锁定）" : string.Empty);
                bool isText = element.Type == BoardElementType.Text;
                bool isFormula = element.Type == BoardElementType.Formula;
                bool isFunctionGraph = element.Type == BoardElementType.FunctionGraph;
                ElementFontFamilyRow.Visibility = isText ? Visibility.Visible : Visibility.Collapsed;
                EditCanvasTextButton.Visibility = isText || isFormula || isFunctionGraph ? Visibility.Visible : Visibility.Collapsed;
                TranslateSelectedTextButton.Visibility = isText || element.IsClosedShape ? Visibility.Visible : Visibility.Collapsed;
                TranslateSelectedTextButton.IsEnabled = CanTranslateElement(element);
                EditCanvasTextButton.Content = isFormula ? "编辑公式" : isFunctionGraph ? "编辑函数图像" : "在画布中编辑";
                EditCanvasTextButton.ToolTip = isFormula ? "打开公式编辑器修改分数、根式和上下标。" :
                    isFunctionGraph ? "修改函数表达式、坐标范围和刻度。" :
                    "双击文本框或按 F2 也可编辑；Esc 或 Ctrl+Enter 完成编辑";
                TextParagraphPanel.Visibility = isText ? Visibility.Visible : Visibility.Collapsed;
                if (isText)
                {
                    SyncTextEffectControls(element);
                    string family = element.FontFamily ?? BoardElement.DefaultFontFamily;
                    if (!ElementFontFamilyCombo.Items.Contains(family)) ElementFontFamilyCombo.Items.Add(family);
                    ElementFontFamilyCombo.SelectedItem = family;
                    ElementBoldCheckBox.IsChecked = element.IsBold;
                    ElementItalicCheckBox.IsChecked = element.IsItalic;
                    BoardTextRun firstStyle = (element.RichText ?? BoardRichText.FromPlainText(element)).Paragraphs[0].Runs[0];
                    ElementUnderlineCheckBox.IsChecked = firstStyle.Underline;
                    ElementStrikeCheckBox.IsChecked = firstStyle.Strikethrough;
                    TextVerticalCombo.SelectedIndex = (int)element.TextVerticalAlignment;
                    TextLineSpacingCombo.SelectedItem = TextLineSpacingCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i =>
                        (string)i.Tag == (element.RichText?.Paragraphs[0].LineSpacing ?? 1).ToString("0.##", CultureInfo.InvariantCulture));
                }
                bool isTable = element.Type == BoardElementType.Table;
                bool isShape = element.IsShape;
                bool hasLabel = element.IsClosedShape;
                bool isLine = element.Type == BoardElementType.Line || element.Type == BoardElementType.Arrow;
                bool supportsOpacity = IsElementOpacityEditable(element);
                SelectedTextSectionPanel.Visibility = isText || hasLabel || isFormula || isFunctionGraph
                    ? Visibility.Visible : Visibility.Collapsed;
                ElementContentCard.Visibility = isText || isTable || isShape || isLine || supportsOpacity
                    ? Visibility.Visible : Visibility.Collapsed;
                SelectedTextLabel.Text = isText ? "文本内容" : isFormula ? "公式" :
                    isFunctionGraph ? "函数图像" : "形状内文字";
                SelectedTextBox.IsEnabled = hasLabel && !element.IsLocked && !_isTeachingMode;
                SelectedTextBox.Visibility = hasLabel ? Visibility.Visible : Visibility.Collapsed;
                SelectedTextBox.ToolTip = isText ? "双击画布文本框编辑，选中文字后可单独设置格式。"
                    : "输入形状内的文字，可换行。";
                SelectedTextBox.Text = isText || hasLabel ? (element.Content ?? string.Empty) : string.Empty;
                ElementAppearancePanel.Visibility = isShape || isLine || isText || isFormula || isFunctionGraph || isTable || supportsOpacity
                    ? Visibility.Visible : Visibility.Collapsed;
                ElementFillColorLabel.Text = isLine || element.Vector?.IsOpen == true ? "线条颜色" : "填充颜色";
                ElementFillColorRow.Visibility = isShape || isLine ? Visibility.Visible : Visibility.Collapsed;
                ElementLineWidthRow.Visibility = isLine || element.Vector?.IsOpen == true ? Visibility.Visible : Visibility.Collapsed;
                ElementLineDashRow.Visibility = isLine ? Visibility.Visible : Visibility.Collapsed;
                ElementLineStartHeadRow.Visibility = isLine ? Visibility.Visible : Visibility.Collapsed;
                ElementLineEndHeadRow.Visibility = isLine ? Visibility.Visible : Visibility.Collapsed;
                ElementOpacityRow.Visibility = supportsOpacity ? Visibility.Visible : Visibility.Collapsed;
                ElementOpacityTextBox.Text = supportsOpacity
                    ? (element.Opacity * 100).ToString("0.##", CultureInfo.CurrentCulture)
                    : string.Empty;
                ElementOpacityTextBox.IsEnabled = supportsOpacity && !_isTeachingMode && !element.IsLocked;
                ElementTextColorRow.Visibility = isText || isFormula || isTable || hasLabel ? Visibility.Visible : Visibility.Collapsed;
                ElementFontSizeRow.Visibility = isText || isFormula || isTable || hasLabel ? Visibility.Visible : Visibility.Collapsed;
                ElementFillColorCombo.SelectedItem = ElementFillColorCombo.Items.OfType<ComboBoxItem>()
                    .FirstOrDefault(item => string.Equals(item.Tag as string, element.FillColor,
                        StringComparison.OrdinalIgnoreCase));
                ElementTextColorCombo.SelectedItem = ElementTextColorCombo.Items.OfType<ComboBoxItem>()
                    .FirstOrDefault(item => string.Equals(item.Tag as string, element.TextColor,
                        StringComparison.OrdinalIgnoreCase));
                string fontSizeTag = element.FontSize.ToString("0.##", CultureInfo.InvariantCulture);
                ElementFontSizeCombo.SelectedItem = ElementFontSizeCombo.Items.OfType<ComboBoxItem>()
                    .FirstOrDefault(item => string.Equals(item.Tag as string, fontSizeTag,
                        StringComparison.OrdinalIgnoreCase));
                string lineWidthTag = element.StrokeThickness.ToString("0.##", CultureInfo.InvariantCulture);
                ElementLineWidthCombo.SelectedItem = ElementLineWidthCombo.Items.OfType<ComboBoxItem>()
                    .FirstOrDefault(item => string.Equals(item.Tag as string, lineWidthTag,
                        StringComparison.OrdinalIgnoreCase));
                ElementLineDashCombo.SelectedItem = ElementLineDashCombo.Items.OfType<ComboBoxItem>()
                    .FirstOrDefault(item => string.Equals(item.Tag as string, element.LineDashStyle.ToString(),
                        StringComparison.OrdinalIgnoreCase));
                ElementLineStartHeadCombo.SelectedItem = ElementLineStartHeadCombo.Items.OfType<ComboBoxItem>()
                    .FirstOrDefault(item => string.Equals(item.Tag as string, element.LineStartHead.ToString(),
                        StringComparison.OrdinalIgnoreCase));
                ElementLineEndHeadCombo.SelectedItem = ElementLineEndHeadCombo.Items.OfType<ComboBoxItem>()
                    .FirstOrDefault(item => string.Equals(item.Tag as string, element.LineEndHead.ToString(),
                        StringComparison.OrdinalIgnoreCase));
                ElementGeometryPanel.IsEnabled = !element.IsLocked;
                ElementRotationTextBox.Text = element.Rotation.ToString("0.##", CultureInfo.CurrentCulture);
                ElementRotationTextBox.IsEnabled = !element.IsLocked && !_isTeachingMode;
                ToggleElementLockButton.IsEnabled = !_isTeachingMode;
                ToggleElementLockButton.Content = element.IsLocked ? "解锁对象" : "锁定对象";
                ElementXTextBox.Text = element.Left.ToString("0.##", CultureInfo.CurrentCulture);
                ElementYTextBox.Text = element.Top.ToString("0.##", CultureInfo.CurrentCulture);
                ElementWidthTextBox.Text = element.Width.ToString("0.##", CultureInfo.CurrentCulture);
                ElementHeightTextBox.Text = element.Height.ToString("0.##", CultureInfo.CurrentCulture);
                bool fixedGeometrySize = element.Type == BoardElementType.DynamicGeometry;
                ElementWidthTextBox.IsEnabled = !element.IsLocked && !fixedGeometrySize;
                ElementHeightTextBox.IsEnabled = !element.IsLocked && !fixedGeometrySize;
                DeleteSelectedButton.IsEnabled = true;
                DeleteSelectedButton.Content = "删除对象";
                _textEditOriginal = isText || hasLabel ? (element.Content ?? string.Empty) : null;
                _textEditRichOriginal = isText ? element.RichText?.Clone() : null;
                _textEditOriginalWidth = element.Width;
                _textEditOriginalHeight = element.Height;
                _textEditPage = isText || hasLabel ? ActivePage : null;
                _textEditElementId = isText || hasLabel ? element.Id : null;
            }
            CopySelectedButton.IsEnabled = (selectedElements.Count > 0 || selectedStrokes.Count > 0) && !_isTeachingMode;
            PasteElementButton.IsEnabled = !_isTeachingMode;
            int selectedIndex = selectedElements.Count == 1 ? ActivePage.Elements.IndexOf(element) : -1;
            bool canArrange = selectedIndex >= 0 && !_isTeachingMode;
            ToggleGroupingButton.IsEnabled = selectedElements.Count > 1 && !_isTeachingMode;
            ToggleGroupingButton.Content = IsCompleteGroup(ActivePage, selectedElements) ? "取消组合" : "组合对象";
            bool canAlign = selectedElements.Count > 1 && !_isTeachingMode && !selectedElements.Any(item => item.IsLocked);
            bool canDistribute = selectedElements.Count > 2 && !_isTeachingMode && !selectedElements.Any(item => item.IsLocked);
            GroupingSection.Visibility = selectedElements.Count > 1
                ? Visibility.Visible : Visibility.Collapsed;
            AlignmentSection.Visibility = canAlign ? Visibility.Visible : Visibility.Collapsed;
            DistributionSection.Visibility = canDistribute ? Visibility.Visible : Visibility.Collapsed;
            LayerSection.Visibility = selectedElements.Count == 1
                ? Visibility.Visible : Visibility.Collapsed;
            AlignLeftButton.IsEnabled = canAlign;
            AlignCenterHorizontalButton.IsEnabled = canAlign;
            AlignRightButton.IsEnabled = canAlign;
            AlignTopButton.IsEnabled = canAlign;
            AlignCenterVerticalButton.IsEnabled = canAlign;
            AlignBottomButton.IsEnabled = canAlign;
            DistributeHorizontalButton.IsEnabled = canDistribute;
            DistributeVerticalButton.IsEnabled = canDistribute;
            MoveLayerForwardButton.IsEnabled = canArrange && selectedIndex < ActivePage.Elements.Count - 1;
            MoveLayerToFrontButton.IsEnabled = canArrange && selectedIndex < ActivePage.Elements.Count - 1;
            MoveLayerBackwardButton.IsEnabled = canArrange && selectedIndex > 0;
            MoveLayerToBackButton.IsEnabled = canArrange && selectedIndex > 0;
            _synchronizingProperties = false;
            SyncTextFormatControls();
            RefreshAnimationInspector();
            RefreshMediaSettings();
            RefreshExternalResource();
            UpdateCanvasTextQuickBar();
        }

        private void UpdateElementSelectionVisuals()
        {
            if (_selectionAdorner != null)
                BoardCanvas.Children.Remove(_selectionAdorner);
            _selectionAdorner = null;
            _selectionFrame = null;
            _rotationHandleLine = null;
            _transformHandles.Clear();

            foreach (FrameworkElement visual in BoardCanvas.Children)
            {
                var element = FindElement(visual.Tag as string);
                if (element == null) continue;
                bool selected = _selectedElementIds.Contains(element.Id);
                if (element.Type == BoardElementType.Line || element.Type == BoardElementType.Arrow)
                {
                    var border = visual as Border;
                    if (border != null)
                    {
                        border.BorderBrush = Brushes.Transparent;
                        border.BorderThickness = new Thickness(0);
                    }
                }
                else if (element.Type == BoardElementType.FunctionGraph)
                {
                    var border = visual as Border;
                    if (border != null)
                    {
                        border.BorderBrush = Brushes.Transparent;
                        border.BorderThickness = new Thickness(0);
                        if (border.Child is FunctionGraphControl fgControl)
                        {
                            bool showChrome = selected && _activeTool == BoardTool.Select && !_isPreviewMode && _selectedElementIds.Count == 1;
                            double effectiveScale = Math.Max(0.25, _fitScale * _zoom);
                            double neededBelow = 68.0 / Math.Max(1.0, effectiveScale);
                            bool placeBelow = element.Top + element.Height + neededBelow <= (_document?.CanvasHeight > 100 ? _document.CanvasHeight : 540);
                            fgControl.SetSelectionChrome(showChrome, placeBelow, effectiveScale);
                        }
                    }
                }
                else if (element.Type == BoardElementType.SolidGeometry)
                {
                    var border = visual as Border;
                    if (border != null)
                    {
                        border.BorderBrush = Brushes.Transparent;
                        border.BorderThickness = new Thickness(0);
                        if (border.Child is SolidGeometryControl solidControl)
                        {
                            bool showChrome = selected && _activeTool == BoardTool.Select && !_isPreviewMode && _selectedElementIds.Count == 1;
                            double effectiveScale = Math.Max(0.25, _fitScale * _zoom);
                            double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
                            double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
                            double neededBelow = 68.0 / Math.Max(1.0, effectiveScale);
                            bool placeBelow = element.Top + element.Height + neededBelow <= canvasH;
                            solidControl.SetSelectionChrome(showChrome, placeBelow, effectiveScale, element.Left, element.Width, canvasW);
                        }
                    }
                }
                else
                {
                    var border = visual as Border;
                    if (border != null)
                    {
                        border.BorderBrush = selected ? (Brush)FindResource("AccentBrush") :
                            element.Type == BoardElementType.Text || element.Type == BoardElementType.Image
                                ? Brushes.Transparent : Brushes.SlateGray;
                        border.BorderThickness = selected ? new Thickness(2) :
                            element.Type == BoardElementType.Text || element.Type == BoardElementType.Image
                                ? new Thickness(0) : new Thickness(1);
                    }
                }
            }

            var selectedElements = GetSelectedElements();
            var selectedElement = selectedElements.Count == 1 ? selectedElements[0] : null;
            if (selectedElement != null && _activeTool == BoardTool.Select)
            {
                if (_playback == null) CreateSelectionAdorner(selectedElement);
                else if (!_playback.Pose(selectedElement.Id).Hidden)
                {
                    CreateSelectionAdorner(selectedElement);
                    _selectionAdorner.RenderTransform = _playbackVisuals[selectedElement.Id].RenderTransform;
                }
            }
            else if (selectedElements.Count == 0 && _activeTool == BoardTool.Select)
            {
                List<BoardStroke> selectedStrokes = GetSelectedStrokes();
                if (selectedStrokes.Count > 0)
                    CreateStrokeSelectionAdorner(selectedStrokes);
            }
        }

        private void CreateStrokeSelectionAdorner(List<BoardStroke> strokes)
        {
            _strokeSelectionBounds = GetStrokeBounds(strokes);
            var adorner = new Canvas
            {
                Width = Math.Max(1, _strokeSelectionBounds.Width),
                Height = Math.Max(1, _strokeSelectionBounds.Height),
                ClipToBounds = false,
                IsHitTestVisible = false
            };
            _selectionAdorner = adorner;
            Canvas.SetLeft(adorner, _strokeSelectionBounds.Left);
            Canvas.SetTop(adorner, _strokeSelectionBounds.Top);
            _selectionFrame = new Border
            {
                Width = Math.Max(1, _strokeSelectionBounds.Width),
                Height = Math.Max(1, _strokeSelectionBounds.Height),
                BorderBrush = (Brush)FindResource("AccentBrush"),
                BorderThickness = new Thickness(1.5),
                Background = Brushes.Transparent,
                IsHitTestVisible = false
            };
            adorner.Children.Add(_selectionFrame);
            Panel.SetZIndex(adorner, int.MaxValue);
            BoardCanvas.Children.Add(adorner);
        }

        private void CreateSelectionAdorner(BoardElement element)
        {
            var adorner = new Canvas
            {
                Width = element.Width,
                Height = element.Height,
                RenderTransformOrigin = PivotPoint(element),
                RenderTransform = Math.Abs(element.Rotation) < 0.01
                    ? Transform.Identity : new RotateTransform(element.Rotation),
                ClipToBounds = false
            };
            _selectionAdorner = adorner;
            Canvas.SetLeft(adorner, element.Left);
            Canvas.SetTop(adorner, element.Top);

            _selectionFrame = new Border
            {
                Width = element.Width,
                Height = element.Height,
                BorderBrush = (Brush)FindResource("AccentBrush"),
                BorderThickness = new Thickness(1.5),
                Background = Brushes.Transparent,
                IsHitTestVisible = false
            };
            adorner.Children.Add(_selectionFrame);

            if (!element.IsLocked && !HasPlaybackTransform(element.Id))
            {
                _rotationHandleLine = new Line
                {
                    X1 = element.Width / 2,
                    Y1 = -19,
                    X2 = element.Width / 2,
                    Y2 = 0,
                    Stroke = (Brush)FindResource("AccentBrush"),
                    StrokeThickness = 1.5,
                    IsHitTestVisible = false
                };
                adorner.Children.Add(_rotationHandleLine);

                if (element.Type != BoardElementType.DynamicGeometry)
                {
                    AddTransformHandle(adorner, TransformHandleKind.NorthWest, Cursors.SizeNWSE);
                    AddTransformHandle(adorner, TransformHandleKind.North, Cursors.SizeNS);
                    AddTransformHandle(adorner, TransformHandleKind.NorthEast, Cursors.SizeNESW);
                    AddTransformHandle(adorner, TransformHandleKind.East, Cursors.SizeWE);
                    AddTransformHandle(adorner, TransformHandleKind.SouthEast, Cursors.SizeNWSE);
                    AddTransformHandle(adorner, TransformHandleKind.South, Cursors.SizeNS);
                    AddTransformHandle(adorner, TransformHandleKind.SouthWest, Cursors.SizeNESW);
                    AddTransformHandle(adorner, TransformHandleKind.West, Cursors.SizeWE);
                }
                AddTransformHandle(adorner, TransformHandleKind.Rotate, Cursors.Hand);
                PositionTransformHandles(element.Width, element.Height);
            }
            if (IsTeachingClone(element)) AddCloneDeleteButton(adorner, element);
            Panel.SetZIndex(adorner, int.MaxValue);
            BoardCanvas.Children.Add(adorner);
        }

        private void AddTransformHandle(Canvas adorner, TransformHandleKind kind, Cursor cursor)
        {
            double size = kind == TransformHandleKind.Rotate ? 14 : 12;
            var handle = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = Brushes.White,
                Stroke = (Brush)FindResource("AccentBrush"),
                StrokeThickness = 1.5,
                Cursor = cursor,
                Tag = kind,
                ToolTip = kind == TransformHandleKind.Rotate ? "拖动旋转对象" : "拖动调整对象大小"
            };
            handle.MouseLeftButtonDown += TransformHandle_MouseLeftButtonDown;
            handle.MouseMove += TransformHandle_MouseMove;
            handle.MouseLeftButtonUp += TransformHandle_MouseLeftButtonUp;
            handle.LostMouseCapture += TransformHandle_LostMouseCapture;
            adorner.Children.Add(handle);
            _transformHandles.Add(kind, handle);
        }

        private BoardElement FindElement(string elementId)
        {
            if (string.IsNullOrWhiteSpace(elementId)) return null;
            return ActivePage.Elements.FirstOrDefault(item => item.Id == elementId);
        }

        private List<BoardElement> GetSelectedElements()
        {
            if (_document == null || string.IsNullOrWhiteSpace(_activePageId)) return new List<BoardElement>();
            BoardPage page = _document.Pages.FirstOrDefault(item => item.Id == _activePageId);
            return page == null
                ? new List<BoardElement>()
                : page.Elements.Where(item => _selectedElementIds.Contains(item.Id)).ToList();
        }

        private List<BoardStroke> GetSelectedStrokes()
        {
            if (_document == null || string.IsNullOrWhiteSpace(_activePageId)) return new List<BoardStroke>();
            BoardPage page = _document.Pages.FirstOrDefault(item => item.Id == _activePageId);
            return page == null
                ? new List<BoardStroke>()
                : page.Strokes.Where(item => _selectedStrokeIds.Contains(item.Id)).ToList();
        }

        private void SelectOnly(string elementId)
        {
            ClearSelectedStrokes();
            _selectedElementIds.Clear();
            _selectedElementId = elementId;
            if (!string.IsNullOrWhiteSpace(elementId))
                _selectedElementIds.Add(elementId);
        }

        private void SelectMany(IEnumerable<BoardElement> elements, string primaryElementId)
        {
            ClearSelectedStrokes();
            _selectedElementIds.Clear();
            List<BoardElement> selection = (elements ?? Enumerable.Empty<BoardElement>())
                .Where(element => element != null).ToList();
            foreach (BoardElement element in selection)
                if (element != null) _selectedElementIds.Add(element.Id);
            _selectedElementId = _selectedElementIds.Contains(primaryElementId)
                ? primaryElementId : selection.LastOrDefault()?.Id;
        }

        private void SelectStrokes(IEnumerable<BoardStroke> strokes, string primaryStrokeId)
        {
            _selectedElementIds.Clear();
            _selectedElementId = null;
            _selectedStrokeIds.Clear();
            List<BoardStroke> selection = (strokes ?? Enumerable.Empty<BoardStroke>())
                .Where(stroke => stroke != null).ToList();
            foreach (BoardStroke stroke in selection)
                _selectedStrokeIds.Add(stroke.Id);
            _selectedStrokeId = _selectedStrokeIds.Contains(primaryStrokeId)
                ? primaryStrokeId : selection.LastOrDefault()?.Id;
        }

        private void ClearSelectedStrokes()
        {
            _selectedStrokeIds.Clear();
            _selectedStrokeId = null;
        }

        private static BoardPage ClonePage(BoardPage source, string title, bool preserveIds = false)
        {
            var clone = BoardPage.Create(title);
            if (preserveIds) clone.Id = source.Id;
            clone.BackgroundColor = source.BackgroundColor;
            clone.BackgroundAssetId = source.BackgroundAssetId;
            clone.MatchActivity = source.MatchActivity == null ? null : source.MatchActivity.Clone();
            clone.ChoiceActivity = source.ChoiceActivity == null ? null : source.ChoiceActivity.Clone();
            clone.Exercises = source.Exercises?.Select(exercise => exercise.Clone()).ToList();
            clone.PoemPractice = source.PoemPractice?.Clone();
            clone.EnglishPractice = source.EnglishPractice?.Clone();
            clone.Transition = source.Transition;
            var idMap = preserveIds ? null : source.Elements.ToDictionary(e => e.Id, e => Guid.NewGuid().ToString("N"));
            foreach (var item in source.Elements)
            {
                var copy = CloneElement(item, preserveIds ? item.Id : idMap[item.Id]);
                if (!preserveIds) copy.Interaction?.Remap(idMap, source.Id, clone.Id);
                clone.Elements.Add(copy);
            }
            clone.Animations = source.Animations.Select(a => a.Clone(idMap)).ToList();
            foreach (var stroke in source.Strokes ?? new List<BoardStroke>())
                clone.Strokes.Add(CloneStroke(stroke, preserveIds ? stroke.Id : Guid.NewGuid().ToString("N")));
            return clone;
        }

        private static BoardElement CloneElement(BoardElement source, string id)
        {
            return new BoardElement
            {
                Id = id,
                Type = source.Type,
                Left = source.Left,
                Top = source.Top,
                Width = source.Width,
                Height = source.Height,
                Rotation = source.Rotation,
                Pivot = source.Pivot,
                Opacity = source.Opacity,
                Content = source.Content,
                FlashcardPayload = source.FlashcardPayload,
                FillColor = source.FillColor,
                TextColor = source.TextColor,
                FontSize = source.FontSize,
                FontFamily = source.FontFamily,
                IsBold = source.IsBold,
                IsItalic = source.IsItalic,
                RichText = source.RichText?.Clone(),
                TextVerticalAlignment = source.TextVerticalAlignment,
                TextDirection = source.TextDirection,
                TextEffects = source.TextEffects?.Clone(),
                Interaction = source.Interaction?.Clone(),
                InitiallyHidden = source.InitiallyHidden,
                MediaSettings = source.MediaSettings?.Clone(),
                Picture = source.Picture?.Clone(),
                ObjectMask = source.ObjectMask,
                Vector = source.Vector?.Clone(),
                Appearance = source.Appearance?.Clone(),
                Table = source.Table?.Clone(),
                Chart = source.Chart?.Clone(),
                MindMap = source.MindMap?.Clone(),
                FunctionGraph = source.FunctionGraph?.Clone(),
                DynamicGeometry = source.DynamicGeometry?.Clone(),
                SolidGeometry = source.SolidGeometry?.Clone(),
                StrokeThickness = source.StrokeThickness,
                LineStartX = source.LineStartX,
                LineStartY = source.LineStartY,
                LineEndX = source.LineEndX,
                LineEndY = source.LineEndY,
                LineDashStyle = source.LineDashStyle,
                LineStartHead = source.LineStartHead,
                LineEndHead = source.LineEndHead,
                AssetId = source.AssetId,
                IsLocked = source.IsLocked,
                GroupId = source.GroupId
            };
        }

        private static BoardAsset CloneAsset(BoardAsset source)
        {
            return new BoardAsset
            {
                Id = source.Id,
                FileName = source.FileName,
                ContentType = source.ContentType,
                Data = (byte[])source.Data.Clone()
            };
        }

        private static bool AssetsMatch(BoardAsset first, BoardAsset second)
        {
            return first.ContentType == second.ContentType && first.Data != null && second.Data != null &&
                first.Data.SequenceEqual(second.Data);
        }

        private static double Clamp(double value, double minimum, double maximum)
        {
            return Math.Max(minimum, Math.Min(value, Math.Max(minimum, maximum)));
        }

        private static Brush ToBrush(string value, Brush fallback)
        {
            try
            {
                return (Brush)new BrushConverter().ConvertFromString(value);
            }
            catch
            {
                return fallback;
            }
        }

        private Brush CreatePageBackgroundBrush(BoardPage page)
        {
            BitmapImage image = page == null ? null : GetImageSource(page.BackgroundAssetId);
            if (image != null)
            {
                return new ImageBrush(image)
                {
                    Stretch = Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = AlignmentY.Center
                };
            }
            return ToBrush(page == null ? null : page.BackgroundColor, Brushes.White);
        }

        private BitmapImage GetImageSource(string assetId)
        {
            BitmapImage image;
            if (_imageSources.TryGetValue(assetId ?? string.Empty, out image))
                return image;

            var asset = _document.Assets.FirstOrDefault(item => item.Id == assetId);
            if (asset == null) return null;
            image = DecodeImage(asset.Data);
            _imageSources[asset.Id] = image;
            return image;
        }

        private void UpdateHeader()
        {
            if (_document == null) return;
            DocumentNameText.Text = _document.Title;
            DocumentNameButton.ToolTip = "点击重命名课件：" + _document.Title;
            SaveStateText.Text = _isDirty
                ? "有未保存更改"
                : _lastAutoSaveTime.HasValue
                    ? "恢复副本已自动保存 " + _lastAutoSaveTime.Value.ToString("HH:mm")
                    : _documentPath == null
                        ? _isRecoveredDocument ? "已恢复，尚未另存为" : "尚未保存"
                        : "已保存";
            SaveStateText.ToolTip = null;
            Title = _document.Title + " - Whiteboard";
            UpdateStatusBar();
        }

        private void UpdateStatusBar()
        {
            if (_document == null || _document.Pages == null || _document.Pages.Count == 0) return;

            int pageIndex = _document.Pages.FindIndex(item => item.Id == _activePageId);
            PagePositionText.Text = "第 " + (pageIndex + 1) + " 页 / 共 " + _document.Pages.Count + " 页";
            string aspect = GetPageAspectTag();
            CanvasAspectStatusText.Text = "比例 " + (string.IsNullOrWhiteSpace(aspect) ? "自定义" : aspect);
            ZoomStatusText.Text = "缩放 " + Math.Round(_zoom * 100).ToString("0") + "%";
            BottomSaveStateText.Text = SaveStateText.Text;
            BottomSaveStateText.ToolTip = SaveStateText.ToolTip;
            UpdateSaveIndicators();
        }

        private void UpdateSaveIndicators()
        {
            string text = SaveStateText.Text ?? string.Empty;
            Brush brush;
            if (text.Contains("失败") || text.Contains("未应用"))
                brush = (Brush)FindResource("DangerBrush");
            else if (text.Contains("尚未保存") || text.Contains("已恢复"))
                brush = (Brush)FindResource("TertiaryTextBrush");
            else if (_isDirty)
                brush = (Brush)FindResource("WarningBrush");
            else
                brush = (Brush)FindResource("SuccessBrush");
            if (SaveStateDot != null) SaveStateDot.Fill = brush;
            if (BottomSaveStateDot != null) BottomSaveStateDot.Fill = brush;
        }

        private void RememberCurrentDocument()
        {
            if (string.IsNullOrWhiteSpace(_documentPath)) return;
            try
            {
                _recentDocumentStore.Add(_documentPath);
            }
            catch (Exception exception)
            {
                ApplicationLog.Error("Failed to update the recent courseware list.", exception);
                SaveStateText.ToolTip = "最近课件列表暂时无法更新：" + exception.Message;
            }
        }

        private static string MakeSafeFileName(string title)
        {
            string safe = title ?? "未命名课件";
            foreach (char invalid in System.IO.Path.GetInvalidFileNameChars())
                safe = safe.Replace(invalid, '_');
            return string.IsNullOrWhiteSpace(safe) ? "未命名课件" : safe;
        }

        private enum BoardTool
        {
            Select,
            Pen,
            Highlighter,
            Eraser,
            PartialEraser,
            Line,
            Arrow
        }

        private enum TransformHandleKind
        {
            None,
            NorthWest,
            North,
            NorthEast,
            East,
            SouthEast,
            South,
            SouthWest,
            West,
            Rotate
        }

        private sealed class ErasedStrokeRecord
        {
            public ErasedStrokeRecord(BoardStroke stroke, int index)
            {
                Stroke = stroke;
                Index = index;
            }

            public BoardStroke Stroke { get; private set; }
            public int Index { get; private set; }
        }
    }
}
