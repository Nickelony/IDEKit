namespace Nickelony.CodeKit.Documents.Views.Autosave;

/// <summary>Holds the policy of a <see cref="DocumentAutosaver"/>: when it saves without being asked.</summary>
public sealed record DocumentAutosaveOptions
{
	private readonly TimeSpan? _idleDelay;

	/// <summary>The policy that saves when the window loses the focus and not while the user is idle.</summary>
	public static DocumentAutosaveOptions Default { get; } = new();

	/// <summary>
	/// Whether <see cref="DocumentAutosaver.HandleFocusLost"/> saves every document with unsaved changes;
	/// <see langword="true"/> by default.
	/// </summary>
	public bool SavesOnFocusLoss { get; init; } = true;

	/// <summary>
	/// How long after the last change the autosaver saves, or <see langword="null"/> (the default)
	/// to save only on a loss of the focus and when asked.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// The delay counts from the last change of the document in the store or the last edit that a view holds
	/// back and announces with <see cref="IDocumentPublishingView.Edited"/>. A view that holds edits back and raises
	/// neither starts no countdown for its typing, so it is saved on a loss of the focus and when asked.
	/// </remarks>
	public TimeSpan? IdleDelay
	{
		get => _idleDelay;
		init
		{
			if (value is { } delay)
				ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(delay, TimeSpan.Zero);

			_idleDelay = value;
		}
	}
}
