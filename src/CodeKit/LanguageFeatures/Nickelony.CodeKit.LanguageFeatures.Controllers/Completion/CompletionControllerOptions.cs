using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

/// <summary>
/// Stores the request timing, the trigger policy and the reaction to an empty answer used
/// by a <see cref="CompletionController"/>.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at controller construction. The record carries request behavior only: the presenter that shows the popup
/// reads the popup geometry (<see cref="CompletionPopupOptions"/>, which sits beside this record), the tooltip delay
/// and the commit-character setting, and an editor binding carries them in its presentation options.
/// </remarks>
public sealed record CompletionControllerOptions
{
	private readonly TimeSpan _requestDebounceDelay = TimeSpan.FromMilliseconds(120.0);

	private readonly CompletionTriggerPolicy _triggers = CompletionTriggerPolicy.Default;

	/// <summary>The debounce delay before a scheduled completion request runs; defaults to 120 milliseconds.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// The debounce collapses a burst of keystrokes into one provider round trip; a host can lower the delay
	/// for a snappier popup at the cost of more requests.
	/// </remarks>
	public TimeSpan RequestDebounceDelay
	{
		get => _requestDebounceDelay;
		init => _requestDebounceDelay = NumericValidation.NonNegative(value, nameof(RequestDebounceDelay));
	}

	/// <summary>
	/// The rule that decides which typed characters open completion;
	/// defaults to <see cref="CompletionTriggerPolicy.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A host that starts every request itself sets <see cref="CompletionTriggerPolicy.Manual"/>; one that turns typing
	/// triggers off at run time answers <see cref="CompletionScopes.None"/> from the controller's scope hook.
	/// </remarks>
	public CompletionTriggerPolicy Triggers
	{
		get => _triggers;
		init => _triggers = value ?? throw new ArgumentNullException(nameof(Triggers));
	}

	/// <summary>
	/// Whether an accepted answer without items closes an open completion popup; defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// A popup that keeps the items of an earlier position commits the wrong text, because a later
	/// request at another position, such as after a trigger character, can find nothing while the popup still lists
	/// the items of the earlier answer. A host that wants the popup to stay sets <see langword="false"/>. A failed,
	/// canceled or superseded request leave the popup as it is under either setting, and so does an answer
	/// whose items the word filtered out (<see cref="CompletionSessionDirective.NoMatches"/>), unless the presenter
	/// does not filter its list, which it then closes.
	/// </remarks>
	public bool ClosesOnEmptyAnswer { get; init; } = true;

	/// <summary>The options with every property at its documented default.</summary>
	public static CompletionControllerOptions Default { get; } = new();
}
