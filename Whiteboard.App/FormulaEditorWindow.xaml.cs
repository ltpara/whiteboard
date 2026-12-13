using System;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class FormulaEditorWindow : Window
    {
        public FormulaEditorWindow(string markup = "x_{i}^{2}", double fontSize = 28, string color = "#FF202733")
        {
            InitializeComponent();
            FontSizeValue = Math.Max(1, fontSize);
            TextColorValue = color;
            FormulaSourceTextBox.Text = markup ?? string.Empty;
            FormulaSourceTextBox.CaretIndex = FormulaSourceTextBox.Text.Length;
        }

        private double FontSizeValue { get; }
        private string TextColorValue { get; }
        public string ResultMarkup => DialogResult == true ? FormulaSourceTextBox.Text.Trim() : null;

        private void FormulaSource_TextChanged(object sender, TextChangedEventArgs e)
        {
            FormulaPreviewHost.Children.Clear();
            try
            {
                BoardFormula.Parse(FormulaSourceTextBox.Text.Trim());
                var preview = new FormulaView(FormulaSourceTextBox.Text.Trim(), FontSizeValue, TextColorValue)
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(12)
                };
                FormulaPreviewHost.Children.Add(preview);
                FormulaErrorText.Text = string.Empty;
                SaveFormulaButton.IsEnabled = true;
            }
            catch (FormatException exception)
            {
                FormulaPreviewHost.Children.Add(FormulaPreviewPlaceholder);
                FormulaErrorText.Text = exception.Message;
                SaveFormulaButton.IsEnabled = false;
            }
        }

        private void InsertTemplate_Click(object sender, RoutedEventArgs e)
        {
            string kind = (sender as Button)?.Tag as string;
            string snippet;
            string placeholder;
            switch (kind)
            {
                case "fraction": snippet = @"\frac{a}{b}"; placeholder = "a"; break;
                case "radical": snippet = @"\sqrt{x}"; placeholder = "x"; break;
                case "scripts": snippet = "x_{i}^{2}"; placeholder = "i"; break;
                case "superscript": snippet = "x^{2}"; placeholder = "2"; break;
                case "subscript": snippet = "x_{i}"; placeholder = "i"; break;
                case "pi": snippet = @"\pi"; placeholder = null; break;
                default: return;
            }

            int start = FormulaSourceTextBox.SelectionStart;
            int length = FormulaSourceTextBox.SelectionLength;
            string text = FormulaSourceTextBox.Text;
            FormulaSourceTextBox.Text = text.Remove(start, length).Insert(start, snippet);
            if (placeholder == null)
            {
                FormulaSourceTextBox.CaretIndex = start + snippet.Length;
            }
            else
            {
                int selected = snippet.IndexOf(placeholder, StringComparison.Ordinal);
                FormulaSourceTextBox.Select(start + selected, placeholder.Length);
            }
            FormulaSourceTextBox.Focus();
        }

        private void SaveFormula_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                BoardFormula.Parse(FormulaSourceTextBox.Text.Trim());
                DialogResult = true;
            }
            catch (FormatException exception)
            {
                FormulaErrorText.Text = exception.Message;
                SaveFormulaButton.IsEnabled = false;
            }
        }
    }
}