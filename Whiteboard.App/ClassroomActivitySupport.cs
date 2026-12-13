using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class ClassroomActivitySettings
    {
        private static readonly string[] ThemeNames = { "深海蓝", "竹叶绿", "丁香紫", "陶土橙" };

        public static void Load(ComboBox theme, CheckBox showTime, int selectedTheme, bool timeEnabled)
        {
            if (theme == null || showTime == null) throw new ArgumentNullException();
            theme.Items.Clear();
            foreach (string name in ThemeNames) theme.Items.Add(new ComboBoxItem { Content = name });
            theme.SelectedIndex = selectedTheme >= 0 && selectedTheme < ThemeNames.Length ? selectedTheme : 0;
            showTime.IsChecked = timeEnabled;
        }

        public static int ReadTheme(ComboBox theme) =>
            theme != null && theme.SelectedIndex >= 0 && theme.SelectedIndex < ThemeNames.Length ? theme.SelectedIndex : 0;

        public static bool ReadShowTime(CheckBox showTime) => showTime?.IsChecked == true;
    }

    internal static class ClassroomActivityPresentation
    {
        private static readonly Brush[] HeaderBrushes =
        {
            new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF2458AB")),
            new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF08715F")),
            new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF7844AF")),
            new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFA34617"))
        };
        private static readonly Brush CorrectBrush = new SolidColorBrush(Color.FromRgb(31, 143, 93));
        private static readonly Brush IncorrectBrush = new SolidColorBrush(Color.FromRgb(196, 78, 78));
        private static readonly Brush NeutralBrush = new SolidColorBrush(Color.FromRgb(51, 68, 90));
        private static readonly Brush HeaderCorrectBrush = new SolidColorBrush(Color.FromRgb(195, 255, 215));
        private static readonly Brush HeaderIncorrectBrush = new SolidColorBrush(Color.FromRgb(255, 208, 208));

        public static void ApplyTheme(Border header, int theme)
        {
            if (header == null) return;
            int safeTheme = theme >= 0 && theme < HeaderBrushes.Length ? theme : 0;
            header.Background = HeaderBrushes[safeTheme];
        }

        public static void SetFeedback(TextBlock text, string message, bool? correct, bool onThemedHeader = false)
        {
            if (text == null) return;
            text.Text = message ?? string.Empty;
            if (onThemedHeader)
                text.Foreground = correct == true ? HeaderCorrectBrush :
                    correct == false ? HeaderIncorrectBrush : Brushes.White;
            else
                text.Foreground = correct == true ? CorrectBrush : correct == false ? IncorrectBrush : NeutralBrush;
        }
    }

    internal sealed class ClassroomActivityUiTimer : IDisposable
    {
        private readonly DispatcherTimer _timer;
        private bool _running;

        public ClassroomActivityUiTimer(Action tick)
        {
            if (tick == null) throw new ArgumentNullException(nameof(tick));
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (sender, args) => tick();
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _timer.Start();
        }

        public void Stop()
        {
            if (!_running) return;
            _running = false;
            _timer.Stop();
        }

        public void Dispose() => Stop();
    }

    internal static class ClassroomActivityDragDrop
    {
        public const string DataFormat = "Whiteboard.ClassroomActivityCard";

        public static void EnableSource(UIElement source, FrameworkElement coordinateRoot, object payload)
        {
            if (source == null || coordinateRoot == null || payload == null) throw new ArgumentNullException();
            Point start = new Point();
            bool armed = false;
            source.PreviewMouseLeftButtonDown += (sender, args) =>
            {
                start = args.GetPosition(coordinateRoot);
                armed = true;
            };
            source.PreviewMouseLeftButtonUp += (sender, args) => armed = false;
            source.PreviewMouseMove += (sender, args) =>
            {
                if (!armed || args.LeftButton != MouseButtonState.Pressed) return;
                Point current = args.GetPosition(coordinateRoot);
                if (Math.Abs(current.X - start.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(current.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                armed = false;
                DragDrop.DoDragDrop(source, new DataObject(DataFormat, payload), DragDropEffects.Move);
            };
        }

        public static void EnableTarget(UIElement target, Action<object> drop)
        {
            if (target == null || drop == null) throw new ArgumentNullException();
            if (target is FrameworkElement frameworkElement) frameworkElement.AllowDrop = true;
            target.DragOver += (sender, args) =>
                args.Effects = args.Data.GetDataPresent(DataFormat) ? DragDropEffects.Move : DragDropEffects.None;
            target.Drop += (sender, args) => DispatchDrop(args.Data, drop);
        }

        public static bool DispatchDrop(IDataObject data, Action<object> drop)
        {
            if (data == null || drop == null || !data.GetDataPresent(DataFormat)) return false;
            drop(data.GetData(DataFormat));
            return true;
        }
    }
}
