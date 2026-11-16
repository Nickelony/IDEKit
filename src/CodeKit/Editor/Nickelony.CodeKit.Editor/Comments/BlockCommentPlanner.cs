using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>Plans the toggle of a block comment around a selection or at a caret.</summary>
/// <remarks>
/// <para>
/// The planner wraps the selection in the block-comment delimiters, each followed or preceded by one space,
/// or removes the delimiters when the selection is a block comment or sits inside one. A caret with no selection
/// inside a block comment removes that comment, and a caret elsewhere inserts an empty comment with the caret
/// in its middle.
/// </para>
/// <para>
/// A syntax with no block comment falls back to the line comment: the planner toggles the selected lines
/// with their delimiters aligned, as <see cref="LineCommentPlacementMode.AtMinimumIndentation"/> describes.
/// </para>
/// </remarks>
public static class BlockCommentPlanner
{
	/// <summary>Tries to plan the toggle of a block comment.</summary>
	/// <param name="request">The toggle inputs.</param>
	/// <param name="plan">
	/// The planned edits and selection
	/// when the method returns <see langword="true"/>; otherwise, <see langword="default"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the toggle changes the text; otherwise, <see langword="false"/>, for a syntax
	/// with neither block nor line comments, or an empty text under the line comment fallback.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <see cref="BlockCommentRequest.Snapshot"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A block comment is found by scanning the whole snapshot, so a delimiter inside a string
	/// literal or a line comment starts no comment. Whitespace that the toggle adds beside a delimiter is removed
	/// again with it, but only one space on each side.
	/// </remarks>
	public static bool TryPlan(in BlockCommentRequest request, out BlockCommentPlan plan)
	{
		ITextSnapshot snapshot = request.Snapshot;
		ArgumentNullException.ThrowIfNull(snapshot);

		plan = default;

		int start = Math.Clamp(request.Selection.Offset, 0, snapshot.TextLength);
		int end = Math.Clamp(request.Selection.EndOffset, start, snapshot.TextLength);

		if (request.Syntax.BlockComments is not { } block)
			return TryPlanLineFallback(snapshot, request, selection: TextRange.FromBounds(start, end), out plan);

		string text = snapshot.GetText(0, snapshot.TextLength);

		if (FindEnclosingComment(text, syntax: request.Syntax, block, start, end) is { } comment)
		{
			plan = Unwrap(text, block, comment);
			return true;
		}

		plan = start == end ? InsertEmpty(start, block) : Wrap(start, end, block);

		return true;
	}

	private static bool TryPlanLineFallback(ITextSnapshot snapshot, in BlockCommentRequest request, TextRange selection, out BlockCommentPlan plan)
	{
		plan = default;

		var lineRequest = new LineCommentRequest(
			snapshot,
			selection,
			Syntax: request.Syntax,
			Action: LineCommentActionKind.Toggle,
			Spacing: LineCommentSpacingStyle.SpaceAfterDelimiter
		)
		{
			Placement = LineCommentPlacementMode.AtMinimumIndentation,
		};

		if (!LineCommentPlanner.TryCreateEdit(lineRequest, out LineCommentEdit edit))
			return false;

		if (string.Equals(snapshot.GetText(edit.ReplaceRange.Offset, edit.ReplaceRange.Length), edit.NewText, StringComparison.Ordinal))
			return false;

		plan = new BlockCommentPlan([new TextIncrementalEdit(edit.ReplaceRange, edit.NewText)], edit.Selection);

		return true;
	}

	/// <summary>
	/// Finds the block comment that the selection sits inside of, or that the selection spells out together
	/// with its padding.
	/// </summary>
	private static CommentSpan? FindEnclosingComment(string text, CommentSyntax syntax, BlockCommentSyntax block, int start, int end)
	{
		TextRange trimmed = Trim(text, start, end);

		foreach (CommentSpan span in CommentOperations.EnumerateComments(text, syntax))
		{
			if (!span.IsBlockComment)
				continue;

			// A selection is inside a comment when it lies between the delimiters, which an empty selection may touch.
			int innerStart = span.DelimiterStart + block.Open.Length;
			int innerEnd = IsClosed(text, span, block) ? span.Range.EndOffset - block.Close.Length : span.Range.EndOffset;

			bool isInside = innerStart <= start && end <= innerEnd;
			bool isSpelledOut = !trimmed.IsEmpty && trimmed.Offset == span.DelimiterStart && trimmed.EndOffset == span.Range.EndOffset;

			if (isInside || isSpelledOut)
				return span;
		}

		return null;
	}

	private static TextRange Trim(string text, int start, int end)
	{
		while (start < end && char.IsWhiteSpace(text[start]))
			start++;

		while (end > start && char.IsWhiteSpace(text[end - 1]))
			end--;

		return TextRange.FromBounds(start, end);
	}

	private static bool IsClosed(string text, CommentSpan span, BlockCommentSyntax block)
	{
		return span.Range.Length >= block.Open.Length + block.Close.Length
			&& text.AsSpan(span.DelimiterStart, span.Range.EndOffset - span.DelimiterStart).EndsWith(block.Close, StringComparison.Ordinal);
	}

	private static BlockCommentPlan Unwrap(string text, BlockCommentSyntax block, CommentSpan comment)
	{
		int openEnd = comment.DelimiterStart + block.Open.Length;

		if (openEnd < text.Length && text[openEnd] == ' ')
			openEnd++;

		var edits = new List<TextIncrementalEdit> { new(TextRange.FromBounds(comment.DelimiterStart, openEnd), string.Empty) };
		int removed = openEnd - comment.DelimiterStart;

		if (IsClosed(text, comment, block))
		{
			int closeStart = comment.Range.EndOffset - block.Close.Length;
			int paddedCloseStart = closeStart > openEnd && text[closeStart - 1] == ' ' ? closeStart - 1 : closeStart;

			edits.Add(new TextIncrementalEdit(TextRange.FromBounds(paddedCloseStart, comment.Range.EndOffset), string.Empty));
			removed += comment.Range.EndOffset - paddedCloseStart;
		}

		return new BlockCommentPlan(edits, new TextRange(comment.DelimiterStart, comment.Range.Length - removed));
	}

	private static BlockCommentPlan Wrap(int start, int end, BlockCommentSyntax block)
	{
		string opening = block.Open + " ";
		string closing = " " + block.Close;

		return new BlockCommentPlan(
			[new TextIncrementalEdit(new TextRange(start, 0), opening), new TextIncrementalEdit(new TextRange(end, 0), closing)],
			new TextRange(start, end - start + opening.Length + closing.Length)
		);
	}

	private static BlockCommentPlan InsertEmpty(int offset, BlockCommentSyntax block)
	{
		string empty = block.Open + "  " + block.Close;
		int caret = offset + block.Open.Length + 1;

		return new BlockCommentPlan([new TextIncrementalEdit(new TextRange(offset, 0), empty)], new TextRange(caret, 0));
	}
}
