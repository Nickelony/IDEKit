namespace Nickelony.Toolkit.TreeList;

/// <summary>The payload of the event that a tree raises when the user asks to delete the selected items.</summary>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
public sealed class DeleteRequestedEventArgs<TKey> : EventArgs
	where TKey : notnull
{
	/// <summary>Creates the payload.</summary>
	/// <param name="keys">The keys of the items to delete in the order of their rows.</param>
	/// <exception cref="ArgumentNullException"><paramref name="keys"/> is <see langword="null"/>.</exception>
	public DeleteRequestedEventArgs(IReadOnlyList<TKey> keys)
	{
		ArgumentNullException.ThrowIfNull(keys);
		Keys = keys;
	}

	/// <summary>
	/// The keys of the items to delete in the order of their rows, without an item whose ancestor is in the list too.
	/// </summary>
	public IReadOnlyList<TKey> Keys { get; }
}
