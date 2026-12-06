using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Formatting;

/// <summary>
/// What the one pass before a save changes: the final newline, the trailing whitespace and the line terminators.
/// </summary>
/// <remarks>
/// <para>
/// The values mirror the <c>insert_final_newline</c>, <c>trim_trailing_whitespace</c> and <c>end_of_line</c>
/// settings of <c>.editorconfig</c>, so a host that reads those settings copies the ones that are set and leaves
/// the rest at their defaults. A host without <c>.editorconfig</c> sets the values from its own settings.
/// </para>
/// <para>
/// <see cref="Default"/> changes nothing.
/// </para>
/// </remarks>
public sealed record SavePassOptions
{
	/// <summary>The options that change nothing, so a save writes the text as it is.</summary>
	public static SavePassOptions Default { get; } = new();

	/// <summary>Whether the text ends with a line terminator; an empty text stays empty.</summary>
	public bool InsertFinalNewline { get; init; }

	/// <summary>
	/// Whether the spaces and tabs at the end of each line are removed, except on a line that holds a caret,
	/// because a user who stopped there is still typing, and on a line of <see cref="LiteralLineNumbers"/>.
	/// </summary>
	public bool TrimTrailingWhitespace { get; init; }

	/// <summary>
	/// The numbers of lines whose trailing whitespace the trim keeps because it is part of a literal, such as a line inside a multi-line
	/// string; <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// A line number starts at <c>1</c> and counts the lines of the text before the pass, which the pass never adds a line to. A number
	/// outside the text matches no line. The line terminator of such a line still converts.
	/// </remarks>
	public IReadOnlySet<int>? LiteralLineNumbers { get; init; }

	/// <summary>
	/// The numbers of lines that also keep their trailing whitespace, besides the lines of the carets of the request, because another view
	/// of the document has a caret there; <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// A line number starts at <c>1</c> and counts the lines of the text before the pass. A number outside the text matches no line.
	/// </remarks>
	public IReadOnlySet<int>? ExtraCaretLineNumbers { get; init; }

	/// <summary>
	/// The terminator that every line terminator takes, or <see langword="null"/> to keep the terminators the text has.
	/// </summary>
	/// <remarks>
	/// The property has the name of its type, <see cref="Nickelony.Toolkit.TextFiles.LineTerminator"/>, which C# allows. A host that
	/// detects the style of a text first converts it with <see cref="LineTerminatorStyleExtensions.ToTerminator"/>.
	/// </remarks>
	public LineTerminator? LineTerminator { get; init; }
}
