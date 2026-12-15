using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static BoardAnimation CueFor(BoardElement item, AnimationEffect effect, int duration = 0,
            AnimationTrigger trigger = AnimationTrigger.OnClick, int delay = 0)
        {
            return new BoardAnimation { TargetId = item.Id, Effect = effect, DurationMs = duration, Trigger = trigger, DelayMs = delay };
        }

        private static FrameworkElement PlaybackVisual(MainWindow window, BoardElement item) =>
            window.BoardCanvas.Children.OfType<FrameworkElement>().Single(v => v.Tag as string == item.Id);

        private static void PlaybackGroupsRespectTimingAndTransforms()
        {
            var page = BoardPage.Create("时序");
            var a = BoardElement.CreateText(10, 10);
            var b = BoardElement.CreateText(80, 100);
            page.Elements.AddRange(new[] { a, b });
            page.Animations.Add(CueFor(a, AnimationEffect.FadeIn, 100, AnimationTrigger.OnClick, 30));
            page.Animations.Add(CueFor(a, AnimationEffect.Move, 200, AnimationTrigger.WithPrevious, 20));
            page.Animations.Add(CueFor(b, AnimationEffect.Appear, 0, AnimationTrigger.AfterPrevious, 10));
            page.Animations.Add(CueFor(a, AnimationEffect.Scale, 0));
            page.Animations.Add(CueFor(a, AnimationEffect.Rotate, 0, AnimationTrigger.AfterPrevious));
            page.Animations.Add(CueFor(a, AnimationEffect.Disappear));
            var state = new PagePlayback(page, 960);
            Assert(state.Pose(a.Id).Hidden && state.Pose(b.Id).Hidden && !state.IsRunning, "Answer leaked on the first frame.");
            state.Advance();
            state.Seek(29);
            Assert(state.Pose(a.Id).Hidden, "Entrance ignored delay.");
            state.Seek(80);
            Assert(state.Pose(a.Id).Opacity == .5 && state.Pose(a.Id).X == 15, "Parallel animation timing drifted.");
            state.Seek(259);
            Assert(state.Pose(b.Id).Hidden && state.Pose(a.Id).X == 100, "AfterPrevious started early.");
            state.Seek(260);
            Assert(!state.Pose(b.Id).Hidden && !state.IsRunning, "Zero-duration cue was skipped.");
            state.Advance();
            Assert(state.Pose(a.Id).Scale == 1.25 && state.Pose(a.Id).Rotation == 90 && state.Pose(a.Id).X == 100,
                "A subsequent animation lost a previous transform.");
            state.Advance();
            Assert(state.Pose(a.Id).Hidden && !state.HasNext && !state.IsRunning, "Last exit did not finish.");

            foreach (AnimationEffect effect in Enum.GetValues(typeof(AnimationEffect)))
            {
                var step = CueFor(a, effect, 800, AnimationTrigger.WithPrevious);
                if (effect == AnimationEffect.Path) step.Path = new System.Collections.Generic.List<MotionPoint>
                    { new MotionPoint(), new MotionPoint { X = 40, Y = -20 }, new MotionPoint { X = 90, Y = 30 } };
                var run = new PagePlayback(page, 960, step);
                Assert(run.IsRunning, "Auto-start failed: " + effect);
                run.Seek(100);
                var mid = run.Pose(a.Id);
                switch (effect)
                {
                    case AnimationEffect.FadeIn: Assert(mid.Opacity == .125, "Fade in"); break;
                    case AnimationEffect.FadeOut: Assert(mid.Opacity == .875, "Fade out"); break;
                    case AnimationEffect.WipeIn: Assert(mid.Reveal == .125, "Wipe in"); break;
                    case AnimationEffect.WipeOut: Assert(mid.Reveal == .875, "Wipe out"); break;
                    case AnimationEffect.FlyIn: Assert(mid.X < -960, "Fly in"); break;
                    case AnimationEffect.FlyOut: Assert(mid.X > 0, "Fly out"); break;
                    case AnimationEffect.Flash: Assert(mid.Opacity < 1, "Flash"); break;
                    case AnimationEffect.Shake: run.Seek(50); Assert(run.Pose(a.Id).X > 5, "Shake"); break;
                    case AnimationEffect.Path: Assert(mid.X == 10 && mid.Y == -5, "Path interpolation"); break;
                    case AnimationEffect.Rotate: Assert(mid.Rotation == 11.25, "Rotate"); break;
                    case AnimationEffect.Scale: Assert(mid.Scale == 1.03125, "Scale"); break;
                    case AnimationEffect.Move: Assert(mid.X == 12.5, "Move"); break;
                    default: Assert(mid.Hidden == step.IsExit, "Appear/disappear"); break;
                }
                run.Advance();
                var end = run.Pose(a.Id);
                Assert(!run.IsRunning && end.Hidden == step.IsExit && end.Reveal == 1 && end.Opacity == 1 &&
                    end.X == (effect == AnimationEffect.Move ? 100 : effect == AnimationEffect.Path ? 90 : 0),
                    "Temporary effect persisted: " + effect);
            }

            page.Animations.Clear();
            page.Animations.Add(new BoardAnimation
            {
                TargetId = a.Id, Effect = AnimationEffect.Scale, DurationMs = 1000,
                ScaleFrom = .05, Scale = 1
            });
            page.Animations.Add(new BoardAnimation
            {
                TargetId = a.Id, Effect = AnimationEffect.Rotate, Trigger = AnimationTrigger.WithPrevious,
                DurationMs = 1000, DegreesFrom = -90, Degrees = 0
            });
            page.Animations.Add(new BoardAnimation
            {
                TargetId = a.Id, Effect = AnimationEffect.Color, Trigger = AnimationTrigger.WithPrevious,
                DurationMs = 1000, ColorFrom = "#FF000000", ColorTo = "#FFFFFFFF",
                ColorTarget = AnimationColorTarget.Text
            });
            var endpointPlayback = new PagePlayback(page, 960);
            endpointPlayback.Advance();
            Assert(Math.Abs(endpointPlayback.Pose(a.Id).Scale - .05) < .001 && endpointPlayback.Pose(a.Id).Rotation == -90,
                "Imported animation start values were not applied on the first frame.");
            endpointPlayback.Seek(500);
            Assert(Math.Abs(endpointPlayback.Pose(a.Id).Scale - .525) < .001 && endpointPlayback.Pose(a.Id).Rotation == -45,
                "Imported animation endpoints did not interpolate together.");
            Assert(endpointPlayback.Pose(a.Id).TextColor == "#FF808080", "Color animation did not interpolate text color.");
            endpointPlayback.Seek(1000);
            Assert(endpointPlayback.Pose(a.Id).Scale == 1 && endpointPlayback.Pose(a.Id).Rotation == 0 &&
                endpointPlayback.Pose(a.Id).TextColor == "#FFFFFFFF",
                "Imported animation end values did not settle correctly.");

            page.Animations.Clear();
            page.Animations.Add(CueFor(a, AnimationEffect.FadeIn, 900, AnimationTrigger.AfterPrevious));
            var auto = new PagePlayback(page, 960);
            auto.Seek(100);
            auto.SetHidden(a.Id, true);
            auto.Seek(800);
            Assert(auto.Pose(a.Id).Hidden, "A later frame overwrote a manual visibility change.");

            var directionalWipe = CueFor(a, AnimationEffect.WipeIn, 1000);
            directionalWipe.WipeDirection = AnimationWipeDirection.BottomToTop;
            var wipePlayback = new PagePlayback(page, 960, directionalWipe);
            wipePlayback.Seek(500);
            Rect clip = ((Geometry)typeof(MainWindow).GetMethod("WipeClip", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .Invoke(null, new object[] { a, wipePlayback.Pose(a.Id) })).Bounds;
            Assert(clip.X == 0 && clip.Y == a.Height / 2 && clip.Width == a.Width && clip.Height == a.Height / 2,
                "Directional wipe did not reveal from the configured edge.");

            Geometry PatternGeometry(AnimationWipePattern pattern)
            {
                directionalWipe.WipePattern = pattern;
                directionalWipe.WipeSpokes = pattern == AnimationWipePattern.Wheel ? 4 : 1;
                var patternPlayback = new PagePlayback(page, 960, directionalWipe);
                patternPlayback.Seek(500);
                return (Geometry)typeof(MainWindow).GetMethod("WipeClip",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(null, new object[] { a, patternPlayback.Pose(a.Id) });
            }
            Assert(((GeometryGroup)PatternGeometry(AnimationWipePattern.BlindsHorizontal)).Children.Count == 8 &&
                ((GeometryGroup)PatternGeometry(AnimationWipePattern.CheckerboardAcross)).Children.Count == 24 &&
                ((GeometryGroup)PatternGeometry(AnimationWipePattern.BarnVertical)).Children.Count == 2 &&
                ((GeometryGroup)PatternGeometry(AnimationWipePattern.BoxOut)).Children.Count == 4 &&
                ((GeometryGroup)PatternGeometry(AnimationWipePattern.DiamondIn)).Children.Count == 1 &&
                ((GeometryGroup)PatternGeometry(AnimationWipePattern.Wheel)).Children.Count == 4,
                "Imported patterned wipes did not create their expected clipping geometry.");
            page.Elements.Clear();
            Assert(!new PagePlayback(page, 960).HasNext, "A missing target left an empty click group.");
        }

        private static void AnimationPreviewsRestoreEditor()
        {
            var doc = BoardDocument.CreateNew();
            var page = doc.Pages[0];
            var item = BoardElement.CreateShape(BoardElementType.Ellipse, 50, 60);
            item.Rotation = 20;
            item.Opacity = .75;
            page.Elements.Add(item);
            page.Animations.Add(CueFor(item, AnimationEffect.FadeIn, 400));
            page.Animations.Add(CueFor(item, AnimationEffect.Move));
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "draft-preview")), () => MessageBoxResult.Cancel);
            ChooseBoardElement(window, item);
            ClickInspector(window.AnimationsTab);
            window.AnimationEffectCombo.SelectedIndex = (int)AnimationEffect.Path;
            window.AnimationParameterText.Text = "0,0 90,30 200,-20";
            ClickInspector(window.PreviewAnimationStep);
            Call(window, "TickPlayback", 200);
            var matrix = PlaybackVisual(window, item).RenderTransform.Value;
            Assert(matrix.OffsetX == 90 && matrix.OffsetY == 30 && window.AnimationPreviewOverlay.Visibility == Visibility.Visible &&
                Get<Canvas>(window, "_selectionAdorner") == null, "Draft preview failed to follow the adjusted path.");
            ClickInspector(window.StopAnimationPreview);
            Assert(PlaybackVisual(window, item).RenderTransform is RotateTransform && Get<Canvas>(window, "_selectionAdorner") != null &&
                window.AnimationParameterText.Text.Contains("90,30") && !Get<CommandHistory>(window, "_history").CanUndo,
                "Stop changed the draft, selection or history.");
            ClickInspector(window.PreviewAnimationPage);
            Call(window, "TickPlayback", 200);
            Assert(PlaybackVisual(window, item).Opacity == .375, "Whole-page preview did not use saved effects and base opacity.");
            Call(window, "TickPlayback", 200);
            Call(window, "TickPlayback", 350);
            Assert(PlaybackVisual(window, item).RenderTransform.Value.OffsetX == 100, "Page preview did not advance automatically.");
            Call(window, "TickPlayback", 700);
            Assert(window.AnimationPreviewOverlay.Visibility == Visibility.Collapsed && item.Left == 50 && item.Rotation == 20 &&
                !Get<DispatcherTimer>(window, "_playbackTimer").IsEnabled && window.AnimationSteps.SelectedIndex == 0,
                "Automatic stop did not restore preparation.");
            page.Animations[0].DurationMs = 80;
            Call(window, "EnterTeachingMode");
            Assert(window.TeachingNextButton.IsEnabled, "Last page disabled its remaining steps.");
            ClickInspector(window.TeachingNextButton);
            var timer = Get<DispatcherTimer>(window, "_playbackTimer");
            Assert(timer.IsEnabled, "Real playback timer did not start.");
            var deadline = System.Diagnostics.Stopwatch.StartNew();
            while (timer.IsEnabled && deadline.ElapsedMilliseconds < 3000)
                WaitForTask(System.Threading.Tasks.Task.Delay(20));
            Assert(!timer.IsEnabled && PlaybackVisual(window, item).Opacity == item.Opacity && window.TeachingNextButton.IsEnabled,
                "Dispatcher did not advance from fade to the next click group.");
            ClickInspector(window.TeachingNextButton);
            Assert(!window.TeachingNextButton.IsEnabled && PlaybackVisual(window, item).RenderTransform.Value.OffsetX == 100,
                "The final step on the final page was skipped.");
            Call(window, "ExitTeachingMode");
        }

        private static void ReadOnlyLinksAndTransitionsPreserveState()
        {
            var doc = BoardDocument.CreateNew();
            var first = doc.Pages[0];
            var answer = BoardElement.CreateText(440, 210);
            answer.InitiallyHidden = true;
            first.Elements.Add(answer);
            var actions = new[] { InteractionAction.Show, InteractionAction.Hide, InteractionAction.Toggle };
            var buttons = actions.Select((action, i) => BoardElement.CreateShape(BoardElementType.Rectangle, 10 + 200 * i, 40)).ToArray();
            for (int i = 0; i < actions.Length; i++)
            {
                buttons[i].Interaction = new BoardInteraction { Action = actions[i], TargetId = answer.Id };
                first.Elements.Add(buttons[i]);
            }
            buttons[0].IsLocked = true;
            first.Animations.Add(CueFor(buttons[0], AnimationEffect.Move, 1000));
            foreach (var transition in new[] { BoardTransition.Push, BoardTransition.Wipe, BoardTransition.Fade })
            {
                var page = BoardPage.Create(transition.ToString());
                page.Transition = transition;
                doc.Pages.Add(page);
            }
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "readonly-playback")), () => MessageBoxResult.Cancel);
            Call(window, "RenameDocument", "保留重做");
            var history = Get<CommandHistory>(window, "_history");
            history.Undo();
            long revision = Get<long>(window, "_editRevision");
            Call(window, "Preview_Click", null, new RoutedEventArgs());
            Assert(!window.BoardCanvas.IsHitTestVisible && (string)window.PreviewNextButton.Content == "下一步", "Read-only animation controls missing.");
            var canvas = window.BoardCanvas;
            DetachCanvasForRendering(window);
            using (var source = new HwndSource(new HwndSourceParameters("Playback verification")
            { Width = 960, Height = 540, WindowStyle = unchecked((int)0x80000000) }))
            {
                source.RootVisual = canvas;
                canvas.Measure(new Size(960, 540));
                canvas.Arrange(new Rect(0, 0, 960, 540));
                string hit = (string)Call(window, "PlaybackLinkAt", new Point(40, 60));
                Assert(hit == buttons[0].Id, "Read-only hit testing did not reach locked object.");
                Call(window, "TriggerPlaybackLink", hit);
                Assert(PlaybackVisual(window, answer).Visibility == Visibility.Visible, "Show action failed.");
                Call(window, "TriggerPlaybackLink", buttons[1].Id);
                Assert(PlaybackVisual(window, answer).Visibility == Visibility.Hidden, "Hide action failed.");
                Call(window, "TriggerPlaybackLink", buttons[2].Id);
                Assert(PlaybackVisual(window, answer).Visibility == Visibility.Visible, "Toggle action failed.");
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Right) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                Call(window, "Window_PreviewKeyDown", window, key);
                Call(window, "TickPlayback", 500);
                Assert(key.Handled, "Keyboard did not handle the right key.");
                Assert(PlaybackVisual(window, buttons[0]).RenderTransform.Value.OffsetX == 50, "Move failed at 500ms.");
                canvas.UpdateLayout();
                Assert((string)Call(window, "PlaybackLinkAt", new Point(40, 60)) == null &&
                    (string)Call(window, "PlaybackLinkAt", new Point(90, 60)) == hit, "Transformed link was not hit at its new position.");
                ClickInspector(window.PreviewNextButton);
                Assert(PlaybackVisual(window, buttons[0]).RenderTransform.Value.OffsetX == 100 &&
                    Get<string>(window, "_activePageId") == first.Id, "A second press skipped the end of a group.");
                canvas.UpdateLayout();
                ClickInspector(window.PreviewNextButton);
                Call(window, "TickPlayback", 160);
                Assert(canvas.RenderTransform.Value.OffsetX == 480 && window.OutgoingPage.Source != null, "Push did not move pages.");
                ClickInspector(window.PreviewNextButton);
                Call(window, "TickPlayback", 160);
                Assert(canvas.RenderTransform.Value.IsIdentity && canvas.Clip.Bounds.Width == 480, "Old push persisted during wipe.");
                ClickInspector(window.PreviewNextButton);
                Call(window, "TickPlayback", 160);
                Assert(canvas.Clip == null && canvas.Opacity == .5 && !window.PreviewNextButton.IsEnabled, "Fade or last page bounds failed.");
                Call(window, "SelectPage", first.Id);
                Call(window, "TickPlayback", 1000);
                Assert(canvas.Opacity == 1 && window.OutgoingPage.Source == null && PlaybackVisual(window, answer).Visibility == Visibility.Visible &&
                    PlaybackVisual(window, buttons[0]).RenderTransform.Value.OffsetX == 100, "Rapid switching lost visibility or motion.");
                Call(window, "ExitTeachingMode");
                Assert(history.CanRedo && !history.CanUndo && revision == Get<long>(window, "_editRevision") && answer.InitiallyHidden &&
                    ReferenceEquals(doc, Get<BoardDocument>(window, "_document")) && PlaybackVisual(window, buttons[0]).RenderTransform.Value.IsIdentity,
                    "Read-only interactions leaked into preparation.");
            }
        }

        private static void TwoClassesCanUseOneLesson()
        {
            var doc = BoardDocument.CreateNew("辅助线讲解");
            var first = doc.Pages[0];
            var notes = BoardPage.Create("知识点");
            doc.Pages.Add(notes);
            var line = BoardElement.CreateShape(BoardElementType.Line, 50, 80);
            var proof = BoardElement.CreateText(40, 250);
            var answer = BoardElement.CreateText(40, 370);
            proof.Content = "底 × 高 ÷ 2";
            answer.Content = "24 平方厘米";
            var jump = BoardElement.CreateShape(BoardElementType.Rectangle, 680, 120);
            jump.Interaction = new BoardInteraction { Action = InteractionAction.GoToPage, TargetId = notes.Id };
            var back = BoardElement.CreateText(70, 80);
            back.Interaction = new BoardInteraction { Action = InteractionAction.Return };
            notes.Elements.Add(back);
            doc.Pages.Insert(1, BoardPage.Create("插入的页面"));
            first.Elements.AddRange(new[] { line, proof, answer, jump });
            first.Animations.Add(CueFor(line, AnimationEffect.Appear));
            first.Animations.Add(CueFor(proof, AnimationEffect.WipeIn, 500));
            first.Animations.Add(CueFor(answer, AnimationEffect.Appear));
            var store = new BoardDocumentStore();
            string original = Path.Combine(_directory, "step-lesson.wboard");
            string saved = Path.Combine(_directory, "step-lesson-1.wboard");
            store.Save(original, doc);
            var window = CreateWindow(store.Open(original), new RecoveryStore(Path.Combine(_directory, "two-classes")), () => MessageBoxResult.Cancel);
            var preparation = Get<CommandHistory>(window, "_history");
            Set(window, "_documentPath", original);
            Call(window, "EnterTeachingMode");
            var live = Get<BoardDocument>(window, "_document");
            Assert(((BoardPage)Call(window, "NavigationPreview", live.Pages[0])).Elements.Single().Id == jump.Id,
                "Navigation thumbnail leaked answers.");
            ClickInspector(window.TeachingNextButton);
            Assert(PlaybackVisual(window, line).Visibility == Visibility.Visible && PlaybackVisual(window, proof).Visibility == Visibility.Hidden,
                "Auxiliary line did not appear alone.");
            ClickInspector(window.TeachingNextButton);
            Call(window, "TickPlayback", 250);
            Call(window, "TriggerPlaybackLink", jump.Id);
            Assert(Get<string>(window, "_activePageId") == notes.Id, "Jump followed an old page index.");
            Call(window, "TickPlayback", 2000);
            Call(window, "TriggerPlaybackLink", back.Id);
            Assert(PlaybackVisual(window, proof).Clip.Bounds.Width == proof.Width / 2 && PlaybackVisual(window, answer).Visibility == Visibility.Hidden,
                "Returning from the notes page did not resume the same frame.");
            Call(window, "TickPlayback", 250);
            DrawClassroomStroke(window, 460, 320);
            Call(window, "TriggerPlaybackLink", jump.Id);
            Assert(Get<string>(window, "_activePageId") == first.Id && PlaybackVisual(window, proof).Clip == null,
                "Pen triggered a link or redrawing restarted playback.");
            Call(window, "TeachingEraser_Click", null, new RoutedEventArgs());
            Call(window, "TriggerPlaybackLink", jump.Id);
            Assert(Get<string>(window, "_activePageId") == first.Id, "Eraser activated a link.");
            Call(window, "TeachingSelect_Click", null, new RoutedEventArgs());
            Set(window, "_pressPosition", new Point(10, 10));
            Assert((bool)Call(window, "IsLinkDrag", new Point(40, 10)) && !(bool)Call(window, "IsLinkDrag", new Point(11, 10)),
                "Click and drag were not distinguished.");
            MoveClassroomElement(window, jump.Id, 12, 5);
            Assert(Get<string>(window, "_activePageId") == first.Id, "Dragging a linked object changed pages.");
            ClickInspector(window.TeachingNextButton);
            Assert(PlaybackVisual(window, answer).Visibility == Visibility.Visible && (string)window.TeachingNextButton.Content == "下一页",
                "Answer was not the final step.");
            var prepared = Get<BoardDocument>(window, "_document");
            preparation.ValidateApplied = () => "模拟合并超限";
            SetTeachingExit(window, TeachingExitChoice.KeepAll);
            Assert(!(bool)Call(window, "ExitTeachingMode") && ReferenceEquals(Get<BoardDocument>(window, "_document"), prepared) &&
                PlaybackVisual(window, answer).Visibility == Visibility.Visible, "Rejected merge ended the class.");
            SetTeachingExit(window, TeachingExitChoice.SaveCopy);
            Set(window, "_chooseSavePath", new Func<SaveFileDialog, bool, bool>((dialog, legacy) => { dialog.FileName = saved; return true; }));
            Assert((bool)Call(window, "ExitTeachingMode") && store.Open(saved).Pages[0].Strokes.Count == 1 &&
                store.Open(original).Pages[0].Strokes.Count == 0, "Saving classroom ink changed the preparation file.");
            Call(window, "EnterTeachingMode");
            Assert(Get<BoardDocument>(window, "_document").Pages[0].Strokes.Count == 0 &&
                new[] { line, proof, answer }.All(item => PlaybackVisual(window, item).Visibility == Visibility.Hidden) &&
                Canvas.GetLeft(PlaybackVisual(window, jump)) == jump.Left, "Second class inherited ink, answers or a position change.");
            Call(window, "ExitTeachingMode");
        }
    }
}
