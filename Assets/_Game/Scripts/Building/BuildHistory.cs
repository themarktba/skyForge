using System;
using System.Collections.Generic;

namespace SkyForge.Building
{
    /// <summary>
    /// Undo/redo for one player. Every change goes through <see cref="Execute"/>.
    /// Keeps the most recent <see cref="Capacity"/> steps; older ones are forgotten.
    /// </summary>
    public sealed class BuildHistory
    {
        public event Action Changed;

        private readonly BuildModel model;
        // LinkedList so the oldest step can be dropped cheaply when we hit the capacity.
        private readonly LinkedList<IBuildCommand> undoSteps = new LinkedList<IBuildCommand>();
        private readonly Stack<IBuildCommand> redoSteps = new Stack<IBuildCommand>();

        public int Capacity { get; }
        public bool CanUndo => undoSteps.Count > 0;
        public bool CanRedo => redoSteps.Count > 0;
        public int UndoCount => undoSteps.Count;

        public BuildHistory(BuildModel model, int capacity = 100)
        {
            this.model = model ?? throw new ArgumentNullException(nameof(model));
            Capacity = Math.Max(1, capacity);
        }

        /// <summary>Runs a new command. A new action makes the redo list invalid, so it is cleared.</summary>
        public bool Execute(IBuildCommand command)
        {
            if (!command.Execute(model)) return false;
            PushUndo(command);
            redoSteps.Clear();
            Changed?.Invoke();
            return true;
        }

        public bool Undo()
        {
            if (!CanUndo) return false;
            IBuildCommand command = undoSteps.Last.Value;
            undoSteps.RemoveLast();

            // If the step can't be undone anymore (e.g. a co-op player changed that spot), it's dropped.
            bool undone = command.Undo(model);
            if (undone) redoSteps.Push(command);
            Changed?.Invoke();
            return undone;
        }

        public bool Redo()
        {
            if (!CanRedo) return false;
            IBuildCommand command = redoSteps.Pop();
            bool redone = command.Execute(model);
            if (redone) PushUndo(command);
            Changed?.Invoke();
            return redone;
        }

        public void Clear()
        {
            undoSteps.Clear();
            redoSteps.Clear();
            Changed?.Invoke();
        }

        private void PushUndo(IBuildCommand command)
        {
            undoSteps.AddLast(command);
            if (undoSteps.Count > Capacity) undoSteps.RemoveFirst();
        }
    }
}
