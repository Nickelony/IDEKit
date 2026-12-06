using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;

/// <summary>Stores the options used by a semantic-tokens controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at controller construction. The changes of the text and the request for the lines on show are host hooks,
/// which <see cref="SemanticTokensControllerHooks"/> groups.
/// </remarks>
public sealed record SemanticTokensControllerOptions
{
	private readonly int _maxMappedChanges = 200;
	private readonly TimeSpan _rangeDebounceDelay = TimeSpan.FromMilliseconds(150.0);

	/// <summary>The most changes that a set is mapped through, past which it is dropped; defaults to 200.</summary>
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
