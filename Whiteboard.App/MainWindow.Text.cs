using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private bool _updatingRichText;
        private BoardTextRun _copiedTextStyle;
        private bool _formatPainterActive;
        private readonly Stack<TextEditSnapshot> _textUndo = new Stack<TextEditSnapshot>();
        private readonly Stack<TextEditSnapshot> _textRedo = new Stack<TextEditSnapshot>();
        private int _lastTextSelectionStart;
        private int _lastTextSelectionEnd;

        private sealed class TextEditSnapshot
        {
            public BoardRichText Text;
            public int Start;
            public int End;
            public double Width;
            public double Height;
        }

        private void BeginCanvasTextEdit(BoardElement element)
        {
            if (element == null || element.Type != BoardElementType.Text || element.IsLocked || _isTeachingMode || _isPreviewMode) return;
            if (_canvasTextEditor != null && _canvasTextHost?.Tag as string == element.Id) { _canvasTextEditor.Focus(); return; }
            EndCanvasTextEdit();
            CommitSelectedTextEdit();
            SetActiveTool(BoardTool.Select);
            SelectOnly(element.Id);
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
            _canvasTextHost = BoardCanvas.Children.OfType<Border>().FirstOrDefault(item => item.Tag as string == element.Id);
            if (_canvasTextHost == null) return;
            _canvasTextEditor = RichTextAdapter.CreateView(element);
            _textUndo.Clear();
            _textRedo.Clear();
            _canvasTextEditor.IsUndoEnabled = false;
            _canvasTextEditor.IsReadOnly = false;
            _canvasTextEditor.IsHitTestVisible = true;
            _canvasTextEditor.Focusable = true;
            _canvasTextEditor.IsInactiveSelectionHighlightEnabled = true;
            _canvasTextEditor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _canvasTextEditor.MaxHeight = Math.Max(1, element.Height);
            _canvasTextEditor.Cursor = Cursors.IBeam;
            RichTextAdapter.AlignView(_canvasTextEditor, element);
            System.Windows.Automation.AutomationProperties.SetName(_canvasTextEditor, "画布文字编辑");
            _canvasTextEditor.TextChanged += CanvasRichText_Changed;
            _canvasTextEditor.SelectionChanged += CanvasRichText_SelectionChanged;
            _canvasTextEditor.PreviewKeyDown += CanvasTextEditor_PreviewKeyDown;
            _canvasTextEditor.PreviewMouseLeftButtonUp += CanvasTextEditor_FormatPainter;
            CommandManager.AddPreviewExecutedHandler(_canvasTextEditor, CanvasTextEditor_PreviewExecuted);
            DataObject.AddPastingHandler(_canvasTextEditor, CanvasRichText_Pasting);
            DataObject.AddCopyingHandler(_canvasTextEditor, CanvasRichText_Copying);
            _canvasTextEditor.CommandBindings.Add(new CommandBinding(ApplicationCommands.Undo,
                (s, args) => { UndoCanvasText(); args.Handled = true; },
                (s, args) => { args.CanExecute = _textUndo.Count > 0; args.Handled = true; }));
            _canvasTextEditor.CommandBindings.Add(new CommandBinding(ApplicationCommands.Redo,
                (s, args) => { RedoCanvasText(); args.Handled = true; },
                (s, args) => { args.CanExecute = _textRedo.Count > 0; args.Handled = true; }));
            _canvasTextDisplay = _canvasTextHost.Child;
            _canvasTextHost.Child = TextPresentation.Create(element, _canvasTextEditor, false);
            _canvasTextEditor.Focus();
            _canvasTextEditor.SelectAll();
            UpdateTextUndoButtons();
        }

        private void CanvasTextEditor_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.ImeProcessed || e.ImeProcessedKey != Key.None) return;
            if (e.Key == Key.Escape && _canvasTextEditor is BoardRichTextBox cancelledEditor &&
                cancelledEditor.ConsumeImeCancellationEscape())
            {
                e.Handled = true;
                return;
            }
            if ((e.Key == Key.Escape || e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0) &&
                _canvasTextEditor is BoardRichTextBox activeEditor && activeEditor.IsImeCompositionActive) return;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && (e.Key == Key.Z || e.Key == Key.Y))
            {
                if (e.Key == Key.Y || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) RedoCanvasText();
                else UndoCanvasText();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape || e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                EndCanvasTextEdit();
                e.Handled = true;
            }
        }

        private void CanvasTextEditor_PreviewExecuted(object sender, ExecutedRoutedEventArgs e)
        {
            if (e.Command == EditingCommands.EnterParagraphBreak) InsertTextParagraph();
            else if (e.Command == EditingCommands.ToggleBold || e.Command == EditingCommands.ToggleItalic || e.Command == EditingCommands.ToggleUnderline)
            {
                var styles = CurrentTextRuns(FindElement(_selectedElementId));
                if (e.Command == EditingCommands.ToggleBold)
                {
                    bool value = !styles.All(style => style.Bold);
                    ApplyTextStyle(style => style.Bold = value);
                }
                else if (e.Command == EditingCommands.ToggleItalic)
                {
                    bool value = !styles.All(style => style.Italic);
                    ApplyTextStyle(style => style.Italic = value);
                }
                else
                {
                    bool value = !styles.All(style => style.Underline);
                    ApplyTextStyle(style => style.Underline = value);
                }
            }
            else return;
            e.Handled = true;
        }

        private void EndCanvasTextEdit()
        {
            if (_canvasTextEditor == null) return;
            CommitSelectedTextEdit();
            RichTextBox editor = _canvasTextEditor;
            Border host = _canvasTextHost;
            _canvasTextEditor = null;
            _canvasTextHost = null;
            editor.TextChanged -= CanvasRichText_Changed;
            editor.SelectionChanged -= CanvasRichText_SelectionChanged;
            editor.PreviewKeyDown -= CanvasTextEditor_PreviewKeyDown;
            editor.PreviewMouseLeftButtonUp -= CanvasTextEditor_FormatPainter;
            CommandManager.RemovePreviewExecutedHandler(editor, CanvasTextEditor_PreviewExecuted);
            DataObject.RemovePastingHandler(editor, CanvasRichText_Pasting);
            DataObject.RemoveCopyingHandler(editor, CanvasRichText_Copying);
            host.Child = _canvasTextDisplay;
            _canvasTextDisplay = null;
            _textUndo.Clear();
            _textRedo.Clear();
            UpdateTextUndoButtons();
        }

        private void CanvasRichText_Changed(object sender, TextChangedEventArgs e)
        {
            if (_updatingRichText || _synchronizingProperties || _canvasTextEditor == null) return;
            BoardElement element = FindElement(_canvasTextHost.Tag as string);
            if (element == null) return;
            BoardRichText oldRich = element.RichText;
            string oldText = element.Content;
            double oldWidth = element.Width;
            double oldHeight = element.Height;
            _updatingRichText = true;
            try
            {
                BoardRichText rich = RichTextAdapter.Read(_canvasTextEditor.Document);
                rich.Validate();
                element.RichText = rich;
                element.Content = rich.PlainText;
                string error = DocumentCapacity.GetPageError(ActivePage);
                if (error != null)
                {
                    element.RichText = oldRich;
                    element.Content = oldText;
                    _canvasTextEditor.Document = RichTextAdapter.CreateDocument(element);
                    CapacityRejected(error);
                    return;
                }
                if (oldText == element.Content && BoardRichText.AreEqual(oldRich, rich)) return;
                GrowTextToFit(element);
                var oldElement = CloneElement(element, element.Id);
                oldElement.Content = oldText;
                oldElement.RichText = oldRich;
                PushTextSnapshot(_textUndo, new TextEditSnapshot { Text = (oldRich ?? BoardRichText.FromPlainText(oldElement)).Clone(),
                    Start = _lastTextSelectionStart, End = _lastTextSelectionEnd, Width = oldWidth, Height = oldHeight });
                _textRedo.Clear();
                UpdateTextUndoButtons();
                RefreshTextViews(element);
                RichTextAdapter.AlignView(_canvasTextEditor, element);
                _isDirty = true;
                _editRevision++;
                UpdateHeader();
            }
            catch (InvalidOperationException exception)
            {
                element.RichText = oldRich;
                element.Content = oldText;
                element.Width = oldWidth;
                element.Height = oldHeight;
                _canvasTextEditor.Document = RichTextAdapter.CreateDocument(element);
                CapacityRejected(exception.Message);
            }
            finally { _updatingRichText = false; }
        }

        private void RefreshTextViews(BoardElement element)
        {
            _pagePreviewKeys.Remove(ActivePage.Id);
            if (_textVisuals.TryGetValue(element.Id, out RichTextBox visual))
            {
                visual.Document = RichTextAdapter.CreateDocument(element);
                RichTextAdapter.AlignView(visual, element);
                TextPresentation.FindView(visual)?.Refresh();
            }
            if (_thumbnailTextVisuals.TryGetValue(element.Id, out RichTextBox thumbnail))
            {
                thumbnail.Document = RichTextAdapter.CreateDocument(element);
                RichTextAdapter.AlignView(thumbnail, element);
                TextPresentation.FindView(thumbnail)?.Refresh();
            }
            TextPresentation.FindView(_canvasTextEditor)?.Refresh();
            if (_canvasTextHost != null)
            {
                _canvasTextHost.Width = element.Width;
                _canvasTextHost.Height = element.Height;
                UpdateSelectionAdorner(element);
            }
            _synchronizingProperties = true;
            try
            {
                SelectedTextBox.Text = element.Content;
                ElementWidthTextBox.Text = element.Width.ToString("0.##", CultureInfo.CurrentCulture);
                ElementHeightTextBox.Text = element.Height.ToString("0.##", CultureInfo.CurrentCulture);
            }
            finally { _synchronizingProperties = false; }
        }

        private void ApplyTextStyle(Action<BoardTextRun> change, Action<BoardElement> updateDefault = null)
        {
            BoardElement element = FindElement(_selectedElementId);
            if (element == null || element.Type != BoardElementType.Text || element.IsLocked || _isTeachingMode || _isPreviewMode) return;
            if (_canvasTextEditor != null)
            {
                if (!_canvasTextEditor.Selection.IsEmpty)
                {
                    ApplySelectedRichStyle(change);
                    return;
                }
                ModifySelectionStyle(_canvasTextEditor, change);
                CanvasRichText_Changed(_canvasTextEditor, null);
                _canvasTextEditor.Focus();
                SyncTextFormatControls();
                return;
            }
            ChangeWholeText(element, copy =>
            {
                copy.RichText = copy.RichText ?? BoardRichText.FromPlainText(copy);
                foreach (var run in copy.RichText.Paragraphs.SelectMany(p => p.Runs)) change(run);
                updateDefault?.Invoke(copy);
            });
        }

        private void ApplySelectedRichStyle(Action<BoardTextRun> change, Action<BoardElement> updateDefault = null)
        {
            BoardElement element = FindElement(_selectedElementId);
            if (element == null || element.IsLocked || _isTeachingMode || _isPreviewMode) return;
            if (_canvasTextEditor == null)
            {
                ChangeWholeText(element, copy =>
                {
                    copy.RichText = copy.RichText ?? BoardRichText.FromPlainText(copy);
                    foreach (BoardTextRun run in copy.RichText.Paragraphs.SelectMany(p => p.Runs)) change(run);
                    updateDefault?.Invoke(copy);
                });
                return;
            }
            RichTextBox editor = _canvasTextEditor;
            int start = PlainOffset(editor.Document, editor.Selection.Start);
            int end = PlainOffset(editor.Document, editor.Selection.End);
            if (start == end)
            {
                BoardTextRun style = RichTextAdapter.ReadStyle(editor.CaretPosition.Parent, string.Empty);
                change(style);
                editor.BeginChange();
                try
                {
                    var inline = new Run(string.Empty, editor.CaretPosition);
                    ApplyRangeStyle(new TextRange(inline.ContentStart, inline.ContentEnd), style);
                    inline.SetValue(RichTextAdapter.EffectsProperty, style.Effects?.Clone());
                    if (style.Effects?.HasDecoration == true)
                        inline.TextEffects = new TextEffectCollection { new TextEffect(null, Brushes.Transparent, null, 0, int.MaxValue) };
                    editor.CaretPosition = inline.ContentStart;
                }
                finally { editor.EndChange(); }
                editor.Focus();
                return;
            }
            BoardRichText rich = RichTextAdapter.Read(editor.Document);
            int offset = 0;
            foreach (BoardTextParagraph paragraph in rich.Paragraphs)
            {
                var runs = new List<BoardTextRun>();
                foreach (BoardTextRun run in paragraph.Runs)
                {
                    int first = Math.Max(0, Math.Min(run.Text.Length, start - offset));
                    int last = Math.Max(0, Math.Min(run.Text.Length, end - offset));
                    if (last <= first) runs.Add(run);
                    else
                    {
                        if (first > 0) { BoardTextRun prefix = run.Clone(); prefix.Text = run.Text.Substring(0, first); runs.Add(prefix); }
                        BoardTextRun selected = run.Clone();
                        selected.Text = run.Text.Substring(first, last - first);
                        change(selected);
                        runs.Add(selected);
                        if (last < run.Text.Length) { BoardTextRun suffix = run.Clone(); suffix.Text = run.Text.Substring(last); runs.Add(suffix); }
                    }
                    offset += run.Text.Length;
                }
                paragraph.Runs = runs;
                offset++;
            }
            ReplaceEditorContent(editor, rich);
            CanvasRichText_Changed(editor, null);
            editor.Focus();
            SyncTextFormatControls();
        }

        private static void ModifySelectionStyle(RichTextBox editor, Action<BoardTextRun> change)
        {
            var ranges = new List<TextRange>();
            TextPointer end = editor.Selection.End;
            TextPointer cursor = editor.Selection.Start;
            if (editor.Selection.IsEmpty) ranges.Add(editor.Selection);
            while (cursor.CompareTo(end) < 0)
            {
                TextPointer next = cursor.GetNextContextPosition(LogicalDirection.Forward);
                if (next == null) break;
                if (next.CompareTo(end) > 0) next = end;
                if (cursor.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
                    ranges.Add(new TextRange(cursor, next));
                cursor = next;
            }
            editor.BeginChange();
            try
            {
                foreach (TextRange range in ranges)
                {
                    BoardTextRun style = RichTextAdapter.ReadStyle(range.Start.Parent, string.Empty);
                    change(style);
                    ApplyRangeStyle(range, style);
                }
                foreach (Paragraph paragraph in RichTextAdapter.Paragraphs(editor.Document))
                    RichTextAdapter.UpdateLineHeight(paragraph);
            }
            finally { editor.EndChange(); }
        }

        private static void ApplyRangeStyle(TextRange range, BoardTextRun style)
        {
            range.ApplyPropertyValue(TextElement.FontFamilyProperty, new FontFamily(style.FontFamily));
            range.ApplyPropertyValue(TextElement.FontSizeProperty, style.FontSize * (style.Script == BoardTextScript.Normal ? 1 : 0.65));
            range.ApplyPropertyValue(TextElement.FontWeightProperty, style.Bold ? FontWeights.Bold : FontWeights.Normal);
            range.ApplyPropertyValue(TextElement.FontStyleProperty, style.Italic ? FontStyles.Italic : FontStyles.Normal);
            range.ApplyPropertyValue(TextElement.ForegroundProperty, RichTextAdapter.RenderingBrush(style, style.Effects, null));
            range.ApplyPropertyValue(Inline.TextDecorationsProperty, RichTextAdapter.Decorations(style.Underline, style.Strikethrough));
            range.ApplyPropertyValue(Inline.BaselineAlignmentProperty, style.Script == BoardTextScript.Superscript ? BaselineAlignment.Superscript :
                style.Script == BoardTextScript.Subscript ? BaselineAlignment.Subscript : BaselineAlignment.Baseline);
        }

        private void ChangeWholeText(BoardElement element, Action<BoardElement> change)
        {
            if (element.IsLocked || _isTeachingMode || _isPreviewMode) return;
            CommitSelectedTextEdit();
            BoardElement old = CloneElement(element, element.Id);
            BoardElement next = CloneElement(element, element.Id);
            change(next);
            if (next.RichText != null) { next.RichText.Validate(); next.Content = next.RichText.PlainText; }
            GrowTextToFit(next);
            ApplyTextState(element, next);
            string error = DocumentCapacity.GetPageError(ActivePage);
            ApplyTextState(element, old);
            if (error != null) { CapacityRejected(error); return; }
            _history.Execute(new UndoableCommand("更改文字格式",
                () => ApplyTextState(element, next), () => ApplyTextState(element, old)));
        }

        private void ApplyTextState(BoardElement element, BoardElement state)
        {
            element.Content = state.Content;
            element.RichText = state.RichText?.Clone();
            element.FontFamily = state.FontFamily;
            element.FontSize = state.FontSize;
            element.TextColor = state.TextColor;
            element.IsBold = state.IsBold;
            element.IsItalic = state.IsItalic;
            element.TextVerticalAlignment = state.TextVerticalAlignment;
            element.TextDirection = state.TextDirection;
            element.TextEffects = state.TextEffects?.Clone();
            element.Width = state.Width;
            element.Height = state.Height;
            if (_textEditElementId == element.Id)
            {
                _textEditOriginal = element.Content;
                _textEditRichOriginal = element.RichText?.Clone();
                _textEditOriginalWidth = element.Width;
                _textEditOriginalHeight = element.Height;
            }
        }

        private void CanvasRichText_SelectionChanged(object sender, RoutedEventArgs e)
        {
            if (_updatingRichText || _canvasTextEditor == null) return;
            _lastTextSelectionStart = PlainOffset(_canvasTextEditor.Document, _canvasTextEditor.Selection.Start);
            _lastTextSelectionEnd = PlainOffset(_canvasTextEditor.Document, _canvasTextEditor.Selection.End);
            SyncTextFormatControls();
        }

        private void UndoCanvasText() { RestoreTextEdit(_textUndo, _textRedo); }
        private void RedoCanvasText() { RestoreTextEdit(_textRedo, _textUndo); }

        private static void PushTextSnapshot(Stack<TextEditSnapshot> stack, TextEditSnapshot snapshot)
        {
            stack.Push(snapshot);
            long bytes = 0;
            var retained = stack.Take(100).TakeWhile(item =>
            {
                bytes += item.Text.Paragraphs.Sum(p => 128L + p.Runs.Sum(r =>
                    1024L + r.Text.Length * 2L + r.FontFamily.Length * 2L));
                return bytes <= 16 * 1024 * 1024 || ReferenceEquals(item, snapshot);
            }).ToArray();
            if (retained.Length == stack.Count) return;
            stack.Clear();
            foreach (TextEditSnapshot item in System.Linq.Enumerable.Reverse(retained)) stack.Push(item);
        }

        private void UpdateTextUndoButtons()
        {
            UndoButton.IsEnabled = _canvasTextEditor == null ? _history.CanUndo : _textUndo.Count > 0;
            RedoButton.IsEnabled = _canvasTextEditor == null ? _history.CanRedo : _textRedo.Count > 0;
            CommandManager.InvalidateRequerySuggested();
        }

        private void RestoreTextEdit(Stack<TextEditSnapshot> source, Stack<TextEditSnapshot> destination)
        {
            if (_canvasTextEditor == null || source.Count == 0) return;
            BoardElement element = FindElement(_selectedElementId);
            var editor = _canvasTextEditor;
            PushTextSnapshot(destination, new TextEditSnapshot { Text = RichTextAdapter.Read(editor.Document),
                Start = PlainOffset(editor.Document, editor.Selection.Start), End = PlainOffset(editor.Document, editor.Selection.End),
                Width = element.Width, Height = element.Height });
            TextEditSnapshot snapshot = source.Pop();
            _updatingRichText = true;
            try
            {
                element.RichText = snapshot.Text.Clone();
                element.Content = element.RichText.PlainText;
                element.Width = snapshot.Width;
                element.Height = snapshot.Height;
                editor.Document = RichTextAdapter.CreateDocument(element);
                editor.Selection.Select(PositionAt(editor.Document, snapshot.Start), PositionAt(editor.Document, snapshot.End));
                _lastTextSelectionStart = snapshot.Start;
                _lastTextSelectionEnd = snapshot.End;
                RefreshTextViews(element);
                RichTextAdapter.AlignView(editor, element);
                _isDirty = true;
                _editRevision++;
                UpdateHeader();
            }
            finally { _updatingRichText = false; }
            editor.Focus();
            UpdateTextUndoButtons();
            SyncTextFormatControls();
        }

        private void SyncTextFormatControls()
        {
            BoardElement element = FindElement(_selectedElementId);
            if (element?.Type != BoardElementType.Text || _synchronizingProperties) return;
            _synchronizingProperties = true;
            try
            {
                if (_canvasTextEditor == null)
                {
                    List<BoardTextRun> runs = (element.RichText ?? BoardRichText.FromPlainText(element)).Paragraphs.SelectMany(p => p.Runs).ToList();
                    BoardTextRun first = runs[0];
                    ElementFontFamilyCombo.SelectedItem = runs.All(r => r.FontFamily == first.FontFamily) ? first.FontFamily : null;
                    ElementFontSizeCombo.Text = runs.All(r => r.FontSize == first.FontSize) ? first.FontSize.ToString("0.##") : string.Empty;
                    ElementBoldCheckBox.IsChecked = runs.All(r => r.Bold == first.Bold) ? first.Bold : (bool?)null;
                    ElementItalicCheckBox.IsChecked = runs.All(r => r.Italic == first.Italic) ? first.Italic : (bool?)null;
                    ElementUnderlineCheckBox.IsChecked = runs.All(r => r.Underline == first.Underline) ? first.Underline : (bool?)null;
                    ElementStrikeCheckBox.IsChecked = runs.All(r => r.Strikethrough == first.Strikethrough) ? first.Strikethrough : (bool?)null;
                    string firstColor = first.Effects?.FillColor ?? first.Color;
                    ElementTextColorCombo.SelectedItem = runs.All(r => (r.Effects?.FillColor ?? r.Color) == firstColor) ?
                        ElementTextColorCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == firstColor) : null;
                    BoardTextMarker marker = element.RichText?.Paragraphs[0].Marker ?? BoardTextMarker.None;
                    TextMarkerCombo.SelectedItem = TextMarkerCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == marker.ToString());
                    return;
                }
                TextSelection selection = _canvasTextEditor.Selection;
                SyncTextEffectControls(FindElement(_selectedElementId));
                object family = selection.GetPropertyValue(TextElement.FontFamilyProperty);
                ElementFontFamilyCombo.SelectedItem = family is FontFamily font ? font.Source : null;
                object bold = selection.GetPropertyValue(TextElement.FontWeightProperty);
                object italic = selection.GetPropertyValue(TextElement.FontStyleProperty);
                ElementBoldCheckBox.IsChecked = bold == DependencyProperty.UnsetValue ? (bool?)null : (FontWeight)bold >= FontWeights.SemiBold;
                ElementItalicCheckBox.IsChecked = italic == DependencyProperty.UnsetValue ? (bool?)null : (FontStyle)italic != FontStyles.Normal;
                object decorations = selection.GetPropertyValue(Inline.TextDecorationsProperty);
                var lines = decorations as TextDecorationCollection;
                ElementUnderlineCheckBox.IsChecked = decorations == DependencyProperty.UnsetValue ? (bool?)null : lines?.Any(d => d.Location == TextDecorationLocation.Underline) == true;
                ElementStrikeCheckBox.IsChecked = decorations == DependencyProperty.UnsetValue ? (bool?)null : lines?.Any(d => d.Location == TextDecorationLocation.Strikethrough) == true;
                object size = selection.GetPropertyValue(TextElement.FontSizeProperty);
                object baseline = selection.GetPropertyValue(Inline.BaselineAlignmentProperty);
                bool script = baseline is BaselineAlignment align && (align == BaselineAlignment.Superscript || align == BaselineAlignment.Subscript);
                ElementFontSizeCombo.Text = size is double value ? (value / (script ? 0.65 : 1)).ToString("0.##") : string.Empty;
                List<BoardTextRun> selectedRuns = CurrentTextRuns(element);
                string hex = selectedRuns.Select(run => run.Effects?.FillColor ?? run.Color).Distinct().Count() == 1
                    ? selectedRuns[0].Effects?.FillColor ?? selectedRuns[0].Color : null;
                ElementTextColorCombo.SelectedItem = ElementTextColorCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == hex);
                Paragraph paragraph = selection.Start.Paragraph;
                if (paragraph != null)
                {
                    string spacing = ((double)paragraph.GetValue(RichTextAdapter.LineSpacingProperty)).ToString("0.##", CultureInfo.InvariantCulture);
                    TextLineSpacingCombo.SelectedItem = TextLineSpacingCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == spacing);
                    var list = (paragraph.Parent as ListItem)?.Parent as System.Windows.Documents.List;
                    var marker = list == null ? BoardTextMarker.None : (BoardTextMarker)list.GetValue(RichTextAdapter.MarkerProperty);
                    TextMarkerCombo.SelectedItem = TextMarkerCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == marker.ToString());
                }
            }
            finally { _synchronizingProperties = false; }
        }

        private List<BoardTextRun> CurrentTextRuns(BoardElement element)
        {
            BoardRichText rich = element.RichText ?? BoardRichText.FromPlainText(element);
            if (_canvasTextEditor == null) return rich.Paragraphs.SelectMany(p => p.Runs).ToList();
            if (_canvasTextEditor.Selection.IsEmpty)
                return new List<BoardTextRun> { RichTextAdapter.ReadStyle(_canvasTextEditor.CaretPosition.Parent, string.Empty) };
            return RichTextClipboard.Slice(rich, PlainOffset(_canvasTextEditor.Document, _canvasTextEditor.Selection.Start),
                PlainOffset(_canvasTextEditor.Document, _canvasTextEditor.Selection.End)).Paragraphs.SelectMany(p => p.Runs).ToList();
        }

        private void TextDecoration_Changed(object sender, RoutedEventArgs e)
        {
            if (_synchronizingProperties) return;
            if (ReferenceEquals(sender, ElementUnderlineCheckBox)) ApplyTextStyle(s => s.Underline = ElementUnderlineCheckBox.IsChecked == true);
            else ApplyTextStyle(s => s.Strikethrough = ElementStrikeCheckBox.IsChecked == true);
        }

        private void TextScript_Click(object sender, RoutedEventArgs e)
        {
            var script = (BoardTextScript)Enum.Parse(typeof(BoardTextScript), (string)((Button)sender).Tag);
            ApplyTextStyle(s => s.Script = s.Script == script ? BoardTextScript.Normal : script);
        }

        private void ResetTextFormat_Click(object sender, RoutedEventArgs e)
        {
            ApplySelectedRichStyle(s =>
            {
                s.FontFamily = BoardElement.DefaultFontFamily; s.FontSize = 28; s.Color = "#FF202733";
                s.Bold = false; s.Italic = false; s.Underline = false; s.Strikethrough = false; s.Script = BoardTextScript.Normal;
                s.Effects = new BoardTextEffects();
            });
        }

        private void CopyTextFormat_Click(object sender, RoutedEventArgs e)
        {
            if (_formatPainterActive) { CancelFormatPainter(); return; }
            BoardElement element = FindElement(_selectedElementId);
            if (element == null) return;
            _copiedTextStyle = _canvasTextEditor != null ? RichTextAdapter.ReadStyle(_canvasTextEditor.Selection.Start.Parent, string.Empty) :
                (element.RichText ?? BoardRichText.FromPlainText(element)).Paragraphs[0].Runs[0].Clone();
            PasteTextFormatButton.IsEnabled = true;
            _formatPainterActive = true;
            FormatPainterButton.Content = "取消格式刷";
            BoardCanvas.Cursor = Cursors.Pen;
        }

        private void CancelFormatPainter()
        {
            _formatPainterActive = false;
            FormatPainterButton.Content = "格式刷";
            BoardCanvas.Cursor = _activeTool == BoardTool.Select ? Cursors.Arrow : Cursors.Cross;
        }

        private void CanvasTextEditor_FormatPainter(object sender, MouseButtonEventArgs e)
        {
            if (!_formatPainterActive || _canvasTextEditor.Selection.IsEmpty) return;
            PasteTextFormat_Click(sender, e);
            e.Handled = true;
        }

        private void PasteTextFormat_Click(object sender, RoutedEventArgs e)
        {
            if (_copiedTextStyle == null) return;
            CancelFormatPainter();
            ApplySelectedRichStyle(s =>
            {
                s.FontFamily = _copiedTextStyle.FontFamily; s.FontSize = _copiedTextStyle.FontSize; s.Color = _copiedTextStyle.Color;
                s.Bold = _copiedTextStyle.Bold; s.Italic = _copiedTextStyle.Italic; s.Underline = _copiedTextStyle.Underline;
                s.Strikethrough = _copiedTextStyle.Strikethrough; s.Script = _copiedTextStyle.Script;
                s.Effects = _copiedTextStyle.Effects?.Clone();
            });
        }

        private void CanvasRichText_Copying(object sender, DataObjectCopyingEventArgs e)
        {
            if (_canvasTextEditor == null || _canvasTextEditor.Selection.IsEmpty) return;
            var editor = _canvasTextEditor;
            BoardRichText selected = RichTextClipboard.Slice(RichTextAdapter.Read(editor.Document),
                PlainOffset(editor.Document, editor.Selection.Start), PlainOffset(editor.Document, editor.Selection.End));
            string json = RichTextClipboard.Serialize(selected);
            if (json != null) e.DataObject.SetData(RichTextClipboard.Format, json);
            string html = HtmlRichTextClipboard.Serialize(selected);
            if (html != null) e.DataObject.SetData(DataFormats.Html, html);
            string rtf = RtfRichTextClipboard.Serialize(selected);
            if (rtf != null) e.DataObject.SetData(DataFormats.Rtf, rtf);
            string xmlText = XmlRichTextClipboard.Serialize(selected);
            if (xmlText != null) e.DataObject.SetData(XmlRichTextClipboard.Format, xmlText);
        }

        private void InsertRichText(BoardRichText inserted)
        {
            var editor = _canvasTextEditor;
            BoardRichText source = RichTextAdapter.Read(editor.Document);
            int start = Math.Min(source.PlainText.Length, PlainOffset(editor.Document, editor.Selection.Start));
            int end = Math.Min(source.PlainText.Length, PlainOffset(editor.Document, editor.Selection.End));
            BoardRichText result = RichTextClipboard.Replace(source, start, end, inserted);
            ReplaceEditorContent(editor, result);
            TextPointer caret = PositionAt(editor.Document, start + inserted.PlainText.Length);
            editor.Selection.Select(caret, caret);
        }

        private void InsertTextParagraph()
        {
            if (_canvasTextEditor == null) return;
            var editor = _canvasTextEditor;
            BoardRichText rich = RichTextAdapter.Read(editor.Document);
            int offset = PlainOffset(editor.Document, editor.Selection.Start);
            BoardTextParagraph paragraph = rich.Paragraphs.Last();
            foreach (BoardTextParagraph candidate in rich.Paragraphs)
            {
                int length = candidate.Runs.Sum(run => run.Text.Length);
                if (offset <= length) { paragraph = candidate; break; }
                offset -= length + 1;
            }
            if (editor.Selection.IsEmpty && paragraph.Marker != BoardTextMarker.None && paragraph.Runs.All(run => run.Text.Length == 0))
            {
                ChangeParagraphs(value => value.Marker = BoardTextMarker.None);
                return;
            }
            BoardTextRun style = RichTextAdapter.ReadStyle(editor.Selection.Start.GetInsertionPosition(LogicalDirection.Forward).Parent, string.Empty);
            BoardTextParagraph next = paragraph.Clone();
            next.Runs = new List<BoardTextRun> { style };
            InsertRichText(new BoardRichText { Paragraphs = new List<BoardTextParagraph> { next, next.Clone() } });
        }

        private void CanvasRichText_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            e.CancelCommand();
            if (_canvasTextEditor == null) return;
            IDataObject source = e.SourceDataObject;
            BoardRichText copied = RichTextClipboard.Deserialize(source.GetData(RichTextClipboard.Format) as string);
            if (copied != null) { InsertRichText(copied); return; }
            BoardRichText xmlText = XmlRichTextClipboard.Parse(source.GetData(XmlRichTextClipboard.Format) as string);
            if (xmlText != null) { InsertRichText(xmlText); return; }

            using (MemoryStream input = RtfRichTextClipboard.CreateInputStream(source.GetData(DataFormats.Rtf)))
            {
                if (input != null)
                {
                    try
                    {
                        var imported = new FlowDocument();
                        new TextRange(imported.ContentStart, imported.ContentEnd).Load(input, DataFormats.Rtf);
                        BoardRichText rich = RichTextAdapter.Read(imported);
                        rich.Validate();
                        InsertRichText(rich);
                        return;
                    }
                    catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException || exception is IOException)
                    {
                    }
                }
            }

            string html = source.GetData(DataFormats.Html) as string;
            if (!string.IsNullOrEmpty(html))
            {
                try
                {
                    TextPointer insertion = _canvasTextEditor.Selection.Start.GetInsertionPosition(LogicalDirection.Forward);
                    BoardTextRun style = RichTextAdapter.ReadStyle(insertion.Parent, string.Empty);
                    BoardRichText rich = HtmlRichTextClipboard.Parse(html, style);
                    if (rich != null) { InsertRichText(rich); return; }
                }
                catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
                {
                }
            }

            string plain = source.GetData(DataFormats.UnicodeText) as string;
            if (plain != null && plain.Length <= 1024 * 1024) _canvasTextEditor.Selection.Text = plain;
        }

        private void CustomTextColor_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true })
            {
                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                string color = "#FF" + dialog.Color.R.ToString("X2") + dialog.Color.G.ToString("X2") + dialog.Color.B.ToString("X2");
                ApplySelectedTextColor(color);
            }
        }

        private void ApplySelectedTextColor(string color)
        {
            ApplySelectedRichStyle(run =>
            {
                run.Color = color;
                if (run.Effects?.FillColor != null) run.Effects.FillColor = color;
            }, element => element.TextColor = color);
        }

        private void TextFontSize_LostFocus(object sender, KeyboardFocusChangedEventArgs e) { ApplyTypedFontSize(); }

        private void TextFontSizeStep_Click(object sender, RoutedEventArgs e)
        {
            double amount = double.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture);
            BoardElement selected = FindElement(_selectedElementId);
            if (selected?.Type == BoardElementType.Table)
            {
                ApplyFontSize(Math.Max(1, Math.Min(1000, selected.FontSize + amount)));
                return;
            }
            ApplyTextStyle(style => style.FontSize = Math.Max(1, Math.Min(1000, style.FontSize + amount)),
                element => element.FontSize = Math.Max(1, Math.Min(1000, element.FontSize + amount)));
        }

        private void TextFontSize_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { ApplyTypedFontSize(); e.Handled = true; }
        }

        private void ApplyTypedFontSize()
        {
            if (_synchronizingProperties || !double.TryParse(ElementFontSizeCombo.Text, out double size) ||
                double.IsNaN(size) || size < 1 || size > 1000) return;
            ApplyFontSize(size);
        }

        private static void GrowTextToFit(BoardElement element)
        {
            if (element.Type != BoardElementType.Text) return;
            if (element.TextDirection == BoardTextDirection.Horizontal)
            {
                RichTextBox measure = RichTextAdapter.CreateView(element);
                measure.MaxHeight = double.PositiveInfinity;
                measure.Measure(new Size(Math.Max(1, element.Width), double.PositiveInfinity));
                element.Height = Math.Max(element.Height, Math.Ceiling(measure.DesiredSize.Height));
            }
            else
            {
                BoardRichText rich = element.RichText ?? BoardRichText.FromPlainText(element);
                element.Height = Math.Max(element.Height, rich.Paragraphs.SelectMany(p => p.Runs).Max(r => r.FontSize) * 1.2 + 12);
                var layout = new VerticalTextLayout(rich, element.Width, element.Height, element.TextDirection,
                    element.TextVerticalAlignment, 1, element.TextEffects, null);
                element.Width = Math.Max(element.Width, Math.Ceiling(layout.RequiredWidth));
            }
        }

        private void ChangeParagraphs(Action<BoardTextParagraph> change)
        {
            BoardElement element = FindElement(_selectedElementId);
            if (element == null || element.Type != BoardElementType.Text || element.IsLocked || _isTeachingMode || _isPreviewMode) return;
            if (_canvasTextEditor == null)
            {
                ChangeWholeText(element, copy =>
                {
                    copy.RichText = copy.RichText ?? BoardRichText.FromPlainText(copy);
                    foreach (var paragraph in copy.RichText.Paragraphs) change(paragraph);
                });
                return;
            }
            var editor = _canvasTextEditor;
            var paragraphs = RichTextAdapter.Paragraphs(editor.Document).ToList();
            BoardRichText rich = RichTextAdapter.Read(editor.Document);
            for (int i = 0; i < paragraphs.Count; i++)
            {
                Paragraph p = paragraphs[i];
                bool selected = editor.Selection.IsEmpty ? editor.CaretPosition.Paragraph == p :
                    p.ContentEnd.CompareTo(editor.Selection.Start) >= 0 && p.ContentStart.CompareTo(editor.Selection.End) < 0;
                if (selected) change(rich.Paragraphs[i]);
            }
            ReplaceEditorContent(editor, rich);
            CanvasRichText_Changed(editor, null);
            editor.Focus();
        }

        private static void ReplaceEditorContent(RichTextBox editor, BoardRichText rich)
        {
            int start = PlainOffset(editor.Document, editor.Selection.Start);
            int end = PlainOffset(editor.Document, editor.Selection.End);
            var model = BoardElement.CreateText(0, 0);
            model.RichText = rich;
            FlowDocument replacement = RichTextAdapter.CreateDocument(model);
            editor.BeginChange();
            try
            {
                editor.Document.Blocks.Clear();
                foreach (Block block in replacement.Blocks.ToArray())
                {
                    replacement.Blocks.Remove(block);
                    editor.Document.Blocks.Add(block);
                }
            }
            finally { editor.EndChange(); }
            editor.Selection.Select(PositionAt(editor.Document, start), PositionAt(editor.Document, end));
        }

        internal static int PlainOffset(FlowDocument document, TextPointer position)
        {
            int offset = 0;
            TextPointer cursor = document.ContentStart;
            while (cursor != null && cursor.CompareTo(position) < 0)
            {
                TextPointerContext context = cursor.GetPointerContext(LogicalDirection.Forward);
                if (context == TextPointerContext.Text)
                    offset += Math.Min(cursor.GetTextRunLength(LogicalDirection.Forward), cursor.GetOffsetToPosition(position));
                else if (context == TextPointerContext.ElementEnd && cursor.Parent is Paragraph ||
                    context == TextPointerContext.ElementStart && cursor.GetAdjacentElement(LogicalDirection.Forward) is LineBreak)
                    offset++;
                cursor = cursor.GetNextContextPosition(LogicalDirection.Forward);
            }
            return offset;
        }

        internal static TextPointer PositionAt(FlowDocument document, int offset)
        {
            TextPointer cursor = document.ContentStart;
            while (cursor != null)
            {
                if (cursor.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
                {
                    int length = cursor.GetTextRunLength(LogicalDirection.Forward);
                    if (offset <= length) return cursor.GetPositionAtOffset(offset,
                        offset == length ? LogicalDirection.Backward : LogicalDirection.Forward);
                    offset -= length;
                }
                else if (cursor.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementEnd && cursor.Parent is Paragraph)
                {
                    if (offset == 0) return cursor;
                    offset--;
                }
                else if (cursor.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementStart &&
                    cursor.GetAdjacentElement(LogicalDirection.Forward) is LineBreak)
                {
                    if (offset == 0) return cursor;
                    offset--;
                }
                TextPointer next = cursor.GetNextContextPosition(LogicalDirection.Forward);
                if (next == null) break;
                cursor = next;
            }
            return document.ContentEnd;
        }

        private void TextAlignment_Click(object sender, RoutedEventArgs e)
        {
            var alignment = (BoardTextAlignment)Enum.Parse(typeof(BoardTextAlignment), (string)((Button)sender).Tag);
            ChangeParagraphs(p => p.Alignment = alignment);
        }

        private void TextIndent_Click(object sender, RoutedEventArgs e)
        {
            string tag = (string)((Button)sender).Tag;
            if (tag == "FirstLine") ChangeParagraphs(p => p.FirstLineIndent = p.FirstLineIndent == 0 ? p.Runs[0].FontSize * 2 : 0);
            else
            {
                double amount = double.Parse(tag, CultureInfo.InvariantCulture);
                ChangeParagraphs(p => p.LeftIndent = Math.Max(0, Math.Min(2000, p.LeftIndent + amount)));
            }
        }

        private void TextVertical_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || TextVerticalCombo.SelectedIndex < 0) return;
            BoardElement element = FindElement(_selectedElementId);
            var alignment = (BoardTextVerticalAlignment)TextVerticalCombo.SelectedIndex;
            if (element == null || element.IsLocked || element.TextVerticalAlignment == alignment) return;
            EndCanvasTextEdit();
            ChangeWholeText(element, copy => copy.TextVerticalAlignment = alignment);
        }

        private void TextMarker_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || !(TextMarkerCombo.SelectedItem is ComboBoxItem item)) return;
            var marker = (BoardTextMarker)Enum.Parse(typeof(BoardTextMarker), (string)item.Tag);
            ChangeParagraphs(p => p.Marker = marker);
        }

        private void TextLineSpacing_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || !(TextLineSpacingCombo.SelectedItem is ComboBoxItem item)) return;
            double spacing = double.Parse((string)item.Tag, CultureInfo.InvariantCulture);
            ChangeParagraphs(p => p.LineSpacing = spacing);
        }
    }
}
