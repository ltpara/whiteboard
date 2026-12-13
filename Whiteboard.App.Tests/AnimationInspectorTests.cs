using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void ClickInspector(Button button)
        {
            Assert(button.IsEnabled, "Disabled inspector button: " + button.Name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        private static void ChooseBoardElement(MainWindow window, BoardElement element)
        {
            Call(window, "SelectOnly", element?.Id);
            Call(window, "UpdateSelectionPanel");
            Call(window, "UpdateElementSelectionVisuals");
        }

        private static void AnimationInspectorEditsAndOrdersSteps()
        {
            var document = BoardDocument.CreateNew();
            var page = document.Pages[0];
            var answer = BoardElement.CreateText(130, 210);
            answer.Content = "计算结果";
            page.Elements.Add(answer);
            var window = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "animations")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            ClickInspector(window.AnimationsTab);
            Assert(window.PageTransitionCard.Visibility == Visibility.Visible && window.PropertyInspector.Visibility == Visibility.Collapsed,
                "The animation tab did not show page transitions.");
            window.PageTransitionCombo.SelectedIndex = (int)BoardTransition.Push;
            Assert(page.Transition == BoardTransition.Push, "Transition editor did not update the page.");
            history.Undo();
            Assert(page.Transition == BoardTransition.None && window.PageTransitionCombo.SelectedIndex == 0, "Transition undo failed.");
            history.Redo();
            ChooseBoardElement(window, answer);
            Assert(window.PageTransitionCard.Visibility == Visibility.Collapsed && (string)window.AnimationTarget.SelectedValue == answer.Id,
                "Selecting a single object didn't select its target.");
            window.AnimationEffectCombo.SelectedIndex = (int)AnimationEffect.FadeIn;
            window.AnimationDuration.Text = "0.7";
            window.AnimationDelay.Text = "0.25";
            ClickInspector(window.AddAnimation);
            Assert(page.Animations.Count == 1 && page.Animations[0].DurationMs == 700 && page.Animations[0].DelayMs == 250 &&
                window.AnimationSteps.SelectedIndex == 0, "Animation timing or selection was lost after insertion.");
            window.AnimationEffectCombo.SelectedIndex = (int)AnimationEffect.Move;
            window.AnimationTriggerCombo.SelectedIndex = (int)AnimationTrigger.WithPrevious;
            window.AnimationParameterText.Text = "25,-20";
            ClickInspector(window.AddAnimation);
            var movement = page.Animations.Last();
            Assert(movement.OffsetY == -20 && movement.Trigger == AnimationTrigger.WithPrevious, "Move parameters ignored.");
            ClickInspector(window.MoveAnimationUp);
            Assert(page.Animations.First() == movement && window.AnimationSteps.SelectedIndex == 0, "Move up lost selection.");
            ClickInspector(window.MoveAnimationDown);
            Assert(page.Animations.Last() == movement && window.AnimationSteps.SelectedIndex == 1, "Move down failed.");
            Call(window, "MoveAnimationStep", 1, 0);
            Assert(page.Animations.First() == movement, "Drag reorder operation failed.");
            history.Undo();
            Assert(page.Animations.Last() == movement, "Undo did not restore order.");
            history.Redo();
            window.AnimationDelay.Text = "-1";
            ClickInspector(window.ApplyAnimation);
            Assert(window.AnimationError.Text.Length > 0 && page.Animations.First() == movement, "Negative delay was accepted.");
            window.AnimationDelay.Text = "0.125";
            window.AnimationTriggerCombo.SelectedIndex = (int)AnimationTrigger.AfterPrevious;
            ClickInspector(window.ApplyAnimation);
            Assert(page.Animations[0].DelayMs == 125 && page.Animations[0].Trigger == AnimationTrigger.AfterPrevious,
                "Timing edits did not apply to the selected step.");
            ClickInspector(window.RemoveAnimation);
            Assert(page.Animations.Count == 1 && page.Animations[0].IsEntrance, "Wrong step removed.");
            history.Undo();
            Assert(page.Animations.Count == 2 && page.Animations[0].DelayMs == 125, "Removing a step could not be undone.");
            window.Width = 900;
            window.Height = 520;
            window.Measure(new Size(900, 520));
            window.Arrange(new Rect(0, 0, 900, 520));
            Call(window, "UpdateEditorLayout");
            window.RootLayoutGrid.Measure(new Size(884, 480));
            window.RootLayoutGrid.Arrange(new Rect(0, 0, 884, 480));
            window.RootLayoutGrid.UpdateLayout();
            var pane = window.AnimationInspector;
            Assert(window.AnimationInspector.ScrollableHeight > 0 && window.AnimationInspector.ViewportWidth >= window.AnimationInspector.ExtentWidth - 1 &&
                window.ApplyAnimation.ActualWidth > 60, $"Animation panel scroll {pane.ScrollableHeight}, viewport {pane.ViewportWidth}x{pane.ViewportHeight}, content {pane.ExtentWidth}x{pane.ExtentHeight}, button {window.ApplyAnimation.ActualWidth}.");
            ClickInspector(window.PropertiesTab);
            Assert(window.PropertyInspector.Visibility == Visibility.Visible && window.AnimationInspector.Visibility == Visibility.Collapsed,
                "Cannot return to the property inspector.");
        }

        private static void InteractionCopiesAndRepairsReferences()
        {
            var document = BoardDocument.CreateNew();
            var first = document.Pages[0];
            var trigger = BoardElement.CreateText(40, 40);
            var target = BoardElement.CreateShape(BoardElementType.Rectangle, 120, 200);
            first.Elements.AddRange(new[] { trigger, target });
            var recovery = new RecoveryStore(Path.Combine(_directory, "interactions"));
            var window = CreateWindow(document, recovery, () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            ClickInspector(window.InteractionsTab);
            Assert(!window.InteractionCard.IsEnabled, "An interaction must have a source object.");
            ChooseBoardElement(window, trigger);
            window.InteractionActionCombo.SelectedIndex = (int)InteractionAction.Toggle + 1;
            window.InteractionTarget.SelectedValue = target.Id;
            ClickInspector(window.ApplyInteraction);
            Assert(trigger.Interaction?.TargetId == target.Id, "Could not link an object to its target.");
            history.Undo();
            Assert(trigger.Interaction == null, "Undo did not remove interaction.");
            history.Redo();
            ChooseBoardElement(window, target);
            window.InitiallyHiddenCheck.IsChecked = true;
            ClickInspector(window.ApplyInteraction);
            ClickInspector(window.AnimationsTab);
            window.AnimationEffectCombo.SelectedIndex = (int)AnimationEffect.Path;
            window.AnimationParameterText.Text = "0,0 50,50 100,0";
            ClickInspector(window.AddAnimation);
            Call(window, "DuplicatePage", first.Id);
            var second = document.Pages.Last();
            Assert(second.Elements[1].InitiallyHidden && second.Elements[0].Interaction.TargetId == second.Elements[1].Id &&
                second.Animations[0].TargetId == second.Elements[1].Id && second.Elements[1].Id != target.Id &&
                !ReferenceEquals(first.Animations[0].Path[1], second.Animations[0].Path[1]), "Page copy did not remap the target or isolate path points.");
            Call(window, "SelectMany", second.Elements.ToArray(), second.Elements[0].Id);
            Call(window, "CopySelectedElement");
            Call(window, "PasteClipboardElement");
            Assert(second.Elements.Count == 4 && second.Elements[2].Interaction.TargetId == second.Elements[3].Id &&
                second.Animations.Count == 2 && second.Animations[1].TargetId == second.Elements[3].Id,
                "Pasting two objects left references pointing at the originals.");
            history.Undo();
            Assert(second.Animations.Count == 1 && second.Elements.Count == 2, "Undo left an orphan animation.");
            history.Redo();
            ChooseBoardElement(window, second.Elements[1]);
            Call(window, "DeleteSelectedElement");
            Assert(window.RepairInteractionButton.Visibility == Visibility.Visible, "Missing target was not flagged.");
            ClickInspector(window.RepairInteractionButton);
            Assert(window.InteractionError.Text.Length > 0, "Repair did not open the broken link.");
            window.InteractionTarget.SelectedValue = second.Elements[2].Id;
            ClickInspector(window.ApplyInteraction);
            ClickInspector(window.RepairInteractionButton);
            Assert(window.AnimationError.Text.Length > 0, "Repair did not select the orphaned animation.");
            window.AnimationTarget.SelectedValue = second.Elements[2].Id;
            ClickInspector(window.ApplyAnimation);
            Assert(window.RepairInteractionButton.Visibility == Visibility.Collapsed &&
                second.Elements[0].Interaction.TargetId == second.Elements[2].Id && second.Animations[0].TargetId == second.Elements[2].Id,
                "Reference repair did not resolve all broken targets.");
            ChooseBoardElement(window, second.Elements[0]);
            ClickInspector(window.InteractionsTab);
            window.InteractionActionCombo.SelectedIndex = (int)InteractionAction.GoToPage + 1;
            window.InteractionTarget.SelectedValue = first.Id;
            ClickInspector(window.ApplyInteraction);
            WaitForRecovery(window);
            var snapshot = recovery.Open().Pages[1];
            Assert(snapshot.Animations.Count == 2 && snapshot.Elements[0].Interaction.TargetId == first.Id,
                "Recovery lost interactive authoring data.");
            string path = Path.Combine(_directory, "interactive-pages.wboard");
            Set(window, "_documentPath", path);
            Assert((bool)Call(window, "SaveCurrentDocument"), "Interactive document save failed.");
            var reopened = new BoardDocumentStore().Open(path).Pages[1];
            Assert(reopened.Animations.Count == 2 && reopened.Elements[0].Interaction.Action == InteractionAction.GoToPage &&
                reopened.Animations[0].Path[1].X == 50, "Saving and reopening lost the path or action.");
            Call(window, "DeletePage", first.Id);
            Assert(window.RepairInteractionButton.Visibility == Visibility.Visible, "Deleted page link is unmarked.");
            history.Undo();
            Assert(window.RepairInteractionButton.Visibility == Visibility.Collapsed, "Undoing page delete did not repair its link.");
        }
    }
}
