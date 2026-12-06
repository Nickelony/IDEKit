using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.Editor.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Editing;

/// <summary>
/// Applies the edits that a <see cref="WorkspaceEdit"/>, such as the one of a code action or a rename,
/// makes to the document of an editor.
/// </summary>
public static class CodeEditorWorkspaceEditExtensions
{
	private static readonly DocumentFormatterService s_applier = new();

	private static readonly DocumentIdentityPolicy s_defaultIdentity = new();

	/// <summary>
	/// Applies the edits that <paramref name="edit"/> makes to the document <paramref name="documentUri"/> names,
	/// as one undo step.
	/// </summary>
	/// <param name="editor">The editor that shows the document.</param>
	/// <param name="edit">The edit whose document edits are applied.</param>
	/// <param name="documentUri">
	/// The URI of the editor's document; the document edits that name the same document under
	/// <paramref name="identityPolicy"/> are applied.
	/// </param>
	/// <param name="editTarget">
	/// The host-owned target to which the edits are applied, or <see langword="null"/> to edit
	/// the editor's document directly. A supplied target must hold the same content as the editor's document.
	/// </param>
	/// <param name="identityPolicy">
	/// The rule that decides which spellings of a URI name one document, or <see langword="null"/> for the default
	/// policy of the platform, which ignores the case of a path where the platform does.
	/// </param>
	/// <returns>
	/// <see cref="TextEditConversionOutcome.Converted"/> when the edits were applied, which includes an edit
	/// with none for the document; otherwise, why nothing changed.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="edit"/>, or <paramref name="documentUri"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// Without an <paramref name="identityPolicy"/>, the document edits are matched to <paramref name="documentUri"/> by the identity
	/// policy of the platform, not by the spelling of the URI, so on a platform that ignores the case of a path an edit that spells the path
	/// in another case applies.
	/// The edits address the editor's current text, so a host rejects an edit that was computed for older
	/// text before it applies it. One edit that ends before it starts, or two that overlap, change nothing. The caret,
	/// the selection and the scroll position stay with the text around them, as they do when the document is formatted.
	/// The call carries out nothing else of the edit: the edits of other documents and the file operations are skipped,
	/// and several steps that name the document apply as one batch over the current text, as the store
	/// applier plans them. A host that must carry out an edit as a whole, in the order of its steps, uses that applier.
	/// </remarks>
	public static TextEditConversionOutcome ApplyDocumentEdits(
		this CodeEditor editor,
		WorkspaceEdit edit,
		DocumentUri documentUri,
		ITextEditTarget? editTarget = null,
		DocumentIdentityPolicy? identityPolicy = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(edit);

		ArgumentNullException.ThrowIfNull(documentUri);

		if (!editor.HasDocument)
			throw new InvalidOperationException("The editor has no document assigned.");

		DocumentUriComparer comparer = (identityPolicy ?? s_defaultIdentity).Comparer;

		List<TextEdit> edits =
		[
			.. edit
				.DocumentEdits.Where(documentEdit => comparer.Equals(documentEdit.DocumentUri, documentUri))
				.SelectMany(documentEdit => documentEdit.TextEdits),
		];

		TextEditConversionOutcome outcome = TextEditConversion.Convert(editor.Text, edits, out PreparedTextEdits prepared);

		if (outcome == TextEditConversionOutcome.Converted && prepared.Operations.Count > 0)
			s_applier.ApplyEdits(editor, prepared, editTarget);

		return outcome;
	}
}
