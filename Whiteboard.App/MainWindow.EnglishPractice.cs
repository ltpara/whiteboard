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
        private void AddEnglishPractice_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            if (_isTeachingMode || _isPreviewMode) return;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            ClassroomAi.Core.Conversation.ILocalSpeechSynthesisService sharedSpeech =
                GetSharedSpeechSynthesisService(out _, out bool hasNeuralSpeech, out _);
            BoardEnglishPractice editedResult;
            using (var editorPlayback = new ClassroomAi.Windows.WindowsAudioPlaybackService())
            {
                var editor = new EnglishWordPracticeEditorWindow(ActivePage.EnglishPractice, sharedSpeech, editorPlayback, hasNeuralSpeech);
                if (IsVisible) editor.Owner = this;
                if (editor.ShowDialog() != true || editor.Result == null) return;
                editedResult = editor.Result.Clone();
            }

            BoardPage page = ActivePage;
            BoardEnglishPractice before = page.EnglishPractice?.Clone();
            BoardEnglishPractice after = editedResult;
            List<BoardElement> elements = EnglishWordPracticeBuilder.CreateElements(after,
                _document.CanvasWidth, _document.CanvasHeight);
            string[] ids = elements.Select(element => element.Id).ToArray();
            var replacedElements = before?.GroupId == null
                ? new List<Tuple<int, BoardElement>>()
                : page.Elements.Select((element, index) => Tuple.Create(index, element))
                    .Where(item => item.Item2.GroupId == before.GroupId).ToList();
            string[] replacedIds = replacedElements.Select(item => item.Item2.Id).ToArray();

            _history.Execute(new UndoableCommand("添加英语单词词卡",
                () =>
                {
                    page.Elements.RemoveAll(element => replacedIds.Contains(element.Id, StringComparer.Ordinal));
                    page.Elements.AddRange(elements);
                    page.EnglishPractice = after.Clone();
                },
                () =>
                {
                    page.Elements.RemoveAll(element => ids.Contains(element.Id, StringComparer.Ordinal));
                    foreach (Tuple<int, BoardElement> item in replacedElements)
                        page.Elements.Insert(Math.Min(item.Item1, page.Elements.Count), item.Item2);
                    page.EnglishPractice = before?.Clone();
                }));
            SelectMany(elements, elements[0].Id);
            RenderAll();
        }

        private void RunEnglishPractice_Click(object sender, RoutedEventArgs e)
        {
            BoardEnglishPractice practice = ActivePage?.EnglishPractice;
            if (!CanUseTeachingTools || practice?.Words == null || practice.Words.Count == 0) return;
            ClassroomAi.Core.Conversation.ILocalSpeechSynthesisService sharedSpeech =
                GetSharedSpeechSynthesisService(out _, out bool hasNeuralSpeech, out _);
            using (var playback = new ClassroomAi.Windows.WindowsAudioPlaybackService())
            {
                var window = new EnglishWordPracticeWindow(practice.Clone(), sharedSpeech, playback, hasNeuralSpeech);
                if (IsVisible) window.Owner = this;
                window.ShowDialog();
            }
        }
    }
}
