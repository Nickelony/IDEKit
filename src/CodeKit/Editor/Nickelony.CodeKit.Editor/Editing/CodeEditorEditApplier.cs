using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Editing;

/// <summary>Applies prepared edits and line replacements to an editor through its edit target.</summary>
/// <remarks>
/// The editing extensions, the line-comment and formatting services share this applier, so a host-owned
/// <see cref="ITextEditTarget"/> and the editor's default target are resolved in one place.
/// </remarks>
internal static class CodeEditorEditApplier
{
	/// <summary>
	/// Applies a single <paramref name="operation"/> through <paramref name="editTarget"/>, or through the default
	/// target of the editor when no target is supplied.
	/// </summary>
	/// <param name="editor">The editor whose document is edited.</param>
	/// <param name="operation">The validated operation to apply.</param>
	/// <param name="editTarget">
	/// The target to apply to, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// The one operation travels as a one-operation batch, because a target applies batches under the documented
	/// edit-target contract.
	/// </remarks>
	internal static void ApplySingleOperation(CodeEditor editor, TextEditOperation operation, ITextEditTarget? editTarget)
	{
		// Every editing helper funnels through here; an editor without a document cannot apply edits
		// (the caret and the default target each need it), so the missing document fails fast instead
		// of surfacing as a null-reference failure mid-edit.
		CodeEditorValidation.ValidateDocument(editor);
		(editTarget ?? editor.EditTarget).Apply(TextEditKernel.Prepare([operation]).Edits);
	}

	/// <summary>
	/// Applies an already prepared batch through <paramref name="editTarget"/>, or through the default target
	/// of the editor when no target is supplied.
	/// </summary>
	/// <param name="editor">The editor whose document is edited.</param>
	/// <param name="edits">
	/// The prepared batch to apply; the caller keeps owning it, for example for its offset mapping.
	/// </param>
	/// <param name="editTarget">
	/// The target to apply to, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	internal static void ApplyPreparedEdits(CodeEditor editor, PreparedTextEdits edits, ITextEditTarget? editTarget)
	{
		CodeEditorValidation.ValidateDocument(editor);
		(editTarget ?? editor.EditTarget).Apply(edits);
	}

	/// <summary>Plans edits against a snapshot of the editor's document and applies them as one batch.</summary>
	/// <param name="editor">The editor whose document is edited.</param>
	/// <param name="plan">
	/// Plans the edits against the snapshot; the edits must lie inside it and not overlap,
	/// so preparation cannot reject them.
	/// </param>
	/// <param name="editTarget">
	/// The target to apply to, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <param name="afterApply">
	/// Runs after the batch is applied with the snapshot the plan read and the prepared batch, so a caller can place
	/// the caret by what changed, or <see langword="null"/> to leave the caret to the editor's anchors.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the plan
	/// held an edit that the kernel accepted; otherwise, <see langword="false"/> for a plan with no edit
	/// and for one the kernel rejects, and the document and its undo stack are untouched.
	/// </returns>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	internal static bool ApplyPlan(
		CodeEditor editor,
		Func<ITextSnapshot, IReadOnlyList<TextIncrementalEdit>> plan,
		ITextEditTarget? editTarget,
		Action<ITextSnapshot, PreparedTextEdits>? afterApply = null
	)
	{
		CodeEditorValidation.ValidateDocument(editor);

		if (editTarget is not null && !string.Equals(editTarget.Text, editor.Text, StringComparison.Ordinal))
			throw new InvalidOperationException("The edit target's content does not match the editor's document.");

		ITextSnapshot snapshot = editor.CaptureSnapshot();
		IReadOnlyList<TextIncrementalEdit> edits = plan(snapshot);

		if (edits.Count == 0)
			return false;

		TextEditPreparationResult preparation = TextEditKernel.Prepare(snapshot, edits);

		// A rejected batch is empty, so applying it would report an edit that never happened.
		if (!preparation.Succeeded)
			return false;

		ApplyPreparedEdits(editor, preparation.Edits, editTarget);
		afterApply?.Invoke(snapshot, preparation.Edits);

		return true;
	}

	/// <summary>Replaces a single text range and then selects the replacement or places the caret at its end.</summary>
	/// <param name="editor">The editor whose document is edited and whose caret is updated.</param>
	/// <param name="request">The range, its current text, the replacement and the selection outcome.</param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <remarks>
	/// The range is replaced under the shared skip-identical policy of the line-level editing helpers:
	/// when the request's replacement equals its current text the document and its undo stack are left untouched,
	/// and otherwise the range is replaced as one edit. The caret offset is computed in 64-bit arithmetic,
	/// so a replacement that grows the document cannot overflow it. It is clamped to the editor's current
	/// document length whether or not an edit was applied, because an identical replacement still moves the caret
	/// and a shrinking replacement must not leave it past the new document end.
	/// </remarks>
	internal static void ReplaceRangeSkippingIdentical(CodeEditor editor, RangeReplacementRequest request, ITextEditTarget? editTarget)
	{
		if (!string.Equals(request.CurrentText, request.Replacement, StringComparison.Ordinal))
		{
			CodeEditorEditingExtensions.ApplyEdit(
				editor,
				new TextEditRequest(new TextRange(request.StartOffset, request.CurrentText.Length), request.Replacement),
				editTarget
			);
		}

		// The final caret/selection is anchored to the editor's document: after a direct edit it is the
		// post-edit length, and after a target that does not publish to the document it is the stale
		// length the host must reconcile (see the remarks of CodeEditorEditingExtensions).
		int documentLength = editor.TextLength;
		int selectionStart = Math.Min(request.StartOffset, documentLength);

		if (request.Selection == LineReplacementSelectionMode.Select)
		{
			int selectionLength = Math.Min(request.Replacement.Length, documentLength - selectionStart);
			editor.SetSelection(selectionStart, selectionLength);
		}
		else
		{
			int caretOffset = (int)Math.Min((long)selectionStart + request.Replacement.Length, documentLength);
			editor.SetSelection(caretOffset, 0);
		}
	}
}
