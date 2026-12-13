using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class ExerciseEditor : Window
    {
        private readonly ExerciseKind _kind;
        private readonly BoardExercise _draft;
        internal BoardExercise Result { get; private set; }
        internal static readonly string[] Names = { "拖拽分类", "判断对错", "选词填空", "知识排序", "分组竞争", "记忆卡片", "多级分类", "拼词练习" };
        private static readonly string[] Hints =
        {
            "同一类别填写相同名称。至少设置两个类别，答题时卡片会随机打乱。",
            "每行写一句话，选好正确判断。作答时逐题显示结果。",
            "用 [] 标记空位，答案按顺序用 / 隔开。例如“[]升起，[]落下”可填“太阳/月亮”。",
            "按正确顺序填写内容，可用上下箭头调整。授课时会打乱顺序。",
            "各组按顺序轮流答判断题，题数应为组数的整数倍。每组分别计分、计时。",
            "每行填写一对相关的词，所有卡片的文字应不同。支持 2 至 12 对。",
            "每张卡片填写所属大类和子类。至少设置两个大类，其中一个大类需要多个子类。",
            "填写提示与英文单词。学生根据提示点选打乱的字母拼出单词。"
        };

        internal static BoardExercise Sample(ExerciseKind kind)
        {
            var sample = new BoardExercise { Kind = kind, Title = Names[(int)kind], ShowTime = true };
            void Add(string prompt, string answer = null, string group = null) => sample.Items.Add(new ExerciseItem { Prompt = prompt, Answer = answer, Group = group });
            switch (kind)
            {
                case ExerciseKind.SortCards:
                    Add("苹果", "水果"); Add("黄瓜", "蔬菜"); Add("梨", "水果"); Add("白菜", "蔬菜"); break;
                case ExerciseKind.Teams:
                    sample.Teams = new List<string> { "第一组", "第二组" };
                    goto case ExerciseKind.TrueFalse;
                case ExerciseKind.TrueFalse:
                    Add("正方形有四条相等的边。", "对"); Add("所有三角形都有直角。", "错");
                    Add("零是正数。", "错"); Add("一米等于一百厘米。", "对"); break;
                case ExerciseKind.FillBlanks:
                    Add("一周有 [] 天，一天有 [] 小时。", "七/二十四"); sample.Distractors = new List<string> { "五", "十二" }; break;
                case ExerciseKind.Sequence:
                    Add("播种"); Add("发芽"); Add("开花"); Add("结果"); break;
                case ExerciseKind.Memory:
                    Add("春", "spring"); Add("夏", "summer"); Add("秋", "autumn"); Add("冬", "winter"); break;
                case ExerciseKind.Subgroups:
                    Add("麻雀", "鸟类", "动物"); Add("鲸", "哺乳类", "动物"); Add("松树", "裸子植物", "植物"); Add("桃树", "被子植物", "植物"); break;
                case ExerciseKind.Spelling:
                    Add("学校", "school"); Add("铅笔", "pencil"); break;
            }
            return sample;
        }

        internal ExerciseEditor(ExerciseKind kind, BoardExercise existing)
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            _kind = kind;
            _draft = existing?.Clone() ?? Sample(kind);
            Title = Heading.Text = Names[(int)kind] + "设置";
            Hint.Text = Hints[(int)kind];
            ExerciseTitle.Text = _draft.Title;
            ClassroomActivitySettings.Load(Theme, ShowTime, _draft.Theme, _draft.ShowTime);
            RemoveExercise.Visibility = existing == null ? Visibility.Collapsed : Visibility.Visible;
            bool teams = kind == ExerciseKind.Teams;
            ExtraPanel.Visibility = teams || kind == ExerciseKind.FillBlanks ? Visibility.Visible : Visibility.Collapsed;
            ExtraLabel.Text = teams ? "组名（用 / 分隔）" : "干扰词（可留空，用 / 分隔）";
            Extra.Text = string.Join("/", _draft.Teams ?? _draft.Distractors ?? new List<string>());
            string prompt = kind == ExerciseKind.Spelling ? "提示" : kind == ExerciseKind.Sequence ? "正确顺序" :
                kind == ExerciseKind.Memory ? "卡片一" : kind == ExerciseKind.SortCards || kind == ExerciseKind.Subgroups ? "卡片内容" : "题目";
            string answer = kind == ExerciseKind.Memory ? "卡片二" : kind == ExerciseKind.SortCards ? "类别" :
                kind == ExerciseKind.Subgroups ? "子类" : kind == ExerciseKind.Spelling ? "单词" : "正确答案";
            SetColumns(Headers);
            void Label(string text, int i) => Put(Headers, new TextBlock { Text = text, Margin = new Thickness(7, 2, 0, 4) }, i);
            Label("序号", 0); Label(prompt, 1);
            if (kind == ExerciseKind.Subgroups) Label("大类", 2);
            if (kind != ExerciseKind.Sequence) Label(answer, 3);
            Label("调整顺序或删除", 4);
            Rebuild();
        }

        private void SetColumns(Grid row)
        {
            void Column(double size, bool star = false) => row.ColumnDefinitions.Add(new ColumnDefinition
                { Width = new GridLength(size, star ? GridUnitType.Star : GridUnitType.Pixel) });
            Column(46); Column(1.6, true); Column(_kind == ExerciseKind.Subgroups ? 1 : 0, true);
            Column(_kind == ExerciseKind.Sequence ? 0 : 1, true); Column(122);
        }

        private static void Put(Grid row, UIElement element, int column)
        {
            Grid.SetColumn(element, column);
            row.Children.Add(element);
        }

        private void Rebuild()
        {
            Rows.Children.Clear();
            AddRow.IsEnabled = _draft.Items.Count < _draft.Maximum;
            for (int i = 0; i < _draft.Items.Count; i++)
            {
                int index = i;
                var item = _draft.Items[i];
                var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                SetColumns(row);
                Put(row, new TextBlock { Text = (i + 1).ToString(), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }, 0);
                void Field(int col, string value, Action<string> set)
                {
                    var box = new TextBox { Text = value ?? "", Margin = new Thickness(3), MaxLength = col == 1 ? 160 : 80,
                        TextWrapping = TextWrapping.Wrap, Style = (Style)FindResource("FieldTextBox") };
                    box.TextChanged += (s, e) => set(box.Text);
                    Put(row, box, col);
                }
                Field(1, item.Prompt, v => item.Prompt = v);
                if (_kind == ExerciseKind.Subgroups) Field(2, item.Group, v => item.Group = v);
                if (_draft.IsJudgment)
                {
                    var choice = new ComboBox { ItemsSource = new[] { "对", "错" }, SelectedItem = item.Answer,
                        Margin = new Thickness(3), Style = (Style)FindResource("FieldComboBox") };
                    choice.SelectionChanged += (s, e) => item.Answer = (string)choice.SelectedItem;
                    Put(row, choice, 3);
                }
                else if (_kind != ExerciseKind.Sequence) Field(3, item.Answer, v => item.Answer = v);
                var actions = new StackPanel { Orientation = Orientation.Horizontal };
                void ActionButton(string text, string tip, int delta, bool enabled)
                {
                    var button = new Button { Content = text, ToolTip = tip, IsEnabled = enabled, Height = 34, Width = 35,
                        Margin = new Thickness(2), Padding = new Thickness(0), Style = (Style)FindResource("PanelButton") };
                    button.Click += (s, e) =>
                    {
                        _draft.Items.RemoveAt(index);
                        if (delta != 0) _draft.Items.Insert(index + delta, item);
                        Rebuild();
                    };
                    actions.Children.Add(button);
                }
                ActionButton("↑", "上移", -1, i > 0);
                ActionButton("↓", "下移", 1, i + 1 < _draft.Items.Count);
                ActionButton("×", "删除", 0, _draft.Items.Count > 1);
                Put(row, actions, 4);
                Rows.Children.Add(row);
            }
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            _draft.Items.Add(new ExerciseItem { Answer = _draft.IsJudgment ? "对" : null });
            Rebuild();
            ListScroll.ScrollToEnd();
        }

        internal BoardExercise ReadExercise()
        {
            var data = _draft.Clone();
            data.Title = ExerciseTitle.Text.Trim();
            data.Theme = ClassroomActivitySettings.ReadTheme(Theme);
            data.ShowTime = ClassroomActivitySettings.ReadShowTime(ShowTime);
            var extra = Extra.Text.Split('/').Select(x => x.Trim()).ToList();
            if (_kind == ExerciseKind.Teams) data.Teams = extra;
            if (_kind == ExerciseKind.FillBlanks) data.Distractors = string.IsNullOrWhiteSpace(Extra.Text) ? null : extra;
            foreach (var row in data.Items)
            {
                row.Prompt = row.Prompt?.Trim();
                row.Group = row.Group?.Trim();
                row.Answer = row.Answer?.Trim();
            }
            try { data.Validate(); ErrorText.Text = ""; return data; }
            catch (InvalidOperationException error) { ErrorText.Text = error.Message; return null; }
        }

        private void Try_Click(object sender, RoutedEventArgs e)
        {
            var data = ReadExercise();
            if (data != null) new ExerciseWindow(data) { Owner = this }.ShowDialog();
        }
        private void Save_Click(object sender, RoutedEventArgs e)
        {
            Result = ReadExercise();
            if (Result != null) DialogResult = true;
        }
        private void Remove_Click(object sender, RoutedEventArgs e) { Result = null; DialogResult = true; }
    }
}
