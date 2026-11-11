using Nickelony.CodeKit.Editor.Comments;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Nickelony.CodeKit.Editor.Wpf.Editing;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Comments;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Comments;

#endif

/// <summary>Creates and applies line-comment edits for selected lines in the editor's <see cref="TextDocument"/>.</summary>
/// <remarks>
/// The edit computation is editor-neutral and lives in <see cref="LineCommentPlanner"/>, which <see cref="TryCreateEdit"/> delegates
/// to over a <see cref="TextDocumentSnapshot"/>. <see cref="ApplyEdit"/> edits the editor's document directly by default; pass a host-owned
/// <see cref="ITextEditTarget"/> to route the edit through it instead.
/// </remarks>
public sealed class LineCommentService : ILineCommentService
{
	/// <inheritdoc/>
	public bool TryCreateEdit(
		TextDocument document,
		TextRange selection,
		CommentSyntax commentSyntax,
		LineCommentActionKind action,
		LineCommentSpacingStyle spacing,
		LineCommentPlacementMode placement,
		out LineCommentEdit edit
	)
	{
		ArgumentNullException.ThrowIfNull(document);

		return LineCommentPlanner.TryCreateEdit(
			new LineCommentRequest(Snapshot: new TextDocumentSnapshot(document), selection, Syntax: commentSyntax, action, spacing) { Placement = placement },
			out edit
		);
	}

	/// <inheritdoc/>
	public void ApplyEdit(
		TextEditor editor,
		CommentSyntax commentSyntax,
		LineCommentActionKind action,
		LineCommentSpacingStyle spacing = LineCommentSpacingStyle.SpaceAfterDelimiter,
		LineCommentPlacementMode placement = LineCommentPlacementMode.AtLineIndentation,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);

		TextEditorValidation.RequireDocument(editor);

		if (
			!TryCreateEdit(
				document: editor.Document,
				selection: new TextRange(editor.SelectionStart, editor.SelectionLength),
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
		string replacedText = editor.Document.GetText(edit.ReplaceRange.Offset, edit.ReplaceRange.Length);

		if (string.Equals(replacedText, edit.NewText, StringComparison.Ordinal))
			return;

		TextEditorEditApplier.ApplySingleOperation(
			editor,
			new TextEditOperation(range: edit.ReplaceRange, newText: edit.NewText, editIndex: 0),
			editTarget
		);

		// Restoring the recorded post-edit selection requires the target to apply synchronously.
		int documentLength = editor.Document.TextLength;
		int selectionStart = Math.Clamp(edit.Selection.Offset, 0, documentLength);
		int selectionLength = Math.Clamp(edit.Selection.Length, 0, documentLength - selectionStart);

		editor.Select(selectionStart, selectionLength);
	}
}
