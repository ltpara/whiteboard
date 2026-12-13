using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private void BuildExerciseButtons()
        {
            ExerciseButtons.Children.Clear();
            foreach (ExerciseKind kind in Enum.GetValues(typeof(ExerciseKind)))
            {
                var existing = ActivePage.Exercises?.FirstOrDefault(exercise => exercise.Kind == kind);
                var button = new Button
                {
                    Style = (Style)FindResource("PanelButton"), Height = 44, Margin = new Thickness(2),
                    Content = ExerciseEditor.Names[(int)kind] + (existing == null ? "" : " ✓"), Tag = kind,
                    ToolTip = existing?.Title ?? "添加本页练习"
                };
                button.Click += ConfigureExercise_Click;
                ExerciseButtons.Children.Add(button);
            }
        }

        private void ConfigureExercise_Click(object sender, RoutedEventArgs e)
        {
            ClassroomActivityPopup.IsOpen = false;
            if (_isTeachingMode) return;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();
            var kind = (ExerciseKind)((Button)sender).Tag;
            var editor = new ExerciseEditor(kind, ActivePage.Exercises?.FirstOrDefault(x => x.Kind == kind)) { Owner = this };
            if (editor.ShowDialog() == true) SetExercise(kind, editor.Result);
        }

        internal void SetExercise(ExerciseKind kind, BoardExercise exercise)
        {
            if (_isTeachingMode || exercise != null && exercise.Kind != kind) return;
            exercise?.Validate();
            var page = ActivePage;
            var before = page.Exercises;
            var after = (before ?? Enumerable.Empty<BoardExercise>()).ToList();
            int index = after.FindIndex(x => x.Kind == kind);
            if (exercise == null)
            {
                if (index < 0) return;
                after.RemoveAt(index);
            }
            else if (index < 0) after.Add(exercise.Clone());
            else after[index] = exercise.Clone();
            _history.Execute(new UndoableCommand((exercise == null ? "移除" : "设置") + ExerciseEditor.Names[(int)kind],
                () => page.Exercises = after.Count == 0 ? null : after, () => page.Exercises = before));
        }

        private void ShowExercises_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools || ActivePage.Exercises?.Count > 0 != true) return;
            var menu = new ContextMenu { PlacementTarget = TeachingExercises, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
            foreach (var exercise in ActivePage.Exercises)
            {
                var entry = new MenuItem { Header = new TextBlock { Text = ExerciseEditor.Names[(int)exercise.Kind] + "  ·  " + exercise.Title,
                    TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 350 }, FontSize = 16, Padding = new Thickness(12, 9, 12, 9) };
                entry.Click += (s, args) => { if (CanUseTeachingTools && ActivePage.Exercises?.Contains(exercise) == true)
                    new ExerciseWindow(exercise) { Owner = this }.ShowDialog(); };
                menu.Items.Add(entry);
            }
            menu.IsOpen = true;
        }
    }
}
