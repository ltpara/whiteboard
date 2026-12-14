using System;
using Whiteboard.Core.Models;
using System.Windows;

namespace Whiteboard.App
{
    public partial class PoemPracticeEditorWindow : Window
    {
        public BoardPoemPractice Result { get; private set; }

        public PoemPracticeEditorWindow(BoardPoemPractice existing = null)
        {
            InitializeComponent();
            if (existing == null) return;
            TitleTextBox.Text = existing.Title;
            AuthorTextBox.Text = existing.Author;
            LinesTextBox.Text = string.Join(Environment.NewLine, existing.Lines);
            DictationWordsTextBox.Text = string.Join(Environment.NewLine, existing.DictationWords);
            MaskVersesCheckBox.IsChecked = existing.MaskVerses;
        }

        private void CreatePoem_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Result = new BoardPoemPractice
                {
                    Title = TitleTextBox.Text.Trim(),
                    Author = AuthorTextBox.Text.Trim(),
                    Lines = BoardPoemPractice.ReadLines(LinesTextBox.Text),
                    DictationWords = BoardPoemPractice.ReadDictationWords(DictationWordsTextBox.Text),
                    MaskVerses = MaskVersesCheckBox.IsChecked == true
                };
                Result.Validate();
                DialogResult = true;
            }
            catch (InvalidOperationException error)
            {
                ErrorText.Text = error.Message;
            }
        }
    }
}
