using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// Renames the segment of the dotted name at the caret in the document of the request and in every other open document of the sample language.
/// </summary>
/// <remarks>
/// A dotted path names the symbol, so renaming <c>shout</c> in <c>function util.shout(text)</c> writes <c>util.yell</c> there and in each document
/// that calls <c>util.shout</c>, and the qualifier stays.
/// </remarks>
internal sealed class IdentifierRenameProvider : IRenameProvider
{
	private readonly Func<IReadOnlyList<(string DocumentId, string Text)>> _openDocuments;

	/// <param name="openDocuments">
	/// Lists the open documents of the sample language with their current text. The provider calls it before its first <see langword="await"/>,
	/// so it runs on the thread of the request, where an editor allows its text.
	/// </param>
	internal IdentifierRenameProvider(Func<IReadOnlyList<(string DocumentId, string Text)>> openDocuments) => _openDocuments = openDocuments;

	public Task<WorkspaceEdit?> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default)
	{
		if (IdentifierScanner.FindSymbolPath(request.DocumentText, request.SymbolOffset) is not { } path)
			return Task.FromResult<WorkspaceEdit?>(null);

		List<TextDocumentEdit> documents = [];

		// The request carries the text of its own document, so the list of open documents is read for the others.
		if (CreateEdit(documentId: request.DocumentId, text: request.DocumentText, path, newName: request.NewName) is { } own)
			documents.Add(own);

		foreach ((string documentId, string text) in _openDocuments())
		{
			if (
				!SampleDocuments.PathComparer.Equals(documentId, request.DocumentId)
				&& CreateEdit(documentId, text, path, newName: request.NewName) is { } edit
			)
			{
				documents.Add(edit);
			}
		}

		return Task.FromResult<WorkspaceEdit?>(new WorkspaceEdit(documents));
	}

	private static TextDocumentEdit? CreateEdit(string documentId, string text, string path, string newName)
	{
		var lineMap = TextLineMap.Build(text);

		List<TextEdit> edits =
		[
			.. IdentifierScanner
				.FindSegments(text, path)
				.Select(segment => new TextEdit(
					new TextPositionRange(lineMap.GetPosition(segment.Offset), lineMap.GetPosition(segment.EndOffset)),
					newName
				)),
		];

		return edits.Count == 0 ? null : new TextDocumentEdit(documentId, edits);
	}
}
