using System;
using System.Collections.Generic;

namespace Whiteboard.Core.Commands
{
    public sealed class CommandHistory
    {
        private const int MaximumHistorySize = 300;
        private readonly List<UndoableCommand> _commands = new List<UndoableCommand>();
        private int _cursor;

        public event EventHandler Changed;
        public Func<string> ValidateApplied { get; set; }
        public event Action<string> Rejected;

        public bool CanUndo { get { return _cursor > 0; } }
        public bool CanRedo { get { return _cursor < _commands.Count; } }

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
            _commands.Clear();
            _cursor = 0;
            OnChanged();
        }

        private void Add(UndoableCommand command)
        {
            if (_cursor < _commands.Count)
                _commands.RemoveRange(_cursor, _commands.Count - _cursor);

            _commands.Add(command);
            _cursor++;
            if (_commands.Count > MaximumHistorySize)
            {
                _commands.RemoveAt(0);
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
