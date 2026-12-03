using System.Text.RegularExpressions;
using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.LinkedEditing;

/// <summary>Stores the options used by a linked editing controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned, so an invalid value fails at the offending expression
/// rather than at controller construction.
/// </remarks>
public sealed record LinkedEditingControllerOptions
{
	private readonly TimeSpan _debounceDelay = TimeSpan.FromMilliseconds(150.0);
	private readonly string _defaultWordPattern = @"[\p{L}\p{N}_-]*";

	/// <summary>
	/// How long the caret must rest before the controller asks for the linked ranges; defaults to 150 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every move of the caret restarts the delay, so a run of cursor keys asks once, where the caret stops.
	/// </remarks>
	public TimeSpan DebounceDelay
	{
		get => _debounceDelay;
		init => _debounceDelay = NumericValidation.ValidateNonNegative(value, nameof(DebounceDelay));
	}

	/// <summary>
	/// The regular expression that the whole content of an edited range has to match when the provider
	/// names no pattern; defaults to <c>[\p{L}\p{N}_-]*</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is not a valid regular expression.</exception>
	/// <remarks>
	/// The default lets a name keep its letters, digits, underscores, and hyphens, and it matches empty content,
	/// so a name can be emptied while a new one is typed. An edit that leaves content that does not match
	/// ends the linking, and the document keeps what the user typed.
	/// </remarks>
	public string DefaultWordPattern
	{
		get => _defaultWordPattern;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(DefaultWordPattern));
			_defaultWordPattern = Validate(value);
		}
	}

	/// <summary>The options a controller uses when the host passes none.</summary>
	public static LinkedEditingControllerOptions Default { get; } = new();

	private static string Validate(string pattern)
	{
		try
		{
			_ = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100.0));
		}
		catch (ArgumentException exception)
		{
			throw new ArgumentException("The word pattern is not a valid regular expression.", nameof(pattern), exception);
		}

		return pattern;
	}
}
