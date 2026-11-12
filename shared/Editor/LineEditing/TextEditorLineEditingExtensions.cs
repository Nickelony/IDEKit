using Nickelony.CodeKit.Editor.LineEditing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using Nickelony.CodeKit.Editor.Wpf.Editing;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.LineEditing;

#else

namespace Nickelony.CodeKit.Editor.Wpf.LineEditing;

#endif

/// <summary>Duplicates, moves, joins and deletes the lines of an editor's selection.</summary>
/// <remarks>
/// <para>
/// The rules are those of <see cref="LineEditPlanner"/>. A command is one undo step, and the editor's own anchors keep the folds,
/// bookmarks and markers of the text that stays in place. A collapsed fold of the editor's folding manager counts as one line.
/// </para>
/// <para>
/// The command acts on the stream selection; the caret and the selection come back as the planner placed them, and the view scrolls to the caret.
/// </para>
/// </remarks>
public static class TextEditorLineEditingExtensions
{
	/// <summary>Applies a line command to the lines the editor's selection touches.</summary>
	/// <param name="textEditor">The editor whose document is edited.</param>
	/// <param name="kind">The command to apply.</param>
	/// <param name="editTarget">The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.</param>
	/// <returns>
	/// <see langword="true"/> when the command changed the text; otherwise, <see langword="false"/>, and the document and its undo stack
	/// are untouched.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="LineEditKind"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The caret and the selection are restored after the edit, so a supplied target must apply the edit synchronously within the call.
	/// </remarks>
	public static bool ApplyLineEdit(this TextEditor textEditor, LineEditKind kind, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(textEditor);

		TextEditorValidation.RequireDocument(textEditor);

		var before = new EditorSelection(textEditor.CaretOffset, new TextRange(textEditor.SelectionStart, textEditor.SelectionLength));

		IReadOnlyList<TextRange> folds = CollectFoldedRanges(textEditor);
		EditorSelection after = default;

		bool changed = TextEditorEditApplier.ApplyPlan(
			textEditor,

			snapshot =>
			{
				var request = new LineEditRequest(snapshot, before, kind)
				{
					FoldedRanges = folds,
					FallbackTerminator = LineTerminatorSubscription.GetChosenStyle(textEditor),
				};

				if (!LineEditPlanner.TryPlan(request, out LineEditPlan plan))
					return [];

				after = plan.Selection;

				return plan.Edits;
			},

			editTarget
		);

		if (!changed)
			return false;

		int length = textEditor.Document.TextLength;
		int start = Math.Clamp(after.Selection.Offset, 0, length);

		textEditor.Select(start, Math.Clamp(after.Selection.Length, 0, length - start));
		textEditor.CaretOffset = Math.Clamp(after.CaretOffset, 0, length);
		textEditor.TextArea.Caret.BringCaretToView();

		return true;
	}

	private static List<TextRange> CollectFoldedRanges(TextEditor textEditor)
	{
		var ranges = new List<TextRange>();

		if (textEditor.TextArea.GetService(typeof(FoldingManager)) is not FoldingManager manager)
			return ranges;

		foreach (FoldingSection section in manager.AllFoldings)
		{
			if (section.IsFolded && section.Length > 0)
				ranges.Add(new TextRange(section.StartOffset, section.Length));
		}

		return ranges;
	}
}
