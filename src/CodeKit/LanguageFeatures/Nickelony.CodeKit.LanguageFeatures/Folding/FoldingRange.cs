namespace Nickelony.CodeKit.LanguageFeatures.Folding;

/// <summary>Describes one region of a document that an editor can fold, by the lines it covers.</summary>
/// <remarks>
/// <para>
/// Folding the range hides the lines after <see cref="StartLine"/> through <see cref="EndLine"/>, so the start line
/// stays visible and shows <see cref="CollapsedText"/> after its text. The range addresses whole lines, as a client
/// that advertises <c>lineFoldingOnly</c> does.
/// </para>
/// <para>
/// A range whose end line is its start line hides no line, and an editor drops it. Ranges may nest, and an editor drops
/// a range that crosses another or starts on the line of an earlier one.
/// </para>
/// </remarks>
public sealed record FoldingRange
{
	private readonly FoldingRangeKind _kind = FoldingRangeKind.None;

	/// <param name="startLine">The zero-based index of the line that stays visible when the range is folded.</param>
	/// <param name="endLine">
	/// The zero-based index of the last line of the range, which the fold hides unless it is <paramref name="startLine"/>.
	/// </param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="startLine"/> is negative,
	/// or <paramref name="endLine"/> is less than <paramref name="startLine"/>.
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

	/// <summary>
	/// The zero-based index of the last line of the range, which the fold hides unless it is <see cref="StartLine"/>.
	/// </summary>
	public int EndLine { get; }

	/// <summary>What the range hides; <see cref="FoldingRangeKind.None"/> when it has no kind.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public FoldingRangeKind Kind
	{
		get => _kind;
		init => _kind = value ?? throw new ArgumentNullException(nameof(Kind));
	}

	/// <summary>
	/// The text that stands in for the hidden lines, or <see langword="null"/> or empty for the editor's
	/// own placeholder.
	/// </summary>
	public string? CollapsedText { get; init; }
}
