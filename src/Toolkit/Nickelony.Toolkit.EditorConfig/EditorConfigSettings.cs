using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Toolkit.EditorConfig;

/// <summary>
/// The indentation, line ending, charset, final-newline and trailing-whitespace settings that the <c>.editorconfig</c>
/// files of a path give a file.
/// </summary>
/// <remarks>
/// A setting that no file sets, or that a file sets to <c>unset</c>, is <see langword="null"/>, and so is a value
/// the specification does not define, such as an indent size that is not a number.
/// </remarks>
public sealed record EditorConfigSettings
{
	private readonly LineTerminatorStyle? _endOfLine;

	/// <summary>The settings of a file that no <c>.editorconfig</c> file mentions.</summary>
	public static EditorConfigSettings Empty { get; } = new();

	/// <summary>The kind of a level of indentation, tabs or spaces, from <c>indent_style</c>.</summary>
	public IndentStyle? IndentStyle { get; init; }

	/// <summary>The number of columns of a level of indentation, from <c>indent_size</c>.</summary>
	/// <remarks>
	/// A file that sets <c>indent_size = tab</c>, or that sets <see cref="IndentStyle"/>
	/// to <see cref="IndentStyle.Tabs"/> and no size, gets <see cref="TabWidth"/>.
	/// </remarks>
	public int? IndentSize { get; init; }

	/// <summary>
	/// The number of columns of a tab, from <c>tab_width</c>; the indent size when the file sets none and the indent
	/// size is a number.
	/// </summary>
	public int? TabWidth { get; init; }

	/// <summary>The line terminator of the file, from <c>end_of_line</c>.</summary>
	/// <exception cref="ArgumentException">
	/// The value names no single terminator, because <c>end_of_line</c> names one terminator:
	/// <list type="bullet">
	/// <item><description><see cref="LineTerminatorStyle.Mixed"/>.</description></item>
	/// <item><description><see cref="LineTerminatorStyle.None"/>.</description></item>
	/// <item><description>A value that is not a defined style.</description></item>
	/// </list>
	/// </exception>
	public LineTerminatorStyle? EndOfLine
	{
		get => _endOfLine;
		init
		{
			if (value is { } style && LineTerminatorOperations.GetText(style) is null)
				throw new ArgumentException($"{style} names no single line terminator.", nameof(value));

			_endOfLine = value;
		}
	}

	/// <summary>The charset of the file, from <c>charset</c>.</summary>
	public CharsetKind? Charset { get; init; }

	/// <summary>Whether the file ends with a line terminator, from <c>insert_final_newline</c>.</summary>
	public bool? InsertFinalNewline { get; init; }

	/// <summary>
	/// Whether a save removes the spaces and tabs at the end of each line, from <c>trim_trailing_whitespace</c>.
	/// </summary>
	public bool? TrimTrailingWhitespace { get; init; }
}
