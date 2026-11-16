using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Rename;

/// <summary>Builds the <see cref="RenamePreview"/> of a rename edit from the texts the edit addresses.</summary>
/// <remarks>
/// The builder reads the texts and applies nothing, and it lists the text edits of the edit alone,
/// not its file operations. A document whose text the host cannot supply still appears with its changes,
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
	/// The preview, with the changes of each document ordered by position and a document without edits left out.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="edit"/> or <paramref name="getDocumentText"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The callback is called once for each entry of the edit that holds changes. A document that appears twice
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

			RenamePreviewChange[] changes =
			[
				.. documentEdit
					.TextEdits.Select(textEdit => CreateChange(textEdit, text, lineMap))
					.OrderBy(static change => change.Range.Start)
					.ThenBy(static change => change.Range.End),
			];

			documents.Add(new RenamePreviewDocument(documentEdit.DocumentUri, changes));
		}

		return new RenamePreview(documents);
	}

	private static RenamePreviewChange CreateChange(TextEdit textEdit, string? text, TextLineMap? lineMap)
	{
		var change = new RenamePreviewChange(textEdit.Range, textEdit.NewText);

		if (text is null || lineMap is null || !lineMap.TryGetOffsets(textEdit.Range, out TextRange range))
			return change;

		int startLine = lineMap.GetPosition(range.Offset).Line;
		int endLine = lineMap.GetPosition(range.EndOffset).Line;

		int lineStart = lineMap.GetLineStartOffset(startLine);
		int endLineEnd = lineMap.GetLineStartOffset(endLine) + lineMap.GetLineLength(endLine);

		return change with
		{
			OriginalText = text.Substring(range.Offset, range.Length),
			OriginalLine = lineMap.GetLineText(startLine),

			ResultLine = string.Concat(
				text.AsSpan(lineStart, range.Offset - lineStart),
				textEdit.NewText,
				text.AsSpan(range.EndOffset, endLineEnd - range.EndOffset)
			),
		};
	}
}
