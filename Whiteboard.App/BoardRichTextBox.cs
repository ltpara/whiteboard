using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class BoardRichTextBox : RichTextBox
    {
        public BoardRichTextBox(FlowDocument document) : base(document) { }

        public BoardElement Model { get; set; }
        public BoardTextEffects EffectLayer { get; set; }
        private VerticalTextLayout _verticalLayout;
        private int _selectionAnchor;
        private bool _selecting;
        private bool _extendingSelection;
        private bool _movingCaret;

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            if (Model?.TextDirection != BoardTextDirection.Horizontal && GetTemplateChild("PART_ContentHost") is UIElement host)
                host.Opacity = 0;
        }

        protected override void OnSelectionChanged(RoutedEventArgs e)
        {
            base.OnSelectionChanged(e);
            if (!_movingCaret) _extendingSelection = false;
            InvalidateVisual();
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (Model?.TextDirection == BoardTextDirection.Horizontal || _verticalLayout == null)
            { base.OnPreviewMouseLeftButtonDown(e); return; }
            Focus();
            _selectionAnchor = _verticalLayout.HitTest(e.GetPosition(this));
            if (e.ClickCount == 2)
            {
                string plain = RichTextAdapter.Read(Document).PlainText;
                int[] boundaries = StringInfo.ParseCombiningCharacters(plain);
                int index = Array.FindLastIndex(boundaries, offset => offset <= _selectionAnchor);
                int start = index < 0 ? 0 : boundaries[index];
                int end = index + 1 < boundaries.Length ? boundaries[index + 1] : plain.Length;
                if (start < plain.Length && IsLatinWordCharacter(plain[start]))
                {
                    while (start > 0 && IsLatinWordCharacter(plain[start - 1])) start--;
                    while (end < plain.Length && IsLatinWordCharacter(plain[end])) end++;
                }
                Selection.Select(MainWindow.PositionAt(Document, start), MainWindow.PositionAt(Document, end));
                e.Handled = true;
                return;
            }
            TextPointer position = MainWindow.PositionAt(Document, _selectionAnchor);
            Selection.Select(position, position);
            _selecting = true;
            CaptureMouse();
            e.Handled = true;
        }

        private static bool IsLatinWordCharacter(char value) => value < 0x2e80 && (char.IsLetterOrDigit(value) || value == '_');

        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            if (!_selecting) { base.OnPreviewMouseMove(e); return; }
            int end = _verticalLayout.HitTest(e.GetPosition(this));
            Selection.Select(MainWindow.PositionAt(Document, _selectionAnchor), MainWindow.PositionAt(Document, end));
            e.Handled = true;
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!_selecting) { base.OnPreviewMouseLeftButtonUp(e); return; }
            _selecting = false;
            ReleaseMouseCapture();
            e.Handled = true;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (Model != null && Model.TextDirection != BoardTextDirection.Horizontal &&
                (e.Key == Key.Up || e.Key == Key.Down || e.Key == Key.Left || e.Key == Key.Right) &&
                (Keyboard.Modifiers & ModifierKeys.Control) == 0)
            {
                MoveVerticalCaret(e.Key, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyDown(e);
        }

        internal void MoveVerticalCaret(Key key, bool extend)
        {
            if (extend && !_extendingSelection)
            {
                TextPointer anchor = CaretPosition.CompareTo(Selection.Start) == 0 ? Selection.End : Selection.Start;
                _selectionAnchor = MainWindow.PlainOffset(Document, anchor);
            }
            TextPointer next;
            if (key == Key.Left || key == Key.Right)
            {
                int offset = MainWindow.PlainOffset(Document, CaretPosition);
                next = MainWindow.PositionAt(Document, _verticalLayout?.MoveAcrossColumns(offset, key == Key.Left ? -1 : 1) ?? offset);
            }
            else next = CaretPosition.GetNextInsertionPosition(key == Key.Down ? LogicalDirection.Forward : LogicalDirection.Backward);
            if (next == null) return;
            _movingCaret = true;
            try
            {
                Selection.Select(extend ? MainWindow.PositionAt(Document, _selectionAnchor) : next, next);
                _extendingSelection = extend;
            }
            finally { _movingCaret = false; }
        }

        protected override void OnTextChanged(TextChangedEventArgs e)
        {
            base.OnTextChanged(e);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            if (Model != null && Model.TextDirection != BoardTextDirection.Horizontal)
            {
                _verticalLayout = new VerticalTextLayout(RichTextAdapter.Read(Document), ActualWidth, ActualHeight,
                    Model.TextDirection, Model.TextVerticalAlignment, VisualTreeHelper.GetDpi(this).PixelsPerDip,
                    Model.TextEffects, EffectLayer);
                drawing.PushClip(new RectangleGeometry(new Rect(RenderSize)));
                _verticalLayout.Draw(drawing, IsReadOnly ? 0 : MainWindow.PlainOffset(Document, Selection.Start),
                    IsReadOnly ? 0 : MainWindow.PlainOffset(Document, Selection.End), !IsReadOnly && IsKeyboardFocusWithin,
                    new SolidColorBrush(Color.FromArgb(100, 40, 120, 208)));
                drawing.Pop();
                return;
            }
            foreach (Paragraph paragraph in RichTextAdapter.Paragraphs(Document))
            {
                var item = paragraph.Parent as ListItem;
                var list = item?.Parent as System.Windows.Documents.List;
                if (list == null || list.MarkerStyle != TextMarkerStyle.None) continue;
                var marker = (BoardTextMarker)list.GetValue(RichTextAdapter.MarkerProperty);
                if (EffectLayer != null) continue;
                int number = 1;
                for (ListItem previous = item.PreviousListItem; previous != null; previous = previous.PreviousListItem) number++;
                string label = MarkerLabel(marker, number);
                if (label.Length == 0) continue;
                Rect rect = paragraph.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                if (rect.IsEmpty) continue;
                BoardTextRun style = RichTextAdapter.ReadStyle(paragraph.Inlines.FirstInline ?? (DependencyObject)paragraph, string.Empty);
                var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily(style.FontFamily), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                    style.FontSize, RichTextAdapter.Brush(style.Color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
                drawing.DrawText(text, new Point(rect.X - text.Width - 6, rect.Y));
            }
        }

        internal static string MarkerLabel(BoardTextMarker marker, int number)
        {
            switch (marker)
            {
                case BoardTextMarker.Triangle: return "▶";
                case BoardTextMarker.Check: return "✓";
                case BoardTextMarker.Star: return "★";
                case BoardTextMarker.Parenthesis: return "(" + number.ToString(CultureInfo.InvariantCulture) + ")";
                case BoardTextMarker.Circle:
                    return number <= 20 ? char.ConvertFromUtf32(0x2460 + number - 1) :
                        number <= 35 ? char.ConvertFromUtf32(0x3251 + number - 21) :
                        number <= 50 ? char.ConvertFromUtf32(0x32B1 + number - 36) : "(" + number.ToString(CultureInfo.InvariantCulture) + ")";
                default: return string.Empty;
            }
        }
    }
}
