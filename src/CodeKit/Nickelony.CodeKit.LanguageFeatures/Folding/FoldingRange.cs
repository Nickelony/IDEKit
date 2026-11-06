namespace Nickelony.CodeKit.LanguageFeatures.Folding;

/// <summary>Describes one region of a document that an editor can fold, by the lines it covers.</summary>
/// <remarks>
/// <para>
/// Folding the range hides the lines after <see cref="StartLine"/> through <see cref="EndLine"/>, so the start line stays visible and shows
/// <see cref="CollapsedText"/> after its text. The range addresses whole lines, as a client that advertises <c>lineFoldingOnly</c> does.
/// </para>
/// <para>
/// A range whose end line is its start line hides no line, and an editor drops it. Ranges may nest, and an editor drops a range that crosses
/// another or starts on the line of an earlier one.
/// </para>
/// </remarks>
public sealed record FoldingRange
{
	private readonly FoldingRangeKind _kind;

	/// <param name="startLine">The zero-based index of the line that stays visible when the range is folded.</param>
	/// <param name="endLine">The zero-based index of the last line that the fold hides.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="startLine"/> is negative, or <paramref name="endLine"/> is less than <paramref name="startLine"/>.
	/// </exception>
	public FoldingRange(int startLine, int endLine)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(startLine);
		ArgumentOutOfRangeException.ThrowIfLessThan(endLine, startLine);

		StartLine = startLine;
		EndLine = endLine;
	}

	/// <summary>The zero-based index of the line that stays visible when the range is folded.</summary>
	public int StartLine { get; }

	/// <summary>The zero-based index of the last line that the fold hides.</summary>
	public int EndLine { get; }

	/// <summary>What the range hides; <see cref="FoldingRangeKind.None"/> when it has no kind.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined <see cref="FoldingRangeKind"/> member.</exception>
	public FoldingRangeKind Kind
	{
		get => _kind;
		init => _kind = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Kind), value, "The kind is not a defined folding kind.");
	}

	/// <summary>The text that stands in for the hidden lines, or <see langword="null"/> or empty for the editor's own placeholder.</summary>
	public string? CollapsedText { get; init; }
}
