namespace Nickelony.Toolkit.TreeList;

/// <summary>One finished operation that can be undone and done again.</summary>
public interface IUndoEntry
{
	/// <summary>The text of the operation, such as "Move 3 files", shown beside undo and redo.</summary>
	string Label { get; }

	/// <summary>Tells whether the operation can be undone now.</summary>
	/// <param name="reason">Why it cannot, or <see langword="null"/> when it can.</param>
	/// <returns><see langword="true"/> when <see cref="UndoAsync"/> can run; otherwise, <see langword="false"/>.</returns>
	bool CanUndo(out string? reason);

	/// <summary>Reverts the operation.</summary>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	Task UndoAsync(CancellationToken cancellationToken);

	/// <summary>Does the operation again after it was undone.</summary>
	/// <param name="cancellationToken">A token that can cancel the redo.</param>
	Task RedoAsync(CancellationToken cancellationToken);
}
