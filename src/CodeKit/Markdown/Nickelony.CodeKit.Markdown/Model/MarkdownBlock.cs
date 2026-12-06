using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Markdown.Model;

/// <summary>A block-level node of the engine-neutral Markdown content model.</summary>
/// <remarks>
/// The model is produced once by <see cref="MarkdownDocumentModelBuilder"/> and turned into toolkit
/// elements by each editor binding's emitter, so the Markdig walk and the mapping decisions it encodes are defined
/// once for every binding. The nodes carry no toolkit types and no resolved brushes or font sizes; a binding's emitter
/// resolves those from its own theme while it walks the model. The nodes are records, but their list members
/// compare by reference, so two separately built models are never equal. Only the library adds node types, so a walk
/// keeps a default branch for a node that a later version adds.
/// </remarks>
public abstract record MarkdownBlock
{
	private protected MarkdownBlock() { }

	/// <summary>
	/// The Markdown the block was parsed from, or <see langword="null"/> when the block did not come
	/// from one source range.
	/// </summary>
	/// <remarks>
	/// An emitter that fails to render the block shows this text as plain text,
	/// so the blocks around it stay rendered. A block built without a source range, such as the list that holds
	/// a document's footnotes, has none, and its failure falls to the block that contains it.
	/// <see cref="SourceRange"/> says where the text lies in the document.
	/// </remarks>
	public string? SourceText { get; init; }

	/// <summary>
	/// The offsets of <see cref="SourceText"/> in the text that <see cref="MarkdownDocumentModelBuilder.Build"/>
	/// received, or <see langword="null"/> when the block has no source text.
	/// </summary>
	/// <remarks>
	/// The range addresses UTF-16 code units of the parsed text, so a host that maps a block back to the text it was
	/// parsed from needs no search. It is <see langword="null"/> exactly when <see cref="SourceText"/> is, and
	/// <see cref="SourceText"/> is the text of the range.
	/// </remarks>
	public TextRange? SourceRange { get; init; }
}

/// <summary>A paragraph: inline content rendered with the theme's body style and a trailing block spacing.</summary>
/// <param name="Inlines">The paragraph's inline content.</param>
public sealed record MarkdownParagraph(IReadOnlyList<MarkdownInline> Inlines) : MarkdownBlock;

/// <summary>An ATX or Setext heading: inline content rendered bold and scaled by the heading level.</summary>
/// <param name="Level">The heading level, one for the outermost heading.</param>
/// <param name="Inlines">The heading's inline content.</param>
public sealed record MarkdownHeading(int Level, IReadOnlyList<MarkdownInline> Inlines) : MarkdownBlock;

/// <summary>A fenced or indented code block, shown in a code surface rather than as body text.</summary>
/// <param name="Language">
/// The fence's first info-string token (fence attributes are dropped), an empty string for a fence with no info string,
/// or <see langword="null"/> for an indented block.
/// </param>
/// <param name="Code">
/// The code text as the source holds it: its line terminators are not normalized, and its last line keeps
/// its terminator when the source has one.
/// </param>
public sealed record MarkdownCodeBlock(string? Language, string Code) : MarkdownBlock
{
	/// <summary>
	/// The code as a renderer shows it: with line feeds only, without one final line feed, and empty when the block
	/// is blank.
	/// </summary>
	public string NormalizedCode => MarkdownBlockTextNormalizer.Normalize(Code);
}

/// <summary>A block quote: its child blocks are rendered inside a quoted surface.</summary>
/// <param name="Blocks">The quoted content.</param>
public sealed record MarkdownQuote(IReadOnlyList<MarkdownBlock> Blocks) : MarkdownBlock;

/// <summary>An ordered or bulleted list.</summary>
/// <remarks>
/// <c>StartNumber</c> is the first number of an ordered list and always <c>1</c> for a bulleted list; a CommonMark list
/// that starts at zero is reported as <c>1</c> because the text marker styles reject a lower start. A loose list
/// has items separated by blank lines, and a tight list suppresses the block spacing that separates its items.
/// </remarks>
public sealed record MarkdownList(bool IsOrdered, int StartNumber, bool IsLoose, IReadOnlyList<MarkdownListItem> Items) : MarkdownBlock;

/// <summary>One item of a <see cref="MarkdownList"/>.</summary>
/// <param name="Blocks">The item's block content.</param>
public sealed record MarkdownListItem(IReadOnlyList<MarkdownBlock> Blocks);

/// <summary>A thematic break (a horizontal rule).</summary>
public sealed record MarkdownThematicBreak : MarkdownBlock;

/// <summary>A pipe table.</summary>
/// <param name="Rows">The table's rows, the first of which is the header row.</param>
/// <param name="ColumnAlignments">
/// The GFM column alignment for each column; <see langword="null"/> for an unaligned column.
/// The alignment is a column property, resolved from a cell's starting column into that cell's
/// own <see cref="MarkdownTableCell.Alignment"/>.
/// </param>
public sealed record MarkdownTable(IReadOnlyList<MarkdownTableRow> Rows, IReadOnlyList<MarkdownColumnAlignment?> ColumnAlignments) : MarkdownBlock;

/// <summary>One row of a <see cref="MarkdownTable"/>.</summary>
/// <param name="IsHeader">Whether the row belongs to the table header.</param>
/// <param name="Cells">The row's cells.</param>
public sealed record MarkdownTableRow(bool IsHeader, IReadOnlyList<MarkdownTableCell> Cells);

/// <summary>One cell of a <see cref="MarkdownTableRow"/>.</summary>
/// <param name="Blocks">The cell's block content.</param>
/// <param name="Alignment">
/// The alignment resolved from the cell's starting column, or <see langword="null"/> for an unaligned column.
/// </param>
/// <remarks>
/// A renderer pads the cell itself, so it removes the vertical block spacing from the blocks the cell holds;
/// that spacing would leave dead space above and below the content.
/// </remarks>
public sealed record MarkdownTableCell(IReadOnlyList<MarkdownBlock> Blocks, MarkdownColumnAlignment? Alignment);

/// <summary>The horizontal alignment of a table column.</summary>
/// <remarks>
/// The set is closed because a table column of the Markdown that the parser reads aligns to the left, to the center, or
/// to the right, so a <see langword="switch"/> over it needs no default branch.
/// </remarks>
public enum MarkdownColumnAlignment
{
	/// <summary>Cell content sits against the left edge of the column.</summary>
	Left,

	/// <summary>Cell content is centered in the column.</summary>
	Center,

	/// <summary>Cell content sits against the right edge of the column.</summary>
	Right,
}
