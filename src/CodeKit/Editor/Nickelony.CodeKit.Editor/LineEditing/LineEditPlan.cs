using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.LineEditing;

/// <summary>The edits of a line command and the caret and selection to apply after them.</summary>
/// <param name="Edits">The edits, in offsets of the snapshot the planner read; they do not overlap.</param>
/// <param name="Selection">The caret and the selection in the edited text.</param>
public readonly record struct LineEditPlan(IReadOnlyList<TextIncrementalEdit> Edits, EditorSelection Selection);
