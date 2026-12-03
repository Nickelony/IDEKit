using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.LineEditing;

/// <summary>Carries the inputs of a line command.</summary>
/// <param name="Snapshot">The text the command acts on.</param>
/// <param name="Selection">
/// The caret and the selection, as offsets into <paramref name="Snapshot"/>; offsets outside it are clamped.
/// </param>
/// <param name="Kind">The command to plan.</param>
/// <remarks>
/// A <see langword="default"/> instance has a <see langword="null"/> snapshot, which the planner rejects.
/// </remarks>
public readonly record struct LineEditRequest(ITextSnapshot Snapshot, EditorSelection Selection, LineEditKind Kind)
{
	/// <summary>The collapsed fold ranges of the text, or <see langword="null"/> when no fold hides lines.</summary>
	/// <remarks>
	/// A range starts on the line that stays visible and ends on the last hidden line. A command treats the visible
	/// line and the lines the fold hides as one line: a block that touches a fold takes the whole fold, and a move
	/// steps over a whole fold.
	/// </remarks>
	public IReadOnlyList<TextRange>? FoldedRanges { get; init; }

	/// <summary>
	/// The terminator a duplicate takes
	/// when the text has none, or <see langword="null"/> for <see cref="Environment.NewLine"/>.
	/// </summary>
	/// <remarks>
	/// A host that records a style for a text with no line terminator passes the answer
	/// of the detector here. <see cref="LineTerminatorStyle.Mixed"/> and <see cref="LineTerminatorStyle.None"/>
	/// name no single terminator, so a fallback ignores them and counts them as <see langword="null"/>, where a setting
	/// that names the terminator to write rejects them.
	/// </remarks>
	public LineTerminatorStyle? FallbackLineTerminator { get; init; }

	/// <summary>
	/// The policy that decides the indentation of a line that <see cref="LineEditKind.InsertLineBelow"/>
	/// or <see cref="LineEditKind.InsertLineAbove"/> starts.
	/// </summary>
	/// <remarks>
	/// The policy is asked as for a line that a line break creates, so a line below a block opener is indented
	/// a level deeper. With <see langword="null"/>, or when the policy answers
	/// <see cref="EnterActionKind.LeaveUnchanged"/>, the new line takes the indentation of the line it starts beside.
	/// </remarks>
	public IIndentationPolicy? IndentationPolicy { get; init; }

	/// <summary>
	/// The text of one level of indentation, such as four spaces or a tab, which <see cref="IndentationPolicy"/> adds
	/// or removes.
	/// </summary>
	/// <remarks>
	/// With <see langword="null"/>, the policy is not asked.
	/// </remarks>
	public string? IndentationUnit { get; init; }
}
