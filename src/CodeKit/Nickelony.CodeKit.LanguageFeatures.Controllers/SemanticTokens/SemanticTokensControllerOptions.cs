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
	/// A source stamps a set with one more than the number that names the text the set describes, because <c>0</c> stands
	/// for a text without a number. The number is the <see cref="ChangeTracker.Version"/> of this tracker when that text was current,
	/// unless <see cref="ChangesVersionOf"/> maps it. A set stamped <c>0</c> applies as the text is now. A set that the tracker cannot carry,
	/// because it does not hold the changes since its version or more than <see cref="MaxCarriedChanges"/> were made, is dropped, and the tokens
	/// on show stay until a fresh set arrives.
	/// </remarks>
	public ChangeTracker? Changes { get; init; }

	/// <summary>
	/// Maps the number that names the text of a set to the <see cref="ChangeTracker.Version"/> of <see cref="Changes"/> at which the editor
	/// held that text, or <see langword="null"/> when the number is that version already; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A host that numbers its texts in its own way, such as a document store that numbers each published text, gives a language-server
	/// provider that number with the text. The host records the version of <see cref="Changes"/> that the editor had when it handed over each number,
	/// and the function answers with it.
	/// </para>
	/// <para>
	/// The function returns <see langword="null"/> for a number it did not record, and the controller then drops the set. It runs on the dispatcher
	/// thread when a set arrives, so it returns quickly and does not throw.
	/// </para>
	/// </remarks>
	public Func<long, long?>? ChangesVersionOf { get; init; }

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
	/// The controller calls it on the dispatcher thread with the lines on show once the text
	/// and the viewport stay unchanged for <see cref="RangeSettleDelay"/>, and when the first lines are laid out. A redraw that shows the same lines
	/// of the same text, such as the one a pushed set causes, asks for nothing. The answer reaches the controller through the source, as the answer
	/// for the whole document does, so the range comes first and the whole document follows when the source refreshes it.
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
