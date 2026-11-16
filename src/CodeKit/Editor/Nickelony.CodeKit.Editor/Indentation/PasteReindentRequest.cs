using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>Carries the inputs of the re-indentation of a pasted block.</summary>
/// <param name="Snapshot">The text after the paste.</param>
/// <param name="Pasted">
/// The range of <paramref name="Snapshot"/> that the paste inserted; a range past the text is clamped to it.
/// </param>
/// <param name="IndentationUnit">
/// The text of one level of indentation, such as four spaces or a tab, which also tells the style that the new
/// indentation takes.
/// </param>
/// <param name="TabSize">
/// The number of columns between two tab stops, which measures the indentation of the pasted lines.
/// </param>
/// <remarks>
/// A <see langword="default"/> instance has a <see langword="null"/> snapshot and a <see langword="null"/> unit,
/// which the planner rejects.
/// </remarks>
public readonly record struct PasteReindentRequest(ITextSnapshot Snapshot, TextRange Pasted, string IndentationUnit, int TabSize)
{
	/// <summary>
	/// The policy that decides the indentation of the line the paste starts on, or <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// The policy is asked as for a line that is re-indented, so a line that it keeps,
	/// such as one inside a multi-line string, is not touched, and a paste at the start of an empty line takes
	/// the indentation that the policy gives that line.
	/// </remarks>
	public IIndentationPolicy? IndentationPolicy { get; init; }
}
