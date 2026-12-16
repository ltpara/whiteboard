using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Whiteboard.App.Controls
{
    public partial class NamePicker : UserControl
    {
        private readonly Random _random = new Random();
        private readonly List<string> _remaining = new List<string>();
        private string[] _names = Array.Empty<string>();
        private string _last;

        public NamePicker()
        {
            InitializeComponent();
            ResetSession();
        }

        public void ResetSession()
        {
            Visibility = Visibility.Collapsed;
            _names = Array.Empty<string>();
            _last = null;
            ResetRound();
        }

        internal IReadOnlyList<string> GetLoadedNames() => Array.AsReadOnly(_names);

        private void Hide_Click(object sender, RoutedEventArgs e) => Visibility = Visibility.Collapsed;
        private void Reset_Click(object sender, RoutedEventArgs e) => ResetRound();

        private void Load_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Title = "选择名单，每行一人", Filter = "文本名单 (*.txt)|*.txt", CheckFileExists = true };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) LoadRoster(dialog.FileName);
        }

        internal void LoadRoster(string path)
        {
            try
            {
                if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("名单不应超过 1 MiB。");
                var names = File.ReadAllLines(path, new UTF8Encoding(false, true)).Select(s => s.Trim())
                    .Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
                if (names.Length == 0 || names.Length > 2000 || names.Any(n => n.Length > 64 || n.Any(char.IsControl)))
                    throw new InvalidDataException("请提供 1–2000 个名字，每行一人，单行最多 64 个字符。");
                _names = names;
                _last = null;
                ResetRound();
            }
            catch (DecoderFallbackException) { Status.Text = "请将名单保存为 UTF-8 文本后重新导入。"; }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidDataException)
            { Status.Text = "无法导入名单。" + error.Message; }
        }

        private void ResetRound()
        {
            _remaining.Clear();
            _remaining.AddRange(_names);
            SelectedName.Text = _names.Length == 0 ? "请导入名单" : "准备就绪";
            UpdateButtons();
        }

        private void Draw_Click(object sender, RoutedEventArgs e)
        {
            if (_remaining.Count == 0) return;
            int index = _random.Next(_remaining.Count);
            if (_remaining.Count > 1 && _remaining[index] == _last)
                index = (index + 1 + _random.Next(_remaining.Count - 1)) % _remaining.Count;
            _last = _remaining[index];
            _remaining.RemoveAt(index);
            SelectedName.Text = _last;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            NewRound.IsEnabled = _names.Length > 0;
            Draw.IsEnabled = _remaining.Count > 0;
            Draw.Content = _remaining.Count == _names.Length ? "抽取一人" : "再抽一人";
            Status.Text = _names.Length == 0 ? "UTF-8 文本，每行一人，重复行合并" :
                _remaining.Count == 0 ? $"本轮 {_names.Length} 人已全部抽完" : $"共 {_names.Length} 人，本轮剩余 {_remaining.Count} 人";
        }
    }
}
