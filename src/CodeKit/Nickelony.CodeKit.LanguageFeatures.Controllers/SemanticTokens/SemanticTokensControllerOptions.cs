using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;

/// <summary>Stores the options used by a semantic-tokens controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression; each option validates itself when assigned,
/// so an invalid value fails at the offending expression rather than at controller construction.
/// </remarks>
public sealed record SemanticTokensControllerOptions
{
	private readonly int _maxCarriedChanges = 200;
	private readonly TimeSpan _rangeSettleDelay = TimeSpan.FromMilliseconds(150.0);

	/// <summary>
	/// The changes of the editor's text, which carry a set computed for an earlier version of the text
	/// through the typing since; defaults to <see langword="null"/>, which applies every set as the text is now.
	/// </summary>
	/// <remarks>
	/// The version that a source stamps on a set is one more than the <see cref="ChangeTracker.Version"/> of this tracker when the text
	/// the set describes was current, because <c>0</c> stands for a source that numbers no document: a host states that number as the document
	/// version when it gives the source the text. A set stamped <c>0</c> applies as the text is now. A set that the tracker cannot carry,
	/// because it does not hold the changes since its version or more than <see cref="MaxCarriedChanges"/> were made, is dropped, and the tokens
	/// on show stay until a fresh set arrives.
	/// </remarks>
	public ChangeTracker? Changes { get; init; }

	/// <summary>The most changes that a set is carried through, past which it is dropped; defaults to 200.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	public int MaxCarriedChanges
	{
		get => _maxCarriedChanges;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			_maxCarriedChanges = value;
		}
	}

	/// <summary>
	/// Asks the source for the tokens of a range of the text, or <see langword="null"/> to ask for nothing; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The controller calls it on the dispatcher thread with the lines on show once the text and the viewport stay
	/// unchanged for <see cref="RangeSettleDelay"/>, and when the first lines are laid out. The answer reaches the controller through the source,
	/// as the answer for the whole document does, so the range comes first and the whole document follows when the source refreshes it.
	/// </para>
	/// <para>
	/// A request that a newer one supersedes is canceled through its token. A failure of the task keeps the tokens on show, because the refresh
	/// of the whole document covers what the range would have colored.
	/// </para>
	/// </remarks>
	public Func<TextRange, CancellationToken, Task>? RequestRangeAsync { get; init; }

	/// <summary>
	/// How long the text and the viewport must stay unchanged before the controller asks for the lines on show; defaults to 150 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every edit and every scroll restarts the delay, so typing and scrolling ask once, after the last change.
	/// </remarks>
	public TimeSpan RangeSettleDelay
	{
		get => _rangeSettleDelay;
		init => _rangeSettleDelay = NumericValidation.NonNegative(value, nameof(RangeSettleDelay));
	}

	/// <summary>The options a controller uses when the host passes none.</summary>
	public static SemanticTokensControllerOptions Default { get; } = new();
}
