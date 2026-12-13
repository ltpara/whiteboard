using System;
using System.Collections.Generic;
using System.Linq;

namespace Whiteboard.Core.Models
{
    // A single play-through. No partially answered state or timing is stored on the page.
    public sealed class ExerciseSession
    {
        private readonly Random _random;
        private readonly ClassroomActivityRunState _run = new ClassroomActivityRunState();
        private TimeSpan _questionStart;
        private readonly List<int> _tiles = new List<int>();
        private readonly List<int> _placements = new List<int>();
        private readonly HashSet<int> _matched = new HashSet<int>();
        private readonly List<string> _words = new List<string>();
        private readonly List<string> _answers = new List<string>();
        private readonly List<ExerciseItem> _categories = new List<ExerciseItem>();
        public BoardExercise Exercise { get; }
        public IReadOnlyList<int> Tiles => _tiles;
        public IReadOnlyList<int> Placements => _placements;
        public IReadOnlyList<ExerciseItem> Categories => _categories;
        public IReadOnlyList<string> Words => _words;
        public IReadOnlyList<int> SpellingTiles => _placements;
        public int PlacedAt(int slot) => _placements[slot];
        public void ClearSpelling()
        {
            if (Kind != ExerciseKind.Spelling || Answered) return;
            if (_placements.Count == 0 && string.IsNullOrEmpty(Feedback)) return;
            _placements.Clear();
            _run.ClearFeedback();
        }
        public int Index { get; private set; }
        public int Score => _run.Score;
        public int Total => Kind == ExerciseKind.FillBlanks ? _answers.Count : Exercise.Items.Count;
        public bool Complete { get; private set; }
        public bool Answered { get; private set; }
        public string Feedback => _run.Feedback;
        public bool? Correct => _run.Correct;
        public TimeSpan Elapsed => _run.Elapsed;
        public ExerciseKind Kind => Exercise.Kind;
        public int Team => Kind == ExerciseKind.Teams ? Index % Exercise.Teams.Count : -1;
        public int[] TeamScores { get; private set; }
        public TimeSpan[] TeamTimes { get; private set; }
        public int FirstCard { get; private set; }
        public int SecondCard { get; private set; }
        public int Attempts { get; private set; }
        public bool Matched(int card) => _matched.Contains(card / 2);
        public bool FaceUp(int card) => Matched(card) || card == FirstCard || card == SecondCard;
        public string CardText(int card) => !FaceUp(card) ? "?" : card % 2 == 0 ? Exercise.Items[card / 2].Prompt : Exercise.Items[card / 2].Answer;
        public bool IsCategory => Kind == ExerciseKind.SortCards || Kind == ExerciseKind.Subgroups;
        public string Spelled => string.Concat(_placements.Select(i => _words[i]));

        public ExerciseSession(BoardExercise exercise, Random random = null)
        {
            if (exercise == null) throw new ArgumentNullException(nameof(exercise));
            exercise.Validate();
            Exercise = exercise.Clone();
            _random = random ?? new Random();
            Restart();
        }

        public static void Shuffle<T>(IList<T> items, Random random)
        {
            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                T temp = items[i];
                items[i] = items[j];
                items[j] = temp;
            }
        }

        public void Restart()
        {
            Index = Attempts = 0;
            FirstCard = SecondCard = -1;
            Complete = Answered = false;
            _run.Restart();
            int teams = Exercise.Teams?.Count ?? 0;
            TeamScores = new int[teams];
            TeamTimes = new TimeSpan[teams];
            _matched.Clear();
            _tiles.Clear();
            _placements.Clear();
            _categories.Clear();
            _answers.Clear();
            _words.Clear();
            int count = Exercise.Items.Count;
            if (Kind == ExerciseKind.Memory) count *= 2;
            if (IsCategory)
            {
                foreach (var item in Exercise.Items)
                    if (!_categories.Any(c => c.Group == item.Group && c.Answer == item.Answer)) _categories.Add(item);
                Shuffle(_categories, _random);
                _placements.AddRange(Enumerable.Repeat(-1, count));
            }
            else if (Kind == ExerciseKind.FillBlanks)
            {
                _answers.AddRange(Exercise.Items.SelectMany(row => row.Answer.Split('/')));
                _words.AddRange(_answers);
                if (Exercise.Distractors != null) _words.AddRange(Exercise.Distractors);
                _placements.AddRange(Enumerable.Repeat(-1, _answers.Count));
                count = _words.Count;
            }
            if (Kind == ExerciseKind.Spelling) ShuffleWord();
            else
            {
                _tiles.AddRange(Enumerable.Range(0, count));
                Shuffle(_tiles, _random);
                if (Kind == ExerciseKind.Sequence && _tiles.SequenceEqual(Enumerable.Range(0, count))) _tiles.Reverse();
            }
            _questionStart = TimeSpan.Zero;
        }

        private void ShuffleWord()
        {
            _words.Clear();
            _words.AddRange(Exercise.Items[Index].Answer.ToLowerInvariant().Select(c => c.ToString()));
            _tiles.Clear();
            _tiles.AddRange(Enumerable.Range(0, _words.Count));
            Shuffle(_tiles, _random);
            if (_tiles.Select(i => _words[i]).SequenceEqual(_words))
            {
                int first = _tiles[0];
                _tiles.RemoveAt(0);
                _tiles.Add(first);
            }
        }

        private void Result(bool correct, string message, bool finished)
        {
            _run.Report(message, correct);
            Answered = true;
            Complete = finished;
            _run.Pause();
        }

        public void Judge(bool value)
        {
            if (!Exercise.IsJudgment || Answered) return;
            var answer = Exercise.Items[Index].Answer;
            bool correct = (value ? "对" : "错") == answer;
            if (correct) _run.AddPoint();
            Result(correct, correct ? "回答正确" : "正确答案是“" + answer + "”", Index + 1 == Total);
            if (Team >= 0)
            {
                if (correct) TeamScores[Team]++;
                TeamTimes[Team] += Elapsed - _questionStart;
            }
        }

        public void Next()
        {
            if (!Answered || Complete || !(Exercise.IsJudgment || Kind == ExerciseKind.Spelling)) return;
            Index++;
            _placements.Clear();
            if (Kind == ExerciseKind.Spelling) ShuffleWord();
            Answered = false;
            _run.ClearFeedback();
            _questionStart = Elapsed;
            _run.Continue();
        }

        // Drag and two-tap input share the same placement checks. Tile IDs stay stable as positions change.
        public bool Place(int tile, int target)
        {
            if (Answered || !_tiles.Contains(tile)) return false;
            if (IsCategory)
            {
                if (target < -1 || target >= _categories.Count) return false;
                _placements[tile] = target;
            }
            else if (Kind == ExerciseKind.Sequence)
            {
                if (target < 0 || target >= _tiles.Count) return false;
                _tiles.Remove(tile);
                _tiles.Insert(target, tile);
            }
            else if (Kind == ExerciseKind.FillBlanks)
            {
                if (target < -1 || target >= _placements.Count) return false;
                int old = _placements.IndexOf(tile);
                if (old >= 0 && old == target) return true;
                if (old >= 0) _placements[old] = target < 0 ? -1 : _placements[target];
                if (target >= 0) _placements[target] = tile;
            }
            else if (Kind == ExerciseKind.Spelling)
            {
                if (target < 0)
                {
                    bool removed = _placements.Remove(tile);
                    if (removed) _run.ClearFeedback();
                    return removed;
                }
                if (_placements.Contains(tile)) return false;
                _placements.Add(tile);
            }
            else return false;
            _run.ClearFeedback();
            return true;
        }

        public bool SlotCorrect(int index)
        {
            if (Kind == ExerciseKind.Sequence) return _tiles[index] == index;
            int placed = _placements[index];
            if (placed < 0) return false;
            if (Kind == ExerciseKind.FillBlanks) return _words[placed] == _answers[index];
            var row = Exercise.Items[index];
            return row.Group == _categories[placed].Group && row.Answer == _categories[placed].Answer;
        }

        public void Submit()
        {
            if (Answered || Exercise.IsJudgment || Kind == ExerciseKind.Memory) return;
            if (Kind == ExerciseKind.Spelling)
            {
                if (_placements.Count != _words.Count) { _run.Report("请先用完所有字母。", null); return; }
                string answer = Exercise.Items[Index].Answer;
                bool correct = string.Equals(Spelled, answer, StringComparison.OrdinalIgnoreCase);
                if (correct) _run.AddPoint();
                Result(correct, correct ? "拼写正确" : "正确拼写是 " + answer, Index + 1 == Total);
                return;
            }
            if (_placements.Contains(-1)) { _run.Report("还有未放置的卡片或空位，请先完成再提交。", null); return; }
            _run.SetScore(Enumerable.Range(0, Total).Count(SlotCorrect));
            Result(Score == Total, Score == Total ? "全部正确" : $"答对 {Score} 项，请查看标记的错误。", true);
        }

        public void Flip(int card)
        {
            if (Complete || Kind != ExerciseKind.Memory || !_tiles.Contains(card) || Matched(card)) return;
            if (SecondCard >= 0) FirstCard = SecondCard = -1;
            if (card == FirstCard) return;
            if (FirstCard < 0) { FirstCard = card; _run.Report("请选择另一张卡片。", null); return; }
            SecondCard = card;
            Attempts++;
            bool matched = FirstCard / 2 == SecondCard / 2;
            _run.Report(matched ? "配对成功" : "这两张不配对，点击卡片再试。", matched);
            if (matched)
            {
                _matched.Add(card / 2);
                _run.AddPoint();
                if (Score == Total) Result(true, $"共翻牌 {Attempts} 组，全部配对完成。", true);
            }

        }
    }
}
