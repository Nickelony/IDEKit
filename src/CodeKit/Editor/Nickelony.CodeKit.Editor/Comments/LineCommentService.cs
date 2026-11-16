using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>Creates and applies line-comment edits for selected lines in the document of an editor.</summary>
/// <remarks>
/// The edit computation is editor-neutral and lives in <see cref="LineCommentPlanner"/>,
/// which <see cref="TryCreateEdit"/> delegates to over a snapshot. <see cref="ApplyEdit"/> edits the editor's document
/// directly by default; pass a host-owned <see cref="ITextEditTarget"/> to route the edit through it instead.
/// </remarks>
public sealed class LineCommentService : ILineCommentService
{
	public bool TryCreateEdit(
		ITextSnapshot snapshot,
		TextRange selection,
		CommentSyntax commentSyntax,
		LineCommentActionKind action,
		LineCommentSpacingStyle spacing,
		LineCommentPlacementMode placement,
		out LineCommentEdit edit
	)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		return LineCommentPlanner.TryCreateEdit(
			new LineCommentRequest(snapshot, selection, Syntax: commentSyntax, action, spacing) { Placement = placement },
			out edit
		);
	}

	/// <inheritdoc/>
	public void ApplyEdit(
		CodeEditor editor,
		CommentSyntax commentSyntax,
		LineCommentActionKind action,
		LineCommentSpacingStyle spacing = LineCommentSpacingStyle.SpaceAfterDelimiter,
		LineCommentPlacementMode placement = LineCommentPlacementMode.AtLineIndentation,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);

		CodeEditorValidation.RequireDocument(editor);

		if (
			!TryCreateEdit(
				snapshot: editor.CreateSnapshot(),
				selection: editor.Selection,
				commentSyntax,
				action,
				spacing,
				placement,
				out LineCommentEdit edit
			)
		)
		{
			return;
		}

		// A transformation that does not change any selected line would still replace the range with
		// identical text, which adds an undo step and marks the document changed, so it is skipped.
		string replacedText = editor.GetText(edit.ReplaceRange.Offset, edit.ReplaceRange.Length);

		if (string.Equals(replacedText, edit.NewText, StringComparison.Ordinal))
			return;

		CodeEditorEditApplier.ApplySingleOperation(
			editor,
			new TextEditOperation(range: edit.ReplaceRange, newText: edit.NewText, editIndex: 0),
			editTarget
		);

		// Restoring the recorded post-edit selection requires the target to apply synchronously.
		int documentLength = editor.TextLength;
		int selectionStart = Math.Clamp(edit.Selection.Offset, 0, documentLength);
		int selectionLength = Math.Clamp(edit.Selection.Length, 0, documentLength - selectionStart);

		editor.SetSelection(selectionStart, selectionLength);
	}
}
