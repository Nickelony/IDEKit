using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.InlineCompletions;

/// <summary>Stores the options used by an inline completion controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at controller construction.
/// </remarks>
public sealed record InlineCompletionControllerOptions
{
	private readonly TimeSpan _debounceDelay = TimeSpan.FromMilliseconds(250.0);

	/// <summary>
	/// How long the text must stay unchanged before the controller asks for a suggestion; defaults to 250 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every edit that the shown suggestion does not absorb restarts the delay,
	/// so typing asks once, after the last keystroke.
	/// </remarks>
	public TimeSpan DebounceDelay
	{
		get => _debounceDelay;
		init => _debounceDelay = NumericValidation.ValidateNonNegative(value, nameof(DebounceDelay));
	}

	/// <summary>The options a controller uses when the host passes none.</summary>
	public static InlineCompletionControllerOptions Default { get; } = new();
}
