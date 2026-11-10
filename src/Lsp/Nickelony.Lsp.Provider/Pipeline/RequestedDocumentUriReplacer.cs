namespace Nickelony.Lsp.Provider;

/// <summary>Names the requested document in a parsed response the way the request named it.</summary>
/// <remarks>
/// A server names the document of every location by its URI, and the path read back from the URI can differ from the request's URI,
/// for example in the case of the drive letter that LuaLS writes. A definition in the requested document therefore carries no URI,
/// as <see cref="DefinitionLocation"/> defines, and a reference or an edit of it carries the request's URI, so a host that compares URIs finds
/// its own document. The caller passes the request's normalized path, which the request pipeline resolved once, so no location normalizes it again.
/// </remarks>
internal static class RequestedDocumentUriReplacer
{
	internal static DefinitionLocation? Replace(DefinitionLocation? location, string requestFilePath, LocalPathComparisonPolicy pathComparison)
	{
		if (location?.DocumentUri is not { } documentUri || !IsRequested(documentUri, requestFilePath, pathComparison))
			return location;

		return new DefinitionLocation(location.TargetRange, documentUri: null, location.SelectionRange);
	}

	internal static IReadOnlyList<ReferenceLocation> Replace(
		IReadOnlyList<ReferenceLocation> locations,
		DocumentUri requestDocumentUri,
		string requestFilePath,
		LocalPathComparisonPolicy pathComparison
	)
	{
		return
		[
			.. locations.Select(location =>
				IsRequested(location.DocumentUri, requestFilePath, pathComparison)
					? new ReferenceLocation(requestDocumentUri, location.Range)
					: location
			),
		];
	}

	internal static WorkspaceEdit? Replace(
		WorkspaceEdit? edit,
		DocumentUri requestDocumentUri,
		string requestFilePath,
		LocalPathComparisonPolicy pathComparison
	)
	{
		if (edit is null)
			return null;

		return new WorkspaceEdit([
			.. edit.DocumentEdits.Select(documentEdit =>
				IsRequested(documentEdit.DocumentUri, requestFilePath, pathComparison)
					? new TextDocumentEdit(requestDocumentUri, documentEdit.TextEdits) { Version = documentEdit.Version }
					: documentEdit
			),
		]);
	}

	internal static IReadOnlyList<CodeAction> Replace(
		IReadOnlyList<CodeAction> actions,
		DocumentUri requestDocumentUri,
		string requestFilePath,
		LocalPathComparisonPolicy pathComparison
	)
	{
		return
		[
			.. actions.Select(action =>
				action.Edit is null
					? action
					: new CodeAction(
						title: action.Title,
						edit: Replace(edit: action.Edit, requestDocumentUri, requestFilePath, pathComparison),
						kind: action.Kind,
						isPreferred: action.IsPreferred,
						data: action.Data,
						command: action.Command
					)
			),
		];
	}

	// A response path and the request's path are both normalized already, and a response URI that is no file names another document.
	private static bool IsRequested(DocumentUri documentUri, string requestFilePath, LocalPathComparisonPolicy pathComparison) =>
		documentUri.LocalPath is { } path && pathComparison.Comparer.Equals(path, requestFilePath);
}
