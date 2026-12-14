using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Whiteboard.App
{
    public partial class WritingPracticeEditorWindow : Window
    {
        private bool _loading = true;
        private bool _accepted;

        public WritingPracticeEditorWindow(WritingGridType gridType)
        {
            InitializeComponent();
            GridTypeCombo.SelectedIndex = (int)gridType;
            RowsCombo.SelectedIndex = 2;
            CharactersTextBox.Text = gridType == WritingGridType.EnglishFourLine ? "AaBbCc" : "永";
            _loading = false;
            UpdateValidation();
        }

        public WritingGridType ResultGridType => (WritingGridType)GridTypeCombo.SelectedIndex;
        public int ResultRows => int.Parse(((ComboBoxItem)RowsCombo.SelectedItem).Tag.ToString());
        public string ResultText => CharactersTextBox.Text.Trim();
        public bool IsAccepted => _accepted;

        private void Characters_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_loading) UpdateValidation();
        }

        private void UpdateValidation()
        {
            try
            {
                int count = WritingPracticeBuilder.GetTextElements(CharactersTextBox.Text).Count;
                CharacterCountText.Text = count + " / " + WritingPracticeBuilder.MaximumCharacters + " 字";
                ErrorText.Text = string.Empty;
                CreatePracticeButton.IsEnabled = true;
            }
            catch (InvalidOperationException error)
            {
                CharacterCountText.Text = string.Empty;
                ErrorText.Text = error.Message;
                CreatePracticeButton.IsEnabled = false;
            }
        }

        private void CreatePractice_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                WritingPracticeBuilder.GetTextElements(CharactersTextBox.Text);
                if (GridTypeCombo.SelectedIndex < 0 || RowsCombo.SelectedItem == null)
                    throw new InvalidOperationException("请选择书写格类型和练习行数。");
                _accepted = true;
                DialogResult = true;
            }
            catch (InvalidOperationException error)
            {
                ErrorText.Text = error.Message;
                CreatePracticeButton.IsEnabled = false;
            }
        }
    }
}
