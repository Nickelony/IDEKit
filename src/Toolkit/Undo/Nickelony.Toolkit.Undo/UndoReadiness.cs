namespace Nickelony.Toolkit.Undo;

/// <summary>The answer of an entry to whether it can run in one direction now.</summary>
/// <param name="Kind">Whether the entry can run, and how a refusal ends.</param>
/// <param name="Reason">Why the entry cannot run, or <see langword="null"/> when it can.</param>
/// <remarks>
/// The entry decides which of the two
/// refusals a condition is. <see cref="Blocked"/> says the entry cannot run now and may later, as a path
/// that another program occupies does, so the history keeps it. <see cref="Obsolete"/> says it cannot run again, as an item
/// that the trash lost does, so the history drops it. In a step of several entries, one that is blocked keeps the whole
/// step from running, and the others run without one that is obsolete. A redo also runs without those that were made over
/// it, unless <see cref="IUndoEntry.ChecksContent"/> is <see langword="true"/>. The default value is <see cref="Ready"/>.
/// </remarks>
public readonly record struct UndoReadiness(UndoReadinessKind Kind, string? Reason)
{
	/// <summary>The answer of an entry that can run now.</summary>
	public static UndoReadiness Ready { get; } = new(UndoReadinessKind.Ready, Reason: null);

	/// <summary>Creates the answer of an entry that cannot run now and may later.</summary>
	/// <param name="reason">Why the entry cannot run, in words that say what to change.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="reason"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public static UndoReadiness Blocked(string reason)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reason);
		return new UndoReadiness(UndoReadinessKind.Blocked, reason);
	}

	/// <summary>Creates the answer of an entry that cannot run again.</summary>
	/// <param name="reason">Why the entry is gone for good.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="reason"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public static UndoReadiness Obsolete(string reason)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reason);
		return new UndoReadiness(UndoReadinessKind.Obsolete, reason);
	}
}

/// <summary>How an entry answers whether it can run.</summary>
/// <remarks>The set is closed because an entry can run now, can run later, or can never run again.</remarks>
public enum UndoReadinessKind
{
	/// <summary>The entry can run now.</summary>
	Ready = 0,

	/// <summary>The entry cannot run now and may later, so the history keeps it.</summary>
	Blocked = 1,

	/// <summary>The entry cannot run again, so the history drops it.</summary>
	Obsolete = 2,
}
