using System;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class ChartEditorWindow : Window
    {
        private BoardChart _draft;
        private bool _loading;
        private bool _accepted;

        public ChartEditorWindow(BoardChart chart = null)
        {
            _draft = chart?.Clone() ?? new BoardChart();
            InitializeComponent();
            _loading = true;
            ChartTitleTextBox.Text = _draft.Title;
            ChartTypeCombo.SelectedIndex = (int)_draft.Type;
            ChartDataTextBox.Text = _draft.ToClipboardText();
            _loading = false;
            UpdatePreview();
        }

        public BoardChart ResultChart => _accepted ? _draft.Clone() : null;

        private void ChartTitle_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_loading) UpdatePreview();
        }

        private void ChartData_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_loading) UpdatePreview();
        }

        private void ChartType_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!_loading) UpdatePreview();
        }

        private void UpdatePreview()
        {
            ChartPreviewHost.Children.Clear();
            try
            {
                _draft = ReadDraft();
                ChartPreviewHost.Children.Add(new BoardChartView(_draft)
                {
                    Width = 600,
                    Height = 390,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8)
                });
                ChartErrorText.Text = string.Empty;
                SaveChartButton.IsEnabled = true;
            }
            catch (Exception exception) when (exception is FormatException || exception is InvalidOperationException)
            {
                ChartPreviewHost.Children.Add(ChartPreviewPlaceholder);
                ChartErrorText.Text = exception.Message;
                SaveChartButton.IsEnabled = false;
            }
        }

        private BoardChart ReadDraft()
        {
            var table = BoardTable.FromClipboard(ChartDataTextBox.Text);
            BoardChart chart = BoardChart.FromTable(table, (BoardChartType)ChartTypeCombo.SelectedIndex);
            chart.Title = ChartTitleTextBox.Text.Trim();
            chart.Validate();
            return chart;
        }

        private void SaveChart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _draft = ReadDraft();
                _accepted = true;
                DialogResult = true;
            }
            catch (Exception exception) when (exception is FormatException || exception is InvalidOperationException)
            {
                ChartErrorText.Text = exception.Message;
                SaveChartButton.IsEnabled = false;
            }
        }
    }
}
