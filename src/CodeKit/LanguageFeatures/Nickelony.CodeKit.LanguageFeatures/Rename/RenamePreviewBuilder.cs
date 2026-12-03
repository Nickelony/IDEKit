using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Rename;

/// <summary>Builds the <see cref="RenamePreview"/> of a rename edit from the texts the edit addresses.</summary>
/// <remarks>
/// The builder reads the texts and applies nothing, and it lists the text edits of the edit alone,
/// not its file operations. A document whose text the host cannot supply still appears with its edits,
/// which carry no original text, so the preview lists every document that the rename would touch.
/// </remarks>
public static class RenamePreviewBuilder
{
	/// <summary>Builds the preview of an edit.</summary>
	/// <param name="edit">The edit that a rename provider returned.</param>
	/// <param name="getDocumentText">
	/// Returns the current text of a document, or <see langword="null"/> when the host has none for it.
	/// </param>
	/// <returns>
	/// The preview, with the edits of each document ordered by position and a document without edits left out.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="edit"/> or <paramref name="getDocumentText"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The callback is called once for each entry of the edit that holds text edits. A document that appears twice
	/// in the edit keeps its two entries, in the order of the edit.
	/// </remarks>
	public static RenamePreview Build(WorkspaceEdit edit, Func<DocumentUri, string?> getDocumentText)
	{
		ArgumentNullException.ThrowIfNull(edit);
		ArgumentNullException.ThrowIfNull(getDocumentText);

		List<RenamePreviewDocument> documents = [];

		foreach (TextDocumentEdit documentEdit in edit.DocumentEdits)
		{
			if (documentEdit.TextEdits.Count == 0)
				continue;

			string? text = getDocumentText(documentEdit.DocumentUri);
			TextLineMap? lineMap = text is null ? null : TextLineMap.Build(text);

			RenamePreviewEdit[] edits =
			[
				.. documentEdit
					.TextEdits.Select(textEdit => CreateEdit(textEdit, text, lineMap))
					.OrderBy(static edit => edit.Range.Start)
					.ThenBy(static edit => edit.Range.End),
			];

			documents.Add(new RenamePreviewDocument(documentEdit.DocumentUri, edits));
		}

		return new RenamePreview(documents);
	}

	private static RenamePreviewEdit CreateEdit(TextEdit textEdit, string? text, TextLineMap? lineMap)
	{
		var edit = new RenamePreviewEdit(textEdit.Range, textEdit.NewText);

		if (text is null || lineMap is null || !lineMap.TryGetOffsetRange(textEdit.Range, out TextRange range))
			return edit;

		int startLineIndex = lineMap.GetPosition(range.Offset).Line;
		int endLineIndex = lineMap.GetPosition(range.EndOffset).Line;

		int lineStart = lineMap.GetLineStartOffset(startLineIndex);
		int endLineEnd = lineMap.GetLineStartOffset(endLineIndex) + lineMap.GetLineLength(endLineIndex);

		return edit with
		{
			OriginalText = text.Substring(range.Offset, range.Length),
			OriginalLine = lineMap.GetLineText(startLineIndex),

			ResultLine = string.Concat(
				text.AsSpan(lineStart, range.Offset - lineStart),
				textEdit.NewText,
				text.AsSpan(range.EndOffset, endLineEnd - range.EndOffset)
			),
		};
	}
}
