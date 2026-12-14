using System;
using System.Windows;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class EnglishWordEntryEditorWindow : Window
    {
        public BoardEnglishWord Result { get; private set; }

        public EnglishWordEntryEditorWindow(BoardEnglishWord existing = null)
        {
            InitializeComponent();
            if (existing == null) return;
            WordTextBox.Text = existing.Word;
            PhoneticTextBox.Text = existing.Phonetic;
            TranslationTextBox.Text = existing.Translation;
            DefinitionTextBox.Text = existing.Definition ?? string.Empty;
        }

        private void AddWord_Click(object sender, RoutedEventArgs e)
        {
            Result = new BoardEnglishWord
            {
                Word = WordTextBox.Text.Trim(),
                Phonetic = PhoneticTextBox.Text.Trim(),
                Translation = SingleLine(TranslationTextBox.Text),
                Definition = string.IsNullOrWhiteSpace(DefinitionTextBox.Text)
                    ? null : SingleLine(DefinitionTextBox.Text)
            };
            try
            {
                Result.Validate();
                DialogResult = true;
            }
            catch (InvalidOperationException error)
            {
                ErrorText.Text = error.Message;
            }
        }

        private static string SingleLine(string value) => string.Join(" ",
            (value ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Split(
                new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
    }
}
