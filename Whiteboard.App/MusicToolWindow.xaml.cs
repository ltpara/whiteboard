using System;
using System.Collections.Generic;
using System.Linq;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Whiteboard.App
{
    public partial class MusicToolWindow : Window
    {
        private readonly List<MusicNote> _notes = new List<MusicNote>();
        private SoundPlayer _soundPlayer;

        public MusicToolWindow()
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            foreach (MusicNote note in MusicNoteCatalog.All)
            {
                var button = new Button
                {
                    Content = note.Name,
                    Tag = note,
                    Width = 46,
                    Height = 52,
                    Margin = new Thickness(2),
                    Padding = new Thickness(2),
                    Foreground = new SolidColorBrush(Color.FromRgb(38, 54, 75)),
                    Background = new SolidColorBrush(Color.FromRgb(250, 252, 253)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(174, 193, 208)),
                    BorderThickness = new Thickness(1),
                    ToolTip = "试听并添加 " + note.Name
                };
                button.Click += Note_Click;
                KeyboardPanel.Children.Add(button);
            }
            RenderStaff();
        }

        internal IReadOnlyList<MusicNote> Notes => _notes;
        internal string ScoreTitle => (TitleTextBox.Text ?? string.Empty).Trim();

        private void Note_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as Button)?.Tag is MusicNote note)) return;
            if (_notes.Count >= 16)
            {
                StatusText.Text = "一行五线谱最多添加 16 个音符。";
                return;
            }
            _notes.Add(note);
            SelectedNoteText.Text = note.Name;
            NoteCountText.Text = "共 " + _notes.Count + " 个音符";
            StatusText.Text = "已添加 " + note.Name + "，点击其他琴键继续。";
            RenderStaff();
            Play(note);
        }

        private void ClearNotes_Click(object sender, RoutedEventArgs e)
        {
            _notes.Clear();
            SelectedNoteText.Text = "尚未选择";
            NoteCountText.Text = "共 0 个音符";
            StatusText.Text = "音符已清空。";
            RenderStaff();
        }

        private void Title_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (StaffCanvas != null) RenderStaff();
        }

        private void RenderStaff()
        {
            if (StaffCanvas == null) return;
            StaffCanvas.Children.Clear();
            StaffCanvas.Children.Add(new TextBlock
            {
                Text = ScoreTitle.Length == 0 ? "我的旋律" : ScoreTitle,
                FontSize = 23,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(41, 58, 80)),
                Margin = new Thickness(8, 5, 0, 0)
            });
            for (int index = 0; index < 5; index++)
                AddLine(StaffCanvas, 20, 112 + index * 18, 590, 112 + index * 18,
                    Color.FromRgb(107, 125, 145), 1.2);
            var clef = new TextBlock
            {
                Text = "𝄞",
                FontSize = 52,
                Foreground = new SolidColorBrush(Color.FromRgb(56, 111, 164)),
                Width = 46,
                Height = 76
            };
            Canvas.SetLeft(clef, 31);
            Canvas.SetTop(clef, 96);
            StaffCanvas.Children.Add(clef);
            AddLine(StaffCanvas, 73, 112, 73, 184, Color.FromRgb(107, 125, 145), 1.2);
            for (int index = 0; index < _notes.Count; index++)
            {
                MusicNote note = _notes[index];
                double x = 112 + index * 31;
                double y = 184 - note.StaffStep * 9;
                var head = new System.Windows.Shapes.Ellipse
                {
                    Width = 17,
                    Height = 12,
                    Fill = new SolidColorBrush(Color.FromRgb(56, 111, 164)),
                    RenderTransform = new RotateTransform(-16)
                };
                Canvas.SetLeft(head, x);
                Canvas.SetTop(head, y - 6);
                StaffCanvas.Children.Add(head);
                AddLine(StaffCanvas, x + 14, y - 2, x + 14, y - 41,
                    Color.FromRgb(56, 111, 164), 2);
                var label = new TextBlock
                {
                    Text = note.Name,
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(41, 58, 80)),
                    Width = 36,
                    TextAlignment = TextAlignment.Center
                };
                Canvas.SetLeft(label, x - 9);
                Canvas.SetTop(label, 218);
                StaffCanvas.Children.Add(label);
            }
            if (_notes.Count == 0)
            {
                var hint = new TextBlock
                {
                    Text = "点击右侧琴键添加音符",
                    FontSize = 17,
                    Foreground = new SolidColorBrush(Color.FromRgb(138, 151, 165))
                };
                Canvas.SetLeft(hint, 220);
                Canvas.SetTop(hint, 140);
                StaffCanvas.Children.Add(hint);
            }
        }

        private static void AddLine(Canvas canvas, double x1, double y1, double x2, double y2,
            Color color, double thickness)
        {
            var line = new System.Windows.Shapes.Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = new SolidColorBrush(color),
                StrokeThickness = thickness
            };
            canvas.Children.Add(line);
        }

        private void Play(MusicNote note)
        {
            try
            {
                _soundPlayer?.Stop();
                _soundPlayer?.Dispose();
                _soundPlayer = ToneSynthesizer.Play(note);
            }
            catch (InvalidOperationException)
            {
                StatusText.Text = "已添加 " + note.Name + "，当前设备无法播放试听音。";
            }
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        protected override void OnClosed(EventArgs e)
        {
            _soundPlayer?.Stop();
            _soundPlayer?.Dispose();
            base.OnClosed(e);
        }
    }
}
