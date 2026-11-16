namespace Nickelony.Toolkit.TreeList;

/// <summary>The payload of the event that a tree raises when the user presses a clipboard key.</summary>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
public sealed class ClipboardRequestedEventArgs<TKey> : EventArgs
	where TKey : notnull
{
	/// <summary>Creates the payload.</summary>
	/// <param name="kind">What the key asks for.</param>
	/// <param name="keys">The keys of the items the request is about.</param>
	/// <exception cref="ArgumentNullException"><paramref name="keys"/> is <see langword="null"/>.</exception>
	public ClipboardRequestedEventArgs(TreeListClipboardKind kind, IReadOnlyList<TKey> keys)
	{
		ArgumentNullException.ThrowIfNull(keys);

		Kind = kind;
		Keys = keys;
	}

	/// <summary>What the key asks for.</summary>
	public TreeListClipboardKind Kind { get; }

	/// <summary>
	/// For a cut or a copy, the keys of the selected items in the order of their rows, without an item whose ancestor
	/// is in the list, or the focused item when nothing is selected; for a paste, the key of the focused item,
	/// or none when no row is focused.
	/// </summary>
	public IReadOnlyList<TKey> Keys { get; }
}
