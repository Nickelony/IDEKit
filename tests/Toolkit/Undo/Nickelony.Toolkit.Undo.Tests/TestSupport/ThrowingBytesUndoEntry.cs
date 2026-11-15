namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>An entry whose size estimate throws, so the history faults when it takes the entry onto a list.</summary>
internal sealed class ThrowingBytesUndoEntry(string description = "bytes") : IUndoEntry
{
	public string Description { get; } = description;

	public long EstimatedBytes => throw new InvalidOperationException("The estimate failed.");

	public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

	public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
