using Microsoft.CodeAnalysis.Text;
using Nickelony.CodeKit.Text.Editing;
using RoslynTextChange = Microsoft.CodeAnalysis.Text.TextChange;

namespace Nickelony.CodeKit.Text.Roslyn;

/// <summary>Converts between the text types of the Roslyn compiler platform and the text model of the editor.</summary>
/// <remarks>
/// <para>
/// A span and a change address offsets,
/// as <see cref="TextRange"/> and <see cref="TextIncrementalEdit"/> do, so they convert without the text.
/// A line position does not: Roslyn also ends a line at U+0085, U+2028, and U+2029, not only at a line feed,
/// a carriage return, or their pair. Its line numbers therefore differ from a host's, which counts only the line feed,
/// the carriage return, and their pair, as soon as a document holds one of the three extra characters. A line position
/// converts through the offset of the <see cref="SourceText"/> it was counted in, and the <see cref="TextLineMap"/>
/// gives the other side its own numbers.
/// </para>
/// <para>
/// Both sides count a character as one UTF-16 code unit.
/// </para>
/// </remarks>
public static class RoslynTextConversion
{
	/// <summary>Converts a Roslyn span into an offset range.</summary>
	/// <param name="span">The span to convert.</param>
	/// <returns>The range with the same start and length.</returns>
	public static TextRange ToTextRange(TextSpan span) => new(span.Start, span.Length);

	/// <summary>Converts an offset range into a Roslyn span.</summary>
	/// <param name="range">The range to convert.</param>
	/// <returns>The span with the same start and length.</returns>
	public static TextSpan ToTextSpan(TextRange range) => new(range.Offset, range.Length);

	/// <summary>Converts a Roslyn change into an edit.</summary>
	/// <param name="change">The change to convert.</param>
	/// <returns>The edit, whose replacement text is empty for a change that deletes its span.</returns>
	public static TextIncrementalEdit ToTextIncrementalEdit(RoslynTextChange change) => new(ToTextRange(change.Span), change.NewText ?? string.Empty);

	/// <summary>Converts an edit into a Roslyn change.</summary>
	/// <param name="edit">The edit to convert.</param>
	/// <returns>The change, whose replacement text is empty for a <see langword="default"/> edit.</returns>
	public static RoslynTextChange ToTextChange(TextIncrementalEdit edit) => new(ToTextSpan(edit.Range), edit.NewText ?? string.Empty);

	/// <summary>Converts a Roslyn line position into a position that the host's line map numbers.</summary>
	/// <param name="position">The line position, counted in <paramref name="source"/>.</param>
	/// <param name="source">The text that Roslyn counted the position in.</param>
	/// <param name="lineMap">The line map of the same text, which numbers its lines as the host does.</param>
	/// <returns>The position in the numbering of <paramref name="lineMap"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/> or <paramref name="lineMap"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The line of <paramref name="position"/> is past the last line of <paramref name="source"/>, or its character
	/// is past the end of its line.
	/// </exception>
	/// <remarks>
	/// Roslyn carries a character past the end of its line over to a following line, so the conversion
	/// checks the character itself. A character inside the line break of its line, such as between the CR and the LF
	/// of a CRLF pair, is a position Roslyn reports, and converts.
	/// </remarks>
	public static TextPosition ToTextPosition(LinePosition position, SourceText source, TextLineMap lineMap)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(lineMap);

		TextLine line = source.Lines[position.Line];
		int offset = line.Start + position.Character;

		if (offset > Math.Max(line.End, line.EndIncludingLineBreak - 1))
			throw new ArgumentOutOfRangeException(nameof(position), position, "The character is past the end of its line.");

		return lineMap.GetPosition(offset);
	}

	/// <summary>Converts a position of the host's line map into a Roslyn line position.</summary>
	/// <param name="position">The position, counted in <paramref name="lineMap"/>, which clamps it to the text.</param>
	/// <param name="lineMap">The line map of the text, which numbers its lines as the host does.</param>
	/// <param name="source">The same text, in which Roslyn counts the result.</param>
	/// <returns>The line position in the numbering of <paramref name="source"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="lineMap"/> or <paramref name="source"/> is <see langword="null"/>.
	/// </exception>
	public static LinePosition ToLinePosition(TextPosition position, TextLineMap lineMap, SourceText source)
	{
		ArgumentNullException.ThrowIfNull(lineMap);
		ArgumentNullException.ThrowIfNull(source);

		return source.Lines.GetLinePosition(lineMap.GetOffset(position));
	}

	/// <summary>Converts a Roslyn line position span into a range that the host's line map numbers.</summary>
	/// <param name="span">The span, counted in <paramref name="source"/>.</param>
	/// <param name="source">The text that Roslyn counted the span in.</param>
	/// <param name="lineMap">The line map of the same text, which numbers its lines as the host does.</param>
	/// <returns>The range in the numbering of <paramref name="lineMap"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/> or <paramref name="lineMap"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// An end of <paramref name="span"/> lies outside <paramref name="source"/>,
	/// as <see cref="ToTextPosition"/> defines it.
	/// </exception>
	public static TextPositionRange ToTextPositionRange(LinePositionSpan span, SourceText source, TextLineMap lineMap) =>
		new(ToTextPosition(span.Start, source, lineMap), ToTextPosition(span.End, source, lineMap));

	/// <summary>Converts a range of the host's line map into a Roslyn line position span.</summary>
	/// <param name="range">The range, counted in <paramref name="lineMap"/>.</param>
	/// <param name="lineMap">The line map of the text, which numbers its lines as the host does.</param>
	/// <param name="source">The same text, in which Roslyn counts the result.</param>
	/// <returns>The span in the numbering of <paramref name="source"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="lineMap"/> or <paramref name="source"/> is <see langword="null"/>.
	/// </exception>
	public static LinePositionSpan ToLinePositionSpan(TextPositionRange range, TextLineMap lineMap, SourceText source) =>
		new(ToLinePosition(range.Start, lineMap, source), ToLinePosition(range.End, lineMap, source));
}
