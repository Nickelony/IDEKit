using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>Creates and applies block-comment toggles for the selection of the document of an editor.</summary>
/// <remarks>
/// The plan is editor-neutral and lives in <see cref="BlockCommentPlanner"/>,
/// which <see cref="TryCreatePlan"/> delegates to over a snapshot. <see cref="ApplyEdit"/> applies the plan
/// as one batch, so the editor's anchors keep the folds, bookmarks and markers of the text it leaves in place.
/// </remarks>
public sealed class BlockCommentService
{
	private const string InstanceSeamJustification =
		"A host composes the service beside LineCommentService, so its members stay instance members, and a static member would break that composition.";

	/// <summary>Creates the plan of a block-comment toggle for the selection.</summary>
	/// <param name="snapshot">A snapshot of the editor's document, which holds the selection.</param>
	/// <param name="selection">The zero-based selection range within the document.</param>
	/// <param name="commentSyntax">The comment syntax of the language.</param>
	/// <param name="plan">
	/// The created plan when the method returns <see langword="true"/>; otherwise, the default plan.
	/// </param>
	/// <returns><see langword="true"/> when the toggle changes the text; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The offsets of the plan are valid only for the document state at call time, so a caller that applies it later
	/// must create it again.
	/// </remarks>
	[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = InstanceSeamJustification)]
	public bool TryCreatePlan(ITextSnapshot snapshot, TextRange selection, CommentSyntax commentSyntax, out BlockCommentPlan plan)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		return BlockCommentPlanner.TryPlan(new BlockCommentRequest(snapshot, selection, commentSyntax), out plan);
	}

	/// <summary>Toggles a block comment around the editor's current selection, as one undo step.</summary>
	/// <param name="editor">The editor whose current selection is toggled.</param>
	/// <param name="commentSyntax">The comment syntax of the language.</param>
	/// <param name="editTarget">
	/// The target that receives the edits, or <see langword="null"/> to edit the editor's document directly.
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
	/// The planned selection is restored after the edit, so a supplied target must apply the edits before it returns.
	/// </remarks>
	[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = InstanceSeamJustification)]
	public bool ApplyEdit(CodeEditor editor, CommentSyntax commentSyntax, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(editor);

		TextRange selection = editor.Selection;
		TextRange planned = default;

		bool changed = CodeEditorEditApplier.ApplyPlan(
			editor,

			snapshot =>
			{
				if (!BlockCommentPlanner.TryPlan(new BlockCommentRequest(snapshot, selection, commentSyntax), out BlockCommentPlan plan))
					return [];

				planned = plan.Selection;

				return plan.Edits;
			},

			editTarget
		);

		if (!changed)
			return false;

		int length = editor.TextLength;
		int start = Math.Clamp(planned.Offset, 0, length);

		editor.SetSelection(start, Math.Clamp(planned.Length, 0, length - start));

		return true;
	}
}
