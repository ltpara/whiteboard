using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private void AddPoemPractice_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            if (_isTeachingMode || _isPreviewMode) return;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            var editor = new PoemPracticeEditorWindow(ActivePage.PoemPractice);
            if (IsVisible) editor.Owner = this;
            if (editor.ShowDialog() != true || editor.Result == null) return;

            BoardPage page = ActivePage;
            BoardPoemPractice before = page.PoemPractice?.Clone();
            BoardPoemPractice after = editor.Result.Clone();
            List<BoardElement> elements = PoemPracticeBuilder.CreateElements(after, _document.CanvasWidth);
            string[] ids = elements.Select(element => element.Id).ToArray();
            var replacedElements = before?.GroupId == null
                ? new List<Tuple<int, BoardElement>>()
                : page.Elements.Select((element, index) => Tuple.Create(index, element))
                    .Where(item => item.Item2.GroupId == before.GroupId).ToList();
            string[] replacedIds = replacedElements.Select(item => item.Item2.Id).ToArray();

            _history.Execute(new UndoableCommand("添加古诗词排版",
                () =>
                {
                    page.Elements.RemoveAll(element => replacedIds.Contains(element.Id, StringComparer.Ordinal));
                    page.Elements.AddRange(elements);
                    page.PoemPractice = after.Clone();
                },
                () =>
                {
                    page.Elements.RemoveAll(element => ids.Contains(element.Id, StringComparer.Ordinal));
                    foreach (Tuple<int, BoardElement> item in replacedElements)
                        page.Elements.Insert(Math.Min(item.Item1, page.Elements.Count), item.Item2);
                    page.PoemPractice = before?.Clone();
                }));
            SelectMany(elements, elements.Last().Id);
            RenderAll();
        }

        private void RunPoemDictation_Click(object sender, RoutedEventArgs e)
        {
            BoardPoemPractice practice = ActivePage?.PoemPractice;
            if (!CanUseTeachingTools || practice?.DictationWords == null || practice.DictationWords.Count == 0) return;
            ClassroomAi.Core.Conversation.ILocalSpeechSynthesisService sharedSpeech =
                GetSharedSpeechSynthesisService(out _, out _, out bool hasDedicatedChineseSpeech);
            using (var dictationPlayback = new ClassroomAi.Windows.WindowsAudioPlaybackService())
            {
                var window = new WordDictationWindow(practice.Clone(), sharedSpeech, dictationPlayback, hasDedicatedChineseSpeech);
                if (IsVisible) window.Owner = this;
                window.ShowDialog();
            }
        }
    }
}
