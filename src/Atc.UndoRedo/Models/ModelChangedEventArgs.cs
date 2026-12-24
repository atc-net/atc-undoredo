namespace Atc.UndoRedo.Models;

/// <summary>
/// Provides data for the <see cref="ModelHistory{T}.Changed"/> event.
/// </summary>
/// <typeparam name="T">The type of the model.</typeparam>
public sealed class ModelChangedEventArgs<T> : EventArgs
    where T : class
{
    public ModelChangedEventArgs(
        UndoRedoActionType actionType,
        ModelChange<T> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        ActionType = actionType;
        Change = change;
    }

    /// <summary>
    /// Gets what happened: <see cref="UndoRedoActionType.Execute"/> for a new change,
    /// <see cref="UndoRedoActionType.Undo"/> or <see cref="UndoRedoActionType.Redo"/>.
    /// </summary>
    public UndoRedoActionType ActionType { get; }

    /// <summary>
    /// Gets the change that was made, undone or redone.
    /// </summary>
    public ModelChange<T> Change { get; }

    /// <summary>
    /// Gets the model to show now: the one before the change after an undo, otherwise the one after it.
    /// </summary>
    public T Model
        => ActionType == UndoRedoActionType.Undo
            ? Change.Before
            : Change.After;
}