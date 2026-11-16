using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.InlineValues;

/// <summary>
/// Represents a value that a debugger holds for a piece of the source, which an editor draws at the end of the line.
/// </summary>
/// <remarks>
/// A value is drawn but not part of the text. The range anchors the value to the source it describes, so an edit moves
/// the value with that source.
/// </remarks>
public sealed record InlineValue
{
	/// <param name="range">
	/// The span of the source the value describes, in the text of the request, whose offsets are zero-based
	/// UTF-16 code units. An editor draws the value on the line where the range starts.
	/// </param>
	/// <param name="kind">How the value gets its text.</param>
	/// <param name="text">
	/// For <see cref="InlineValueKind.Text"/>, the text to show; for <see cref="InlineValueKind.VariableLookup"/>,
	/// the name of the variable; and for <see cref="InlineValueKind.EvaluatableExpression"/>, the expression.
	/// </param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not defined.</exception>
	/// <exception cref="ArgumentException"><paramref name="text"/> is empty.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	public InlineValue(TextRange range, InlineValueKind kind, string text)
	{
		ArgumentException.ThrowIfNullOrEmpty(text);

		if (!Enum.IsDefined(kind))
			throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value kind is not defined.");

		Range = range;
		Kind = kind;
		Text = text;
	}

	/// <summary>The span of the source the value describes.</summary>
	public TextRange Range { get; }

	/// <summary>How the value gets its text.</summary>
	public InlineValueKind Kind { get; }

	/// <summary>
	/// The text to show, the name to look up, or the expression to evaluate, as <see cref="Kind"/> says.
	/// </summary>
	public string Text { get; }

	/// <summary>
	/// Whether a lookup distinguishes letter case; it matters only for <see cref="InlineValueKind.VariableLookup"/>.
	/// </summary>
	public bool IsCaseSensitive { get; init; }
}
