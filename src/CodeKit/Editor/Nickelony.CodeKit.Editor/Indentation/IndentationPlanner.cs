using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// Plans the edits that convert the leading whitespace of every line of a snapshot between spaces and tabs.
/// </summary>
/// <remarks>
/// Each plan holds one edit per line whose leading whitespace changes, and an edit replaces that whitespace
/// and nothing else, so the content and the line terminator of a line never change. The plans apply the rules
/// of <see cref="WhitespaceOperations"/> to a snapshot without copying its text, so a binding applies them to an editor
/// document as one batch. A size above <see cref="IndentationOperations.MaxSize"/> is rejected, and a plan
/// for a snapshot that needs no change is empty. A plan with <see cref="IndentationConversionOptions"/> also leaves
/// the lines inside a literal alone, and refuses a conversion that could change a block of a language whose blocks
/// are its indentation.
/// </remarks>
public static class IndentationPlanner
{
	/// <summary>Plans the conversion of the leading tabs of every line to spaces.</summary>
	/// <param name="snapshot">The text to plan against.</param>
	/// <param name="tabSize">The number of spaces per tab stop.</param>
	/// <returns>One edit per line that has a tab in its leading whitespace, in line order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="tabSize"/> is less than or equal to zero or greater
	/// than <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	public static IReadOnlyList<TextIncrementalEdit> PlanToSpaces(ITextSnapshot snapshot, int tabSize)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		LeadingIndentation.ValidateSize(tabSize);

		return Plan(snapshot, conversion: static (indentation, size, _) => LeadingIndentation.ToSpaces(indentation, size), size: tabSize, newSize: 0);
	}

	/// <summary>
	/// Plans the conversion of the leading tabs of every line to spaces, leaving the lines of a literal alone.
	/// </summary>
	/// <param name="snapshot">The text to plan against.</param>
	/// <param name="tabSize">The number of spaces per tab stop.</param>
	/// <param name="options">The lines to leave alone and the blocks to protect.</param>
	/// <returns>
	/// One edit per line that has a tab in its leading whitespace and is no literal line, in line order,
	/// with the number of literal lines that were left; no edit, and the line of the block at risk, when the conversion
	/// is refused.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="snapshot"/> or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="tabSize"/> is less than or equal to zero or greater
	/// than <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	public static IndentationConversionPlan PlanToSpaces(ITextSnapshot snapshot, int tabSize, IndentationConversionOptions options)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(options);

		LeadingIndentation.ValidateSize(tabSize);

		return Plan(
			snapshot,
			conversion: static (indentation, size, _) => LeadingIndentation.ToSpaces(indentation, size),
			size: tabSize,
			newSize: 0,
			options,
			toTabs: false
		);
	}

	/// <summary>
	/// Plans the conversion of the leading groups of spaces that fill a tab stop of every line to tabs.
	/// </summary>
	/// <param name="snapshot">The text to plan against.</param>
	/// <param name="tabSize">The number of spaces per tab stop.</param>
	/// <returns>One edit per line whose leading spaces reach a tab stop, in line order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="tabSize"/> is less than or equal to zero or greater
	/// than <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	public static IReadOnlyList<TextIncrementalEdit> PlanToTabs(ITextSnapshot snapshot, int tabSize)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		LeadingIndentation.ValidateSize(tabSize);

		return Plan(snapshot, conversion: static (indentation, size, _) => LeadingIndentation.ToTabs(indentation, size), size: tabSize, newSize: 0);
	}

	/// <summary>
	/// Plans the conversion of the leading groups of spaces that fill a tab stop of every line to tabs,
	/// leaving the lines of a literal alone.
	/// </summary>
	/// <param name="snapshot">The text to plan against.</param>
	/// <param name="tabSize">The number of spaces per tab stop.</param>
	/// <param name="options">The lines to leave alone and the blocks to protect.</param>
	/// <returns>
	/// One edit per line whose leading spaces reach a tab stop and that is no literal line, in line order,
	/// with the number of literal lines that were left; no edit, and the line of the block at risk, when the conversion
	/// is refused.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="snapshot"/> or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="tabSize"/> is less than or equal to zero or greater
	/// than <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	public static IndentationConversionPlan PlanToTabs(ITextSnapshot snapshot, int tabSize, IndentationConversionOptions options)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(options);

		LeadingIndentation.ValidateSize(tabSize);

		return Plan(
			snapshot,
			conversion: static (indentation, size, _) => LeadingIndentation.ToTabs(indentation, size),
			size: tabSize,
			newSize: 0,
			options,
			toTabs: true
		);
	}

	/// <summary>Plans the change of the number of spaces of one indentation level.</summary>
	/// <returns>One edit per line whose space indentation changes, in line order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="currentSize"/> or <paramref name="newSize"/> is less than or equal to zero or greater
	/// than <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	/// <remarks>
	/// A line whose leading whitespace holds a tab has no edit, and a remainder that is not a whole level is kept,
	/// as <see cref="WhitespaceOperations.ResizeIndentation"/> describes.
	/// </remarks>
	public static IReadOnlyList<TextIncrementalEdit> PlanResize(ITextSnapshot snapshot, int currentSize, int newSize)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		LeadingIndentation.ValidateSize(currentSize);
		LeadingIndentation.ValidateSize(newSize);

		return Plan(
			snapshot,
			conversion: static (indentation, size, resized) => LeadingIndentation.Resize(indentation, size, resized),
			size: currentSize,
			newSize
		);
	}

	/// <summary>
	/// Plans the change of the number of spaces of one indentation level, leaving the lines of a literal alone.
	/// </summary>
	/// <param name="snapshot">The text to plan against.</param>
	/// <param name="currentSize">The number of spaces of one level in the text.</param>
	/// <param name="newSize">The number of spaces of one level after the plan.</param>
	/// <param name="options">
	/// The lines to leave alone; <see cref="IndentationConversionOptions.BlockWords"/> does not apply to a resize.
	/// </param>
	/// <returns>
	/// One edit per line whose space indentation changes and that is no literal line, in line order, with the number
	/// of literal lines that were left.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="snapshot"/> or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="currentSize"/> or <paramref name="newSize"/> is less than or equal to zero or greater
	/// than <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	public static IndentationConversionPlan PlanResize(ITextSnapshot snapshot, int currentSize, int newSize, IndentationConversionOptions options)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(options);

		LeadingIndentation.ValidateSize(currentSize);
		LeadingIndentation.ValidateSize(newSize);

		return Plan(
			snapshot,
			conversion: static (indentation, size, resized) => LeadingIndentation.Resize(indentation, size, resized),
			size: currentSize,
			newSize,
			options,
			toTabs: null
		);
	}

	private delegate string? IndentationConversion(ReadOnlySpan<char> indentation, int size, int newSize);

	private static IReadOnlyList<TextIncrementalEdit> Plan(ITextSnapshot snapshot, IndentationConversion conversion, int size, int newSize) =>
		Plan(snapshot, conversion, size, newSize, options: IndentationConversionOptions.Default, toTabs: null).Edits;

	// A way of null is a resize, which scales the levels together and so changes no block.
	private static IndentationConversionPlan Plan(
		ITextSnapshot snapshot,
		IndentationConversion conversion,
		int size,
		int newSize,
		IndentationConversionOptions options,
		bool? toTabs
	)
	{
		if (
			toTabs is { } way
			&& options.BlockWords is { } blockWords
			&& IndentationBlockProbe.FindFirstLineNumber(
				snapshot,
				tabSize: size,
				toTabs: way,
				literalLineNumbers: options.LiteralLineNumbers,
				blockWords
			)
				is { } riskLineNumber
		)
		{
			return new IndentationConversionPlan([], KeptLineCount: 0, riskLineNumber);
		}

		List<TextIncrementalEdit> edits = [];
		int kept = 0;

		foreach (ITextLine line in snapshot.Lines)
		{
			int indentLength = 0;

			while (indentLength < line.Length && WhitespaceScan.IsSpaceOrTab(snapshot.GetCharAt(line.Offset + indentLength)))
				indentLength++;

			if (indentLength == 0)
				continue;

			string? converted = conversion(snapshot.GetText(line.Offset, indentLength), size, newSize);

			if (converted is null)
				continue;

			if (options.LiteralLineNumbers.Contains(line.LineNumber))
				kept++;
			else
				edits.Add(new TextIncrementalEdit(new TextRange(line.Offset, indentLength), converted));
		}

		return new IndentationConversionPlan(edits, kept);
	}
}
