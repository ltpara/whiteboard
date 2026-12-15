using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Ink;
using System.Windows.Media;

namespace Whiteboard.App.Controls
{
    public partial class ScratchBoard : UserControl
    {
        private sealed class Sheet
        {
            public readonly StrokeCollection Strokes = new StrokeCollection();
            public readonly List<Stroke> Order = new List<Stroke>();
            public readonly LinkedList<Action> History = new LinkedList<Action>();

            public void Record(StrokeCollectionChangedEventArgs change)
            {
                var removed = change.Removed.Select(stroke => new { Stroke = stroke, Index = Order.IndexOf(stroke) })
                    .OrderBy(entry => entry.Index).ToArray();
                var added = change.Added.ToArray();
                foreach (var entry in System.Linq.Enumerable.Reverse(removed)) Order.RemoveAt(entry.Index);
                foreach (var stroke in added) Order.Insert(Strokes.IndexOf(stroke), stroke);
                History.AddLast(() =>
                {
                    foreach (var stroke in added) { Strokes.Remove(stroke); Order.Remove(stroke); }
                    foreach (var entry in removed)
                    {
                        Strokes.Insert(entry.Index, entry.Stroke);
                        Order.Insert(entry.Index, entry.Stroke);
                    }
                });
                if (History.Count > 100) History.RemoveFirst();
            }
        }

        private readonly List<Sheet> _sheets = new List<Sheet>();
        private int _page;
        private bool _undoing;
        private double _left = 30, _top = 30;
        public event EventHandler Folded;

        public ScratchBoard()
        {
            InitializeComponent();
            Reset();
        }

        public void Reset()
        {
            Pad.Strokes.StrokesChanged -= RecordChange;
            _sheets.Clear();
            _sheets.Add(new Sheet());
            ShowPage(0);
            Pen_Click(Pen, null);
            _left = _top = 30;
            Visibility = Visibility.Collapsed;
        }

        public void Expand()
        {
            Visibility = Visibility.Visible;
            Fit();
        }

        public void FoldBoard()
        {
            Visibility = Visibility.Collapsed;
            Folded?.Invoke(this, EventArgs.Empty);
        }

        public void Fit()
        {
            if (!(Parent is Canvas area) || area.ActualWidth <= 0 || area.ActualHeight <= 0) return;
            Width = Math.Min(620, area.ActualWidth);
            Height = Math.Min(410, area.ActualHeight);
            _left = Math.Max(0, Math.Min(_left, area.ActualWidth - Width));
            _top = Math.Max(0, Math.Min(_top, area.ActualHeight - Height));
            Canvas.SetLeft(this, _left);
            Canvas.SetTop(this, _top);
        }

        private void Grip_DragDelta(object sender, DragDeltaEventArgs e)
        {
            _left += e.HorizontalChange;
            _top += e.VerticalChange;
            Fit();
        }

        private void Fold_Click(object sender, RoutedEventArgs e) => FoldBoard();

        private void ShowPage(int index)
        {
            if (index < 0 || index >= _sheets.Count) return;
            Pad.Strokes.StrokesChanged -= RecordChange;
            _page = index;
            Pad.Strokes = _sheets[index].Strokes;
            Pad.Strokes.StrokesChanged += RecordChange;
            PageNumber.Text = $"{index + 1} / {_sheets.Count}";
            Previous.IsEnabled = index > 0;
            Next.IsEnabled = index < _sheets.Count - 1;
            Add.IsEnabled = _sheets.Count < 100;
            UpdateButtons();
        }

        private void RecordChange(object sender, StrokeCollectionChangedEventArgs e)
        {
            if (_undoing) return;
            _sheets[_page].Record(e);
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            Undo.IsEnabled = _sheets[_page].History.Count != 0;
            Clear.IsEnabled = Pad.Strokes.Count > 0;
        }

        private void Undo_Click(object sender, RoutedEventArgs e)
        {
            if (_sheets[_page].History.Count == 0) return;
            var restore = _sheets[_page].History.Last.Value;
            _sheets[_page].History.RemoveLast();
            _undoing = true;
            try { restore(); }
            finally { _undoing = false; UpdateButtons(); }
        }

        private void Pen_Click(object sender, RoutedEventArgs e)
        {
            Pad.DefaultDrawingAttributes = new DrawingAttributes
            {
                Color = sender == Red ? Colors.Firebrick : Colors.MidnightBlue, Width = 4, Height = 4, FitToCurve = true
            };
            Pad.EditingMode = InkCanvasEditingMode.Ink;
            HighlightTool(sender);
        }

        private void Eraser_Click(object sender, RoutedEventArgs e)
        {
            Pad.EditingMode = InkCanvasEditingMode.EraseByStroke;
            HighlightTool(sender);
        }

        private void HighlightTool(object selected)
        {
            foreach (var button in new[] { Pen, Red, Eraser })
                button.Background = button == selected ? (Brush)FindResource("AccentSoftBrush") : Brushes.White;
        }

        private void Clear_Click(object sender, RoutedEventArgs e) => Pad.Strokes.Clear();
        private void Previous_Click(object sender, RoutedEventArgs e) => ShowPage(_page - 1);
        private void Next_Click(object sender, RoutedEventArgs e) => ShowPage(_page + 1);

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            if (!Add.IsEnabled) return;
            _sheets.Add(new Sheet());
            ShowPage(_sheets.Count - 1);
        }
    }
}
