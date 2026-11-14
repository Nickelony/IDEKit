namespace Nickelony.CodeKit.Documents.Views.Drafts;

/// <summary>Holds the timing choice of a <see cref="DocumentDraftSynchronizer"/>.</summary>
public sealed record DocumentDraftSynchronizerOptions
{
	private readonly TimeSpan _writeDelay = TimeSpan.FromSeconds(1);

	/// <summary>The options with a quiet period of one second.</summary>
	public static DocumentDraftSynchronizerOptions Default { get; } = new();

	/// <summary>How long a document must stay unchanged before its draft is written; one second by default.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
	/// <remarks>
	/// A shorter delay loses less typing to a crash and writes more often. A zero delay writes after every change.
	/// </remarks>
	public TimeSpan WriteDelay
	{
		get => _writeDelay;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
			_writeDelay = value;
		}
	}
}
