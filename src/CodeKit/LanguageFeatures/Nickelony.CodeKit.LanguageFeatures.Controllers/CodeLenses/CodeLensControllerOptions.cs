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
	private readonly TimeSpan _settleDelay = TimeSpan.FromMilliseconds(500.0);
	private readonly int _resolveParallelism = 4;

	/// <summary>
	/// How long the text must stay unchanged after an edit before the controller asks for the lenses;
	/// defaults to 500 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every edit restarts the delay, so typing asks once, after the last keystroke.
	/// </remarks>
	public TimeSpan SettleDelay
	{
		get => _settleDelay;
		init => _settleDelay = NumericValidation.NonNegative(value, nameof(SettleDelay));
	}

	/// <summary>How many lenses the controller asks the provider to resolve at once; defaults to 4.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is less than 1.</exception>
	public int ResolveParallelism
	{
		get => _resolveParallelism;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_resolveParallelism = value;
		}
	}

	/// <summary>The options a controller uses when the host passes none.</summary>
	public static CodeLensControllerOptions Default { get; } = new();
}
