using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>Applies line-comment edits to the selected lines in the document of an editor.</summary>
/// <remarks>
/// The edit computation is editor-neutral and lives in <see cref="LineCommentPlanner"/>, which
/// <see cref="ApplyEdit"/> calls over a snapshot of the editor's document and applies through the same path as
/// <see cref="BlockCommentService"/>. <see cref="ApplyEdit"/> edits the editor's
/// document directly by default; pass a host-owned <see cref="ITextEditTarget"/> to route
/// the edit through it instead. The planner preserves leading whitespace, leaves whitespace-only lines unchanged,
/// keeps each line's terminator, and gives a final unterminated line no new one. The service keeps no per-call state,
/// so a host can compose one instance per editor, and it mutates the document of the editor, so it must run
/// on the thread of the editor.
/// </remarks>
public sealed class LineCommentService
{
	private const string InstanceSeamJustification =
		"A host composes the service beside BlockCommentService, so its members stay instance members, and a static member would break that composition.";

	/// <summary>Applies the requested line-comment transformation to the editor's current selection.</summary>
	/// <param name="editor">The editor whose current selection is transformed.</param>
	/// <param name="syntax">The syntax providing the line-comment delimiter.</param>
	/// <param name="action">The transformation to apply.</param>
	/// <param name="spacing">
	/// How a commented line follows its delimiter; see <see cref="LineCommentSpacingStyle"/>.
	/// </param>
	/// <param name="placement">
	/// Where the delimiter goes on each commented line; see <see cref="LineCommentPlacementMode"/>.
	/// </param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the text changed; otherwise, <see langword="false"/>, and the document and its undo
	/// stack are untouched.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The transformation covers every line the selection touches: a non-collapsed selection ending at a line start
	/// excludes that line, while a collapsed selection at a line start includes it. A transformation that would not
	/// change the selected text is not applied, so the document and undo stack stay untouched when no selected line has
	/// the delimiter to remove or <paramref name="syntax"/> has no line-comment delimiter. A supplied target must apply
	/// the operation synchronously within the call, because the recorded post-edit selection is restored right
	/// after the target returns; a target that publishes the change later leaves the selection on stale content.
	/// </remarks>
	[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = InstanceSeamJustification)]
	public bool ApplyEdit(
		CodeEditor editor,
		CommentSyntax syntax,
		LineCommentActionKind action,
		LineCommentSpacingStyle spacing = LineCommentSpacingStyle.SpaceAfterDelimiter,
		LineCommentPlacementMode placement = LineCommentPlacementMode.AtLineIndentation,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);

		TextRange selection = editor.Selection;
		TextRange planned = default;

		bool changed = CodeEditorEditApplier.ApplyPlan(
			editor,

			snapshot =>
			{
				var request = new LineCommentRequest(snapshot, selection, Syntax: syntax, action, spacing) { Placement = placement };

				if (!LineCommentPlanner.TryPlan(request, out LineCommentEdit edit))
					return [];

				planned = edit.Selection;

				return [new TextIncrementalEdit(edit.ReplaceRange, edit.NewText)];
			},

			editTarget
		);

		if (!changed)
			return false;

		// Restoring the recorded post-edit selection requires the target to apply synchronously.
		int documentLength = editor.TextLength;
		int selectionStart = Math.Clamp(planned.Offset, 0, documentLength);

		editor.SetSelection(selectionStart, Math.Clamp(planned.Length, 0, documentLength - selectionStart));

		return true;
	}
}
