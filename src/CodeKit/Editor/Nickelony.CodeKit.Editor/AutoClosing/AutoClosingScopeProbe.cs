using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.AutoClosing;

/// <summary>
/// Tells whether an insertion point of a text lies inside a string literal or a comment, by the comment syntax
/// of the language.
/// </summary>
/// <remarks>
/// <para>
/// A host with a tokenizer
/// of its own answers the same question from its tokens and passes it as <see cref="AutoClosingOptions.GetScopeAt"/>.
/// This probe serves a host that has only a <see cref="CommentSyntax"/>:
/// on a question, it scans the text from its start through the end of the line that holds the point and classifies
/// the points of that line, because a typed pair character asks only about the caret's own line. A later question
/// on the same line costs nothing, and one on another line scans again, so a host with large documents creates
/// one probe for each snapshot and asks about one line.
/// </para>
/// <para>
/// An insertion point is a position between two characters.
/// It is inside a string literal when the character before it belongs to the literal, which includes the opening quote
/// and leaves out the closing one. It is inside a comment when it lies after the comment's delimiter and before the end
/// of the comment, and a line comment includes the point at the end of its line.
/// </para>
/// </remarks>
public sealed class AutoClosingScopeProbe
{
	private readonly ITextSnapshot _snapshot;
	private readonly CommentSyntax _syntax;

	private AutoClosingScopeKinds[] _scopes = [];
	private int _firstPoint;

	/// <param name="snapshot">The text to classify.</param>
	/// <param name="syntax">
	/// The comment syntax of the language; a <see langword="default"/> syntax finds neither strings nor comments.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	public AutoClosingScopeProbe(ITextSnapshot snapshot, CommentSyntax syntax)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		_snapshot = snapshot;
		_syntax = syntax;
	}

	/// <summary>Classifies the insertion point at an offset.</summary>
	/// <param name="offset">The zero-based offset of the insertion point; a value outside the text is clamped.</param>
	/// <returns>
	/// <see cref="AutoClosingScopeKinds.StringLiteral"/> or <see cref="AutoClosingScopeKinds.Comment"/> inside one,
	/// otherwise <see cref="AutoClosingScopeKinds.None"/>.
	/// </returns>
	public AutoClosingScopeKinds GetScopeAt(int offset)
	{
		offset = Math.Clamp(offset, 0, _snapshot.TextLength);

		if (offset < _firstPoint || offset >= _firstPoint + _scopes.Length)
			Scan(offset);

		return _scopes[offset - _firstPoint];
	}

	/// <summary>Classifies the points of the line that holds the offset, and one point on each side of it.</summary>
	private void Scan(int offset)
	{
		int lineStart = offset;

		while (lineStart > 0 && !LineTerminatorOperations.IsTerminator(_snapshot.GetCharAt(lineStart - 1)))
			lineStart--;

		int lineEnd = offset;

		while (lineEnd < _snapshot.TextLength && !LineTerminatorOperations.IsTerminator(_snapshot.GetCharAt(lineEnd)))
			lineEnd++;

		int firstPoint = Math.Max(0, lineStart - 1);
		int lastPoint = Math.Min(_snapshot.TextLength, lineEnd + 1);

		string text = _snapshot.GetText(0, lastPoint);
		var scopes = new AutoClosingScopeKinds[lastPoint - firstPoint + 1];

		MarkStrings(text, scopes, firstPoint);
		MarkComments(text, scopes, firstPoint);

		_scopes = scopes;
		_firstPoint = firstPoint;
	}

	/// <summary>Marks the insertion points that follow a character of a string literal.</summary>
	private void MarkStrings(string text, AutoClosingScopeKinds[] scopes, int firstPoint)
	{
		var scanner = new CommentScanner(text, _syntax);
		int previousIndex = -1;

		while (scanner.MoveNext())
		{
			// A move that consumes a run of characters reports the last one, and a run is never code.
			if (!scanner.IsInCode)
			{
				for (int point = Math.Max(previousIndex + 2, firstPoint); point <= scanner.CurrentIndex + 1; point++)
					scopes[point - firstPoint] = AutoClosingScopeKinds.StringLiteral;
			}

			previousIndex = scanner.CurrentIndex;
		}
	}

	/// <summary>
	/// Marks the insertion points inside a comment, which replaces the string mark the scan leaves
	/// on comment characters.
	/// </summary>
	private void MarkComments(string text, AutoClosingScopeKinds[] scopes, int firstPoint)
	{
		foreach (CommentSpan comment in CommentOperations.EnumerateComments(text, _syntax))
		{
			int end = comment.Range.EndOffset;
			bool endsInside = comment.IsLineComment || !IsClosed(text, comment);

			for (int point = Math.Max(comment.DelimiterStart + 1, firstPoint); point <= end; point++)
				scopes[point - firstPoint] = point < end || endsInside ? AutoClosingScopeKinds.Comment : AutoClosingScopeKinds.None;
		}
	}

	private bool IsClosed(string text, CommentSpan comment)
	{
		if (_syntax.BlockComments is not { } block)
			return false;

		int length = comment.Range.EndOffset - comment.DelimiterStart;

		return length >= block.Open.Length + block.Close.Length
			&& text.AsSpan(comment.DelimiterStart, length).EndsWith(block.Close, StringComparison.Ordinal);
	}
}
