using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static BoardExercise Exercise(ExerciseKind kind)
        {
            var data = new BoardExercise { Kind = kind, Title = "验证 " + kind, ShowTime = true };
            void Add(string prompt, string answer = null, string group = null) => data.Items.Add(new ExerciseItem { Prompt = prompt, Answer = answer, Group = group });
            switch (kind)
            {
                case ExerciseKind.SortCards: Add("苹果", "水果"); Add("白菜", "蔬菜"); Add("梨", "水果"); Add("萝卜", "蔬菜"); break;
                case ExerciseKind.TrueFalse: Add("一周有七天", "对"); Add("零大于一", "错"); break;
                case ExerciseKind.FillBlanks: Add("[]和[]", "甲/乙"); data.Distractors = new List<string> { "丙" }; break;
                case ExerciseKind.Sequence: Add("第一步"); Add("第二步"); Add("第三步"); break;
                case ExerciseKind.Teams: data.Teams = new List<string> { "红队", "蓝队" }; Add("红队题", "对"); Add("蓝队题", "错"); break;
                case ExerciseKind.Memory: Add("春", "spring"); Add("夏", "summer"); break;
                case ExerciseKind.Subgroups: Add("麻雀", "鸟", "动物"); Add("鲸", "兽", "动物"); Add("松树", "裸子植物", "植物"); break;
                case ExerciseKind.Spelling: Add("学校", "school"); Add("书", "book"); break;
            }
            data.Validate();
            return data;
        }

        private static void ClassroomExercisesRoundTripAndValidate()
        {
            var all = Enum.GetValues(typeof(ExerciseKind)).Cast<ExerciseKind>().Select(Exercise).ToList();
            var page = BoardPage.Create("八种课堂练习");
            page.Exercises = all;
            page.MatchActivity = new BoardMatchActivity { Pairs = new List<BoardMatchPair>
                { new BoardMatchPair { Id = "m1", Prompt = "一", Answer = "1" }, new BoardMatchPair { Id = "m2", Prompt = "二", Answer = "2" } } };
            page.ChoiceActivity = new BoardChoiceActivity { Questions = new List<BoardChoiceQuestion>
                { new BoardChoiceQuestion { Id = "q1", Prompt = "選?", CorrectOptionId = "o1", Options = new List<BoardChoiceOption>
                    { new BoardChoiceOption { Id = "o1", Text = "是" }, new BoardChoiceOption { Id = "o2", Text = "否" },
                      new BoardChoiceOption { Id = "o3", Text = "或" } } } } };
            var document = BoardDocument.CreateNew();
            document.Pages[0] = page;
            document.Validate();
            Assert(document.SchemaVersion == BoardDocument.CurrentSchemaVersion && DocumentCapacity.GetError(document) == null &&
                DocumentCapacity.EstimatePageBytes(page) > 0, "Exercise schema or page budget was not applied.");
            string path = Path.Combine(Path.GetTempPath(), "whiteboard-exercises-" + Guid.NewGuid().ToString("N") + ".wboard");
            try
            {
                var store = new BoardDocumentStore();
                store.Save(path, document);
                using (var opened = store.Open(path))
                {
                    var saved = opened.Pages[0];
                    Assert(saved.Exercises.Count == 8 && saved.Exercises.Select(x => x.Kind).Distinct().Count() == 8 &&
                        saved.Exercises.Single(x => x.Kind == ExerciseKind.Teams).Teams.SequenceEqual(new[] { "红队", "蓝队" }) &&
                        saved.Exercises.Single(x => x.Kind == ExerciseKind.FillBlanks).Distractors.Single() == "丙" &&
                        saved.MatchActivity.Pairs.Count == 2 && saved.ChoiceActivity.Questions.Count == 1,
                        "Exercises did not round-trip alongside legacy match and choice activities.");
                }
            }
            finally { if (File.Exists(path)) File.Delete(path); }

            var current = Exercise(ExerciseKind.SortCards);
            current.Items[0].Prompt = " ";
            AssertInvalid(current, "Blank exercise content passed validation.");
            var duplicate = Exercise(ExerciseKind.TrueFalse);
            page.Exercises = new List<BoardExercise> { duplicate, duplicate.Clone() };
            AssertInvalid(page, "Duplicate exercise types passed validation.");
            var teams = Exercise(ExerciseKind.Teams);
            teams.Items.RemoveAt(1);
            AssertInvalid(teams, "Unbalanced team rounds passed validation.");
            var blanks = Exercise(ExerciseKind.FillBlanks);
            blanks.Items[0].Prompt = "Only one []";
            AssertInvalid(blanks, "A blank-count mismatch passed validation.");

            var sort = new ExerciseSession(Exercise(ExerciseKind.SortCards), new Random(9));
            for (int i = 0; i < sort.Total; i++)
            {
                var item = sort.Exercise.Items[i];
                int target = sort.Categories.ToList().FindIndex(c => c.Answer == item.Answer);
                Assert(sort.Place(i, target), "Category card could not be placed.");
            }
            sort.Submit();
            Assert(sort.Complete && sort.Score == 4 && sort.Correct == true, "Category scoring failed.");
            sort.Submit();
            Assert(sort.Score == 4, "Repeat submission changed the score.");
            sort.Restart();
            Assert(sort.Score == 0 && !sort.Complete && sort.Placements.All(i => i == -1), "Category restart retained answers.");
            for (int i = 0; i < sort.Total; i++)
            {
                var item = sort.Exercise.Items[i];
                int target = sort.Categories.ToList().FindIndex(c => c.Answer == item.Answer);
                if (i == 0) target = (target + 1) % sort.Categories.Count;
                sort.Place(i, target);
            }
            sort.Submit();
            Assert(sort.Complete && sort.Score == sort.Total - 1 && sort.Correct == false &&
                sort.Feedback.Contains("查看标记"), "Classification did not report partial correctness.");

            var subgroup = new ExerciseSession(Exercise(ExerciseKind.Subgroups), new Random(4));
            for (int i = 0; i < subgroup.Total; i++)
            {
                var item = subgroup.Exercise.Items[i];
                int target = subgroup.Categories.ToList().FindIndex(c => c.Group == item.Group && c.Answer == item.Answer);
                subgroup.Place(i, target);
            }
            subgroup.Submit();
            Assert(subgroup.Score == 3, "Hierarchical classification did not include both group levels.");

            var fill = new ExerciseSession(Exercise(ExerciseKind.FillBlanks), new Random(2));
            int first = fill.Words.ToList().IndexOf("甲"), second = fill.Words.ToList().IndexOf("乙");
            Assert(fill.Total == 2 && fill.Tiles.Count == 3 && fill.Place(first, 0) && fill.Place(first, 1) &&
                fill.PlacedAt(0) < 0 && fill.PlacedAt(1) == first && fill.Place(second, 0), "Multi-blank movement or uniqueness failed.");
            fill.Place(first, 0);
            fill.Submit();
            Assert(fill.Score == 2 && fill.Complete, "Blank scoring failed.");
            fill.Restart();
            Assert(fill.Placements.All(i => i == -1) && fill.Score == 0, "Blank restart retained state.");
            int distractor = fill.Words.ToList().IndexOf("丙");
            fill.Place(distractor, 0);
            fill.Place(fill.Words.ToList().IndexOf("乙"), 1);
            fill.Submit();
            Assert(fill.Complete && fill.Score == 1 && fill.Correct == false,
                "Fill-in scoring counted a distractor as the correct answer.");

            var sequence = new ExerciseSession(Exercise(ExerciseKind.Sequence), new Random(5));
            foreach (int tile in new[] { 0, 1, 2 }) sequence.Place(tile, tile);
            Assert(sequence.Tiles.SequenceEqual(new[] { 0, 1, 2 }), "Sequence insertion did not produce a correct order.");
            sequence.Submit();
            Assert(sequence.Score == 3 && sequence.Complete, "Sequence scoring failed.");
            sequence.Restart();
            sequence.Place(0, 0);
            sequence.Place(1, 2);
            sequence.Submit();
            Assert(sequence.Complete && sequence.Score < sequence.Total && sequence.Correct == false,
                "An incorrect sequence did not receive partial scoring and feedback.");

            var judgment = new ExerciseSession(Exercise(ExerciseKind.TrueFalse));
            judgment.Judge(false);
            Assert(judgment.Answered && judgment.Score == 0 && judgment.Correct == false, "Incorrect judgment was not recorded.");
            int score = judgment.Score;
            judgment.Judge(true);
            Assert(judgment.Score == score, "Double-answer scored twice.");
            judgment.Next(); judgment.Judge(false);
            Assert(judgment.Complete && judgment.Score == 1, "Judgment navigation or final score failed.");

            var competition = new ExerciseSession(Exercise(ExerciseKind.Teams));
            Thread.Sleep(24); competition.Judge(true);
            var held = competition.TeamTimes[0]; Thread.Sleep(30);
            Assert(competition.TeamScores[0] == 1 && competition.TeamTimes[0] == held && competition.Team == 0,
                "Team score or paused per-question timer failed.");
            competition.Next(); Thread.Sleep(18); competition.Judge(true);
            Assert(competition.TeamScores[1] == 0 && competition.TeamScores[0] == 1 && competition.TeamTimes[1] > TimeSpan.Zero && competition.Complete,
                "Alternating team score and time attribution failed.");
            competition.Restart();
            Assert(competition.TeamScores.All(x => x == 0) && competition.TeamTimes.All(x => x == TimeSpan.Zero), "Team restart retained results.");

            var memory = new ExerciseSession(Exercise(ExerciseKind.Memory), new Random(7));
            memory.Flip(0); memory.Flip(2);
            Assert(!memory.Complete && memory.Attempts == 1 && !memory.Correct.Value, "Memory mismatch failed.");
            memory.Flip(0); memory.Flip(1); memory.Flip(2); memory.Flip(3);
            Assert(memory.Complete && memory.Score == 2 && memory.Attempts == 3, "Memory matching failed.");
            memory.Restart();
            Assert(!memory.Complete && memory.Attempts == 0 && memory.Score == 0, "Memory restart retained state.");

            var spelling = new ExerciseSession(Exercise(ExerciseKind.Spelling), new Random(3));
            foreach (char letter in spelling.Exercise.Items[0].Answer.Take(2))
            {
                int tile = spelling.Tiles.First(id => spelling.Words[id] == letter.ToString() && !spelling.SpellingTiles.Contains(id));
                spelling.Place(tile, spelling.SpellingTiles.Count);
            }
            spelling.Submit();
            Assert(spelling.Feedback.Contains("用完所有字母"), "Incomplete spelling did not ask for the remaining letters.");
            int placedTile = spelling.SpellingTiles[0];
            Assert(spelling.Place(placedTile, -1) && spelling.Feedback.Length == 0,
                "Removing a spelling tile did not clear stale validation feedback.");
            spelling.ClearSpelling();
            foreach (char letter in spelling.Exercise.Items[0].Answer)
            {
                int tile = spelling.Tiles.First(id => spelling.Words[id] == letter.ToString() && !spelling.SpellingTiles.Contains(id));
                spelling.Place(tile, spelling.SpellingTiles.Count);
            }
            Assert(spelling.Spelled == "school", "Spelling tile order was not assembled correctly.");
            spelling.Submit();
            Assert(spelling.Score == 1 && spelling.Answered && !spelling.Complete, "Spelling result or scoring failed.");
            spelling.Next();
            Assert(spelling.Index == 1 && !spelling.Answered && spelling.SpellingTiles.Count == 0, "Spelling next question retained prior letters.");
            spelling.Restart();
            Assert(spelling.Index == 0 && spelling.Score == 0, "Spelling restart retained score.");
            foreach (char letter in spelling.Exercise.Items[0].Answer.Take(2))
            {
                int tile = spelling.Tiles.First(id => spelling.Words[id] == letter.ToString() && !spelling.SpellingTiles.Contains(id));
                spelling.Place(tile, spelling.SpellingTiles.Count);
            }
            spelling.Submit();
            spelling.ClearSpelling();
            Assert(spelling.SpellingTiles.Count == 0 && spelling.Feedback.Length == 0,
                "Clearing spelling after incomplete feedback retained stale state.");
            spelling.ClearSpelling();
            spelling.Submit();
            spelling.ClearSpelling();
            Assert(spelling.SpellingTiles.Count == 0 && spelling.Feedback.Length == 0,
                "Clearing an empty spelling after validation feedback retained stale state.");
        }

        private static void AssertInvalid(BoardExercise exercise, string message)
        {
            try { exercise.Validate(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException(message);
        }

        private static void AssertInvalid(BoardPage page, string message)
        {
            try { BoardExercise.ValidatePage(page.Exercises); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException(message);
        }
    }
}
