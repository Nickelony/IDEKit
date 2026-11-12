namespace Nickelony.Lsp.Provider;

/// <summary>Names the requested document in a parsed response the way the request named it.</summary>
/// <remarks>
/// A server names the document of every location by its URI, and the path read back from the URI can differ from the request's URI,
/// for example in the case of the drive letter that LuaLS writes. A definition in the requested document therefore carries no URI,
/// as <see cref="DefinitionLocation"/> defines, and a reference or an edit of it carries the request's URI, so a host that compares URIs finds
/// its own document. The caller passes the request's URI and the comparer of the document identity, so a location is the requested document exactly
/// when the provider's collections would key it alike.
/// </remarks>
internal static class RequestedDocumentUriReplacer
{
	internal static DefinitionLocation? Replace(DefinitionLocation? location, DocumentUri requestDocumentUri, DocumentUriComparer comparer)
	{
		if (location?.DocumentUri is not { } documentUri || !comparer.Equals(documentUri, requestDocumentUri))
			return location;

		return new DefinitionLocation(location.TargetRange, documentUri: null, location.SelectionRange);
	}

	internal static IReadOnlyList<ReferenceLocation> Replace(
		IReadOnlyList<ReferenceLocation> locations,
		DocumentUri requestDocumentUri,
		DocumentUriComparer comparer
	)
	{
		return
		[
			.. locations.Select(location =>
				comparer.Equals(location.DocumentUri, requestDocumentUri)
					? new ReferenceLocation(requestDocumentUri, location.Range)
					: location
			),
		];
	}

	internal static WorkspaceEdit? Replace(
		WorkspaceEdit? edit,
		DocumentUri requestDocumentUri,
		DocumentUriComparer comparer
	)
	{
		if (edit is null)
			return null;

		return new WorkspaceEdit([
			.. edit.Changes.Select(change =>
				change is TextDocumentEdit documentEdit && comparer.Equals(documentEdit.DocumentUri, requestDocumentUri)
					? new TextDocumentEdit(requestDocumentUri, documentEdit.TextEdits) { Version = documentEdit.Version }
					: change
			),
		]);
	}

	internal static IReadOnlyList<CodeAction> Replace(
		IReadOnlyList<CodeAction> actions,
		DocumentUri requestDocumentUri,
		DocumentUriComparer comparer
	)
	{
		return
		[
			.. actions.Select(action =>
				action.Edit is null && action.Children.Count == 0
					? action
					: new CodeAction(
						title: action.Title,
						edit: Replace(edit: action.Edit, requestDocumentUri, comparer),
						kind: action.Kind,
						isPreferred: action.IsPreferred,
						data: action.Data,
						command: action.Command
					)
					{
						Children = Replace(actions: action.Children, requestDocumentUri, comparer),
					}
			),
		];
	}
}
