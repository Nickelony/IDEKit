using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Editing;

/// <summary>
/// Provides programmatic text insertion, replacement, and line-based editing for a <see cref="CodeEditor"/>.
/// </summary>
/// <remarks>
/// <para>
/// The helpers must be called on the editor's thread. Editing is synchronous, so a host that tracks
/// content changes updates its own state after the call. The edit operations apply to the editor's document by default;
/// pass a host-owned <see cref="ITextEditTarget"/> to route the edit through it instead, under the contract
/// that type describes. The selection and caret helpers never use an edit target, so a host that owns its documents
/// must observe those calls and keep its own content in sync.
/// </para>
/// <para>
/// The caret is always clamped to the current length of the editor's document. That document does not reflect
/// a target's post-edit content until the host applies the change, so a target that returns without updating
/// the document leaves the requested caret clamped to that stale length.
/// </para>
/// </remarks>
public static class CodeEditorEditingExtensions
{
	/// <summary>
	/// Applies a single text edit described by <paramref name="request"/> and places the caret
	/// at the request's caret offset, or immediately after the inserted text when no caret offset is set.
	/// </summary>
	/// <param name="editor">The editor whose caret is updated.</param>
	/// <param name="request">The edit to apply.</param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/> is <see langword="null"/>, or <paramref name="request"/> carries a
	/// <see langword="null"/> <see cref="TextEditRequest.NewText"/>, as a <see langword="default"/> request does.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The target, or the editor's document without one, rejects the requested range.
	/// </exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// With no edit target, the default target records the edit as one undo step. A request with an empty
	/// <see cref="TextEditRequest.Range"/> inserts <see cref="TextEditRequest.NewText"/> at the offset of that range.
	/// </remarks>
	public static void ApplyEdit(this CodeEditor editor, TextEditRequest request, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(request.NewText, nameof(request));

		CodeEditorEditApplier.ApplySingleOperation(
			editor,
			new TextEditOperation(range: request.Range, newText: request.NewText, editIndex: 0),
			editTarget
		);

		// The default caret offset is computed in 64-bit arithmetic so a large insert cannot overflow.
		long requestedCaretOffset = request.CaretOffsetAfterEdit ?? ((long)request.Range.Offset + request.NewText.Length);

		editor.CaretOffset = (int)Math.Clamp(requestedCaretOffset, 0L, editor.TextLength);
	}

	/// <summary>
	/// Inserts <paramref name="newText"/> at <paramref name="offset"/> as a single edit operation and places
	/// the caret immediately after the inserted text.
	/// </summary>
	/// <param name="editor">The editor whose caret is updated.</param>
	/// <param name="offset">The zero-based offset at which to insert the text.</param>
	/// <param name="newText">The text to insert.</param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/> or <paramref name="newText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="offset"/> is negative, or the target (or the editor's
	/// document without one) rejects the requested range.
	/// </exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// Replacing a range or setting the caret explicitly goes
	/// through <see cref="ApplyEdit(CodeEditor, TextEditRequest, ITextEditTarget?)"/>.
	/// </remarks>
	public static void InsertText(this CodeEditor editor, int offset, string newText, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(newText);

		ArgumentOutOfRangeException.ThrowIfNegative(offset);

		ApplyEdit(editor, new TextEditRequest(new TextRange(offset, 0), newText), editTarget);
	}

	/// <summary>Selects a document line's content, excluding its line terminator.</summary>
	/// <param name="editor">The editor whose selection is updated.</param>
	/// <param name="lineNumber">The one-based line whose content is selected.</param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="lineNumber"/> is not a line of the document.
	/// </exception>
	public static void SelectLine(this CodeEditor editor, int lineNumber)
	{
		ArgumentNullException.ThrowIfNull(editor);

		CodeEditorValidation.ValidateDocument(editor);
		CodeEditorValidation.ValidateLine(editor, lineNumber);

		editor.SetSelection(editor.GetLineOffset(lineNumber), editor.GetLineLength(lineNumber));
	}

	/// <summary>
	/// Replaces a document line's content and places the caret immediately after the replacement text.
	/// </summary>
	/// <param name="editor">The editor whose document is updated.</param>
	/// <param name="lineNumber">The one-based line whose content is replaced.</param>
	/// <param name="replacement">The replacement text.</param>
	/// <param name="selectionMode">What happens to the selection after the replacement.</param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/> or <paramref name="replacement"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="lineNumber"/> is not a line of the document.
	/// </exception>
	/// <remarks>
	/// The replaced line's terminator is preserved, so the caret ends up in front
	/// of it when one is present, and the caret is always placed at the end of the replacement text even when that text
	/// spans multiple lines. When <paramref name="selectionMode"/> is
	/// <see cref="LineReplacementSelectionMode.Select"/>, the replacement stays selected with the caret at its end.
	/// Replacing a line with identical text leaves the document and its undo stack untouched. The post-edit selection
	/// is applied to the editor's document, also when <paramref name="editTarget"/> is supplied.
	/// </remarks>
	public static void ReplaceLine(
		this CodeEditor editor,
		int lineNumber,
		string replacement,
		LineReplacementSelectionMode selectionMode = LineReplacementSelectionMode.Collapse,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(replacement);

		CodeEditorValidation.ValidateDocument(editor);
		CodeEditorValidation.ValidateLine(editor, lineNumber);

		int lineOffset = editor.GetLineOffset(lineNumber);

		// The skip-identical policy and the post-edit selection clamp are shared with
		// TryReplaceFirstMatchingLine.
		CodeEditorEditApplier.ReplaceRangeSkippingIdentical(
			editor,

			new RangeReplacementRequest(
				StartOffset: lineOffset,
				CurrentText: editor.GetText(lineOffset, editor.GetLineLength(lineNumber)),
				replacement,
				selectionMode
			),

			editTarget
		);
	}

	/// <summary>
	/// Replaces the first document line for which <paramref name="replacementSelector"/> returns replacement text.
	/// </summary>
	/// <param name="editor">The editor containing the lines to inspect.</param>
	/// <param name="replacementSelector">
	/// Returns replacement text for a line, or <see langword="null"/> to skip that line.
	/// </param>
	/// <param name="scrollingMode">
	/// <see cref="LineScrollingMode.ScrollToLine"/> to scroll
	/// to the replaced line; otherwise, <see cref="LineScrollingMode.LeaveUnchanged"/>.
	/// </param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when a matching line was found; otherwise, <see langword="false"/>,
	/// which includes an editor without a document.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/> or <paramref name="replacementSelector"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The scan inspects a snapshot of the document one line at a time and edits only the first
	/// matching line's range, optionally scrolling to it. The selector must not mutate the document, because the scan
	/// captures the matching line's offset, text, and number and a mutation during the scan invalidates those captures.
	/// When the replacement text equals the current line text the document and its undo stack are left untouched,
	/// but the line is still reported found and the caret still moves to the end of the resulting line text,
	/// including after a multi-line replacement. A target that does not update the editor's document
	/// still has the caret applied against the editor's document.
	/// </remarks>
	public static bool TryReplaceFirstMatchingLine(
		this CodeEditor editor,
		Func<string, string?> replacementSelector,
		LineScrollingMode scrollingMode = LineScrollingMode.ScrollToLine,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(replacementSelector);

		// A Try member reports failure instead of throwing: an editor without a document has no lines
		// to scan.
		if (!editor.HasDocument)
			return false;

		bool matched = false;
		int matchedLineNumber = 0;

		string matchedLineText = string.Empty;
		string matchedReplacementText = string.Empty;

		int matchedLineOffset = 0;

		// Find the match before editing, because the document must not change while its lines are enumerated, and the captured line data must
		// describe the document as scanned. The scan captures the offset and the line number, so the edit and the scroll use the scanned
		// range and line, even if the snapshot would resolve differently after a mutation-performing selector.
		ITextSnapshot snapshot = editor.CaptureSnapshot();

		foreach (ITextLine line in snapshot.Lines)
		{
			string lineText = snapshot.GetText(line.Offset, line.Length);
			string? replacementText = replacementSelector(lineText);

			if (replacementText is null)
				continue;

			matched = true;
			matchedLineNumber = line.LineNumber;
			matchedLineText = lineText;
			matchedReplacementText = replacementText;
			matchedLineOffset = line.Offset;

			break;
		}

		if (!matched)
			return false;

		// The scanned range goes through the shared skip-identical core, so an identical replacement
		// leaves the document and undo stack untouched while the caret still moves, and the caret is
		// clamped by the same rule as ReplaceLine.
		CodeEditorEditApplier.ReplaceRangeSkippingIdentical(
			editor,

			new RangeReplacementRequest(
				StartOffset: matchedLineOffset,
				CurrentText: matchedLineText,
				Replacement: matchedReplacementText,
				Selection: LineReplacementSelectionMode.Collapse
			),

			editTarget
		);

		if (scrollingMode == LineScrollingMode.ScrollToLine)
			editor.RevealLine(matchedLineNumber);

		return true;
	}

	/// <summary>
	/// Replaces the entire document content with minimal edits, keeping the caret,
	/// the selection and the scroll position.
	/// </summary>
	/// <param name="editor">The editor whose document is updated.</param>
	/// <param name="newText">The content to set.</param>
	/// <param name="editTarget">
	/// The target that receives the edits, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/> or <paramref name="newText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or the content of <paramref name="editTarget"/> differs
	/// from the editor's document.
	/// </exception>
	/// <remarks>
	/// The edits are the ones <see cref="TextIncrementalEditCalculator.ComputeHunkEdits"/> computes:
	/// one per changed line, or per changed run of lines that adds or removes lines,
	/// each trimmed to the characters that differ, and applied as one batch.
	/// A caret or a selection that no edit replaces keeps its place, also between two edits, and one inside a replaced
	/// span moves to the end of the line that has the caret's old line number. A change that rewrites many lines in place,
	/// such as an undo of a conversion of the indentation, therefore leaves the caret and the selection on their text.
	/// Identical content leaves the document, its undo stack and the selection untouched.
	/// </remarks>
	public static void ReplaceText(this CodeEditor editor, string newText, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(newText);

		CodeEditorValidation.ValidateDocument(editor);

		string currentContent = editor.Text;

		// The edit is computed against the editor's document, so a target that holds other text would receive offsets that do not belong to it.
		if (editTarget is not null && !string.Equals(editTarget.Text, currentContent, StringComparison.Ordinal))
			throw new InvalidOperationException("The edit target's content does not match the editor's document.");

		IReadOnlyList<TextIncrementalEdit> changes = TextIncrementalEditCalculator.ComputeHunkEdits(currentContent, newText);

		if (changes.Count == 0)
			return;

		PreparedTextEdits edits = TextEditKernel
			.Prepare([.. changes.Select((change, index) => new TextEditOperation(range: change.Range, newText: change.NewText, editIndex: index))])
			.Edits;

		ViewPreservingEditApplier.Apply(editor, edits, editTarget);
	}
}
