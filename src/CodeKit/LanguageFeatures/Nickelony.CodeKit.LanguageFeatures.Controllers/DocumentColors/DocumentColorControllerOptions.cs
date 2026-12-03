using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentColors;

/// <summary>Stores the options used by a document color controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at controller construction.
/// </remarks>
public sealed record DocumentColorControllerOptions
{
	private readonly TimeSpan _debounceDelay = TimeSpan.FromMilliseconds(300.0);

	/// <summary>
	/// How long the text must stay unchanged before the controller asks for the colors; defaults to 300 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every edit restarts the delay, so typing asks once, after the last edit.
	/// </remarks>
	public TimeSpan DebounceDelay
	{
		get => _debounceDelay;
		init => _debounceDelay = NumericValidation.ValidateNonNegative(value, nameof(DebounceDelay));
	}

	/// <summary>
	/// The provider that lists the ways to write a color, or <see langword="null"/> to ask the color provider
	/// when it implements <see cref="IColorPresentationProvider"/>; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A host that keeps the colors and the presentations in separate providers sets it, and it wins over the color
	/// provider even when that one implements the interface.
	/// </remarks>
	public IColorPresentationProvider? PresentationProvider { get; init; }

	/// <summary>The options a controller uses when the host passes none.</summary>
	public static DocumentColorControllerOptions Default { get; } = new();
}
