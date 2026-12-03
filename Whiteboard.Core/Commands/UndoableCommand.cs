using System;

namespace Whiteboard.Core.Commands
{
    public sealed class UndoableCommand
    {
        private readonly Action _execute;
        private readonly Action _undo;

        public UndoableCommand(string name, Action execute, Action undo)
        {
            if (execute == null) throw new ArgumentNullException("execute");
            if (undo == null) throw new ArgumentNullException("undo");
            Name = name ?? string.Empty;
            _execute = execute;
            _undo = undo;
        }

        public string Name { get; private set; }
        public void Execute() { _execute(); }
        public void Undo() { _undo(); }
    }
}
