using Nickelony.CodeKit.Editor.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Editing;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Editing;

#endif

/// <summary>
/// Applies the edits that a <see cref="WorkspaceEdit"/>, such as the one of a code action or a rename, makes to the document of an editor.
/// </summary>
public static class TextEditorWorkspaceEditExtensions
{
	private static readonly DocumentFormatterService s_applier = new();

	/// <summary>
	/// Applies the edits that <paramref name="edit"/> makes to the document <paramref name="documentUri"/> names, as one undo step.
	/// </summary>
	/// <param name="textEditor">The editor that shows the document.</param>
	/// <param name="edit">The edit whose document edits are applied.</param>
	/// <param name="documentUri">The URI of the editor's document; the document edits that name it with the same spelling are applied.</param>
	/// <param name="editTarget">
	/// The host-owned target to which the edits are applied, or <see langword="null"/> to edit the editor's document directly. A supplied target
	/// must hold the same content as the editor's document.
	/// </param>
	/// <returns>
	/// <see cref="TextEditConversionOutcome.Converted"/> when the edits were applied, which includes an edit
	/// with none for the document; otherwise, why nothing changed.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textEditor"/>, <paramref name="edit"/>, or <paramref name="documentUri"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The edits address the editor's current text, so a host rejects an edit
	/// that was computed for older text before it applies it. One edit that ends before it starts, or two that overlap, change nothing. The caret,
	/// the selection and the scroll position stay with the text around them, as they do when the document is formatted. The call carries
	/// out nothing else of the edit: the edits of other documents and the file operations are skipped, and several steps that name the document apply
	/// as one batch over the current text, as the store applier plans them. A host that must carry out an edit as a whole, in the order of its steps,
	/// uses that applier.
	/// </remarks>
	public static TextEditConversionOutcome ApplyDocumentEdits(
		this TextEditor textEditor,
		WorkspaceEdit edit,
		DocumentUri documentUri,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(textEditor);
		ArgumentNullException.ThrowIfNull(edit);

		ArgumentNullException.ThrowIfNull(documentUri);

		if (textEditor.Document is null)
			throw new InvalidOperationException("The editor has no document assigned.");

		List<TextEdit> edits =
		[
			.. edit
				.DocumentEdits.Where(documentEdit => string.Equals(documentEdit.DocumentUri.ToString(), documentUri.ToString(), StringComparison.Ordinal))
				.SelectMany(documentEdit => documentEdit.TextEdits),
		];

		TextEditConversionOutcome outcome = TextEditConversion.Convert(textEditor.Text, edits, out PreparedTextEdits prepared);

		if (outcome == TextEditConversionOutcome.Converted && prepared.Operations.Count > 0)
			s_applier.ApplyEdits(textEditor.GetCodeEditor(), prepared, editTarget);

		return outcome;
	}
}
