using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.InlineValues;

/// <summary>Stores the options used by an inline value controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at controller construction.
/// </remarks>
public sealed record InlineValueControllerOptions
{
	private readonly TimeSpan _debounceDelay = TimeSpan.FromMilliseconds(300.0);

	/// <summary>
	/// How long the text and the viewport must stay unchanged before the controller asks for the values;
	/// defaults to 300 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every edit and every scroll restarts the delay, so typing and scrolling ask once, after the last change.
	/// </remarks>
	public TimeSpan DebounceDelay
	{
		get => _debounceDelay;
		init => _debounceDelay = NumericValidation.ValidateNonNegative(value, nameof(DebounceDelay));
	}

	/// <summary>The options a controller uses when the host passes none.</summary>
	public static InlineValueControllerOptions Default { get; } = new();
}
