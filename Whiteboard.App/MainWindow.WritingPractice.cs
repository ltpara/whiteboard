using System.Collections.Generic;
using System.Windows;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private void AddTianZiWritingPractice_Click(object sender, RoutedEventArgs e)
        {
            CreateWritingPractice(WritingGridType.TianZi);
        }

        private void AddMiZiWritingPractice_Click(object sender, RoutedEventArgs e)
        {
            CreateWritingPractice(WritingGridType.MiZi);
        }

        private void AddEnglishWritingPractice_Click(object sender, RoutedEventArgs e)
        {
            CreateWritingPractice(WritingGridType.EnglishFourLine);
        }

        private void CreateWritingPractice(WritingGridType gridType)
        {
            SubjectToolsPopup.IsOpen = false;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            var editor = new WritingPracticeEditorWindow(gridType);
            if (IsVisible) editor.Owner = this;
            if (editor.ShowDialog() != true || !editor.IsAccepted) return;

            List<BoardElement> elements = WritingPracticeBuilder.Create(120, 90,
                editor.ResultText, editor.ResultGridType, editor.ResultRows);
            string name = editor.ResultGridType == WritingGridType.TianZi ? "田字格描红" :
                editor.ResultGridType == WritingGridType.MiZi ? "米字格描红" : "英语四线三格";
            AddSubjectToolElements(elements, "插入" + name);
        }
    }
}
