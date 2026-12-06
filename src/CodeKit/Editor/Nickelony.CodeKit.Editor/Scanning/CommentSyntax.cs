namespace Nickelony.CodeKit.Editor.Scanning;

/// <summary>
/// Describes the comment syntax of a language: the line-comment delimiter, the optional block-comment delimiters,
/// and which string-literal styles are recognized while scanning.
/// </summary>
/// <remarks>
/// Block-comment delimiters are fixed strings, so parameterized long-bracket forms such as Lua's <c>--[==[</c>
/// cannot be expressed.
/// </remarks>
public readonly record struct CommentSyntax
{
	/// <summary>
	/// The line-comment delimiter, such as <c>"//"</c>, <c>"--"</c>, or <c>";"</c>,
	/// or <see langword="null"/> when the language has no line comments or the delimiter is empty or whitespace-only.
	/// </summary>
	public string? LineCommentDelimiter { get; }

	/// <summary>
	/// The block-comment delimiters and nesting rule, or <see langword="null"/> when the language
	/// has no block comments.
	/// </summary>
	public BlockCommentSyntax? BlockComment { get; }

	/// <summary>
	/// The string-literal styles recognized while scanning, so a delimiter inside string content is not treated
	/// as a comment start.
	/// </summary>
	public StringLiteralStyles StringLiteralStyles { get; }

	/// <exception cref="ArgumentException">
	/// <paramref name="blockComment"/> is an uninitialized pair whose delimiters are <see langword="null"/>
	/// (for example the result of <c>default(BlockCommentSyntax)</c>).
	/// </exception>
	/// <remarks>
	/// A blank or <see langword="null"/> line delimiter disables line-comment awareness. A non-blank delimiter
	/// is used exactly as supplied, so its surrounding whitespace is significant (for example <c>"REM "</c>).
	/// Block comments are enabled exactly when <paramref name="blockComment"/> carries a pair,
	/// which validates that both delimiters are present and non-blank.
	/// </remarks>
	public CommentSyntax(string? lineCommentDelimiter, BlockCommentSyntax? blockComment, StringLiteralStyles stringLiteralStyles)
	{
		if (blockComment is { Open: null } or { Close: null })
		{
			throw new ArgumentException(
				"The block-comment syntax must carry an opener and a closer; pass null for a language without block comments.",
				nameof(blockComment)
			);
		}

		// An empty or whitespace-only line delimiter disables line-comment awareness, so a stray
		// whitespace delimiter cannot make every whitespace character a comment opener.
		LineCommentDelimiter = string.IsNullOrWhiteSpace(lineCommentDelimiter) ? null : lineCommentDelimiter;
		BlockComment = blockComment;
		StringLiteralStyles = stringLiteralStyles;
	}

	/// <summary>Creates the syntax of a language that has line comments or none, and no block comments.</summary>
	/// <param name="lineCommentDelimiter">
	/// The line-comment delimiter, or <see langword="null"/> or blank for a language without line comments.
	/// </param>
	/// <param name="stringLiteralStyles">
	/// The string-literal styles to recognize while scanning; <see cref="StringLiteralStyles.None"/> recognizes none, so
	/// a comment delimiter inside a string counts as a comment start, and a host passes the styles of its language.
	/// </param>
	/// <remarks>
	/// The same as <see cref="CommentSyntax(string?, BlockCommentSyntax?, StringLiteralStyles)"/> with no block comment.
	/// </remarks>
	public CommentSyntax(string? lineCommentDelimiter, StringLiteralStyles stringLiteralStyles)
		: this(lineCommentDelimiter, blockComment: null, stringLiteralStyles) { }
}
