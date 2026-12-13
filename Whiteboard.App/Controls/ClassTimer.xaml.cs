using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Whiteboard.App.Controls
{
    public partial class ClassTimer : UserControl
    {
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        private int _duration;
        private bool _finished;

        public ClassTimer()
        {
            InitializeComponent();
            _timer.Tick += (sender, args) => Refresh();
            ResetTimeDisplay();
        }

        private void Mode_Click(object sender, RoutedEventArgs e) => ResetTimeDisplay();
        private void Reset_Click(object sender, RoutedEventArgs e) => ResetTimeDisplay();
        private void Close_Click(object sender, RoutedEventArgs e) => CloseTimer();

        public void CloseTimer()
        {
            Visibility = Visibility.Collapsed;
            ResetTimeDisplay();
        }

        private void Duration_Changed(object sender, TextChangedEventArgs e)
        {
            if (StartPause != null && Modes.IsEnabled) ResetTimeDisplay();
        }

        private void ResetTimeDisplay()
        {
            _timer.Stop();
            _clock.Reset();
            _finished = false;
            Modes.IsEnabled = DurationFields.IsEnabled = true;
            Face.Background = Brushes.White;
            StartPause.Content = "开始";
            Hint.Text = "";
            DurationFields.Visibility = CountDown.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            _duration = 0;
            if (CountDown.IsChecked == true)
            {
                if (!int.TryParse(Minutes.Text, out int minutes) || minutes < 0 || minutes > 999 ||
                    !int.TryParse(Seconds.Text, out int seconds) || seconds < 0 || seconds > 59 || minutes + seconds == 0)
                    Hint.Text = "请输入 0–999 分和 0–59 秒，总时长至少 1 秒。";
                else _duration = minutes * 60 + seconds;
            }
            StartPause.IsEnabled = Hint.Text.Length == 0;
            Refresh();
        }

        private void StartPause_Click(object sender, RoutedEventArgs e)
        {
            if (_finished) ResetTimeDisplay();
            if (!StartPause.IsEnabled) return;
            if (_clock.IsRunning)
            {
                _clock.Stop();
                _timer.Stop();
                StartPause.Content = "继续";
            }
            else
            {
                Modes.IsEnabled = DurationFields.IsEnabled = false;
                StartPause.Content = "暂停";
                _clock.Start();
                _timer.Start();
            }
            Refresh();
        }

        private void Refresh()
        {
            int elapsed = (int)_clock.Elapsed.TotalSeconds;
            int value = _duration == 0 ? elapsed : Math.Max(0, _duration - elapsed);
            TimeDisplay.Text = (value / 60).ToString("00") + ":" + (value % 60).ToString("00");
            if (_duration <= 0 || value > 0 || _finished) return;
            _clock.Stop();
            _timer.Stop();
            _finished = true;
            Face.Background = Brushes.LemonChiffon;
            Hint.Text = "时间到！";
            StartPause.Content = "再来一次";
            Modes.IsEnabled = DurationFields.IsEnabled = true;
        }
    }
}
