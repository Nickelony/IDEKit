using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.LineEditing;

/// <summary>Carries the inputs of a line command.</summary>
/// <param name="Snapshot">The text the command acts on.</param>
/// <param name="Selection">The caret and the selection, as offsets into <paramref name="Snapshot"/>; offsets outside it are clamped.</param>
/// <param name="Kind">The command to plan.</param>
/// <remarks>
/// A <see langword="default"/> instance has a <see langword="null"/> snapshot, which the planner rejects.
/// </remarks>
public readonly record struct LineEditRequest(ITextSnapshot Snapshot, EditorSelection Selection, LineEditKind Kind)
{
	/// <summary>The collapsed fold ranges of the text, or <see langword="null"/> when no fold hides lines.</summary>
	/// <remarks>
	/// A range starts on the line that stays visible and ends on the last hidden line. A command treats the visible line and the lines the fold hides
	/// as one line: a block that touches a fold takes the whole fold, and a move steps over a whole fold.
	/// </remarks>
	public IReadOnlyList<TextRange>? FoldedRanges { get; init; }

	/// <summary>The terminator a duplicate takes when the text has none, or <see langword="null"/> for <see cref="Environment.NewLine"/>.</summary>
	/// <remarks>
	/// A host that records a style for a text with no line terminator
	/// passes it here. <see cref="LineTerminatorStyle.Mixed"/> and <see cref="LineTerminatorStyle.None"/> name no single terminator, so they count
	/// as <see langword="null"/>.
	/// </remarks>
	public LineTerminatorStyle? FallbackTerminator { get; init; }
}
