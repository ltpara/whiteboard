using System;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class ChemicalEquationEditorWindow : Window
    {
        private bool _isInitialized;

        public ChemicalEquationExpression Result { get; private set; }

        public ChemicalEquationEditorWindow()
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            _isInitialized = true;
            Equation_TextChanged(EquationTextBox, null);
        }

        private void Equation_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isInitialized) return;
            try
            {
                Result = ChemicalEquationParser.Parse(EquationTextBox.Text);
                PreviewText.Text = Result.UnicodePreview;
                ErrorText.Text = string.Empty;
                InsertEquationButton.IsEnabled = true;
            }
            catch (FormatException error)
            {
                Result = null;
                PreviewText.Text = string.Empty;
                ErrorText.Text = error.Message;
                InsertEquationButton.IsEnabled = false;
            }
        }

        private void InsertExample_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as Button)?.Tag is string sample)
            {
                EquationTextBox.Text = sample;
                EquationTextBox.CaretIndex = EquationTextBox.Text.Length;
            }
        }

        private void InsertEquation_Click(object sender, RoutedEventArgs e)
        {
            if (Result == null)
            {
                Equation_TextChanged(EquationTextBox, null);
                if (Result == null) return;
            }
            DialogResult = true;
        }
    }
}
