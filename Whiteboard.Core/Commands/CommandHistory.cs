using System;
using System.Collections.Generic;

namespace Whiteboard.Core.Commands
{
    public sealed class CommandHistory
    {
        private const int MaximumHistorySize = 300;
        private readonly List<UndoableCommand> _commands = new List<UndoableCommand>();
        private int _cursor;
        private int _undoFloor;
        private bool _hidePriorRedo;

        public event EventHandler Changed;
        public Func<string> ValidateApplied { get; set; }
        public event Action<string> Rejected;

        public bool CanUndo { get { return _cursor > _undoFloor; } }
        public bool CanRedo { get { return !_hidePriorRedo && _cursor < _commands.Count; } }

        // Changing the accessible range is not an edit. Keep any pending redo until a new edit branches.
        public void BeginScope()
        {
            _undoFloor = _cursor;
            _hidePriorRedo = true;
        }

        public void EndScope()
        {
            _undoFloor = 0;
            _hidePriorRedo = false;
        }

        public bool Execute(UndoableCommand command)
        {
            if (command == null) throw new ArgumentNullException("command");
            command.Execute();
            if (!Accept(command)) return false;
            Add(command);
            return true;
        }

        public bool RecordApplied(UndoableCommand command)
        {
            if (command == null) throw new ArgumentNullException("command");
            if (!Accept(command)) return false;
            Add(command);
            return true;
        }

        private bool Accept(UndoableCommand command)
        {
            string error;
            try { error = ValidateApplied?.Invoke(); }
            catch { command.Undo(); throw; }
            if (error == null) return true;
            command.Undo();
            Rejected?.Invoke(error);
            return false;
        }

        public void Undo()
        {
            if (!CanUndo) return;
            _commands[_cursor - 1].Undo();
            _cursor--;
            OnChanged();
        }

        public void Redo()
        {
            if (!CanRedo) return;
            _commands[_cursor].Execute();
            _cursor++;
            OnChanged();
        }

        public void Clear()
        {
            EndScope();
            _commands.Clear();
            _cursor = 0;
            OnChanged();
        }

        private void Add(UndoableCommand command)
        {
            if (_cursor < _commands.Count)
                _commands.RemoveRange(_cursor, _commands.Count - _cursor);

            _hidePriorRedo = false;
            _commands.Add(command);
            _cursor++;
            if (_commands.Count > MaximumHistorySize)
            {
                _commands.RemoveAt(0);
                if (_undoFloor > 0) _undoFloor--;
                _cursor--;
            }

            OnChanged();
        }

        private void OnChanged()
        {
            var handler = Changed;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
