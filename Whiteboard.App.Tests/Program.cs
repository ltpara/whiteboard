using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static class Program
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly List<MainWindow> Windows = new List<MainWindow>();
        private static string _directory;

        [STAThread]
        private static int Main(string[] args)
        {
            _directory = Path.Combine(Path.GetTempPath(), "Whiteboard-App-Tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            var app = new App();
            app.InitializeComponent();
            System.Threading.SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            try
            {
                AutosavedDraftRequiresConfirmationBeforeNewDocument();
                SavingRecoveredDraftClearsTheLeavePrompt();
                AspectChangesPreserveInkAcrossPagesAndUndo();
                PngRenderingExcludesSelectionAndRestoresIt();
                AutosavePreservesOriginalAndCanceledNavigationKeepsRecovery();
                PageAndObjectCommandsRoundTripThroughHistory();
                InkGesturesAndErasingSupportUndo();
                BackgroundRecoveryDoesNotLoseConcurrentEdits();
                ThumbnailCacheTracksEditsUndoAndPageSize();
                ImageInsertionUndoPreservesAssets();
                MatchActivitySelectionDoesNotRevealAnswers();
                CompactLayoutAndTeachingToolbarRemainUsable();
                if (args.Contains("--benchmark")) MeasureEditorRefresh();
                Console.WriteLine("All application verification checks passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 1;
            }
            finally
            {
                foreach (MainWindow window in Windows)
                {
                    Set(window, "_skipCloseConfirmation", true);
                    window.Close();
                }
                app.Shutdown();
                string fullPath = Path.GetFullPath(_directory);
                string tempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\') + "\\";
                if (fullPath.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
                    Directory.Delete(fullPath, true);
            }
        }

        private static MainWindow CreateWindow(BoardDocument document, RecoveryStore recovery,
            Func<MessageBoxResult> prompt)
        {
            var recent = new RecentDocumentStore(Path.Combine(_directory, "recent"),
                Path.Combine(_directory, "library"));
            var window = (MainWindow)Activator.CreateInstance(typeof(MainWindow), PrivateInstance, null,
                new object[] { null, document, null, recent, recovery, prompt }, null);
            Get<DispatcherTimer>(window, "_autoSaveTimer").Stop();
            Windows.Add(window);
            return window;
        }

        private static void AutosavedDraftRequiresConfirmationBeforeNewDocument()
        {
            var recovery = new RecoveryStore(Path.Combine(_directory, "draft"));
            var document = BoardDocument.CreateNew("未命名草稿");
            document.Pages[0].Elements.Add(BoardElement.CreateText(10, 10));
            int promptCount = 0;
            MessageBoxResult response = MessageBoxResult.Cancel;
            MainWindow window = CreateWindow(document, recovery, () => { promptCount++; return response; });
            Set(window, "_isDirty", true);
            WaitForRecovery(window);
            Assert(recovery.Exists && !Get<bool>(window, "_isDirty"), "Draft autosave did not complete.");

            Call(window, "NewDocument_Click", null, new RoutedEventArgs());
            Assert(promptCount == 1 && recovery.Exists && Get<BoardDocument>(window, "_document") == document,
                "Canceling New must preserve the autosaved draft and its recovery snapshot.");
            response = MessageBoxResult.No;
            Call(window, "NewDocument_Click", null, new RoutedEventArgs());
            Assert(promptCount == 2 && !recovery.Exists && Get<BoardDocument>(window, "_document") != document,
                "Only an explicit discard may replace an autosaved draft.");
            Call(window, "NewDocument_Click", null, new RoutedEventArgs());
            Assert(promptCount == 2, "An untouched empty document must not require a save prompt.");
        }

        private static void SavingRecoveredDraftClearsTheLeavePrompt()
        {
            var recovery = new RecoveryStore(Path.Combine(_directory, "recovered"));
            var document = BoardDocument.CreateNew("恢复课件");
            recovery.Save(document);
            int promptCount = 0;
            MainWindow window = CreateWindow(recovery.Open(), recovery,
                () => { promptCount++; return MessageBoxResult.Cancel; });
            Set(window, "_isRecoveredDocument", true);
            Assert(!(bool)Call(window, "ConfirmCanLeaveCurrentDocument") && promptCount == 1 && recovery.Exists,
                "An unchanged recovered draft still needs confirmation before leaving.");
            string path = Path.Combine(_directory, "saved.wboard");
            Set(window, "_documentPath", path);
            Assert((bool)Call(window, "SaveCurrentDocument"), "Saving a recovered document failed.");
            Assert(!recovery.Exists && (bool)Call(window, "ConfirmCanLeaveCurrentDocument") && promptCount == 1,
                "A successfully saved recovery must no longer need a leave prompt.");
            Assert(new BoardDocumentStore().Open(path).Title == document.Title, "Saved recovery is unreadable.");
        }

        private static void AspectChangesPreserveInkAcrossPagesAndUndo()
        {
            var document = BoardDocument.CreateNew();
            document.CanvasHeight = 960;
            document.Pages.Add(BoardPage.Create("页面 2"));
            foreach (BoardPage page in document.Pages)
            {
                var stroke = BoardStroke.Create("#80FFD84A", 18);
                stroke.Points.Add(new BoardStrokePoint { X = 100, Y = 800 });
                page.Strokes.Add(stroke);
            }
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "aspect")),
                () => MessageBoxResult.Cancel);
            var combo = (ComboBox)window.FindName("PageAspectCombo");
            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().First(item => (string)item.Tag == "16:9");
            var store = new BoardDocumentStore();
            string path = Path.Combine(_directory, "aspect.wboard");
            store.Save(path, document);
            BoardDocument loaded = store.Open(path);
            Assert(loaded.CanvasHeight == 540 && loaded.Pages.All(page => page.Strokes[0].Points[0].Y == 800),
                "Changing aspect ratio must save all pages without discarding cropped ink.");
            CommandHistory history = Get<CommandHistory>(window, "_history");
            history.Undo();
            Assert(document.CanvasHeight == 960 && document.Pages.All(page => page.Strokes[0].Points[0].Y == 800),
                "Undo must restore the page size and the original ink coordinates.");
            history.Redo();
            document.Validate();
            Assert(document.CanvasHeight == 540, "Redo did not restore the selected aspect ratio.");
        }

        private static void PngRenderingExcludesSelectionAndRestoresIt()
        {
            var document = BoardDocument.CreateNew();
            var first = BoardElement.CreateShape(BoardElementType.Rectangle, 100, 100);
            var second = BoardElement.CreateShape(BoardElementType.Ellipse, 400, 100);
            document.Pages[0].Elements.AddRange(new[] { first, second });
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "export")),
                () => MessageBoxResult.Cancel);
            var canvas = (Canvas)window.FindName("BoardCanvas");
            // Render without showing a window; a hidden Window suppresses its children's layout.
            ((Border)window.FindName("BoardPageFrame")).Child = null;
            using (var source = new HwndSource(new HwndSourceParameters("Whiteboard export verification")
            {
                Width = (int)document.CanvasWidth,
                Height = (int)document.CanvasHeight,
                WindowStyle = unchecked((int)0x80000000) // WS_POPUP, without WS_VISIBLE.
            }))
            {
                source.RootVisual = canvas;
                canvas.Measure(new Size(document.CanvasWidth, document.CanvasHeight));
                canvas.Arrange(new Rect(0, 0, document.CanvasWidth, document.CanvasHeight));
                byte[] baseline = ExportPixels(window);
                Assert(baseline.Distinct().Count() > 2, "The export baseline did not render page content.");

                Call(window, "SelectOnly", first.Id);
                Call(window, "UpdateSelectionPanel");
                Call(window, "UpdateElementSelectionVisuals");
                Assert(baseline.SequenceEqual(ExportPixels(window)), "PNG includes selection borders or resize handles.");
                Assert(Get<string>(window, "_selectedElementId") == first.Id &&
                    Get<Canvas>(window, "_selectionAdorner") != null, "PNG export did not restore single selection.");

                Call(window, "SelectMany", document.Pages[0].Elements, second.Id);
                Call(window, "UpdateSelectionPanel");
                Call(window, "UpdateElementSelectionVisuals");
                Assert(baseline.SequenceEqual(ExportPixels(window)), "PNG includes multi-selection decorations.");
                Assert(Get<HashSet<string>>(window, "_selectedElementIds").SetEquals(new[] { first.Id, second.Id }) &&
                    Get<string>(window, "_selectedElementId") == second.Id, "PNG export did not restore multi-selection.");
            }
        }

        private static void AutosavePreservesOriginalAndCanceledNavigationKeepsRecovery()
        {
            var document = BoardDocument.CreateNew("original");
            string path = Path.Combine(_directory, "original.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            byte[] originalBytes = File.ReadAllBytes(path);
            var recovery = new RecoveryStore(Path.Combine(_directory, "saved-document-recovery"));
            MainWindow window = CreateWindow(document, recovery, () => MessageBoxResult.No);
            Set(window, "_documentPath", path);
            document.Title = "changed";
            Set(window, "_isDirty", true);
            WaitForRecovery(window);
            Assert(File.ReadAllBytes(path).SequenceEqual(originalBytes) && recovery.Open().Title == "changed",
                "Autosave must preserve the original file and write changes to a recovery snapshot.");
            Assert((bool)Call(window, "ConfirmCanLeaveCurrentDocument") && recovery.Exists &&
                Get<bool>(window, "_isRecoveredDocument"),
                "Accepting navigation must not delete recovery before the file dialog succeeds.");
            Assert((bool)Call(window, "SaveCurrentDocument") && store.Open(path).Title == "changed" && !recovery.Exists,
                "Explicit save must update the original file and clear its recovery snapshot.");
        }

        private static void PageAndObjectCommandsRoundTripThroughHistory()
        {
            var document = BoardDocument.CreateNew();
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "commands")),
                () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            string firstPageId = document.Pages[0].Id;
            Call(window, "AddPage_Click", null, new RoutedEventArgs());
            string addedPageId = document.Pages[1].Id;
            history.Undo();
            Assert(document.Pages.Count == 1, "Undo did not remove the added page.");
            history.Redo();
            Call(window, "ReorderPage", addedPageId, 0);
            Assert(document.Pages[0].Id == addedPageId, "Page reorder failed.");
            history.Undo();
            Assert(document.Pages[0].Id == firstPageId, "Page order was not restored.");
            Call(window, "SelectPage", firstPageId);
            Call(window, "AddRectangle_Click", null, new RoutedEventArgs());
            Call(window, "AddEllipse_Click", null, new RoutedEventArgs());
            BoardPage page = document.Pages[0];
            Call(window, "SelectMany", page.Elements, page.Elements[1].Id);
            Call(window, "ToggleGrouping_Click", null, new RoutedEventArgs());
            string groupId = page.Elements[0].GroupId;
            Assert(groupId != null && page.Elements.All(element => element.GroupId == groupId), "Grouping failed.");
            Call(window, "CopySelectedElement");
            Call(window, "PasteClipboardElement");
            Assert(page.Elements.Count == 4 && page.Elements[2].GroupId != groupId &&
                page.Elements[2].GroupId == page.Elements[3].GroupId, "Group paste must create an independent group.");
            Call(window, "DeleteSelectedElement");
            Assert(page.Elements.Count == 2, "Group deletion failed.");
            history.Undo();
            Assert(page.Elements.Count == 4, "Undo did not restore a deleted group.");
            double oldLeft = page.Elements[2].Left;
            Call(window, "NudgeSelectedElements", 10.0, 0.0);
            Assert(page.Elements[2].Left == oldLeft + 10, "Group movement failed.");
            history.Undo();
            Assert(page.Elements[2].Left == oldLeft, "Undo did not restore group positions.");
            Call(window, "DuplicatePage", firstPageId);
            Assert(document.Pages.Count == 3, "Page duplication failed.");
            document.Validate();
            string duplicateId = Get<string>(window, "_activePageId");
            Call(window, "DeletePage", duplicateId);
            history.Undo();
            Assert(document.Pages.Any(item => item.Id == duplicateId), "Undo did not restore a deleted page.");
            string path = Path.Combine(_directory, "commands.wboard");
            new BoardDocumentStore().Save(path, document);
            Assert(new BoardDocumentStore().Open(path).Pages.Count == 3, "Edited pages failed to round-trip.");
        }

        private static void InkGesturesAndErasingSupportUndo()
        {
            var document = BoardDocument.CreateNew();
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "ink")),
                () => MessageBoxResult.Cancel);
            Type toolType = typeof(MainWindow).GetNestedType("BoardTool", BindingFlags.NonPublic);
            Call(window, "SetActiveTool", Enum.Parse(toolType, "Highlighter"));
            Call(window, "StartInputGesture", new Point(100, 100), false);
            Call(window, "ProcessInputPoint", new Point(200, 100));
            Call(window, "FinishInputGesture");
            BoardStroke stroke = document.Pages[0].Strokes.Single();
            Assert(stroke.Color == "#80FFD84A" && stroke.Thickness == 18 && stroke.Points.Count == 2,
                "Highlighter input did not preserve points and style.");
            Call(window, "SetActiveTool", Enum.Parse(toolType, "Eraser"));
            Call(window, "StartInputGesture", new Point(150, 100), false);
            Call(window, "FinishInputGesture");
            Assert(document.Pages[0].Strokes.Count == 0, "Eraser did not remove the intersecting stroke.");
            Get<CommandHistory>(window, "_history").Undo();
            Assert(document.Pages[0].Strokes.Single().Id == stroke.Id, "Undo did not restore erased ink.");

            Call(window, "SetActiveTool", Enum.Parse(toolType, "Pen"));
            Call(window, "StartInputGesture", new Point(20, 20), false);
            Set(window, "_strokePointBudget", 2);
            Call(window, "ProcessInputPoint", new Point(30, 30));
            Call(window, "ProcessInputPoint", new Point(40, 40));
            Call(window, "FinishInputGesture");
            Assert(document.Pages[0].Strokes.Last().Points.Count == 2, "Input continued beyond its remaining point budget.");
            document.Validate();
        }

        private static void BackgroundRecoveryDoesNotLoseConcurrentEdits()
        {
            var document = BoardDocument.CreateNew();
            var recovery = new RecoveryStore(Path.Combine(_directory, "background"));
            MainWindow window = CreateWindow(document, recovery, () => MessageBoxResult.Cancel);
            Call(window, "AddRectangle_Click", null, new RoutedEventArgs());
            var pending = (Task)Call(window, "SaveRecoveryAsync");
            Call(window, "AddEllipse_Click", null, new RoutedEventArgs());
            WaitForTask(pending);
            Assert(Get<bool>(window, "_isDirty") && recovery.Open().Pages[0].Elements.Count == 1 &&
                document.Pages[0].Elements.Count == 2,
                "An earlier background snapshot cleared dirty state or included concurrent mutable edits.");
            pending = (Task)Call(window, "SaveRecoveryAsync");
            string path = Path.Combine(_directory, "background-explicit.wboard");
            Set(window, "_documentPath", path);
            Assert((bool)Call(window, "SaveCurrentDocument"), "Explicit save during background recovery failed.");
            WaitForTask(pending);
            Assert(!recovery.Exists && !Get<bool>(window, "_isRecoveredDocument") && !Get<bool>(window, "_isDirty"),
                "A late recovery continuation resurrected state after explicit save.");
            Assert(new BoardDocumentStore().Open(path).Pages[0].Elements.Count == 2,
                "Explicit save omitted changes made during background recovery.");
        }

        private static void ThumbnailCacheTracksEditsUndoAndPageSize()
        {
            var document = BoardDocument.CreateNew();
            document.Pages.Add(BoardPage.Create("second"));
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "thumbnails")),
                () => MessageBoxResult.Cancel);
            var buttons = Get<Dictionary<string, Button>>(window, "_pageButtons");
            Button first = buttons[document.Pages[0].Id];
            Button second = buttons[document.Pages[1].Id];
            Call(window, "RenderAll");
            Assert(ReferenceEquals(first, buttons[document.Pages[0].Id]) &&
                ReferenceEquals(second, buttons[document.Pages[1].Id]), "Unchanged thumbnails were rebuilt.");
            Call(window, "AddRectangle_Click", null, new RoutedEventArgs());
            Button edited = buttons[document.Pages[0].Id];
            Assert(!ReferenceEquals(first, edited) && ReferenceEquals(second, buttons[document.Pages[1].Id]),
                "Thumbnail cache failed to update just the edited page.");
            Get<CommandHistory>(window, "_history").Undo();
            Assert(!ReferenceEquals(edited, buttons[document.Pages[0].Id]), "Undo left a stale thumbnail.");
            var combo = (ComboBox)window.FindName("PageAspectCombo");
            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().First(item => (string)item.Tag == "1:1");
            Assert(!ReferenceEquals(second, buttons[document.Pages[1].Id]), "Page-size changes left a stale thumbnail.");
        }

        private static void ImageInsertionUndoPreservesAssets()
        {
            var document = BoardDocument.CreateNew();
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "images")),
                () => MessageBoxResult.Cancel);
            var asset = new BoardAsset
            {
                Id = Guid.NewGuid().ToString("N"), FileName = "pixel.png", ContentType = "image/png",
                Data = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO5qU1cAAAAASUVORK5CYII=")
            };
            var image = new BitmapImage();
            using (var stream = new MemoryStream(asset.Data))
            {
                image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream; image.EndInit(); image.Freeze();
            }
            var element = BoardElement.CreateImage(asset.Id, 20, 20, 80, 80);
            Call(window, "AddImageElement", asset, element, image);
            var history = Get<CommandHistory>(window, "_history");
            history.Undo();
            Assert(document.Assets.Count == 0 && document.Pages[0].Elements.Count == 0,
                "Undoing image insertion left an unused asset behind.");
            history.Redo();
            Call(window, "SelectOnly", element.Id);
            Call(window, "CopySelectedElement");
            Call(window, "PasteClipboardElement");
            Assert(document.Assets.Count == 1 && document.Pages[0].Elements.Count == 2,
                "Image paste failed to reuse its embedded asset.");
            history.Undo();
            Assert(document.Assets.Count == 1 && document.Pages[0].Elements.Single().AssetId == asset.Id,
                "Undoing image paste removed a resource still in use.");
            document.Validate();
        }

        private static void MeasureEditorRefresh()
        {
            var document = BoardDocument.CreateNew();
            document.Pages.Clear();
            for (int p = 0; p < 100; p++)
            {
                var page = BoardPage.Create("Page " + p);
                for (int i = 0; i < 20; i++) page.Elements.Add(BoardElement.CreateText(i * 10, 20));
                for (int s = 0; s < 20; s++)
                {
                    var stroke = BoardStroke.Create("#FF202733", 3);
                    for (int i = 0; i < 100; i++) stroke.Points.Add(new BoardStrokePoint { X = i * 5, Y = s * 10 });
                    page.Strokes.Add(stroke);
                }
                document.Pages.Add(page);
            }
            var clock = Stopwatch.StartNew();
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "benchmark")),
                () => MessageBoxResult.Cancel);
            long createMs = clock.ElapsedMilliseconds;
            clock.Restart();
            Call(window, "RenderAll");
            long refreshMs = clock.ElapsedMilliseconds;
            Set(window, "_isDirty", true);
            clock.Restart();
            Task pending = (Task)Call(window, "SaveRecoveryAsync");
            long snapshotMs = clock.ElapsedMilliseconds;
            WaitForTask(pending);
            Console.WriteLine("EDITOR BENCHMARK pages=100 objects=2000 inkPoints=200000 createMs=" + createMs +
                " refreshMs=" + refreshMs + " snapshotOnUiMs=" + snapshotMs + " recoveryTotalMs=" + clock.ElapsedMilliseconds + " privateMemoryMB=" +
                Process.GetCurrentProcess().PrivateMemorySize64 / (1024 * 1024) + " (hidden window, excludes display layout)");
        }

        private static byte[] ExportPixels(MainWindow window)
        {
            var bitmap = (RenderTargetBitmap)Call(window, "RenderCurrentPageBitmap");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                stream.Position = 0;
                BitmapFrame frame = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad).Frames[0];
                int stride = (frame.PixelWidth * frame.Format.BitsPerPixel + 7) / 8;
                var pixels = new byte[stride * frame.PixelHeight];
                frame.CopyPixels(pixels, stride, 0);
                return pixels;
            }
        }

        private static void WaitForRecovery(MainWindow window)
        {
            WaitForTask((Task)Call(window, "SaveRecoveryAsync"));
        }

        private static void WaitForTask(Task task)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
            var clock = Stopwatch.StartNew();
            timer.Tick += (sender, args) =>
            {
                if (task.IsCompleted || clock.ElapsedMilliseconds > 15000) frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
            Assert(task.IsCompleted, "Background recovery timed out.");
            task.GetAwaiter().GetResult();
        }

        private static void MatchActivitySelectionDoesNotRevealAnswers()
        {
            var activity = new BoardMatchActivity
            {
                Pairs = new List<BoardMatchPair>
                {
                    new BoardMatchPair { Id = "one", Prompt = "1 + 1", Answer = "2" },
                    new BoardMatchPair { Id = "two", Prompt = "2 + 2", Answer = "4" }
                }
            };
            var document = BoardDocument.CreateNew("课堂活动回归");
            document.Pages[0].MatchActivity = activity;
            string path = Path.Combine(_directory, "activity.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            var window = new MatchActivityWindow(store.Open(path).Pages[0].MatchActivity);
            try
            {
                var prompts = Get<Dictionary<string, Button>>(window, "_promptButtons");
                var answers = Get<Dictionary<string, Button>>(window, "_answerButtons");
                var session = Get<MatchActivitySession>(window, "_session");
                prompts["one"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(answers.Values.All(button => ((SolidColorBrush)button.Background).Color == Colors.White),
                    "Selecting a prompt revealed its corresponding answer.");
                answers["two"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(session.CompletedPairCount == 0 && prompts.Values.All(button => button.IsEnabled),
                    "A wrong answer changed the completion count or disabled a prompt.");
                answers["one"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(prompts.Values.All(button => ((SolidColorBrush)button.Background).Color == Colors.White),
                    "Selecting an answer revealed its corresponding prompt.");
                prompts["one"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(session.CompletedPairCount == 1 && !prompts["one"].IsEnabled && !answers["one"].IsEnabled,
                    "A correct pair did not become completed and disabled.");
                prompts["two"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                answers["two"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(session.CompletedPairCount == 2, "The activity did not complete.");
                Call(window, "Restart_Click", null, new RoutedEventArgs());
                Assert(session.CompletedPairCount == 0 &&
                    Get<Dictionary<string, Button>>(window, "_promptButtons").Values.All(button => button.IsEnabled),
                    "Restart did not restore all cards.");
                Assert(store.Open(path).Pages[0].MatchActivity.Pairs.Count == 2,
                    "Playing the activity changed its saved configuration.");
            }
            finally { window.Close(); }
        }

        private static void CompactLayoutAndTeachingToolbarRemainUsable()
        {
            MainWindow window = CreateWindow(BoardDocument.CreateNew(),
                new RecoveryStore(Path.Combine(_directory, "compact-layout")), () => MessageBoxResult.Cancel);
            window.Width = 1092;
            window.Height = 580;
            window.Measure(new Size(1092, 580));
            window.Arrange(new Rect(0, 0, 1092, 580));
            Call(window, "UpdateEditorLayout");
            var root = (Grid)window.FindName("RootLayoutGrid");
            root.Measure(new Size(1076, 540));
            root.Arrange(new Rect(0, 0, 1076, 540));
            var tools = (ScrollViewer)window.FindName("AuthoringToolsScrollViewer");
            Assert(Grid.GetRow(tools) == 1 && tools.ViewportWidth >= tools.ExtentWidth - 1,
                "Compact editing layout clips authoring tools.");
            Call(window, "EnterTeachingMode");
            var toolbar = (Border)window.FindName("TeachingToolbar");
            var restore = (Button)window.FindName("RestoreTeachingToolbarButton");
            var boardLayout = (Grid)window.FindName("BoardLayoutGrid");
            Assert(Grid.GetRow(toolbar) == 1 && boardLayout.RowDefinitions[1].Height.IsAuto,
                "Teaching toolbar covers the bottom of the fitted page.");
            Call(window, "ToggleTeachingToolbar_Click", null, new RoutedEventArgs());
            Assert(toolbar.Visibility == Visibility.Collapsed && restore.Visibility == Visibility.Visible,
                "Collapsed teaching toolbar has no restore control.");
            restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(toolbar.Visibility == Visibility.Visible && restore.Visibility == Visibility.Collapsed,
                "Teaching toolbar cannot be restored.");
            Call(window, "ExitTeachingMode");
            Assert(restore.Visibility == Visibility.Collapsed, "Restore control leaked into editing mode.");
            var zoom = (Border)window.FindName("ZoomControlsPanel");
            Assert(zoom.Visibility == Visibility.Visible, "Exiting teaching hid the editor zoom controls.");
            Call(window, "Preview_Click", null, new RoutedEventArgs());
            Assert(!((System.Windows.Controls.Canvas)window.FindName("BoardCanvas")).IsHitTestVisible,
                "Preview canvas accepts editing input.");
            Call(window, "ExitTeachingMode");
            Assert(zoom.Visibility == Visibility.Visible, "Exiting preview hid the editor zoom controls.");
            Assert(((System.Windows.Controls.Canvas)window.FindName("BoardCanvas")).IsHitTestVisible,
                "Exiting preview did not restore editing input.");
            var sizing = typeof(MainWindow).Assembly.GetType("Whiteboard.App.WindowSizing");
            sizing.GetMethod("FitToWorkArea").Invoke(null,
                new object[] { window, new Rect(0, 0, 1092, 580) });
            Assert(window.Width <= 1092 && window.Height <= 580 && window.MinHeight <= 580,
                "Window sizing exceeds a small desktop work area.");
        }

        private static object Call(object window, string name, params object[] args)
        {
            return window.GetType().GetMethod(name, PrivateInstance).Invoke(window, args);
        }

        private static T Get<T>(object window, string name)
        {
            return (T)window.GetType().GetField(name, PrivateInstance).GetValue(window);
        }

        private static void Set(MainWindow window, string name, object value)
        {
            typeof(MainWindow).GetField(name, PrivateInstance).SetValue(window, value);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
