using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    public enum ExerciseKind { SortCards, TrueFalse, FillBlanks, Sequence, Teams, Memory, Subgroups, Spelling }

    [DataContract]
    public sealed class ExerciseItem
    {
        [DataMember(Order = 0)] public string Prompt { get; set; }
        [DataMember(Order = 1, EmitDefaultValue = false)] public string Answer { get; set; }
        [DataMember(Order = 2, EmitDefaultValue = false)] public string Group { get; set; }
        public ExerciseItem Clone() => (ExerciseItem)MemberwiseClone();
    }

    [DataContract]
    public sealed class BoardExercise
    {
        [DataMember(Order = 0)] public ExerciseKind Kind { get; set; }
        [DataMember(Order = 1)] public string Title { get; set; }
        [DataMember(Order = 2)] public int Theme { get; set; }
        [DataMember(Order = 3)] public bool ShowTime { get; set; }
        [DataMember(Order = 4)] public List<ExerciseItem> Items { get; set; } = new List<ExerciseItem>();
        [DataMember(Order = 5, EmitDefaultValue = false)] public List<string> Teams { get; set; }
        [DataMember(Order = 6, EmitDefaultValue = false)] public List<string> Distractors { get; set; }
        public bool IsJudgment => Kind == ExerciseKind.TrueFalse || Kind == ExerciseKind.Teams;
        public int Minimum => IsJudgment || Kind == ExerciseKind.Spelling || Kind == ExerciseKind.FillBlanks ? 1 : 2;
        public int Maximum => Kind == ExerciseKind.Memory ? 12 : 24;
        public BoardExercise Clone() => new BoardExercise { Kind = Kind, Title = Title, Theme = Theme, ShowTime = ShowTime,
            Teams = Teams?.ToList(), Distractors = Distractors?.ToList(), Items = Items.Select(i => i.Clone()).ToList() };

        private static bool Valid(string value, int limit = 80) => !string.IsNullOrWhiteSpace(value) && value.Length <= limit &&
            value.Trim() == value && !value.Any(char.IsControl);

        public static void ValidatePage(List<BoardExercise> exercises)
        {
            if (exercises == null) return;
            if (exercises.Count > 8 || exercises.Any(e => e == null) || exercises.Select(e => e.Kind).Distinct().Count() != exercises.Count)
                throw new InvalidOperationException("同一页面的每种练习只能配置一份。");
            foreach (var exercise in exercises) exercise.Validate();
        }

        public void Validate()
        {
            if (!Enum.IsDefined(typeof(ExerciseKind), Kind) || Theme < 0 || Theme > 3 || !Valid(Title))
                throw new InvalidOperationException("请检查练习类型、主题并填写 1 至 80 字的标题。");
            if (Items == null || Items.Count < Minimum || Items.Count > Maximum)
                throw new InvalidOperationException($"请设置 {Minimum} 至 {Maximum} 行内容。");
            if (Kind == ExerciseKind.Teams)
            {
                if (Teams == null || Teams.Count < 2 || Teams.Count > 6 || Teams.Any(t => !Valid(t, 15)) || Teams.Distinct().Count() != Teams.Count)
                    throw new InvalidOperationException("请填写 2 至 6 个不同的组名，每个不超过 15 字。");
                if (Items.Count % Teams.Count != 0) throw new InvalidOperationException("各组轮流作答，题目数需要是组数的整数倍。");
            }
            else if (Teams != null) throw new InvalidOperationException("当前活动不需要组名。");
            if (Distractors != null && (Kind != ExerciseKind.FillBlanks || Distractors.Count > 12 || Distractors.Any(t => !Valid(t))))
                throw new InvalidOperationException("选词填空可添加最多 12 个干扰词，每个不超过 80 字。");
            for (int i = 0; i < Items.Count; i++)
            {
                var row = Items[i];
                string prefix = $"第 {i + 1} 行";
                if (row == null || !Valid(row.Prompt, 160)) throw new InvalidOperationException(prefix + "请填写 1 至 160 字的内容。");
                if (Kind != ExerciseKind.Sequence && !Valid(row.Answer)) throw new InvalidOperationException(prefix + "请填写答案，每项最多 80 字。");
                if (Kind == ExerciseKind.Sequence && row.Answer != null || Kind != ExerciseKind.Subgroups && row.Group != null)
                    throw new InvalidOperationException(prefix + "含有不适用的字段。");
                if (IsJudgment && row.Answer != "对" && row.Answer != "错") throw new InvalidOperationException(prefix + "请选择对或错。");
                if (Kind == ExerciseKind.Subgroups && !Valid(row.Group)) throw new InvalidOperationException(prefix + "请填写大类。");
                if (Kind == ExerciseKind.FillBlanks)
                {
                    string[] words = row.Answer.Split('/');
                    if (words.Any(w => !Valid(w)) || row.Prompt.Split(new[] { "[]" }, StringSplitOptions.None).Length != words.Length + 1)
                        throw new InvalidOperationException(prefix + "请用 [] 标记空位，答案按顺序用 / 隔开，每空一个词。");
                }
                if (Kind == ExerciseKind.Spelling && (row.Answer.Length < 2 || row.Answer.Length > 24 ||
                    row.Answer.ToLowerInvariant().Any(c => c < 'a' || c > 'z')))
                    throw new InvalidOperationException(prefix + "单词需要 2 至 24 个英文字母。");
            }
            if (Kind == ExerciseKind.FillBlanks && Items.Sum(i => i.Answer.Split('/').Length) > 36)
                throw new InvalidOperationException("每次练习最多 36 个空位。");
            if (Items.Select(i => i.Prompt).Distinct().Count() != Items.Count && Kind != ExerciseKind.FillBlanks)
                throw new InvalidOperationException("请为每行填写不同的题目或卡片内容。");
            if (Kind == ExerciseKind.Memory && Items.SelectMany(i => new[] { i.Prompt, i.Answer }).Distinct().Count() != Items.Count * 2)
                throw new InvalidOperationException("记忆卡片的正面文字需要互不重复。");
            if (Kind == ExerciseKind.SortCards && Items.Select(i => i.Answer).Distinct().Count() < 2)
                throw new InvalidOperationException("至少需要两个不同的类别。");
            if (Kind == ExerciseKind.Subgroups && (Items.Select(i => i.Group).Distinct().Count() < 2 ||
                !Items.GroupBy(i => i.Group).Any(g => g.Select(i => i.Answer).Distinct().Count() >= 2)))
                throw new InvalidOperationException("至少需要两个大类，其中一个大类应有两个或更多子类。");
        }
    }
}
