using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.AutoClosing;

/// <summary>Tells whether an insertion point of a text lies inside a string literal or a comment, by the comment syntax of the language.</summary>
/// <remarks>
/// <para>
/// A host with a tokenizer of its own answers the same question from its tokens and passes it as <see cref="AutoClosingOptions.GetScopeAt"/>.
/// This probe serves a host that has only a <see cref="CommentSyntax"/>: it scans the whole snapshot once, on the first question, so a host
/// with large documents creates one probe for each snapshot and keeps it across the questions that the snapshot raises.
/// </para>
/// <para>
/// An insertion point is a position between two characters. It is inside a string literal when the character before it belongs
/// to the literal, which includes the opening quote and leaves out the closing one. It is inside a comment when it lies after the comment's delimiter
/// and before the end of the comment, and a line comment includes the point at the end of its line.
/// </para>
/// </remarks>
public sealed class AutoClosingScopeProbe
{
	private readonly ITextSnapshot _snapshot;
	private readonly CommentSyntax _syntax;

	private AutoClosingScopeKinds[]? _scopes;

	/// <param name="snapshot">The text to classify.</param>
	/// <param name="syntax">The comment syntax of the language; a <see langword="default"/> syntax finds neither strings nor comments.</param>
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
		AutoClosingScopeKinds[] scopes = _scopes ??= Scan();
		return scopes[Math.Clamp(offset, 0, scopes.Length - 1)];
	}

	private AutoClosingScopeKinds[] Scan()
	{
		string text = _snapshot.GetText(0, _snapshot.TextLength);
		var scopes = new AutoClosingScopeKinds[text.Length + 1];

		MarkStrings(text, scopes);
		MarkComments(text, scopes);

		return scopes;
	}

	/// <summary>Marks the insertion points that follow a character of a string literal.</summary>
	private void MarkStrings(string text, AutoClosingScopeKinds[] scopes)
	{
		var scanner = new CommentScanner(text, _syntax);
		int previousIndex = -1;

		while (scanner.MoveNext())
		{
			// A move that consumes a run of characters reports the last one, and a run is never code.
			if (!scanner.IsInCode)
			{
				for (int index = previousIndex + 1; index <= scanner.CurrentIndex; index++)
					scopes[index + 1] = AutoClosingScopeKinds.StringLiteral;
			}

			previousIndex = scanner.CurrentIndex;
		}
	}

	/// <summary>Marks the insertion points inside a comment, which replaces the string mark the scan leaves on comment characters.</summary>
	private void MarkComments(string text, AutoClosingScopeKinds[] scopes)
	{
		foreach (CommentSpan comment in CommentOperations.EnumerateComments(text, _syntax))
		{
			int end = comment.Range.EndOffset;
			bool endsInside = comment.IsLineComment || !IsClosed(text, comment);

			for (int point = comment.DelimiterStart + 1; point <= end; point++)
				scopes[point] = point < end || endsInside ? AutoClosingScopeKinds.Comment : AutoClosingScopeKinds.None;
		}
	}

	private bool IsClosed(string text, CommentSpan comment)
	{
		if (_syntax.BlockComments is not { } block)
			return false;

		int length = comment.Range.EndOffset - comment.DelimiterStart;

		return length >= block.Open.Length + block.Close.Length && text.AsSpan(comment.DelimiterStart, length).EndsWith(block.Close, StringComparison.Ordinal);
	}
}
