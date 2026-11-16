namespace Nickelony.Toolkit.Undo;

/// <summary>Stores how a tracker compares the keys of its histories.</summary>
public sealed record UndoTrackerOptions
{
	/// <summary>The default options: the keys compare by their own equality.</summary>
	public static UndoTrackerOptions Default { get; } = new();

	/// <summary>
	/// The comparer of the history keys, or <see langword="null"/> for the default equality of each key.
	/// </summary>
	/// <remarks>
	/// A host that keys documents passes the identity comparer of its document store, so two spellings of one path
	/// are one history.
	/// </remarks>
	public IEqualityComparer<object>? KeyComparer { get; init; }
}
