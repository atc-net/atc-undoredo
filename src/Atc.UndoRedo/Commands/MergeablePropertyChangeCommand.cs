namespace Atc.UndoRedo.Commands;

/// <summary>
/// An <see cref="IMergeableUndoCommand"/> that gives a property of one or more objects a new value as one undo step.
/// A following command for the same property of the same objects joins it, so typing a text or dragging a slider is
/// one step, also when several objects are selected.
/// </summary>
/// <remarks>
/// The old values are read when the command is created, so create it before the property is changed.
/// Undo gives every object its own old value back.
/// </remarks>
/// <typeparam name="TOwner">The type of the objects.</typeparam>
/// <typeparam name="TValue">The type of the property value.</typeparam>
public sealed class MergeablePropertyChangeCommand<TOwner, TValue> : IMergeableUndoCommand
    where TOwner : class
{
    private readonly string propertyName;
    private readonly TOwner[] owners;
    private readonly TValue[] oldValues;
    private readonly Action<TOwner, TValue> setter;
    private TValue newValue;

    /// <summary>
    /// Initializes a new instance of the <see cref="MergeablePropertyChangeCommand{TOwner, TValue}"/> class.
    /// </summary>
    /// <param name="description">A human-readable description of the change.</param>
    /// <param name="propertyName">The name of the property. Together with the objects it decides which commands merge.</param>
    /// <param name="owners">The objects to change.</param>
    /// <param name="getter">Reads the property of an object.</param>
    /// <param name="setter">Writes the property of an object.</param>
    /// <param name="newValue">The value to give every object.</param>
    public MergeablePropertyChangeCommand(
        string description,
        string propertyName,
        IReadOnlyList<TOwner> owners,
        Func<TOwner, TValue> getter,
        Action<TOwner, TValue> setter,
        TValue newValue)
    {
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(propertyName);
        ArgumentNullException.ThrowIfNull(owners);
        ArgumentNullException.ThrowIfNull(getter);
        ArgumentNullException.ThrowIfNull(setter);

        Description = description;
        this.propertyName = propertyName;
        this.owners = [.. owners];
        this.setter = setter;
        this.newValue = newValue;
        oldValues = [.. this.owners.Select(getter)];
        MergeId = CreateMergeId();
    }

    /// <inheritdoc />
    public string Description { get; private set; }

    /// <inheritdoc />
    public int MergeId { get; }

    /// <inheritdoc />
    public bool IsObsolete
        => Array.TrueForAll(oldValues, x => EqualityComparer<TValue>.Default.Equals(x, newValue));

    /// <inheritdoc />
    public void Execute()
    {
        foreach (var owner in owners)
        {
            setter(owner, newValue);
        }
    }

    /// <inheritdoc />
    public void UnExecute()
    {
        for (var i = 0; i < owners.Length; i++)
        {
            setter(owners[i], oldValues[i]);
        }
    }

    /// <inheritdoc />
    public bool TryMergeWith(IUndoCommand other)
    {
        // The merge id is only a hash, so the property and the objects are compared too.
        if (other is not MergeablePropertyChangeCommand<TOwner, TValue> newer ||
            !string.Equals(newer.propertyName, propertyName, StringComparison.Ordinal) ||
            !newer.owners.SequenceEqual(owners, ReferenceEqualityComparer.Instance))
        {
            return false;
        }

        newValue = newer.newValue;
        Description = newer.Description;
        return true;
    }

    private int CreateMergeId()
    {
        var hash = default(HashCode);
        hash.Add(propertyName, StringComparer.Ordinal);

        foreach (var owner in owners)
        {
            hash.Add(owner, ReferenceEqualityComparer.Instance);
        }

        return hash.ToHashCode();
    }
}