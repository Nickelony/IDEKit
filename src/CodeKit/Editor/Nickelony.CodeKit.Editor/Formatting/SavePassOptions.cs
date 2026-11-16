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
	/// because a person who stopped there is still typing.
	/// </summary>
	public bool TrimTrailingWhitespace { get; init; }

	/// <summary>
	/// The style that every line terminator takes, or <see langword="null"/> to keep the terminators the text has.
	/// </summary>
	/// <remarks>
	/// <see cref="LineTerminatorStyle.Mixed"/> and <see cref="LineTerminatorStyle.None"/> name no single terminator,
	/// and the planner rejects them.
	/// </remarks>
	public LineTerminatorStyle? LineTerminator { get; init; }
}
