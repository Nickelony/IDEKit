using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>Creates and applies line-comment edits for selected lines in the document of an editor.</summary>
/// <remarks>
/// The edit computation is editor-neutral and lives in <see cref="LineCommentPlanner"/>,
/// which <see cref="TryCreateEdit"/> delegates to over a snapshot. <see cref="ApplyEdit"/> edits the editor's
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

	/// <summary>Creates an edit for the requested line-comment transformation on the selected lines.</summary>
	/// <param name="snapshot">A snapshot of the editor's document, which holds the selection.</param>
	/// <param name="selection">The zero-based selection range within the document.</param>
	/// <param name="commentSyntax">The comment syntax whose line-comment delimiter is applied.</param>
	/// <param name="action">The line-comment transformation to apply.</param>
	/// <param name="spacing">
	/// How a commented line follows its delimiter; see <see cref="LineCommentSpacingStyle"/>.
	/// </param>
	/// <param name="placement">
	/// Where the delimiter goes on each commented line; see <see cref="LineCommentPlacementMode"/>.
	/// </param>
	/// <param name="edit">
	/// The created edit when the method returns <see langword="true"/>; otherwise, the default edit.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the document contains text and <paramref name="commentSyntax"/> provides
	/// a non-blank line-comment delimiter; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The transformation covers every line the selection touches: a non-collapsed selection ending at a line start
	/// excludes that line, while a collapsed selection at a line start includes it. The returned edit can be a no-op
	/// when no selected line changes; <see cref="ApplyEdit"/> skips identical text, and a caller that applies
	/// edits directly should too, to avoid a pointless undo entry. The edit's offsets are valid only for the document
	/// state at call time, so a caller that applies it later must re-create it. The method takes the snapshot
	/// and the options separately instead of a <see cref="LineCommentRequest"/>; a caller that builds a request calls
	/// <see cref="LineCommentPlanner"/> directly.
	/// </remarks>
	[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = InstanceSeamJustification)]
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

	/// <summary>Applies the requested line-comment transformation to the editor's current selection.</summary>
	/// <param name="editor">The editor whose current selection is transformed.</param>
	/// <param name="commentSyntax">The syntax providing the line-comment delimiter.</param>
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
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// A transformation that would not change the selected text is not applied, so the document
	/// and undo stack stay untouched when no selected line has the delimiter to remove. A supplied target must apply
	/// the operation synchronously within the call, because the recorded post-edit selection is restored right
	/// after the target returns; a target that publishes the change later leaves the selection on stale content.
	/// </remarks>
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
