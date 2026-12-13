using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private void AddFormula_Click(object sender, RoutedEventArgs e)
        {
            var editor = new FormulaEditorWindow();
            if (IsVisible) editor.Owner = this;
            if (editor.ShowDialog() != true) return;

            BoardElement formula = BoardElement.CreateFormula(editor.ResultMarkup, 100, 90);
            Size naturalSize = FormulaView.ForElement(formula).NaturalSize;
            formula.Width = naturalSize.Width;
            formula.Height = naturalSize.Height;
            AddElement(formula, "插入公式");
        }

        private void EditFormula(BoardElement element)
        {
            if (element == null || element.Type != BoardElementType.Formula || element.IsLocked ||
                _isTeachingMode || _isPreviewMode) return;
            var editor = new FormulaEditorWindow(element.Content, element.FontSize, element.TextColor);
            if (IsVisible) editor.Owner = this;
            if (editor.ShowDialog() != true || editor.ResultMarkup == element.Content) return;

            BoardPage page = ActivePage;
            string elementId = element.Id;
            var oldState = new FormulaEditState(element.Content, element.Width, element.Height);
            var probe = CloneElement(element, element.Id);
            probe.Content = editor.ResultMarkup;
            Size size = FormulaView.ForElement(probe).NaturalSize;
            var newState = new FormulaEditState(editor.ResultMarkup, size.Width, size.Height);
            _history.Execute(new UndoableCommand("编辑公式",
                () => SetFormulaState(page, elementId, newState),
                () => SetFormulaState(page, elementId, oldState)));
        }

        private sealed class FormulaEditState
        {
            public FormulaEditState(string markup, double width, double height)
            { Markup = markup; Width = width; Height = height; }
            public string Markup { get; }
            public double Width { get; }
            public double Height { get; }
        }

        private static void SetFormulaState(BoardPage page, string elementId, FormulaEditState state)
        {
            BoardElement formula = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (formula == null || formula.Type != BoardElementType.Formula) return;
            formula.Content = state.Markup;
            formula.Width = state.Width;
            formula.Height = state.Height;
        }
    }
}