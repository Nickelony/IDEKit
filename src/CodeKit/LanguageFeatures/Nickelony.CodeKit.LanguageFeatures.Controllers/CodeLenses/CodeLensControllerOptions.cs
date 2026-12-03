using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeLenses;

/// <summary>Stores the options used by a code lens controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at controller construction.
/// </remarks>
public sealed record CodeLensControllerOptions
{
	private readonly TimeSpan _debounceDelay = TimeSpan.FromMilliseconds(500.0);
	private readonly int _maxConcurrentResolves = 4;

	/// <summary>
	/// How long the text and the viewport must stay unchanged before the controller asks for the lenses and resolves
	/// the ones that scrolled into view; defaults to 500 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every edit restarts the delay, so typing asks once, after the last keystroke, and every scroll restarts
	/// the delay of the resolve calls, so scrolling resolves once, after the last change of the view.
	/// </remarks>
	public TimeSpan DebounceDelay
	{
		get => _debounceDelay;
		init => _debounceDelay = NumericValidation.ValidateNonNegative(value, nameof(DebounceDelay));
	}

	/// <summary>How many lenses the controller asks the provider to resolve at once; defaults to 4.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is less than 1.</exception>
	public int MaxConcurrentResolves
	{
		get => _maxConcurrentResolves;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_maxConcurrentResolves = value;
		}
	}

	/// <summary>The options a controller uses when the host passes none.</summary>
	public static CodeLensControllerOptions Default { get; } = new();
}
