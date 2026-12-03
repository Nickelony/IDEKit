using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;

/// <summary>Stores the options used by a semantic-tokens controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at controller construction.
/// </remarks>
public sealed record SemanticTokensControllerOptions
{
	private readonly int _maxMappedChanges = 200;
	private readonly TimeSpan _rangeDebounceDelay = TimeSpan.FromMilliseconds(150.0);

	/// <summary>
	/// The changes of the editor's text, which carry a set computed for an earlier version
	/// through the typing since; defaults to <see langword="null"/>, which applies each set to the current text.
	/// </summary>
	/// <remarks>
	/// A source states the number that names the text the set describes,
	/// or none for a text without a number. The number is the <see cref="ChangeTracker.Version"/> of this tracker
	/// when that text was current, unless <see cref="GetChangesVersion"/> maps it. A set without a number applies
	/// as the text is now. A set that the tracker cannot carry, because it does not hold the changes since its version
	/// or more than <see cref="MaxMappedChanges"/> were made, is dropped, and the tokens on show stay until a fresh
	/// set arrives.
	/// </remarks>
	public ChangeTracker? Changes { get; init; }

	/// <summary>
	/// Maps the number of a set to the <see cref="ChangeTracker.Version"/> of <see cref="Changes"/> at which the editor
	/// held that text; defaults to <see langword="null"/>, which takes the number as that version.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A host that numbers its texts in its own way, such as a document store that numbers
	/// each published text, gives a language-server provider that number with the text. The host records the version
	/// of <see cref="Changes"/> that the editor had when it handed over each number, and the function answers with it.
	/// </para>
	/// <para>
	/// The function returns <see langword="null"/> for a number it did not record, and the controller
	/// then drops the set. It runs on the dispatcher thread when a set arrives, so it returns quickly
	/// and does not throw.
	/// </para>
	/// </remarks>
	public Func<long, long?>? GetChangesVersion { get; init; }

	/// <summary>The most changes that a set is carried through, past which it is dropped; defaults to 200.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	public int MaxMappedChanges
	{
		get => _maxMappedChanges;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			_maxMappedChanges = value;
		}
	}

	/// <summary>
	/// Asks the source for the tokens of a range of the text,
	/// or <see langword="null"/> to ask for nothing; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The controller calls it on the dispatcher thread with the lines on show once the text and the viewport
	/// stay unchanged for <see cref="RangeDebounceDelay"/>, and when the first lines are laid out. A redraw that shows
	/// the same lines of the same text, such as the one a pushed set causes, asks for nothing. The answer reaches
	/// the controller through the source, as the answer for the whole document does, so the range comes first
	/// and the whole document follows when the source refreshes it.
	/// </para>
	/// <para>
	/// A request that a newer one supersedes is canceled through its token. A failure of the task keeps
	/// the tokens on show, because the refresh of the whole document covers what the range would have colored.
	/// </para>
	/// </remarks>
	public Func<TextRange, CancellationToken, Task>? RequestRangeAsync { get; init; }

	/// <summary>
	/// How long the text and the viewport must stay unchanged before the controller asks for the lines on show;
	/// defaults to 150 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every edit and every scroll restarts the delay, so typing and scrolling ask once, after the last change.
	/// </remarks>
	public TimeSpan RangeDebounceDelay
	{
		get => _rangeDebounceDelay;
		init => _rangeDebounceDelay = NumericValidation.ValidateNonNegative(value, nameof(RangeDebounceDelay));
	}

	/// <summary>The options a controller uses when the host passes none.</summary>
	public static SemanticTokensControllerOptions Default { get; } = new();
}
