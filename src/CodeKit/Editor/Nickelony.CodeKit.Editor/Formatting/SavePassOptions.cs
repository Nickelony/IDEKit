using System.Collections.Frozen;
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
	private static readonly IReadOnlySet<int> s_noLineNumbers = FrozenSet<int>.Empty;

	private readonly IReadOnlySet<int> _literalLineNumbers = s_noLineNumbers;

	/// <summary>The options that change nothing, so a save writes the text as it is.</summary>
	public static SavePassOptions Default { get; } = new();

	/// <summary>Whether the text ends with a line terminator; an empty text stays empty.</summary>
	public bool InsertFinalNewline { get; init; }

	/// <summary>
	/// Whether the spaces and tabs at the end of each line are removed, except on a line that holds a caret,
	/// because a user who stopped there is still typing, and on a line that ends inside a literal of <see cref="LiteralLineNumbers"/>.
	/// </summary>
	public bool TrimTrailingWhitespace { get; init; }

	/// <summary>
	/// The one-based numbers of the lines that begin inside a literal, such as the lines of a multi-line string after the one that opens
	/// it, or an empty set for none.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// It is the set that a grammar reports and that <see cref="Indentation.IndentationConversionOptions.LiteralLineNumbers"/> takes, so a
	/// host passes one set to both. The trim keeps the trailing whitespace of each line before an entry, because the end of that line lies
	/// inside the literal: the line that opens the string and its inner lines keep it, and the line that closes the string, which
	/// begins inside the literal but ends outside it, is trimmed.
	/// </para>
	/// <para>
	/// A line number counts the lines of the text before the pass, which the pass never adds a line to, and a number outside the text
	/// matches no line. The line terminator of a spared line still converts. The record keeps the set as supplied.
	/// </para>
	/// </remarks>
	public IReadOnlySet<int> LiteralLineNumbers
	{
		get => _literalLineNumbers;
		init => _literalLineNumbers = value ?? throw new ArgumentNullException(nameof(LiteralLineNumbers));
	}

	/// <summary>
	/// The offsets of the carets of other views of the document, whose lines also keep their trailing whitespace besides the lines of
	/// <see cref="SavePassRequest.CaretOffsets"/>; <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// An offset counts the text before the pass, and one outside the text is clamped to it, as for <see cref="SavePassRequest.CaretOffsets"/>.
	/// </remarks>
	public IReadOnlyList<int>? ExtraCaretOffsets { get; init; }

	/// <summary>
	/// The terminator that every line terminator takes, or <see langword="null"/> to keep the terminators the text has.
	/// </summary>
	/// <remarks>
	/// The property has the name of its type, <see cref="Nickelony.Toolkit.TextFiles.LineTerminator"/>, which C# allows. A host that
	/// detects the style of a text first converts it with <see cref="LineTerminatorStyleExtensions.ToTerminator"/>.
	/// </remarks>
	public LineTerminator? LineTerminator { get; init; }
}
