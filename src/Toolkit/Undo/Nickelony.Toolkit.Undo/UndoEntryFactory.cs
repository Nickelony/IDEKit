namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Creates the entries of changes that need no class of their own: two delegates, synchronous or asynchronous,
/// make one entry.
/// </summary>
/// <remarks>
/// A synchronous entry runs on the dispatcher of its history
/// when that history names one, and on the calling thread otherwise. An entry that has an undo and no redo drops
/// itself on its undo, and the redo list is emptied, because the entries on it were made for a state that the undo
/// changed without a way back.
/// </remarks>
public static class UndoEntryFactory
{
	/// <summary>Creates an entry from two synchronous delegates.</summary>
	/// <param name="description">The text of the change, such as "Delete room".</param>
	/// <param name="undo">Reverts the change.</param>
	/// <param name="redo">Does the change again.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="undo"/> or <paramref name="redo"/> is <see langword="null"/>.
	/// </exception>
	public static IUndoEntry Create(string description, Action undo, Action redo)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);

		ArgumentNullException.ThrowIfNull(undo);
		ArgumentNullException.ThrowIfNull(redo);

		return new UndoDelegateEntry(
			description,

			_ =>
			{
				undo();
				return ValueTask.CompletedTask;
			},

			_ =>
			{
				redo();
				return ValueTask.CompletedTask;
			}
		);
	}

	/// <summary>Creates an entry from two asynchronous delegates.</summary>
	/// <param name="description">The text of the change, such as "Move 3 files".</param>
	/// <param name="undoAsync">Reverts the change.</param>
	/// <param name="redoAsync">Does the change again.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="undoAsync"/> or <paramref name="redoAsync"/> is <see langword="null"/>.
	/// </exception>
	public static IUndoEntry Create(string description, Func<CancellationToken, ValueTask> undoAsync, Func<CancellationToken, ValueTask> redoAsync)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);

		ArgumentNullException.ThrowIfNull(undoAsync);
		ArgumentNullException.ThrowIfNull(redoAsync);

		return new UndoDelegateEntry(description, undoAsync, redoAsync);
	}

	/// <summary>Creates an entry that can be undone and never done again, from one synchronous delegate.</summary>
	/// <param name="description">The text of the change, such as "Create room".</param>
	/// <param name="undo">Reverts the change.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="undo"/> is <see langword="null"/>.</exception>
	public static IUndoEntry CreateWithoutRedo(string description, Action undo)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentNullException.ThrowIfNull(undo);

		return new UndoDelegateEntry(
			description,

			_ =>
			{
				undo();
				return ValueTask.CompletedTask;
			},

			redoAsync: null
		);
	}

	/// <summary>Creates an entry that can be undone and never done again, from one asynchronous delegate.</summary>
	/// <param name="description">The text of the change, such as "Create room".</param>
	/// <param name="undoAsync">Reverts the change.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="undoAsync"/> is <see langword="null"/>.</exception>
	public static IUndoEntry CreateWithoutRedo(string description, Func<CancellationToken, ValueTask> undoAsync)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentNullException.ThrowIfNull(undoAsync);

		return new UndoDelegateEntry(description, undoAsync, redoAsync: null);
	}
}
