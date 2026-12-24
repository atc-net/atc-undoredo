namespace Atc.UndoRedo.Services;

/// <summary>
/// Undo and redo for an immutable model, such as a record: every change is one step that keeps the model before and
/// after it, so a change needs no code of its own to be undone.
/// </summary>
/// <remarks>
/// <para>
/// The steps go into an <see cref="IUndoRedoService"/> that can be shared with other histories and commands. Undo and
/// redo are done on that service; <see cref="Changed"/> then tells which model to show.
/// </para>
/// <para>
/// The history belongs to one thread, usually the UI thread.
/// </para>
/// </remarks>
/// <typeparam name="T">The type of the model. It must not change after it was given to the history.</typeparam>
public sealed class ModelHistory<T>
    where T : class
{
    private readonly IUndoRedoService service;
    private readonly IEqualityComparer<T> comparer;
    private readonly TimeProvider timeProvider;

    /// <summary>
    /// The run of merged commits that can still go on, or <see langword="null"/> when the next commit is a step of its own.
    /// </summary>
    private object? run;

    private string? runKey;
    private long runTimestamp;

    private int blockCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="ModelHistory{T}"/> class.
    /// </summary>
    /// <param name="service">The undo/redo service that gets the steps.</param>
    /// <param name="model">The model to start with.</param>
    /// <param name="comparer">
    /// Tells whether two models are the same, so that a change that changes nothing is no step. The default is the
    /// model's own equality. Give one for a record that holds lists: such records are only equal when they share the lists.
    /// </param>
    /// <param name="timeProvider">The clock for <see cref="MergeWindow"/>; the default is the system's.</param>
    public ModelHistory(
        IUndoRedoService service,
        T model,
        IEqualityComparer<T>? comparer = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(model);

        this.service = service;
        this.comparer = comparer ?? EqualityComparer<T>.Default;
        this.timeProvider = timeProvider ?? TimeProvider.System;
        Current = model;
    }

    /// <summary>
    /// Raised after the model changed by a commit, an undo or a redo.
    /// </summary>
    /// <remarks>
    /// During an undo or a redo the service's stacks are not up to date yet. Use
    /// <see cref="IUndoRedoService.StateChanged"/> to update what depends on <see cref="CanUndo"/> and <see cref="CanRedo"/>.
    /// </remarks>
    public event EventHandler<ModelChangedEventArgs<T>>? Changed;

    /// <summary>
    /// Gets the model as it is now.
    /// </summary>
    public T Current { get; private set; }

    /// <summary>
    /// Gets or sets the time within which a commit joins the one before it when both have the same merge key.
    /// It is counted from the last commit of the run, not the first. Default is one second.
    /// </summary>
    public TimeSpan MergeWindow { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets a value indicating whether the service has a step to undo and undo is not blocked by <see cref="BlockUndoRedo"/>.
    /// </summary>
    public bool CanUndo => blockCount == 0 && service.CanUndo;

    /// <summary>
    /// Gets a value indicating whether the service has a step to redo and redo is not blocked by <see cref="BlockUndoRedo"/>.
    /// </summary>
    public bool CanRedo => blockCount == 0 && service.CanRedo;

    /// <summary>
    /// Changes the model as one undo step. Nothing happens when the new model is the same as the current one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// While the service is executing, undoing or redoing, or its recording is suspended, the model changes
    /// but no step is recorded.
    /// </para>
    /// <para>
    /// <see cref="Changed"/> is not raised for a model that is the same as the current one. A view that showed something
    /// else in between, such as a preview of a drag, has to show <see cref="Current"/> again itself.
    /// </para>
    /// </remarks>
    /// <param name="after">The model after the change.</param>
    /// <param name="description">What the change did, in words.</param>
    /// <param name="mergeKey">
    /// Names a run of small changes, such as arrow-key moves of the same objects. A commit with the same key as the one
    /// right before it, within <see cref="MergeWindow"/>, joins that step. Another commit, an undo or a redo ends the run.
    /// The default, <see langword="null"/>, always makes a step of its own.
    /// </param>
    /// <returns><see langword="true"/> if the change was recorded; otherwise <see langword="false"/>.</returns>
    public bool Commit(
        T after,
        string description,
        string? mergeKey = null)
    {
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(description);

        if (ReferenceEquals(Current, after) || comparer.Equals(Current, after))
        {
            return false;
        }

        var change = new ModelChange<T>(Current, after, description);
        var isRecorded = !service.IsExecuting && !service.IsRecordingSuspended;

        // The model comes first: the service tells its listeners about the step, and they may read the model.
        Current = after;

        if (isRecorded)
        {
            ContinueOrStartRun(mergeKey);
            service.Add(new ModelChangeCommand<T>(change, run, timeProvider.GetUtcNow(), ShowStep));
        }
        else
        {
            run = null;
        }

        Changed?.Invoke(this, new ModelChangedEventArgs<T>(UndoRedoActionType.Execute, change));
        return isRecorded;
    }

    /// <summary>
    /// Blocks undo and redo on the service until the returned scope is disposed, for example while something is
    /// dragged. Commits are still recorded, so the drop can be committed inside the scope. Supports nesting.
    /// </summary>
    /// <remarks>
    /// No event is raised when the block starts or ends, so update what depends on <see cref="CanUndo"/> and
    /// <see cref="CanRedo"/> yourself then. The service's own <see cref="IUndoRedoService.CanUndo"/> doesn't know of the block.
    /// </remarks>
    /// <returns>An <see cref="IDisposable"/> scope; dispose to allow undo and redo again.</returns>
    public IDisposable BlockUndoRedo()
        => new UndoRedoBlock(this);

    private void ContinueOrStartRun(string? mergeKey)
    {
        var now = timeProvider.GetTimestamp();

        // Something to redo means that something was undone since, maybe by another user of the service.
        var isContinued = run is not null &&
                          string.Equals(runKey, mergeKey, StringComparison.Ordinal) &&
                          timeProvider.GetElapsedTime(runTimestamp, now) < MergeWindow &&
                          !service.CanRedo;

        if (!isContinued)
        {
            run = mergeKey is null ? null : new object();
        }

        runKey = mergeKey;
        runTimestamp = now;
    }

    private void ShowStep(
        ModelChange<T> change,
        UndoRedoActionType actionType)
    {
        var args = new ModelChangedEventArgs<T>(actionType, change);
        run = null;
        Current = args.Model;
        Changed?.Invoke(this, args);
    }

    /// <summary>
    /// Vetoes every undo and redo on the service until it is disposed.
    /// </summary>
    private sealed class UndoRedoBlock : IUndoOperationApprover, IDisposable
    {
        private readonly ModelHistory<T> history;
        private bool disposed;

        public UndoRedoBlock(ModelHistory<T> history)
        {
            this.history = history;
            history.blockCount++;
            history.service.RegisterApprover(this);
        }

        public bool ApproveUndo(IUndoCommand command) => false;

        public bool ApproveRedo(IUndoCommand command) => false;

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            history.service.UnregisterApprover(this);
            history.blockCount--;
        }
    }
}