using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;

/// <summary>Stores the options used by a document highlight controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at controller construction.
/// </remarks>
public sealed record DocumentHighlightControllerOptions
{
	private readonly TimeSpan _debounceDelay = TimeSpan.FromMilliseconds(250.0);

	/// <summary>
	/// How long the caret must rest after it moved or the text changed before the controller asks for the occurrences;
	/// defaults to 250 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every caret move and every edit restarts the delay, so a caret that travels
	/// through the text asks once, where it stops.
	/// </remarks>
	public TimeSpan DebounceDelay
	{
		get => _debounceDelay;
		init => _debounceDelay = NumericValidation.ValidateNonNegative(value, nameof(DebounceDelay));
	}

	/// <summary>The options with every property at its documented default.</summary>
	public static DocumentHighlightControllerOptions Default { get; } = new();
}
