using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;

/// <summary>Stores the options used by a folding controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at controller construction.
/// </remarks>
public sealed record FoldingControllerOptions
{
	private readonly TimeSpan _debounceDelay = TimeSpan.FromMilliseconds(300.0);

	/// <summary>
	/// How long the text must stay unchanged after an edit before the controller asks for the folding ranges;
	/// defaults to 300 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every edit restarts the delay, so typing asks once, after the last keystroke.
	/// </remarks>
	public TimeSpan DebounceDelay
	{
		get => _debounceDelay;
		init => _debounceDelay = NumericValidation.ValidateNonNegative(value, nameof(DebounceDelay));
	}

	/// <summary>The options with every property at its documented default.</summary>
	public static FoldingControllerOptions Default { get; } = new();
}
