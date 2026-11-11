using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>Plans the text that continues a comment on the line that Enter adds below it.</summary>
/// <remarks>
/// <para>
/// A line that is a comment by itself continues with its own marker: the line-comment delimiter, any repeats of its last character such as the third
/// slash of <c>///</c>, and the whitespace that followed it. A comment line with no text after its marker ends the comment, so a second Enter
/// does not add another empty one, and a comment that trails code does not continue.
/// </para>
/// <para>
/// A block comment in the <c>/*</c> and <c>*/</c> style continues with a star: the line that opens the comment adds <c>" * "</c>, and a line
/// that starts with a star adds <c>"* "</c> under it, until the line that closes the comment. Any other block comment style continues with nothing.
/// </para>
/// </remarks>
internal static class CommentContinuationPlanner
{
	/// <summary>Tries to plan the continuation of the comment that a line holds.</summary>
	/// <param name="previousLineText">The text of the line above the new line, up to the caret that Enter split it at.</param>
	/// <param name="syntax">The comment syntax of the language.</param>
	/// <param name="continuation">
	/// The text that follows the indentation of the new line when the method returns <see langword="true"/>; otherwise, <see langword="null"/>.
	/// </param>
	/// <returns><see langword="true"/> when the new line continues a comment; otherwise, <see langword="false"/>.</returns>
	internal static bool TryPlan(string previousLineText, CommentSyntax syntax, [NotNullWhen(true)] out string? continuation)
	{
		int indentation = LineTextOperations.GetLeadingWhitespaceLength(previousLineText);
		ReadOnlySpan<char> content = previousLineText.AsSpan(indentation);

		// A line that opens a block comment is no line comment, even when the opener begins with the line delimiter, as the Lua opener does.
		continuation =
			syntax.BlockComments is { } block && content.StartsWith(block.Open, StringComparison.Ordinal)
				? FindBlockContinuation(content, block)
				: FindLineContinuation(content, syntax.LineCommentDelimiter) ?? FindBlockContinuation(content, syntax.BlockComments);

		return continuation is not null;
	}

	private static string? FindLineContinuation(ReadOnlySpan<char> content, string? delimiter)
	{
		if (string.IsNullOrEmpty(delimiter) || !content.StartsWith(delimiter, StringComparison.Ordinal))
			return null;

		int markerLength = delimiter.Length;

		while (markerLength < content.Length && content[markerLength] == delimiter[^1])
			markerLength++;

		int textStart = markerLength;

		while (textStart < content.Length && content[textStart] is ' ' or '\t')
			textStart++;

		// A comment line with nothing after its marker has no text to continue.
		return textStart == content.Length ? null : content[..textStart].ToString();
	}

	private static string? FindBlockContinuation(ReadOnlySpan<char> content, BlockCommentSyntax? block)
	{
		if (block is not { } syntax || !IsStarStyle(syntax))
			return null;

		if (content.StartsWith(syntax.Open, StringComparison.Ordinal))
			return content[syntax.Open.Length..].Contains(syntax.Close, StringComparison.Ordinal) ? null : " * ";

		bool isStarLine = content.Length > 0 && content[0] == '*' && (content.Length == 1 || content[1] == ' ') && !content.StartsWith(syntax.Close, StringComparison.Ordinal);

		return isStarLine && !content.Contains(syntax.Close, StringComparison.Ordinal) ? "* " : null;
	}

	/// <summary>Determines whether the block comment is the <c>/*</c> and <c>*/</c> style, whose lines carry a star.</summary>
	private static bool IsStarStyle(BlockCommentSyntax block) =>
		block.Open.Length == 2 && block.Open[1] == '*' && block.Close.Length == 2 && block.Close[0] == '*' && block.Close[1] == block.Open[0];
}
