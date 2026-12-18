using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using Microsoft.Win32;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void FocusToolsRespectPageLayout()
        {
            var doc = BoardDocument.CreateNew();
            doc.Pages.Add(BoardPage.Create("下一页"));
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "focus")), () => MessageBoxResult.Cancel);
            Call(window, "EnterTeachingMode");
            var focus = window.FocusTool;
            var size = new Size(900, 500);
            double zoom = Get<double>(window, "_zoom");
            ClickInspector(window.TeachingSpotlight);
            focus.Measure(size);
            focus.Arrange(new Rect(size));
            focus.MoveTo(new Point(300, 160));
            focus.Adjustment.Value = 20;
            Assert(!focus.Shade.Data.FillContains(new Point(300, 160)) && focus.Shade.Data.FillContains(new Point(435, 160)),
                "Spotlight aperture did not follow pointer.");
            focus.Adjustment.Value = 35;
            Assert(!focus.Shade.Data.FillContains(new Point(435, 160)), "Spotlight range did not grow.");
            ClickInspector(focus.Pin);
            Assert(focus.Toolbar.VerticalAlignment == VerticalAlignment.Top, "Tool strip cannot move away from content.");
            ClickInspector(window.TeachingCurtain);
            focus.MoveTo(new Point(180, 200));
            Assert(focus.Curtain.Height == 300 && Canvas.GetTop(focus.Curtain) == 200, "Vertical curtain failed.");
            ClickInspector(focus.Direction);
            focus.MoveTo(new Point(180, 200));
            Assert(focus.Curtain.Width == 720 && Canvas.GetLeft(focus.Curtain) == 180, "Horizontal curtain failed.");
            ClickInspector(window.TeachingMagnifier);
            focus.MoveTo(new Point(300, 160));
            var brush = (VisualBrush)focus.Lens.Fill;
            Assert(brush.Visual == window.BoardViewportFrame, "Magnifier did not sample the live viewport.");
            var source = new Canvas { Width = 900, Height = 500, Background = Brushes.White };
            var patch = new Border { Width = 20, Height = 20, Background = Brushes.Red };
            Canvas.SetLeft(patch, 290);
            Canvas.SetTop(patch, 150);
            source.Children.Add(patch);
            source.Measure(size);
            source.Arrange(new Rect(size));
            brush.Visual = source;
            int Sample()
            {
                focus.Measure(size);
                focus.Arrange(new Rect(size));
                focus.UpdateLayout();
                var pixels = new RenderTargetBitmap(900, 500, 96, 96, PixelFormats.Pbgra32);
                pixels.Render(focus);
                var value = new int[1];
                pixels.CopyPixels(new Int32Rect(329, 160, 1, 1), value, 4, 0);
                return value[0] & 0x00ffffff;
            }
            focus.Adjustment.Value = 2;
            Assert(Sample() == 0xffffff, "Magnifier showed unexpected pixels outside 2x patch.");
            focus.Adjustment.Value = 4;
            Assert(Sample() == 0xff0000, "Magnifier did not enlarge the expected pixels at 4x.");
            focus.MoveTo(new Point(600, 300));
            Assert(Math.Abs(brush.Viewbox.X + brush.Viewbox.Width / 2 - 600) < .01 && Get<double>(window, "_zoom") == zoom,
                "Lens movement changed page zoom or did not follow drag.");
            Call(window, "NavigateTeachingPage", 1);
            Assert(focus.Visibility == Visibility.Collapsed && brush.Visual == null && !Get<CommandHistory>(window, "_history").CanUndo,
                "Focus overlay survived page change or modified document.");
            ClickInspector(window.TeachingSpotlight);
            Call(window, "ExitTeachingMode");
            Assert(focus.Visibility == Visibility.Collapsed && !Get<bool>(window, "_isDirty"), "Focus tool leaked out of class.");
        }

        private static void PartialEraseKeepsBothSides()
        {
            var doc = BoardDocument.CreateNew();
            var original = BoardStroke.Create("#FF112233", 4);
            original.Points.Add(new BoardStrokePoint { X = 100, Y = 150, Pressure = .2 });
            original.Points.Add(new BoardStrokePoint { X = 600, Y = 150, Pressure = .8 });
            original.PressureSensitive = true;
            doc.Pages[0].Strokes.Add(original);
            var pieces = MainWindow.CutStroke(original, new Point(350, 50), new Point(350, 300), 15);
            Assert(pieces.Count == 2 && Math.Abs(pieces[0].Points.Last().X - 335) < .001 &&
                Math.Abs(pieces[1].Points.First().X - 365) < .001 && pieces[0].Points.Last().Pressure < .5 &&
                pieces[1].Points.First().Pressure > .5 && pieces.All(s => s.PressureSensitive && s.Thickness == 4 && s.Color == original.Color),
                "Swept partial eraser did not preserve the ends or pressure of a sparse line.");
            Assert(MainWindow.CutStroke(original, new Point(350, 150), new Point(350, 150), 15).Count == 2,
                "Stationary eraser missed a line segment.");
            Assert(MainWindow.CutStroke(original, new Point(30, 150), new Point(660, 150), 15).Count == 0,
                "A fully covered line was retained.");
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "partial")), () => MessageBoxResult.Cancel);
            Call(window, "EnterTeachingMode");
            var live = Get<BoardDocument>(window, "_document");
            var history = Get<CommandHistory>(window, "_history");
            var page = live.Pages[0];
            ClickInspector(window.TeachingHighlighterButton);
            Call(window, "StartInputGesture", new Point(100, 150), false);
            Call(window, "ProcessInputPoint", new Point(600, 150));
            Call(window, "FinishInputGesture");
            var written = page.Strokes.Last();
            ClickInspector(window.TeachingPartialEraser);
            Call(window, "StartInputGesture", new Point(200, 60), false);
            Call(window, "ProcessInputPoint", new Point(200, 240));
            Call(window, "ProcessInputPoint", new Point(450, 240));
            Call(window, "ProcessInputPoint", new Point(450, 60));
            Call(window, "FinishInputGesture");
            var cut = page.Strokes.ToArray();
            Assert(cut.Length == 4 && cut[0].Id == original.Id && cut.Skip(1).All(s => s.Color == written.Color && s.Thickness == written.Thickness) &&
                cut[1].Points.Last().X < 200 && cut[2].Points.First().X > 200 && cut[2].Points.Last().X < 450 && cut[3].Points.First().X > 450,
                "One gesture did not make two gaps or damaged prepared ink.");
            history.Undo();
            Assert(page.Strokes.Count == 2 && page.Strokes.Last() == written, "Undo did not restore original ink in one step.");
            history.Redo();
            Assert(page.Strokes.SequenceEqual(cut), "Redo changed fragment identities.");
            ClickInspector(window.TeachingEraserButton);
            Assert(Get<object>(window, "_activeTool").ToString() == "PartialEraser", "Second eraser click should keep PartialEraser active.");
            Assert(window.LastTeachingEraserClearPopupRequested, "Second eraser click did not trigger the slide-to-clear popup.");
            window.TeachingSlideToClear.TriggerClearForTest();
            Assert(!window.TeachingEraserPopup.IsOpen && page.Strokes.Count == 1 && page.Strokes[0].Id == original.Id,
                "Slide-to-clear did not clear classroom ink while keeping prepared ink.");
            history.Undo();
            Assert(page.Strokes.Count == 4, "Undo did not restore slide-cleared classroom ink.");
            SetTeachingExit(window, TeachingExitChoice.KeepInk);
            Call(window, "ExitTeachingMode");
            doc.Validate();
            Assert(doc.Pages[0].Strokes.Count == 4 && doc.Pages[0].Strokes[0] == original, "Teaching merge lost split strokes.");
        }

        private static void TimerAndNamesStayInClass()
        {
            var doc = BoardDocument.CreateNew();
            doc.Pages.Add(BoardPage.Create("第二页"));
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "timing")), () => MessageBoxResult.Cancel);
            Call(window, "EnterTeachingMode");
            ClickInspector(window.TeachingTimer);
            var timer = window.LessonClock;
            var ticks = Get<DispatcherTimer>(timer, "_timer");
            Assert(timer.Visibility == Visibility.Visible && timer.TimeDisplay.Text == "00:00", "Timer was not ready.");
            ClickInspector(timer.StartPause);
            WaitForMedia(() => timer.TimeDisplay.Text != "00:00", window, "Stopwatch did not advance.");
            ClickInspector(timer.StartPause);
            string paused = timer.TimeDisplay.Text;
            WaitForTask(Task.Delay(1100));
            Assert(!ticks.IsEnabled && timer.TimeDisplay.Text == paused, "Paused timer advanced.");
            ClickInspector(timer.StartPause);
            WaitForMedia(() => timer.TimeDisplay.Text != paused, window, "Stopwatch did not resume.");
            ClickInspector(timer.ResetTime);
            Assert(!ticks.IsEnabled && timer.TimeDisplay.Text == "00:00", "Reset did not stop stopwatch.");
            timer.CountDown.IsChecked = true;
            timer.CountDown.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            timer.Minutes.Text = "0";
            timer.Seconds.Text = "60";
            Assert(!timer.StartPause.IsEnabled, "Invalid seconds accepted.");
            timer.Seconds.Text = "01";
            ClickInspector(timer.StartPause);
            ClickInspector(timer.StartPause);
            Assert(!ticks.IsEnabled && timer.TimeDisplay.Text == "00:01", "Countdown pause failed.");
            ClickInspector(timer.StartPause);
            Call(window, "NavigateTeachingPage", 1);
            WaitForMedia(() => timer.Hint.Text == "时间到！", window, "Countdown did not alert across pages.");
            Assert(timer.TimeDisplay.Text == "00:00" && !ticks.IsEnabled, "Countdown did not stop at zero.");
            ClickInspector(timer.ResetTime);
            Assert(timer.TimeDisplay.Text == "00:01" && timer.Hint.Text.Length == 0, "Countdown reset did not restore duration.");
            ClickInspector(timer.StartPause);
            ClickInspector(window.TeachingNames);
            var picker = window.Roster;
            string path = Path.Combine(_directory, "名单.txt");
            File.WriteAllText(path, "小明\n 小红 \n\n小明\n小蓝");
            picker.LoadRoster(path);
            var chosen = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < 3; i++)
            {
                ClickInspector(picker.Draw);
                Assert(chosen.Add(picker.SelectedName.Text), "Roster repeated a name before the end of a round.");
                ClickInspector(picker.HidePicker);
                ClickInspector(window.TeachingNames);
            }
            Assert(chosen.SetEquals(new[] { "小明", "小红", "小蓝" }) && !picker.Draw.IsEnabled, "Roster did not normalize lines or stop when empty.");
            string last = picker.SelectedName.Text;
            ClickInspector(picker.NewRound);
            File.WriteAllText(path, "\n ");
            picker.LoadRoster(path);
            Assert(picker.Status.Text.Contains("无法导入"), "Empty roster was accepted.");
            ClickInspector(picker.Draw);
            Assert(picker.SelectedName.Text != last && chosen.Contains(picker.SelectedName.Text), "Redraw repeated last result or lost the previous list.");
            Call(window, "ExitTeachingMode");
            Assert(!ticks.IsEnabled && timer.Visibility == Visibility.Collapsed && picker.Visibility == Visibility.Collapsed &&
                !picker.Draw.IsEnabled && !chosen.Contains(picker.SelectedName.Text) && !Get<bool>(window, "_isDirty"),
                "Timer or names survived teaching exit.");
        }

        private static void ScratchBoardPreservesClassroom()
        {
            var doc = BoardDocument.CreateNew();
            doc.Pages.Add(BoardPage.Create("下一页"));
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "scratch")), () => MessageBoxResult.Cancel);
            Call(window, "EnterTeachingMode");
            var live = Get<BoardDocument>(window, "_document");
            var overlay = window.ClassroomOverlay;
            overlay.Measure(new Size(960, 510));
            overlay.Arrange(new Rect(0, 0, 960, 510));
            ClickInspector(window.TeachingScratch);
            var board = window.Scratch;
            Assert(board.Visibility == Visibility.Visible && board.PageNumber.Text == "1 / 1", "Scratch board was not ready.");
            board.Grip.RaiseEvent(new DragDeltaEventArgs(120, 40) { RoutedEvent = Thumb.DragDeltaEvent });
            Assert(Canvas.GetLeft(board) == 150 && Canvas.GetTop(board) == 70, "Scratch drag failed.");
            board.Grip.RaiseEvent(new DragDeltaEventArgs(500, -220) { RoutedEvent = Thumb.DragDeltaEvent });
            Assert(Canvas.GetLeft(board) + board.Width <= 960 && Canvas.GetTop(board) == 0, "Scratch escaped the viewport.");
            var first = new Stroke(new StylusPointCollection { new StylusPoint(40, 30), new StylusPoint(70, 50) });
            var second = first.Clone();
            board.Pad.Strokes.Add(first);
            board.Pad.Strokes.Add(second);
            ClickInspector(board.Eraser);
            board.Pad.Strokes.Remove(first);
            ClickInspector(board.Undo);
            Assert(board.Pad.Strokes[0] == first && board.Pad.Strokes[1] == second, "Scratch undo lost stacking order.");
            ClickInspector(board.Clear);
            Assert(!board.Clear.IsEnabled, "Clear did not empty scratch page.");
            ClickInspector(board.Undo);
            ClickInspector(board.Add);
            Assert(board.Pad.Strokes.Count == 0 && !board.Undo.IsEnabled, "New sheet inherited ink or history.");
            ClickInspector(board.Red);
            board.Pad.Strokes.Add(first.Clone());
            ClickInspector(board.Previous);
            Assert(board.Pad.Strokes.Count == 2, "First sheet was lost.");
            ClickInspector(board.Fold);
            Assert(board.Visibility == Visibility.Collapsed && window.RestoreScratch.Visibility == Visibility.Visible, "Fold did not offer restore.");
            Call(window, "NavigateTeachingPage", 1);
            ClickInspector(window.RestoreScratch);
            ClickInspector(board.Next);
            Assert(board.Pad.Strokes.Count == 1 && board.PageNumber.Text == "2 / 2" && live.Pages.All(p => p.Strokes.Count == 0) &&
                !Get<CommandHistory>(window, "_history").CanUndo, "Scratch state mixed with class history or was lost.");
            Call(window, "ExitTeachingMode");
            Assert(board.Visibility == Visibility.Collapsed && board.Pad.Strokes.Count == 0 && board.PageNumber.Text == "1 / 1" &&
                window.RestoreScratch.Visibility == Visibility.Collapsed && doc.Pages.Count == 2 && !Get<bool>(window, "_isDirty"),
                "Scratch content leaked into original or next class.");
        }

        private static void TemporaryPagesPicturesAndClearInk()
        {
            var doc = BoardDocument.CreateNew();
            var first = doc.Pages[0];
            var answer = BoardElement.CreateText(80, 60);
            first.Elements.Add(answer);
            first.Animations.Add(CueFor(answer, AnimationEffect.Appear));
            var prepared = BoardStroke.Create("#FF112233", 4);
            prepared.Points.Add(new BoardStrokePoint { X = 20, Y = 20 });
            first.Strokes.Add(prepared);
            doc.Pages.Add(BoardPage.Create("下一页"));
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "teaching-tools")), () => MessageBoxResult.Cancel);
            Call(window, "EnterTeachingMode");
            var live = Get<BoardDocument>(window, "_document");
            var history = Get<CommandHistory>(window, "_history");
            Assert(!window.TeachingClearInk.IsEnabled, "Prepared ink alone enabled clear classroom ink.");
            ClickInspector(window.TeachingNextButton);
            Assert(PlaybackVisual(window, answer).Visibility == Visibility.Visible, "Initial reveal failed.");
            ClickInspector(window.TeachingBlankPage);
            var temporary = live.Pages[1];
            Assert(live.Pages.Count == 3 && temporary.Id != doc.Pages[1].Id && Get<string>(window, "_activePageId") == temporary.Id &&
                Get<object>(window, "_activeTool").ToString() == "Pen", "Temporary page was not ready for writing.");
            history.Undo();
            Assert(live.Pages.Count == 2 && Get<string>(window, "_activePageId") == first.Id &&
                PlaybackVisual(window, answer).Visibility == Visibility.Visible, "Undo lost original slide progress.");
            history.Redo();
            DrawClassroomStroke(window);
            Call(window, "NavigateTeachingPage", -1);
            Assert(PlaybackVisual(window, answer).Visibility == Visibility.Visible, "Returning to a slide restarted its animation.");
            DrawClassroomStroke(window, 260, 120);
            DrawClassroomStroke(window, 320, 165);
            var before = live.Pages[0].Strokes.ToArray();
            ClickInspector(window.TeachingClearInk);
            Assert(live.Pages[0].Strokes.Single().Id == prepared.Id && temporary.Strokes.Count == 1 && !window.TeachingClearInk.IsEnabled,
                "Clear affected prepared ink or other pages.");
            history.Undo();
            Assert(live.Pages[0].Strokes.SequenceEqual(before), "Clear undo did not restore ink in order.");
            history.Redo();
            string image = Path.Combine(_directory, "临时图片.png");
            File.WriteAllBytes(image, PixelPng);
            Call(window, "InsertImageFile", image);
            File.Delete(image);
            Assert(live.Assets.Count == 1 && doc.Assets.Count == 0 && live.Pages[0].Elements.Last().Type == BoardElementType.Image,
                "Classroom picture did not stay in the live document.");
            history.Undo();
            Assert(live.Assets.Count == 0, "Undoing inserted image left a resource.");
            history.Redo();
            SetTeachingExit(window, TeachingExitChoice.Cancel);
            Assert(!(bool)Call(window, "ExitTeachingMode"), "Temporary-only changes were silently discarded.");
            var hint = new TeachingExitDialog(0, 0, true);
            Assert(hint.SaveCopyHint.Text.Contains("临时页") && !hint.ApplyButton.IsEnabled, "Temporary resources were incorrectly offered for merge.");
            hint.Close();
            string saved = Path.Combine(_directory, "新课堂记录.wboard");
            Set(window, "_chooseSavePath", new Func<SaveFileDialog, bool, bool>((dialog, legacy) => { dialog.FileName = saved; return true; }));
            SetTeachingExit(window, TeachingExitChoice.SaveCopy);
            Assert((bool)Call(window, "ExitTeachingMode"), "Saving temporary class failed.");
            using (var copy = new BoardDocumentStore().Open(saved))
                Assert(copy.Pages.Count == 3 && copy.Pages[1].Strokes.Count == 1 && copy.Assets.Count == 1 &&
                    copy.Pages[0].Elements.Last().AssetId == copy.Assets.Single().Id, "Class record omitted temporary resources.");
            Assert(doc.Pages.Count == 2 && first.Elements.Count == 1 && first.Strokes.Single() == prepared && !Get<bool>(window, "_isDirty"),
                "Classroom tools changed preparation.");
            Call(window, "Preview_Click", null, new RoutedEventArgs());
            Call(window, "TeachingBlankPage_Click", null, new RoutedEventArgs());
            Call(window, "InsertImageFile", image);
            Assert(Get<BoardDocument>(window, "_document").Pages.Count == 2, "Read-only preview accepted a temporary page.");
            Call(window, "ExitTeachingMode");
        }
    }
}
