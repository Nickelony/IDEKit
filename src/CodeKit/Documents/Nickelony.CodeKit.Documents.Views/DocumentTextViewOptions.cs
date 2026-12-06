namespace Nickelony.CodeKit.Documents.Views;

/// <summary>
/// Holds the publication delay and the conflict policy of a <see cref="DocumentTextViewBase"/>.
/// </summary>
public sealed record DocumentTextViewOptions
{
	private readonly TimeSpan? _publishDebounceDelay;
	private readonly DocumentTextViewConflictPolicy _conflictPolicy;

	/// <summary>
	/// The options that publish only when the coordinator asks, and leave a conflict to the host.
	/// </summary>
	public static DocumentTextViewOptions Default { get; } = new();

	/// <summary>
	/// How long the text must stay unchanged before the view publishes it; <see cref="TimeSpan.Zero"/> publishes on
	/// each change, and <see langword="null"/> (the default) publishes only when the coordinator asks.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
	public TimeSpan? PublishDebounceDelay
	{
		get => _publishDebounceDelay;
		init
		{
			if (value is { } delay)
				ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero, nameof(PublishDebounceDelay));

			_publishDebounceDelay = value;
		}
	}

	/// <summary>
	/// What the view does when the text another writer changed overlaps the text the user typed with different
	/// lines; <see cref="DocumentTextViewConflictPolicy.Raise"/> (the default) leaves the decision to the host.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is no member of the enum.</exception>
	public DocumentTextViewConflictPolicy ConflictPolicy
	{
		get => _conflictPolicy;
		init
		{
			if (!Enum.IsDefined(value))
				throw new ArgumentOutOfRangeException(nameof(ConflictPolicy), value, "The conflict policy is not defined.");

			_conflictPolicy = value;
		}
	}
}

/// <summary>
/// Describes what a <see cref="DocumentTextViewBase"/> does with a conflict between the typed text and the text of
/// another writer.
/// </summary>
/// <remarks>
/// The enum can grow as the view learns another way to settle a conflict, and an existing value keeps its meaning.
/// </remarks>
public enum DocumentTextViewConflictPolicy
{
	/// <summary>
	/// The view reports the conflict through <see cref="DocumentTextViewBase.HasConflict"/> and
	/// <see cref="DocumentTextViewBase.ConflictChanged"/>, keeps the typed text pending and leaves it unpublished
	/// until the host calls <see cref="DocumentTextViewBase.KeepViewText"/> or
	/// <see cref="DocumentTextViewBase.TakeStoreText"/>.
	/// </summary>
	Raise = 0,

	/// <summary>
	/// The view ends the conflict at once with its own side of each conflicting region, as
	/// <see cref="DocumentTextViewBase.KeepViewText"/> does, and no conflict is reported.
	/// </summary>
	KeepViewText = 1,

	/// <summary>
	/// The view ends the conflict at once with the store's side of each conflicting region, as
	/// <see cref="DocumentTextViewBase.TakeStoreText"/> does, and no conflict is reported.
	/// </summary>
	TakeStoreText = 2,
}
