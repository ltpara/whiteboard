using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void SetTeachingExit(MainWindow window, TeachingExitChoice choice)
        {
            Set(window, "_chooseTeachingExit", new Func<int, int, TeachingExitChoice>((ink, transforms) => choice));
        }

        private static void DrawClassroomStroke(MainWindow window, double x = 100, double y = 80)
        {
            if (Get<object>(window, "_activeTool").ToString() != "Pen")
                Call(window, "TeachingPen_Click", null, new RoutedEventArgs());
            Call(window, "StartInputGesture", new Point(x, y), false);
            Call(window, "ProcessInputPoint", new Point(x + 70, y + 20));
            Call(window, "FinishInputGesture");
        }

        private static void MoveClassroomElement(MainWindow window, string id, double dx, double dy)
        {
            Call(window, "TeachingSelect_Click", null, new RoutedEventArgs());
            var canvas = (Canvas)window.FindName("BoardCanvas");
            var visual = canvas.Children.OfType<FrameworkElement>().Single(v => v.Tag as string == id);
            var start = new Point(Canvas.GetLeft(visual), Canvas.GetTop(visual));
            Get<Dictionary<string, Point>>(window, "_dragStartPositions")[id] = start;
            Get<Dictionary<string, FrameworkElement>>(window, "_draggingVisuals")[id] = visual;
            Set(window, "_draggingElement", visual);
            Canvas.SetLeft(visual, start.X + dx);
            Canvas.SetTop(visual, start.Y + dy);
            Call(window, "FinishElementDrag");
        }

        private static void TeachingUndoStopsAtSessionBoundary()
        {
            var document = BoardDocument.CreateNew();
            MainWindow window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "teaching-history")),
                () => MessageBoxResult.Cancel);
            var preparation = Get<CommandHistory>(window, "_history");
            var undo = (Button)window.FindName("TeachingUndoButton");
            var redo = (Button)window.FindName("TeachingRedoButton");
            Call(window, "AddPage_Click", null, new RoutedEventArgs());
            Call(window, "AddText_Click", null, new RoutedEventArgs());
            SetEditorText(Get<RichTextBox>(window, "_canvasTextEditor"), "备课内容");
            SetTeachingExit(window, TeachingExitChoice.KeepInk);
            Call(window, "EnterTeachingMode");
            var live = Get<BoardDocument>(window, "_document");
            var history = Get<CommandHistory>(window, "_history");
            Call(window, "Undo_Click", null, new RoutedEventArgs());
            Call(window, "Undo_Click", null, new RoutedEventArgs());
            Assert(!undo.IsEnabled && !redo.IsEnabled && !history.CanUndo && preparation.CanUndo &&
                !ReferenceEquals(live, document) && live.Pages.Count == 2 &&
                document.Pages[1].Elements.Single().Content == "备课内容", "Teaching undo changed preparation.");
            DrawClassroomStroke(window);
            Call(window, "NavigateTeachingPage", -1);
            DrawClassroomStroke(window);
            Assert(undo.IsEnabled && live.Pages.All(page => page.Strokes.Count == 1) &&
                document.Pages.All(p => p.Strokes.Count == 0), "Cross-page classroom ink leaked to the original.");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Call(window, "Undo_Click", null, new RoutedEventArgs());
            history.Undo();
            Assert(!undo.IsEnabled && redo.IsEnabled && live.Pages.All(page => page.Strokes.Count == 0) &&
                live.Pages[1].Elements.Single().Content == "备课内容", "Undo crossed the boundary after two strokes.");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(live.Pages[1].Strokes.Count == 1, "Teaching redo did not restore ink.");
            Call(window, "ExitTeachingMode");
            Assert(ReferenceEquals(preparation, Get<CommandHistory>(window, "_history")) &&
                document.Pages[1].Strokes.Count == 1, "Session did not apply the chosen ink.");
            Set(window, "_isDirty", false);
            Call(window, "EnterTeachingMode");
            Call(window, "Redo_Click", null, new RoutedEventArgs());
            Call(window, "Undo_Click", null, new RoutedEventArgs());
            var next = Get<CommandHistory>(window, "_history");
            Assert(!next.CanUndo && !next.CanRedo && document.Pages[0].Strokes.Count == 0 &&
                document.Pages[1].Strokes.Count == 1, "A second session changed the previous session's ink.");
            Call(window, "ExitTeachingMode");
            Assert(!Get<bool>(window, "_isDirty") && preparation.CanUndo && !preparation.CanRedo,
                "A classroom redo branch leaked into preparation.");
            preparation.Undo();
            Assert(document.Pages[1].Strokes.Count == 0, "Could not undo retained classroom ink.");
            preparation.Undo();
            Assert(document.Pages[1].Elements.Single().Content != "备课内容", "Preparation history was not restored.");
        }

        private static void TeachingDiscardRestoresPreparationAndRedo()
        {
            var original = BoardDocument.CreateNew();
            var first = original.Pages[0];
            var text = BoardElement.CreateText(100, 60);
            text.TextEffects = new BoardTextEffects { Masked = true };
            first.Elements.Add(text);
            var prepared = BoardStroke.Create("#FF112233", 3);
            prepared.Points.Add(new BoardStrokePoint { X = 120, Y = 85 });
            first.Strokes.Add(prepared);
            original.Pages.Add(BoardPage.Create("第二页"));
            var window = CreateWindow(original, new RecoveryStore(Path.Combine(_directory, "discard-session")),
                () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            Call(window, "RenameDocument", "未保存的课件");
            Call(window, "RenameDocument", "应能重做");
            history.Undo();
            Call(window, "SelectOnly", text.Id);
            Call(window, "RenderAll");
            Call(window, "SetZoom", 1.4);
            long revision = Get<long>(window, "_editRevision");
            Call(window, "EnterTeachingMode");
            var live = Get<BoardDocument>(window, "_document");
            Call(window, "TeachingEraser_Click", null, new RoutedEventArgs());
            Call(window, "StartInputGesture", new Point(120, 85), false);
            Call(window, "ProcessInputPoint", new Point(170, 85));
            Call(window, "FinishInputGesture");
            Assert(live.Pages[0].Strokes.Count == 1, "Classroom eraser erased prepared ink.");
            MoveClassroomElement(window, text.Id, 25, 20);
            DrawClassroomStroke(window, 310, 250);
            Call(window, "NavigateTeachingPage", 1);
            DrawClassroomStroke(window, 420, 320);
            Call(window, "NavigateTeachingPage", -1);
            var masks = Get<Dictionary<string, Geometry>>(window, "_textMaskReveals");
            var canvas = (Canvas)window.FindName("BoardCanvas");
            var visual = canvas.Children.OfType<Border>().Single(v => v.Tag as string == text.Id);
            var maskView = (Grid)visual.Child;
            Assert(Canvas.GetLeft(visual) == 125 && live.Pages[0].Strokes.Count == 2 && live.Pages[1].Strokes.Count == 1 &&
                masks[text.Id].FillContains(new Point(45, 25)) && !((Grid)maskView.Children[0]).Clip.IsEmpty(),
                "Cross-page navigation lost an object move, ink, or the revealed part of a mask.");
            Assert(text.Left == 100 && first.Strokes.Single() == prepared && Get<long>(window, "_editRevision") == revision,
                "Classroom gestures changed original objects or the edit revision.");
            SetTeachingExit(window, TeachingExitChoice.Cancel);
            var closing = new CancelEventArgs();
            Call(window, "Window_Closing", window, closing);
            Assert(closing.Cancel && ReferenceEquals(Get<BoardDocument>(window, "_document"), live) && masks.Count == 1,
                "Canceling close lost the classroom session.");
            SetTeachingExit(window, TeachingExitChoice.Discard);
            Assert((bool)Call(window, "ExitTeachingMode") && Get<bool>(window, "_isDirty") &&
                ReferenceEquals(Get<BoardDocument>(window, "_document"), original) && history.CanRedo &&
                Get<string>(window, "_selectedElementId") == text.Id && Get<double>(window, "_zoom") == 1.4 &&
                Get<long>(window, "_editRevision") == revision, "Discard did not restore preparation.");
            history.Redo();
            Assert(original.Title == "应能重做", "Discard destroyed a preparation redo.");
            Call(window, "EnterTeachingMode");
            var fresh = Get<BoardDocument>(window, "_document");
            Assert(masks.Count == 0 && fresh.Pages[0].Elements[0].Left == 100 && fresh.Pages[0].Strokes.Count == 1 &&
                fresh.Pages[1].Strokes.Count == 0, "New class inherited the previous class's changes.");
            Call(window, "ExitTeachingMode");
        }

        private static void TeachingChangesCanBeSelectedAndUndone()
        {
            foreach (var choice in new[] { TeachingExitChoice.KeepInk, TeachingExitChoice.KeepTransforms, TeachingExitChoice.KeepAll })
            {
                var original = BoardDocument.CreateNew();
                original.Pages.Add(BoardPage.Create("第二页"));
                var shape = BoardElement.CreateShape(BoardElementType.Rectangle, 80, 70);
                original.Pages[0].Elements.Add(shape);
                var window = CreateWindow(original, new RecoveryStore(Path.Combine(_directory, choice.ToString())),
                    () => MessageBoxResult.Cancel);
                Set(window, "_chooseTeachingExit", new Func<int, int, TeachingExitChoice>((ink, transforms) =>
                {
                    Assert(ink == 2 && transforms == 1, "Exit dialog has the wrong change counts.");
                    return choice;
                }));
                Call(window, "EnterTeachingMode");
                MoveClassroomElement(window, shape.Id, 40, 15);
                DrawClassroomStroke(window);
                Call(window, "NavigateTeachingPage", 1);
                DrawClassroomStroke(window);
                Assert(!Get<bool>(window, "_isDirty"), "Classroom edits marked preparation dirty.");
                Call(window, "ExitTeachingMode");
                var history = Get<CommandHistory>(window, "_history");
                double left = choice == TeachingExitChoice.KeepInk ? 80 : 120;
                int strokes = choice == TeachingExitChoice.KeepTransforms ? 0 : 1;
                Assert(shape.Left == left && original.Pages.All(p => p.Strokes.Count == strokes) &&
                    Get<bool>(window, "_isDirty"), "Selective apply saved the wrong changes.");
                history.Undo();
                Assert(!history.CanUndo && shape.Left == 80 && original.Pages.All(p => p.Strokes.Count == 0),
                    "Applying classroom changes was not a single undo step.");
                history.Redo();
                Assert(shape.Left == left && original.Pages.All(p => p.Strokes.Count == strokes), "Apply redo failed.");
            }
        }

        private static void TeachingCopiesProtectOriginalAndRecovery()
        {
            var original = BoardDocument.CreateNew("备课");
            string source = Path.Combine(_directory, "prepared.wboard");
            string saved = Path.Combine(_directory, "classroom.wboard");
            var store = new BoardDocumentStore();
            store.Save(source, original);
            var sourceBytes = File.ReadAllBytes(source);
            var recovery = new RecoveryStore(Path.Combine(_directory, "classroom-backup"));
            var window = CreateWindow(original, recovery, () => MessageBoxResult.Cancel);
            Set(window, "_documentPath", source);
            Call(window, "RenameDocument", "未保存标题");
            SetTeachingExit(window, TeachingExitChoice.SaveCopy);
            Call(window, "EnterTeachingMode");
            DrawClassroomStroke(window);
            WaitForRecovery(window);
            var draft = recovery.Open();
            Assert(draft.Title == "未保存标题" && draft.Pages[0].Strokes.Count == 0,
                "The recovery file must contain only preparation changes.");
            string target = null;
            string error = null;
            Set(window, "_showSaveError", new Action<string>(message => error = message));
            Set(window, "_chooseSavePath", new Func<SaveFileDialog, bool, bool>((dialog, legacy) =>
            {
                Assert(dialog.Title == "另存课堂记录" && !legacy, "Classroom save used the preparation dialog.");
                if (target == null) return false;
                dialog.FileName = target;
                return true;
            }));
            Assert(!(bool)Call(window, "ExitTeachingMode") && Get<bool>(window, "_isTeachingMode"),
                "Canceled classroom save exited teaching.");
            target = source;
            Assert(!(bool)Call(window, "SaveCurrentDocument") && error.Contains("原稿"), "Allowed overwriting preparation.");
            target = Path.Combine(source, "impossible.wboard");
            Assert(!(bool)Call(window, "ExitTeachingMode") && error.Contains("失败") &&
                Get<BoardDocument>(window, "_document").Pages[0].Strokes.Count == 1,
                "A failed write lost classroom content.");
            target = saved;
            Assert((bool)Call(window, "SaveCurrentDocument") && Get<bool>(window, "_isTeachingMode"),
                "Classroom Save should create a copy and continue teaching.");
            var copy = store.Open(saved);
            Assert(copy.Id != original.Id && copy.Title.Contains("未保存标题") && copy.Pages[0].Strokes.Count == 1,
                "Saved classroom copy lost original edits or teaching ink.");
            DrawClassroomStroke(window, 250, 160);
            Assert((bool)Call(window, "ExitTeachingMode") && !Get<bool>(window, "_isTeachingMode") &&
                store.Open(saved).Pages[0].Strokes.Count == 2 && original.Pages[0].Strokes.Count == 0 &&
                Get<string>(window, "_documentPath") == source && Get<bool>(window, "_isRecoveredDocument") &&
                recovery.Exists && File.ReadAllBytes(source).SequenceEqual(sourceBytes),
                "Classroom save modified preparation, the active path or its recovery state.");
            Call(window, "Preview_Click", null, new RoutedEventArgs());
            Assert(!(bool)Call(window, "SaveCurrentDocument") && store.Open(saved).Pages[0].Strokes.Count == 2,
                "Read-only preview saved a classroom copy.");
            Call(window, "ExitTeachingMode");
        }

        private static void TeachingExitDialogSupportsSelectiveApply()
        {
            var dialog = new TeachingExitDialog(0, 2);
            try
            {
                dialog.Measure(new Size(540, 325));
                dialog.Arrange(new Rect(0, 0, 540, 325));
                Assert(!dialog.InkCheck.IsEnabled && dialog.TransformCheck.IsChecked == true && dialog.ApplyButton.IsEnabled,
                    "Exit dialog allowed unavailable ink changes.");
                dialog.TransformCheck.IsChecked = false;
                dialog.TransformCheck.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(!dialog.ApplyButton.IsEnabled, "Exit dialog allows applying an empty selection.");
            }
            finally { dialog.Close(); }
        }
    }
}
