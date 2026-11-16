using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>
/// Continues a comment on the new line, and leaves every other line to the indentation policy it wraps.
/// </summary>
/// <remarks>
/// The policy asks <see cref="CommentContinuationPlanner"/> whether the line
/// above is a comment that continues. When it is, the new line keeps the indentation of that line and gets
/// the continuation as <see cref="EnterAction.AppendText"/>, because a code rule such as an indent after a keyword
/// does not apply inside a comment. A request that turns smart indentation off goes to the wrapped policy unchanged.
/// A line that starts with a star continues a block comment only when <see cref="IndentationRequest.Snapshot"/> shows
/// the comment open at the start of the line, because the same line is code when it continues an expression.
/// </remarks>
public sealed class CommentContinuationPolicy : IIndentationPolicy
{
	private readonly IIndentationPolicy _inner;
	private readonly CommentSyntax _syntax;

	/// <param name="inner">The policy that decides every line that continues no comment.</param>
	/// <param name="syntax">The comment syntax of the language.</param>
	/// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
	public CommentContinuationPolicy(IIndentationPolicy inner, CommentSyntax syntax)
	{
		ArgumentNullException.ThrowIfNull(inner);

		_inner = inner;
		_syntax = syntax;
	}

	/// <inheritdoc/>
	public EnterAction GetEnterAction(in IndentationRequest request)
	{
		ArgumentNullException.ThrowIfNull(request.PreviousLineText);

		if (
			request.UseSmartIndent
			&& CommentContinuationPlanner.TryPlan(
				previousLineText: request.PreviousLineText,
				syntax: _syntax,
				snapshot: request.Snapshot,
				previousLineOffset: request.PreviousLineOffset,
				out string? continuation
			)
		)
		{
			return new EnterAction { Kind = EnterActionKind.None, AppendText = continuation };
		}

		return _inner.GetEnterAction(in request);
	}
}
