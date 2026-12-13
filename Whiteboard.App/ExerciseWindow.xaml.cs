using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class ExerciseWindow : Window
    {
        private readonly ExerciseSession _session;
        private readonly ClassroomActivityUiTimer _timer;
        private int _selectedTile = -1;

        internal ExerciseWindow(BoardExercise exercise)
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            _session = new ExerciseSession(exercise ?? throw new ArgumentNullException(nameof(exercise)));
            _timer = new ClassroomActivityUiTimer(UpdateStatus);
            Closed += (s, e) => _timer.Dispose();
            Refresh();
            _timer.Start();
        }

        private void Refresh(bool clearSelection = true)
        {
            if (clearSelection) _selectedTile = -1;
            BuildBoard();
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            int theme = _session.Exercise.Theme;
            ClassroomActivityPresentation.ApplyTheme(Header, theme);
            Heading.Text = _session.Exercise.Title;
            bool hasClock = _session.Exercise.ShowTime;
            Clock.Visibility = hasClock ? Visibility.Visible : Visibility.Collapsed;
            Clock.Text = "用时 " + _session.Elapsed.ToString(@"mm\:ss");
            Score.Visibility = Visibility.Visible;
            Score.Text = _session.Kind == ExerciseKind.Teams
                ? string.Join("    ", _session.Exercise.Teams.Select((team, i) => team + " " + _session.TeamScores[i] + "分" +
                    (hasClock ? " " + _session.TeamTimes[i].ToString(@"mm\:ss") : string.Empty)))
                : "得分 " + _session.Score + " / " + _session.Total;
            if (string.IsNullOrEmpty(Instruction.Text)) Instruction.Text = InstructionForSession();
            ClassroomActivityPresentation.SetFeedback(Feedback, _session.Feedback, _session.Correct);
            if (_session.Answered || _session.Complete) _timer.Stop(); else _timer.Start();
            Submit.Visibility = _session.Kind == ExerciseKind.Memory ? Visibility.Collapsed : Visibility.Visible;
            Submit.Content = _session.Kind == ExerciseKind.Spelling
                ? _session.Answered ? _session.Complete ? "本轮完成" : "下一题" : "检查拼写"
                : _session.Kind == ExerciseKind.TrueFalse || _session.Kind == ExerciseKind.Teams
                    ? _session.Complete ? "本轮完成" : "下一题"
                    : _session.Kind == ExerciseKind.Memory ? "自动判定" : "提交判定";
            Submit.IsEnabled = _session.Kind == ExerciseKind.Memory ? false
                : _session.Kind == ExerciseKind.Spelling ? !_session.Complete
                : _session.Kind == ExerciseKind.TrueFalse || _session.Kind == ExerciseKind.Teams
                    ? _session.Answered && !_session.Complete : !_session.Answered;
        }

        private string InstructionForSession()
        {
            switch (_session.Kind)
            {
                case ExerciseKind.SortCards: return "将卡片拖到类别；也可先点卡片，再点类别。全部完成后提交。";
                case ExerciseKind.TrueFalse: return $"第 {_session.Index + 1} / {_session.Total} 题。选择判断，查看反馈后继续。";
                case ExerciseKind.FillBlanks: return "依次点击候选词和空位，或把词拖入空位。填完后提交。";
                case ExerciseKind.Sequence: return "拖动卡片排序，也可先点卡片再点目标位置，或选中后按上／下方向键微调。";
                case ExerciseKind.Teams: return $"{_session.Exercise.Teams[_session.Team]} 作答 · 第 {_session.Index + 1} / {_session.Total} 题。";
                case ExerciseKind.Memory: return $"翻开两张相关卡片，已尝试 {_session.Attempts} 组。";
                case ExerciseKind.Subgroups: return "将卡片放入对应的大类和子类；也可先点卡片，再点目标。";
                default: return $"第 {_session.Index + 1} / {_session.Total} 题 · 按提示拼出单词。";
            }
        }

        private static Brush Brush(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        private Button Tile(string text, object tag = null)
        {
            return new Button { Content = text, Tag = tag, Style = (Style)FindResource("Tile"),
                AllowDrop = true, IsEnabled = !_session.Answered && !_session.Complete };
        }

        private void AddDrag(Button button, int tile) =>
            ClassroomActivityDragDrop.EnableSource(button, this, tile);

        private void AddDrop(Button target, int index)
        {
            ClassroomActivityDragDrop.EnableTarget(target, payload =>
            {
                if (!(payload is int tile) || _session.Kind == ExerciseKind.Memory) return;
                if (_session.Place(tile, index)) Refresh();
            });
        }

        private void BuildBoard()
        {
            Board.Children.Clear();
            Instruction.Text = InstructionForSession();
            switch (_session.Kind)
            {
                case ExerciseKind.TrueFalse:
                case ExerciseKind.Teams: BuildJudgment(); break;
                case ExerciseKind.SortCards:
                case ExerciseKind.Subgroups: BuildCategories(); break;
                case ExerciseKind.FillBlanks: BuildBlanks(); break;
                case ExerciseKind.Sequence: BuildSequence(); break;
                case ExerciseKind.Memory: BuildMemory(); break;
                case ExerciseKind.Spelling: BuildSpelling(); break;
            }
        }

        private void BuildJudgment()
        {
            var item = _session.Exercise.Items[_session.Index];
            Board.Children.Add(new TextBlock { Text = item.Prompt, FontSize = 29, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(8, 24, 8, 28), HorizontalAlignment = HorizontalAlignment.Center });
            var row = new UniformGrid { Columns = 2, MaxWidth = 650, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (bool answer in new[] { true, false })
            {
                var button = Tile(answer ? "对" : "错");
                button.FontSize = 30;
                button.Click += (s, e) => { if (!_session.Answered) { _session.Judge(answer); Refresh(); } };
                row.Children.Add(button);
            }
            Board.Children.Add(row);
        }

        private void BuildCategories()
        {
            var targets = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(4) };
            for (int i = 0; i < _session.Categories.Count; i++)
            {
                int categoryIndex = i;
                var category = _session.Categories[categoryIndex];
                string title = _session.Kind == ExerciseKind.Subgroups ? category.Group + "\n› " + category.Answer : category.Answer;
                var target = Tile(title, i);
                target.MinWidth = 175;
                target.Click += (s, e) => PlaceSelected(categoryIndex);
                if (_session.Answered)
                {
                    int[] assigned = Enumerable.Range(0, _session.Total).Where(j => _session.Placements[j] == categoryIndex).ToArray();
                    if (assigned.Length > 0) target.BorderBrush = Brush(assigned.All(_session.SlotCorrect) ? "#FF298A52" : "#FFC04444");
                }
                AddDrop(target, i);
                targets.Children.Add(target);
            }
            Board.Children.Add(targets);
            var cards = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(6, 18, 6, 6) };
            foreach (int id in _session.Tiles)
            {
                int tileId = id;
                var button = Tile(_session.Exercise.Items[tileId].Prompt, tileId);
                if (_session.Placements[tileId] >= 0) button.Content += "  ✓";
                if (tileId == _selectedTile) button.BorderBrush = Brush("#FF198BDB");
                if (_session.Answered) button.BorderBrush = Brush(_session.SlotCorrect(tileId) ? "#FF298A52" : "#FFC04444");
                button.Click += (s, e) => { _selectedTile = tileId; Refresh(false); };
                AddDrag(button, tileId);
                cards.Children.Add(button);
            }
            Board.Children.Add(cards);
        }

        private void BuildBlanks()
        {
            int slot = 0;
            foreach (var item in _session.Exercise.Items)
            {
                var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(4, 10, 4, 10) };
                string[] parts = item.Prompt.Split(new[] { "[]" }, StringSplitOptions.None);
                for (int part = 0; part < parts.Length; part++)
                {
                    if (parts[part].Length > 0) row.Children.Add(new TextBlock { Text = parts[part], FontSize = 23, VerticalAlignment = VerticalAlignment.Center });
                    if (part == parts.Length - 1) continue;
                    int slotId = slot++;
                    int placed = _session.PlacedAt(slotId);
                    var target = Tile(placed < 0 ? "［　］" : _session.Words[placed], slotId);
                    target.MinWidth = 108;
                    target.BorderBrush = Brush(_session.Answered ? _session.SlotCorrect(slotId) ? "#FF298A52" : "#FFC04444" : "#FFBCCDE0");
                    target.Click += (s, e) => PlaceSelected(slotId);
                    AddDrop(target, slotId);
                    row.Children.Add(target);
                }
                Board.Children.Add(row);
            }
            var words = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(5, 22, 5, 8) };
            foreach (int tileId in _session.Tiles)
            {
                int id = tileId;
                bool used = Enumerable.Range(0, _session.Placements.Count).Any(i => _session.PlacedAt(i) == id);
                var button = Tile(_session.Words[id], id);
                button.IsEnabled = !used && !_session.Answered;
                if (id == _selectedTile) button.BorderBrush = Brush("#FF198BDB");
                button.Click += (s, e) => { _selectedTile = id; Refresh(false); };
                AddDrag(button, id);
                words.Children.Add(button);
            }
            Board.Children.Add(words);
        }

        private void BuildSequence()
        {
            var list = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 760 };
            for (int position = 0; position < _session.Tiles.Count; position++)
            {
                int slot = position, tile = _session.Tiles[position];
                var row = new DockPanel { Margin = new Thickness(3) };
                var arrows = new StackPanel { Orientation = Orientation.Horizontal };
                var up = Tile("↑"); up.Width = 56; up.MinHeight = 46; up.Click += (s, e) => MoveSequence(tile, Math.Max(0, slot - 1));
                var down = Tile("↓"); down.Width = 56; down.MinHeight = 46; down.Click += (s, e) => MoveSequence(tile, Math.Min(_session.Tiles.Count - 1, slot + 1));
                arrows.Children.Add(up); arrows.Children.Add(down);
                DockPanel.SetDock(arrows, Dock.Right); row.Children.Add(arrows);
                var card = Tile((position + 1) + ".  " + _session.Exercise.Items[tile].Prompt, tile);
                card.HorizontalContentAlignment = HorizontalAlignment.Left;
                card.Click += (s, e) => SequenceClicked(tile);
                AddDrag(card, tile);
                if (_selectedTile == tile) card.BorderBrush = Brush("#FF198BDB");
                else if (_session.Answered) card.BorderBrush = Brush(_session.SlotCorrect(slot) ? "#FF298A52" : "#FFC04444");
                ClassroomActivityDragDrop.EnableTarget(card, payload =>
                {
                    if (payload is int draggedTile) MoveSequence(draggedTile, slot);
                });
                row.Children.Add(card); list.Children.Add(row);
            }
            Board.Children.Add(list);
            if (_session.Answered)
                Board.Children.Add(new TextBlock { Text = string.Join("  →  ", _session.Exercise.Items.Select(i => i.Prompt)), FontSize = 17, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        }

        private void SequenceClicked(int tile)
        {
            if (_selectedTile >= 0 && _selectedTile != tile)
            {
                int target = _session.Tiles.ToList().IndexOf(tile);
                MoveSequence(_selectedTile, target);
                return;
            }
            _selectedTile = tile;
            Refresh(false);
        }

        private void MoveSequence(int tile, int target) { if (_session.Place(tile, target)) Refresh(); }

        private bool MoveSequenceByKeyboard(Key key)
        {
            if (_session.Kind != ExerciseKind.Sequence || _selectedTile < 0 ||
                (key != Key.Up && key != Key.Down)) return false;
            int position = _session.Tiles.ToList().IndexOf(_selectedTile);
            int target = Math.Max(0, Math.Min(_session.Tiles.Count - 1, position + (key == Key.Up ? -1 : 1)));
            if (target == position || !_session.Place(_selectedTile, target)) return false;
            Refresh(false);
            return true;
        }

        private void BuildMemory()
        {
            var cards = new UniformGrid { Columns = Math.Min(4, Math.Max(2, (int)Math.Ceiling(Math.Sqrt(_session.Tiles.Count)))), HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 830 };
            foreach (int cardId in _session.Tiles)
            {
                int id = cardId;
                var button = Tile(_session.CardText(id), id);
                button.Width = 175; button.Height = 110;
                button.IsEnabled = !_session.Complete && !_session.Matched(id);
                button.Click += (s, e) => { _session.Flip(id); Refresh(); };
                cards.Children.Add(button);
            }
            Board.Children.Add(cards);
        }

        private void BuildSpelling()
        {
            Board.Children.Add(new TextBlock { Text = _session.Exercise.Items[_session.Index].Prompt, FontSize = 30,
                Margin = new Thickness(8, 22, 8, 12), TextAlignment = TextAlignment.Center });
            var built = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MinHeight = 70 };
            foreach (int id in _session.SpellingTiles)
            {
                int tile = id;
                var letter = Tile(_session.Words[id], id); letter.MinWidth = 53;
                letter.Click += (s, e) => { _session.Place(tile, -1); Refresh(); };
                built.Children.Add(letter);
            }
            Board.Children.Add(built);
            var letters = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(5, 24, 5, 6) };
            foreach (int id in _session.Tiles)
            {
                var tile = id;
                var button = Tile(_session.Words[id], tile);
                button.IsEnabled = !_session.SpellingTiles.Contains(tile) && !_session.Answered;
                button.Click += (s, e) => { _session.Place(tile, _session.SpellingTiles.Count); Refresh(); };
                AddDrag(button, tile);
                letters.Children.Add(button);
            }
            Board.Children.Add(letters);
            var tip = new Button { Content = "清空拼写", Style = (Style)FindResource("PanelButton"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 15, 0, 0) };
            tip.Click += (s, e) => { _session.ClearSpelling(); Refresh(); };
            Board.Children.Add(tip);
        }

        private void PlaceSelected(int target)
        {
            if (_selectedTile >= 0 && _session.Place(_selectedTile, target)) Refresh();
            else { Feedback.Text = "请先选择一张卡片。"; }
        }

        private void Submit_Click(object sender, RoutedEventArgs e)
        {
            if (_session.Kind == ExerciseKind.TrueFalse || _session.Kind == ExerciseKind.Teams)
            {
                if (_session.Answered) _session.Next();
            }
            else if (_session.Kind == ExerciseKind.Spelling)
            {
                if (_session.Answered) _session.Next(); else _session.Submit();
            }
            else _session.Submit();
            Refresh();
        }

        private void Restart_Click(object sender, RoutedEventArgs e) { _session.Restart(); Refresh(); }
        private void Dismiss_Click(object sender, RoutedEventArgs e) => Close();
        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; return; }
            if (MoveSequenceByKeyboard(e.Key)) e.Handled = true;
        }
    }
}
