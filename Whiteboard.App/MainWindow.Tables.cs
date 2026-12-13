using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private string _tableId;
        private int _cellRow, _cellColumn;
        private TextBox _cellEditor;
        private string _cellRecoveryText;
        private bool _keepCellRecovery;
        private long _cellEditRevision;
        private TableSurface _editingTable;
        private BoardElement _cellItem;
        private TableSurface _resizingTable;
        private int _divider;
        private bool _resizeRows;
        private double _dividerOrigin;
        private BoardTable _resizeInitial;

        private BoardElement SelectedTable => !_isTeachingMode && SingleTarget?.Type == BoardElementType.Table ? SingleTarget : null;
        private TableSurface FindTable(BoardElement item) => BoardCanvas.Children.OfType<TableSurface>().FirstOrDefault(t => (string)t.Tag == item.Id);

        private void UpdateTablePanel()
        {
            var item = SelectedTable;
            TableCard.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
            foreach (var surface in BoardCanvas.Children.OfType<TableSurface>())
            {
                if (surface.SelectedIndex < 0) continue;
                surface.SelectedIndex = -1;
                surface.InvalidateVisual();
            }
            if (item == null) return;
            var view = FindTable(item);
            if (view == null) return;
            if (_tableId != item.Id) { _tableId = item.Id; _cellRow = _cellColumn = 0; }
            var data = view.Data;
            _cellRow = Math.Min(_cellRow, data.Rows - 1);
            _cellColumn = Math.Min(_cellColumn, data.Columns - 1);
            int index = view.Owners[_cellRow * data.Columns + _cellColumn];
            _cellRow = index / data.Columns;
            _cellColumn = index % data.Columns;
            view.SelectedIndex = index;
            view.InvalidateVisual();
            var cell = data.Cells[index];
            TableCard.IsEnabled = !item.IsLocked;
            SelectedCellLabel.Text = $"第 {_cellRow + 1} 行 · 第 {_cellColumn + 1} 列";
            TableTheme.SelectedIndex = data.Theme;
            CellAlignment.SelectedIndex = cell.Alignment;
            CellFill.Background = RichTextAdapter.Brush(cell.Fill ?? "#FFFFFF");
            CellBorder.Background = RichTextAdapter.Brush(cell.Border ?? "#ABBBCD");
            MergeRows.ItemsSource = Enumerable.Range(1, data.Rows - _cellRow);
            MergeColumns.ItemsSource = Enumerable.Range(1, data.Columns - _cellColumn);
            MergeRows.SelectedItem = cell.Rows;
            MergeColumns.SelectedItem = cell.Columns;
            SplitCell.IsEnabled = cell.Rows > 1 || cell.Columns > 1;
            MergeCell.IsEnabled = !SplitCell.IsEnabled;
            RemoveRow.IsEnabled = data.Rows > 1;
            RemoveColumn.IsEnabled = data.Columns > 1;
        }

        internal void SelectTableCell(BoardElement item, int index, bool edit)
        {
            if (_isTeachingMode || item.IsLocked || item.Type != BoardElementType.Table) return;
            EndCellEdit(true);
            var view = FindTable(item);
            if (view == null || index < 0 || index >= view.Data.Cells.Count) return;
            index = view.Owners[index];
            _tableId = item.Id;
            _cellRow = index / view.Data.Columns;
            _cellColumn = index % view.Data.Columns;
            SelectOnly(item.Id);
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
            if (!edit) return;
            var area = view.CellBounds(index);
            _cellEditor = new TextBox { Text = view.Data.Cells[index].Text, Background = Brushes.White,
                Foreground = Brushes.Black, BorderBrush = Brushes.DodgerBlue, BorderThickness = new Thickness(1.5),
                Width = area.Width, Height = area.Height, FontSize = Math.Max(1, Math.Min(1000, item.FontSize)),
                VerticalContentAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AcceptsReturn = true, MaxLength = 100000 };
            _cellItem = item;
            _cellEditRevision = _editRevision;
            _keepCellRecovery = _isDirty || _isRecoveredDocument || _recoveryWriteTask != null;
            _cellEditor.MaxLength = Math.Max(1, 100000 - view.Data.Cells.Sum(c => c.Text.Length) + _cellEditor.Text.Length);
            _editingTable = view;
            Canvas.SetLeft(_cellEditor, area.X);
            Canvas.SetTop(_cellEditor, area.Y);
            view.Children.Add(_cellEditor);
            _cellEditor.LostKeyboardFocus += CellEditor_LostFocus;
            _cellEditor.Focus();
            _cellEditor.SelectAll();
        }

        private bool HasPendingCellInput => _cellEditor != null && _cellEditor.Text !=
            (_cellRecoveryText ?? _editingTable.Data.At(_cellRow, _cellColumn).Text);

        // Save the in-progress input only on the isolated copy. The live edit remains a single undo step.
        private void IncludeCellInput(BoardDocument snapshot)
        {
            string text = _cellEditor.Text;
            if (text != _editingTable.Data.At(_cellRow, _cellColumn).Text)
            {
                var page = snapshot.Pages.Single(p => p.Id == _activePageId);
                var copy = page.Elements.Single(i => i.Id == _cellItem.Id);
                copy.Table = copy.Table ?? BoardTable.FromLegacy(copy.Content);
                copy.Content = null;
                copy.Table.At(_cellRow, _cellColumn).Text = text;
                string error = DocumentCapacity.GetPageError(page);
                if (error != null) throw new InvalidOperationException(error);
            }
            _cellRecoveryText = text;
        }

        private void RestoreCanceledCellRecovery()
        {
            CompleteRecoveryWrite();
            if (!_keepCellRecovery && _cellEditRevision == _editRevision)
            {
                try
                {
                    _recoveryStore.Delete();
                    _isDirty = _isRecoveredDocument = false;
                    _lastAutoSaveTime = null;
                    UpdateHeader();
                    return;
                }
                catch (Exception error) { ApplicationLog.Error("Cannot remove canceled cell draft.", error); }
            }
            _isDirty = true;
            _ = SaveRecoveryAsync();
        }

        private void CellEditor_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_cellEditor != null && !_cellEditor.IsKeyboardFocusWithin) EndCellEdit(true);
        }

        internal void EndCellEdit(bool apply)
        {
            if (_cellEditor == null) return;
            var editor = _cellEditor;
            var item = _cellItem;
            var view = _editingTable;
            int row = _cellRow, column = _cellColumn;
            _cellEditor = null;
            _editingTable = null;
            _cellItem = null;
            editor.LostKeyboardFocus -= CellEditor_LostFocus;
            view.Children.Remove(editor);
            string savedText = _cellRecoveryText;
            _cellRecoveryText = null;
            string original = view.Data.At(row, column).Text;
            if (apply && !item.IsLocked && !_isTeachingMode && original != editor.Text)
            {
                var next = view.Data.Clone();
                next.At(row, column).Text = editor.Text;
                ApplyTable(item, next, "编辑单元格", view);
                if (item.Table == next) return;
            }
            if (savedText != null && (savedText != original || !_keepCellRecovery)) RestoreCanceledCellRecovery();
        }

        private bool HandleCellKey(KeyEventArgs e)
        {
            if (_cellEditor == null) return false;
            if (e.Key == Key.Escape || e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
            {
                EndCellEdit(e.Key != Key.Escape);
                e.Handled = true;
                BoardCanvas.Focus();
                return true;
            }
            if (e.Key == Key.Tab)
            {
                var item = _cellItem;
                var view = _editingTable;
                int direction = Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1;
                int index = _cellRow * view.Data.Columns + _cellColumn + direction;
                while (index >= 0 && index < view.Owners.Length && view.Owners[index] != index) index += direction;
                EndCellEdit(true);
                SelectTableCell(item, index, true);
                e.Handled = true;
                return true;
            }
            if (e.Key == Key.F5 || e.Key == Key.S && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                EndCellEdit(true);
                return false;
            }
            return true;
        }

        private void ApplyTable(BoardElement item, BoardTable next, string action, TableSurface live = null)
        {
            if (_isTeachingMode || item.IsLocked) return;
            try { next.Validate(); }
            catch (InvalidOperationException error) { ResourceMessage(error.Message); return; }
            var previous = item.Table;
            string legacy = item.Content;
            bool suppress = _suppressHistoryRender;
            if (live != null) _suppressHistoryRender = true;
            try
            {
                bool accepted = _history.Execute(new UndoableCommand(action,
                    () => { item.Table = next; item.Content = null; },
                    () => { item.Table = previous; item.Content = legacy; }));
                if (live != null)
                {
                    live.SetTable(accepted ? next : previous ?? BoardTable.FromLegacy(legacy));
                    RenderPageList();
                }
            }
            finally { _suppressHistoryRender = suppress; }
        }

        private void ChangeTable(string name, Action<BoardTable> edit)
        {
            EndCellEdit(true);
            var item = SelectedTable;
            if (item == null || item.IsLocked) return;
            var data = item.Table?.Clone() ?? BoardTable.FromLegacy(item.Content);
            try { edit(data); }
            catch (InvalidOperationException error) { ResourceMessage(error.Message); return; }
            ApplyTable(item, data, name);
        }

        private void TableCommand_Click(object sender, RoutedEventArgs e)
        {
            if (sender == EditCell && SelectedTable != null)
            {
                var view = FindTable(SelectedTable);
                SelectTableCell(SelectedTable, view.SelectedIndex, true);
            }
            else if (sender == MergeCell && MergeRows.SelectedItem is int rows && MergeColumns.SelectedItem is int columns)
            {
                if (rows == 1 && columns == 1) { ResourceMessage("请将合并行数或列数设为 2 以上。"); return; }
                ChangeTable("合并单元格", table => table.Merge(_cellRow, _cellColumn, rows, columns));
            }
            else if (sender == SplitCell) ChangeTable("拆分单元格", table => table.Split(_cellRow, _cellColumn));
            else if (sender == ClearCellStyle) ChangeTable("还原单元格样式", table =>
            {
                var cell = table.At(_cellRow, _cellColumn);
                cell.Fill = cell.Border = null;
                cell.Alignment = 0;
            });
            else if (sender is Button button && button.Tag is string action)
            {
                bool row = action.StartsWith("row", StringComparison.Ordinal);
                bool remove = action.EndsWith("remove", StringComparison.Ordinal);
                int index = (row ? _cellRow : _cellColumn) + (action.EndsWith("after", StringComparison.Ordinal) ? 1 : 0);
                ChangeTable(button.Content.ToString(), table => table.ChangeAxis(row, index, !remove));
            }
        }

        private void TableStyle_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null || SelectedTable == null) return;
            if (sender == TableTheme && TableTheme.SelectedIndex >= 0) ChangeTable("表格主题", t => t.Theme = TableTheme.SelectedIndex);
            else if (sender == CellAlignment && CellAlignment.SelectedIndex >= 0)
                ChangeTable("单元格对齐", t => t.At(_cellRow, _cellColumn).Alignment = CellAlignment.SelectedIndex);
        }

        private void CellColor_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true })
            {
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    var c = dialog.Color;
                    SetCellColor(sender == ChangeCellFill, $"#{c.R:X2}{c.G:X2}{c.B:X2}");
                }
            }
        }

        internal void SetCellColor(bool fill, string color) => ChangeTable("单元格颜色", table =>
        {
            var cell = table.At(_cellRow, _cellColumn);
            if (fill) cell.Fill = color;
            else cell.Border = color;
        });

        internal bool PasteTable(string text, bool explicitPaste)
        {
            if (_isTeachingMode || string.IsNullOrEmpty(text) || !explicitPaste && !text.Contains("\t")) return false;
            try
            {
                var source = BoardTable.FromClipboard(text);
                if (SelectedTable != null)
                {
                    if (SelectedTable.IsLocked) { ResourceMessage("请先解锁表格。"); return true; }
                    ChangeTable("粘贴单元格", data => data.Paste(_cellRow, _cellColumn, source));
                }
                else
                {
                    SetActiveTool(BoardTool.Select);
                    var item = BoardElement.CreateTable(100, 80);
                    item.Table = source;
                    item.Content = null;
                    item.Width = Math.Min(_document.CanvasWidth * .8, Math.Max(120, source.Columns * 110));
                    item.Height = Math.Min(_document.CanvasHeight * .8, Math.Max(60, source.Rows * 42));
                    AddElement(item, "粘贴表格");
                }
            }
            catch (InvalidOperationException error) { ResourceMessage(error.Message); }
            return true;
        }

        private void PasteCells_Click(object sender, RoutedEventArgs e)
        {
            try { if (!PasteTable(Clipboard.GetText(), true)) ResourceMessage("剪贴板中没有表格文本。"); }
            catch (Exception error) { ResourceMessage("无法粘贴表格。" + error.Message); }
        }

        private bool HandleTableDown(TableSurface view, BoardElement item, MouseButtonEventArgs e)
        {
            if (_isTeachingMode || item.IsLocked || _activeTool != BoardTool.Select || Keyboard.Modifiers != ModifierKeys.None) return false;
            if (_cellEditor != null && _cellEditor.IsMouseOver) return true;
            var point = e.GetPosition(view);
            if (SelectedTable == item && e.ClickCount == 1 && BeginDivider(view, point))
            {
                view.CaptureMouse();
                return true;
            }
            if (e.ClickCount == 2 || string.IsNullOrEmpty(item.GroupId) && !(_selectedElementIds.Count > 1 && _selectedElementIds.Contains(item.Id))) SelectTableCell(item, view.HitCell(point), e.ClickCount == 2);
            return e.ClickCount == 2;
        }

        internal bool BeginDivider(TableSurface view, Point point)
        {
            if (SelectedTable == null || SelectedTable.IsLocked || SelectedTable.Id != (string)view.Tag) return false;
            double tolerance = 4 / Math.Max(.1, _fitScale * _zoom);
            int column = view.Divider(point, false, tolerance), row = view.Divider(point, true, tolerance);
            if (column < 0 && row < 0) return false;
            _resizeRows = column < 0;
            _divider = _resizeRows ? row : column;
            _resizingTable = view;
            _resizeInitial = view.Data;
            _dividerOrigin = _resizeRows ? point.Y : point.X;
            return true;
        }

        internal void MoveDivider(Point point)
        {
            if (_resizingTable == null) return;
            var draft = _resizeInitial.Clone();
            var sizes = _resizeRows ? draft.Heights : draft.Widths;
            double unit = sizes.Sum() / Math.Max(1, _resizeRows ? _resizingTable.Height : _resizingTable.Width);
            double change = ((_resizeRows ? point.Y : point.X) - _dividerOrigin) * unit;
            double total = sizes[_divider - 1] + sizes[_divider];
            double minimum = Math.Min(total * .25, Math.Max(.000001, 8 * unit));
            sizes[_divider - 1] = Math.Max(minimum, Math.Min(total - minimum, sizes[_divider - 1] + change));
            sizes[_divider] = total - sizes[_divider - 1];
            _resizingTable.SetTable(draft);
        }

        internal void EndDivider(bool apply)
        {
            if (_resizingTable == null) return;
            var view = _resizingTable;
            var initial = _resizeInitial;
            _resizingTable = null;
            _resizeInitial = null;
            if (view.IsMouseCaptured) view.ReleaseMouseCapture();
            var next = view.Data;
            view.SetTable(initial);
            if (apply && SelectedTable != null && SelectedTable.Id == (string)view.Tag &&
                (!initial.Widths.SequenceEqual(next.Widths) || !initial.Heights.SequenceEqual(next.Heights)))
                ApplyTable(SelectedTable, next, _resizeRows ? "调整行高" : "调整列宽");
        }
    }
}
