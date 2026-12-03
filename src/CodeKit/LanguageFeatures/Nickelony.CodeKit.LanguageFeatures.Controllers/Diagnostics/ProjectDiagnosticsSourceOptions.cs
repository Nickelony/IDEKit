using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;

/// <summary>Stores the options used by a project diagnostics source.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at source construction.
/// </remarks>
public sealed record ProjectDiagnosticsSourceOptions
{
	private readonly TimeSpan _debounceDelay = TimeSpan.FromMilliseconds(500.0);

	/// <summary>
	/// How long the project must stay unchanged after a reported change
	/// before the source analyzes it; defaults to 500 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every reported change restarts the delay, so typing analyzes once, after the last keystroke.
	/// </remarks>
	public TimeSpan DebounceDelay
	{
		get => _debounceDelay;
		init => _debounceDelay = NumericValidation.ValidateNonNegative(value, nameof(DebounceDelay));
	}

	/// <summary>The options with every property at its documented default.</summary>
	public static ProjectDiagnosticsSourceOptions Default { get; } = new();
}
