namespace Atc.UndoRedo.Commands;

/// <summary>
/// The undo step of a <see cref="ModelHistory{T}"/>: undo shows the model before the change, redo the one after it.
/// Its <see cref="Parameter"/> is the <see cref="ModelChange{T}"/>. Steps of the same run merge into one.
/// </summary>
/// <typeparam name="T">The type of the model.</typeparam>
internal sealed class ModelChangeCommand<T> : IRichUndoCommand, IMergeableUndoCommand
    where T : class
{
    private readonly Action<ModelChange<T>, UndoRedoActionType> show;
    private readonly object? run;
    private ModelChange<T> change;

    /// <summary>
    /// Initializes a new instance of the <see cref="ModelChangeCommand{T}"/> class.
    /// </summary>
    /// <param name="change">The model before and after the change.</param>
    /// <param name="run">The run the step belongs to, or <see langword="null"/> for a step that never merges.</param>
    /// <param name="timestamp">When the change was made.</param>
    /// <param name="show">Shows the change after it was undone or redone.</param>
    public ModelChangeCommand(
        ModelChange<T> change,
        object? run,
        DateTimeOffset timestamp,
        Action<ModelChange<T>, UndoRedoActionType> show)
    {
        this.change = change;
        this.run = run;
        this.show = show;
        Timestamp = timestamp;
        MergeId = run is null
            ? 0
            : ReferenceEqualityComparer.Instance.GetHashCode(run);
    }

    /// <inheritdoc />
    public string Description => change.Description;

    /// <inheritdoc />
    public Guid Id { get; } = Guid.NewGuid();

    /// <inheritdoc />
    public object? Image => null;

    /// <inheritdoc />
    public object? Parameter => change;

    /// <inheritdoc />
    public object? Data => null;

    /// <inheritdoc />
    public DateTimeOffset Timestamp { get; }

    /// <inheritdoc />
    public bool AllowUserAction => true;

    /// <inheritdoc />
    public IReadOnlyList<UndoContext> Contexts => [];

    /// <inheritdoc />
    public int MergeId { get; }

    /// <inheritdoc />
    public void Execute()
        => show(change, UndoRedoActionType.Redo);

    /// <inheritdoc />
    public void UnExecute()
        => show(change, UndoRedoActionType.Undo);

    /// <inheritdoc />
    public bool TryMergeWith(IUndoCommand other)
    {
        // The service calls this inside its lock, so only fields are read here.
        if (run is null ||
            other is not ModelChangeCommand<T> newer ||
            !ReferenceEquals(newer.run, run))
        {
            return false;
        }

        change = newer.change with { Before = change.Before };
        return true;
    }
}