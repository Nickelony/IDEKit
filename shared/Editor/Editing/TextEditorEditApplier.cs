using Nickelony.CodeKit.Text.Editing;
#if AVALONIA
using AvaloniaEdit;

namespace Nickelony.CodeKit.Editor.Avalonia.Editing;

#else
using ICSharpCode.AvalonEdit;

namespace Nickelony.CodeKit.Editor.Wpf.Editing;

#endif // AVALONIA

/// <summary>Applies the operations of a keystroke to an editor through its edit target.</summary>
/// <remarks>
/// The auto-closing service applies one operation for each keystroke, and the default target of the editor
/// takes it without the <see cref="PreparedTextEdits"/> carrier and its defensive copy. A selection of several parts,
/// such as a column selection, travels as one batch. The other editing helpers work over the editor contract
/// and prepare a batch.
/// </remarks>
internal static class TextEditorEditApplier
{
	/// <summary>
	/// Applies a single <paramref name="operation"/> through <paramref name="editTarget"/>, or directly to the editor's
	/// document when no target is supplied.
	/// </summary>
	/// <param name="textEditor">The editor whose document is edited.</param>
	/// <param name="operation">The validated operation to apply.</param>
	/// <param name="editTarget">
	/// The target to apply to, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// This is the single-operation fast path of the typing hot path. For the default target it bypasses the carrier;
	/// a host target keeps the documented batch contract, so the one operation travels as a one-operation batch.
	/// </remarks>
	internal static void ApplySingleOperation(TextEditor textEditor, TextEditOperation operation, ITextEditTarget? editTarget)
	{
		// An editor without a document cannot apply edits (the caret and the default target each need it), so the missing document
		// fails fast instead of surfacing as a null-reference failure mid-edit.
		TextEditorValidation.ValidateDocument(textEditor);

		ITextEditTarget target = editTarget ?? textEditor.GetCodeEditor().EditTarget;

		if (target is TextEditorEditTarget defaultTarget)
			defaultTarget.ApplySingle(operation);
		else
			target.Apply(TextEditKernel.Prepare([operation]).Edits);
	}

	/// <summary>
	/// Applies <paramref name="operations"/> as one batch through <paramref name="editTarget"/>,
	/// or directly to the editor's document when no target is supplied.
	/// </summary>
	/// <param name="textEditor">The editor whose document is edited.</param>
	/// <param name="operations">The operations to apply, which do not overlap.</param>
	/// <param name="editTarget">
	/// The target to apply to, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	internal static void ApplyBatch(TextEditor textEditor, IReadOnlyList<TextEditOperation> operations, ITextEditTarget? editTarget)
	{
		TextEditorValidation.ValidateDocument(textEditor);

		ITextEditTarget target = editTarget ?? textEditor.GetCodeEditor().EditTarget;

		target.Apply(TextEditKernel.Prepare(operations).Edits);
	}
}
