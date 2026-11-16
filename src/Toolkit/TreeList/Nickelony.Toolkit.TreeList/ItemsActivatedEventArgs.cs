namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// The payload of the event that a tree raises when the user activates items with Enter or a double click.
/// </summary>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
public sealed class ItemsActivatedEventArgs<TKey> : EventArgs
	where TKey : notnull
{
	/// <summary>Creates the payload.</summary>
	/// <param name="keys">The keys of the activated items in the order of their rows.</param>
	/// <exception cref="ArgumentNullException"><paramref name="keys"/> is <see langword="null"/>.</exception>
	public ItemsActivatedEventArgs(IReadOnlyList<TKey> keys)
	{
		ArgumentNullException.ThrowIfNull(keys);
		Keys = keys;
	}

	/// <summary>The keys of the activated items in the order of their rows.</summary>
	public IReadOnlyList<TKey> Keys { get; }
}
