using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class BoardRichTextBox : RichTextBox
    {
        public BoardRichTextBox(FlowDocument document) : base(document)
        {
            InputMethod.SetIsInputMethodEnabled(this, true);
            AddHandler(TextCompositionManager.PreviewTextInputStartEvent,
                new TextCompositionEventHandler(TextComposition_Started), true);
            AddHandler(TextCompositionManager.PreviewTextInputUpdateEvent,
                new TextCompositionEventHandler(TextComposition_Updated), true);
            AddHandler(TextCompositionManager.PreviewTextInputEvent,
                new TextCompositionEventHandler(TextComposition_Completed), true);
        }

        public BoardElement Model { get; set; }
        public BoardTextEffects EffectLayer { get; set; }
        private VerticalTextLayout _verticalLayout;
        private int _selectionAnchor;
        private bool _selecting;
        private bool _extendingSelection;
        private bool _movingCaret;
        private bool _imeCompositionActive;
        private bool _imeCancellationEscapePending;
        private bool _imeUpdateQueued;
        private bool _hasImeCandidatePoint;
        private bool _hasSavedImeWindowForms;
        private int _lastImeCandidateX;
        private int _lastImeCandidateY;
        private IntPtr _imeWindowHandle;
        private CompositionForm _savedCompositionForm;
        private CandidateForm _savedCandidateForm;

        public bool IsImeCompositionActive => _imeCompositionActive;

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
            QueueImeCandidateUpdate();
        }

        private void TextComposition_Started(object sender, TextCompositionEventArgs e)
        {
            _imeCancellationEscapePending = false;
            _imeCompositionActive = true;
            SaveImeWindowForms();
            QueueImeCandidateUpdate();
        }

        private void TextComposition_Updated(object sender, TextCompositionEventArgs e)
        {
            _imeCompositionActive = true;
            QueueImeCandidateUpdate();
        }

        private void TextComposition_Completed(object sender, TextCompositionEventArgs e)
        {
            _imeCancellationEscapePending = _imeCompositionActive && string.IsNullOrEmpty(e.Text);
            _imeCompositionActive = false;
            RestoreImeWindowForms();
        }

        internal bool ConsumeImeCancellationEscape()
        {
            bool pending = _imeCancellationEscapePending;
            _imeCancellationEscapePending = false;
            return pending;
        }

        private void QueueImeCandidateUpdate()
        {
            if (_imeUpdateQueued || Model?.TextDirection == BoardTextDirection.Horizontal) return;
            _imeUpdateQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                _imeUpdateQueued = false;
                if (_imeCompositionActive) UpdateImeCandidateWindow();
                else RestoreImeWindowForms();
            }));
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            _imeCompositionActive = false;
            _imeCancellationEscapePending = false;
            RestoreImeWindowForms();
        }

        private void SaveImeWindowForms()
        {
            if (_hasSavedImeWindowForms || PresentationSource.FromVisual(this) is not HwndSource source || source.Handle == IntPtr.Zero) return;
            IntPtr context = ImmGetContext(source.Handle);
            if (context == IntPtr.Zero) return;
            try
            {
                var candidate = new CandidateForm { Index = 0 };
                if (!ImmGetCompositionWindow(context, out CompositionForm composition) ||
                    !ImmGetCandidateWindow(context, 0, ref candidate)) return;
                _savedCompositionForm = composition;
                _savedCandidateForm = candidate;
                _imeWindowHandle = source.Handle;
                _hasSavedImeWindowForms = true;
            }
            finally { ImmReleaseContext(source.Handle, context); }
        }

        private void RestoreImeWindowForms()
        {
            if (!_hasSavedImeWindowForms || _imeWindowHandle == IntPtr.Zero) return;
            IntPtr windowHandle = _imeWindowHandle;
            IntPtr context = ImmGetContext(windowHandle);
            if (context == IntPtr.Zero) return;
            try
            {
                ImmSetCompositionWindow(context, ref _savedCompositionForm);
                ImmSetCandidateWindow(context, ref _savedCandidateForm);
                _hasSavedImeWindowForms = false;
                _imeWindowHandle = IntPtr.Zero;
                _hasImeCandidatePoint = false;
            }
            finally { ImmReleaseContext(windowHandle, context); }
        }

        internal void UpdateImeCandidateWindow()
        {
            if (!IsKeyboardFocusWithin || Model?.TextDirection == BoardTextDirection.Horizontal || _verticalLayout == null ||
                PresentationSource.FromVisual(this) is not HwndSource source || source.Handle == IntPtr.Zero) return;

            IntPtr context = ImmGetContext(source.Handle);
            if (context == IntPtr.Zero) return;
            try
            {
                int offset = MainWindow.PlainOffset(Document, Selection.Start);
                Rect caret = _verticalLayout.CaretBounds(offset);
                Point screenPoint = PointToScreen(new Point(caret.Left, caret.Bottom));
                var point = new NativePoint
                {
                    X = (int)Math.Round(screenPoint.X),
                    Y = (int)Math.Round(screenPoint.Y)
                };
                if (!ScreenToClient(source.Handle, ref point) ||
                    _hasImeCandidatePoint && point.X == _lastImeCandidateX && point.Y == _lastImeCandidateY) return;

                _lastImeCandidateX = point.X;
                _lastImeCandidateY = point.Y;
                _hasImeCandidatePoint = true;
                var composition = new CompositionForm { Style = 0x0002, CurrentPosition = point };
                var candidate = new CandidateForm { Index = 0, Style = 0x0040, CurrentPosition = point };
                ImmSetCompositionWindow(context, ref composition);
                ImmSetCandidateWindow(context, ref candidate);
            }
            finally { ImmReleaseContext(source.Handle, context); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left; public int Top; public int Right; public int Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct CompositionForm { public int Style; public NativePoint CurrentPosition; public NativeRect Area; }
        [StructLayout(LayoutKind.Sequential)]
        private struct CandidateForm { public int Index; public int Style; public NativePoint CurrentPosition; public NativeRect Area; }

        [DllImport("imm32.dll")]
        private static extern IntPtr ImmGetContext(IntPtr window);
        [DllImport("imm32.dll")]
        private static extern bool ImmReleaseContext(IntPtr window, IntPtr context);
        [DllImport("imm32.dll")]
        private static extern bool ImmGetCompositionWindow(IntPtr context, out CompositionForm form);
        [DllImport("imm32.dll")]
        private static extern bool ImmGetCandidateWindow(IntPtr context, uint index, ref CandidateForm form);
        [DllImport("imm32.dll")]
        private static extern bool ImmSetCompositionWindow(IntPtr context, ref CompositionForm form);
        [DllImport("imm32.dll")]
        private static extern bool ImmSetCandidateWindow(IntPtr context, ref CandidateForm form);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ScreenToClient(IntPtr window, ref NativePoint point);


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

        protected override void OnPreviewStylusDown(StylusDownEventArgs e)
        {
            if (Model?.TextDirection == BoardTextDirection.Horizontal || _verticalLayout == null)
            { base.OnPreviewStylusDown(e); return; }
            Focus();
            _selectionAnchor = _verticalLayout.HitTest(e.GetPosition(this));
            TextPointer position = MainWindow.PositionAt(Document, _selectionAnchor);
            Selection.Select(position, position);
            _selecting = true;
            CaptureStylus();
            e.Handled = true;
        }

        protected override void OnPreviewStylusMove(StylusEventArgs e)
        {
            if (!_selecting || Model?.TextDirection == BoardTextDirection.Horizontal)
            { base.OnPreviewStylusMove(e); return; }
            int end = _verticalLayout.HitTest(e.GetPosition(this));
            Selection.Select(MainWindow.PositionAt(Document, _selectionAnchor), MainWindow.PositionAt(Document, end));
            e.Handled = true;
        }

        protected override void OnPreviewStylusUp(StylusEventArgs e)
        {
            if (!_selecting || Model?.TextDirection == BoardTextDirection.Horizontal)
            { base.OnPreviewStylusUp(e); return; }
            _selecting = false;
            if (IsStylusCaptured) ReleaseStylusCapture();
            e.Handled = true;
        }

        protected override void OnLostStylusCapture(StylusEventArgs e)
        {
            base.OnLostStylusCapture(e);
            _selecting = false;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (Model != null && Model.TextDirection != BoardTextDirection.Horizontal &&
                (e.Key == Key.Up || e.Key == Key.Down || e.Key == Key.Left || e.Key == Key.Right) &&
                (Keyboard.Modifiers & ModifierKeys.Control) == 0 && !_imeCompositionActive &&
                e.Key != Key.ImeProcessed && e.ImeProcessedKey == Key.None)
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
                QueueImeCandidateUpdate();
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
