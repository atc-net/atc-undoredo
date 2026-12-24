namespace Atc.UndoRedo.Models;

/// <summary>
/// One change of an immutable model: the model before and after it, and what it did in words.
/// </summary>
/// <typeparam name="T">The type of the model.</typeparam>
/// <param name="Before">The model before the change.</param>
/// <param name="After">The model after the change.</param>
/// <param name="Description">What the change did, in words.</param>
public sealed record ModelChange<T>(
    T Before,
    T After,
    string Description)
    where T : class
{
    /// <inheritdoc />
    public override string ToString() => Description;
}