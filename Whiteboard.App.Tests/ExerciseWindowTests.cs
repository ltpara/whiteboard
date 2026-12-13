using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void RaiseClassroomDrop(UIElement target, object payload)
        {
            var data = new DataObject(ClassroomActivityDragDrop.DataFormat, payload);
            var ctor = typeof(DragEventArgs).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
            var args = (DragEventArgs)ctor.Invoke(new object[]
                { data, DragDropKeyStates.None, DragDropEffects.Move, target, new Point(0, 0) });
            args.RoutedEvent = UIElement.DropEvent;
            target.RaiseEvent(args);
        }

        private static void ExerciseEditorSupportsDraftRowsAndCancellation()
        {
            var existing = ExerciseEditor.Sample(ExerciseKind.Sequence);
            var before = existing.Clone();
            var canceled = new ExerciseEditor(ExerciseKind.Sequence, existing);
            ((TextBox)((Grid)((StackPanel)canceled.FindName("Rows")).Children[0]).Children[1]).Text = "不应写回";
            canceled.Close();
            Assert(existing.Items[0].Prompt == before.Items[0].Prompt,
                "Canceling exercise configuration mutated the persisted draft.");

            var editor = new ExerciseEditor(ExerciseKind.Sequence, existing);
            var rows = (StackPanel)editor.FindName("Rows");
            ((Button)editor.FindName("AddRow")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var finalRow = (Grid)rows.Children[rows.Children.Count - 1];
            finalRow.Children.OfType<TextBox>().Single().Text = "完成";
            Assert(rows.Children.Count == before.Items.Count + 1,
                "Exercise editor did not append a new row.");
            var firstRowActions = ((Grid)rows.Children[0]).Children.OfType<StackPanel>().Single();
            firstRowActions.Children.OfType<Button>().ElementAt(1).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(Get<BoardExercise>(editor, "_draft").Items[1].Prompt == before.Items[0].Prompt,
                "Exercise editor move-down did not reorder its draft rows.");
            rows = (StackPanel)editor.FindName("Rows");
            var secondRowActions = ((Grid)rows.Children[1]).Children.OfType<StackPanel>().Single();
            secondRowActions.Children.OfType<Button>().ElementAt(2).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(rows.Children.Count == before.Items.Count &&
                Get<BoardExercise>(editor, "_draft").Items.All(item => item.Prompt != before.Items[0].Prompt),
                "Exercise editor did not delete the selected row.");
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new Action(() => Call(editor, "Save_Click", null, new RoutedEventArgs())));
            Assert(editor.ShowDialog() == true && editor.Result != null && editor.Result.Items.Count == before.Items.Count,
                "Exercise editor did not validate and save the edited draft.");
            Assert(existing.Items.Select(item => item.Prompt).SequenceEqual(before.Items.Select(item => item.Prompt)),
                "Saving the editor draft mutated the source activity.");
        }

        private static void ClassroomExerciseEditorAndWindows()
        {
            var document = BoardDocument.CreateNew();
            var page = document.Pages[0];
            page.MatchActivity = new BoardMatchActivity { Pairs = new System.Collections.Generic.List<BoardMatchPair>
            {
                new BoardMatchPair { Id = "one", Prompt = "一", Answer = "1" }, new BoardMatchPair { Id = "two", Prompt = "二", Answer = "2" }
            }};
            page.ChoiceActivity = new BoardChoiceActivity { Questions = new System.Collections.Generic.List<BoardChoiceQuestion>
            {
                new BoardChoiceQuestion { Id = "q", Prompt = "选？", CorrectOptionId = "a", Options = new System.Collections.Generic.List<BoardChoiceOption>
                { new BoardChoiceOption { Id = "a", Text = "是" }, new BoardChoiceOption { Id = "b", Text = "否" }, new BoardChoiceOption { Id = "c", Text = "也许" } } }
            }};
            var main = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "exercise-ui")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(main, "_history");
            foreach (ExerciseKind kind in Enum.GetValues(typeof(ExerciseKind)))
            {
                var editor = new ExerciseEditor(kind, null);
                BoardExercise configured = editor.ReadExercise();
                Assert(configured != null && configured.Kind == kind, "Invalid built-in sample or editor row layout: " + kind);
                editor.Theme.SelectedIndex = 2;
                editor.ShowTime.IsChecked = false;
                configured = editor.ReadExercise();
                Assert(configured.Theme == 2 && !configured.ShowTime, "Theme and timer options were not read back: " + kind);
                var play = new ExerciseWindow(configured);
                try
                {
                    var session = Get<ExerciseSession>(play, "_session");
                    var board = (StackPanel)play.FindName("Board");
                    var submit = (Button)play.FindName("Submit");
                    Assert(board.Children.Count > 0 && play.FindName("Heading") is TextBlock &&
                        ((TextBlock)play.FindName("Clock")).Visibility == Visibility.Collapsed,
                        "Exercise renderer, timer setting, or title was incorrect: " + kind);
                    if (kind == ExerciseKind.Teams)
                        Assert(!((TextBlock)play.FindName("Score")).Text.Contains(":"),
                            "Disabling the activity timer did not hide per-team time.");
                    if (kind == ExerciseKind.SortCards || kind == ExerciseKind.Subgroups)
                    {
                        for (int i = 0; i < session.Total; i++)
                        {
                            var item = session.Exercise.Items[i];
                            int target = session.Categories.ToList().FindIndex(c => c.Answer == item.Answer && c.Group == item.Group);
                            var panels = board.Children.OfType<WrapPanel>().ToArray();
                            var category = board.Children.OfType<WrapPanel>().First().Children.OfType<Button>().Single(b => (int)b.Tag == target);
                            RaiseClassroomDrop(category, i);
                        }
                        submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert(session.Complete && session.Score == session.Total, "Classification play failed: " + kind);
                    }
                    else if (kind == ExerciseKind.TrueFalse || kind == ExerciseKind.Teams)
                    {
                        for (int question = 0; question < session.Total; question++)
                        {
                            var answers = ((UniformGrid)board.Children.OfType<UniformGrid>().First()).Children.OfType<Button>().ToArray();
                            answers.Single(b => (string)b.Content == session.Exercise.Items[question].Answer).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            if (question == 0) Assert(session.Answered && submit.IsEnabled, "Judgment did not provide answer feedback: " + kind);
                            if (question + 1 < session.Total) submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        }
                        Assert(session.Complete, "Judgment navigation failed: " + kind);
                    }
                    else if (kind == ExerciseKind.FillBlanks)
                    {
                        for (int i = 0; i < session.Total; i++)
                        {
                            int tile = session.Words.ToList().IndexOf(session.Exercise.Items[0].Answer.Split('/')[i]);
                            var wordPanel = board.Children.OfType<WrapPanel>().Last();
                            Assert(wordPanel.Children.OfType<Button>().Any(b => (int)b.Tag == tile),
                                "Correct or distractor word tile disappeared before it was placed.");
                            var blank = board.Children.OfType<WrapPanel>().First().Children.OfType<Button>().Single(b => (int)b.Tag == i);
                            RaiseClassroomDrop(blank, tile);
                        }
                        submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert(session.Complete && session.Score == session.Total, "Fill-in activity failed.");
                    }
                    else if (kind == ExerciseKind.Sequence)
                    {
                        int selectedSequenceTile = session.Tiles[session.Total - 1];
                        var firstOrderCards = board.Children.OfType<StackPanel>().Single().Children.OfType<DockPanel>()
                            .SelectMany(row => row.Children.OfType<Button>()).ToArray();
                        firstOrderCards.Single(button => (int)button.Tag == selectedSequenceTile)
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        int beforeArrowPosition = session.Tiles.ToList().IndexOf(selectedSequenceTile);
                        Assert(Call(play, "MoveSequenceByKeyboard", Key.Up).Equals(true) &&
                            session.Tiles.ToList().IndexOf(selectedSequenceTile) == beforeArrowPosition - 1 &&
                            Call(play, "MoveSequenceByKeyboard", Key.Down).Equals(true) &&
                            session.Tiles.ToList().IndexOf(selectedSequenceTile) == beforeArrowPosition,
                            "Selected sequence card did not respond to the up/down keys.");
                        for (int targetIndex = 0; targetIndex < session.Total; targetIndex++)
                        {
                            int tile = targetIndex;
                            int current = session.Tiles.ToList().IndexOf(tile);
                            if (current == targetIndex) continue;
                            var orderedCards = board.Children.OfType<StackPanel>().Single().Children.OfType<DockPanel>()
                                .SelectMany(row => row.Children.OfType<Button>()).ToArray();
                            int targetTile = session.Tiles[targetIndex];
                            RaiseClassroomDrop(orderedCards.Single(button => (int)button.Tag == targetTile), tile);
                        }
                        submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert(session.Complete && session.Score == session.Total, "Sequence UI drag ordering failed.");
                    }
                    else if (kind == ExerciseKind.Memory)
                    {
                        Button MemoryCard(int id) => board.Children.OfType<UniformGrid>().Single().Children.OfType<Button>()
                            .Single(button => (int)button.Tag == id);
                        MemoryCard(0).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        MemoryCard(2).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert(session.FaceUp(0) && session.FaceUp(2) && session.Attempts == 1 &&
                            session.Feedback.Contains("不配对"), "Memory mismatch did not reveal both cards and provide retry feedback.");
                        MemoryCard(1).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        MemoryCard(0).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        MemoryCard(2).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        MemoryCard(3).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        for (int pair = 2; pair < session.Total; pair++)
                        {
                            MemoryCard(pair * 2).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            MemoryCard(pair * 2 + 1).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        }
                        Assert(session.Complete && session.Score == session.Total && !submit.IsVisible,
                            "Memory UI did not finish after all pairs were matched: complete=" + session.Complete + ", score=" + session.Score + ", total=" + session.Total + ", attempts=" + session.Attempts + ", feedback=" + session.Feedback + ", submitVisible=" + submit.IsVisible + ".");
                    }
                    else
                    {
                        for (int i = 0; i < session.Exercise.Items[0].Answer.Length; i++)
                        {
                            char letter = session.Exercise.Items[0].Answer[i];
                            int tile = session.Tiles.First(id => session.Words[id] == letter.ToString() && !session.SpellingTiles.Contains(id));
                            board.Children.OfType<WrapPanel>().Last().Children.OfType<Button>().Single(b => (int)b.Tag == tile)
                                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        }
                        submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert(session.Score == 1 && session.Answered, "Spelling did not score first word.");
                    }
                    ((Button)play.FindName("Restart")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert(session.Score == 0 && session.Index == 0 && !session.Complete && session.Attempts == 0,
                        "Restart failed: " + kind);
                }
                finally { play.Close(); }
                main.SetExercise(kind, configured);
            }
            Assert(page.Exercises.Count == 8 && history.CanUndo && page.MatchActivity.Pairs.Count == 2 && page.ChoiceActivity.Questions.Count == 1,
                "Exercise configuration replaced legacy activities or was not undoable.");
            history.Undo();
            Assert(page.Exercises.Count == 7, "Undo did not remove latest activity.");
            history.Redo();
            var clone = (BoardPage)typeof(MainWindow).GetMethod("ClonePage", PrivateInstance | BindingFlags.Static)
                .Invoke(null, new object[] { page, "副本", false });
            Assert(clone.Exercises.Count == 8 && !ReferenceEquals(clone.Exercises[0], page.Exercises[0]), "Page copy shared exercise state.");
            string path = Path.Combine(_directory, "exercises.wboard");
            new BoardDocumentStore().Save(path, document);
            using (var opened = new BoardDocumentStore().Open(path))
                Assert(opened.Pages[0].Exercises.Count == 8 && opened.Pages[0].MatchActivity.Pairs.Count == 2 &&
                    opened.Pages[0].ChoiceActivity.Questions.Count == 1, "WPF-configured exercises did not persist with existing activities.");
            Call(main, "EnterTeachingMode");
            Assert(((Button)main.FindName("TeachingExercises")).Visibility == Visibility.Visible,
                "Classroom toolbar did not reveal configured exercises.");
            Call(main, "ExitTeachingMode");
        }
    }
}
