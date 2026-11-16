namespace Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;

/// <summary>Stores the options used by a sticky-scroll controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at controller construction.
/// </remarks>
public sealed record StickyScrollControllerOptions
{
	private readonly int _maxLines = 5;

	/// <summary>
	/// The most header lines the controller pins; defaults to 5, and the outermost scopes win when more apply.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not positive.</exception>
	public int MaxLines
	{
		get => _maxLines;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxLines));
			_maxLines = value;
		}
	}

	/// <summary>The options with every member at its default.</summary>
	public static StickyScrollControllerOptions Default { get; } = new();
}
