namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Opens the documents that an action on files needs, and closes the ones that the store did not track before.</summary>
/// <remarks>
/// A document that stayed tracked would answer a later open of its file with an old text, and the host would never learn of it,
/// because no result lists it. Each one is found by its key, which a rename keeps, and one that has unsaved changes or
/// that a view shows by then stays.
/// </remarks>
/// <param name="coordinator">The coordinator whose store holds the documents.</param>
internal sealed class OpenedDocumentTracker(IDocumentViewCoordinator coordinator)
{
	private readonly HashSet<DocumentKey> _opened = [];

	/// <inheritdoc cref="IDocumentViewCoordinator.OpenAsync"/>
	internal async Task<DocumentViewCoordinatorOpenResult> OpenAsync(string path, DocumentOpenOptions options, CancellationToken cancellationToken)
	{
		DocumentViewCoordinatorOpenResult result = await coordinator.OpenAsync(path, options, cancellationToken).ConfigureAwait(false);

		if (result is { Snapshot: { } snapshot, StoreResult.Outcome: DocumentOpenOutcome.Opened })
			_ = _opened.Add(snapshot.DocumentKey);

		return result;
	}

	/// <summary>Whether the action opened a document, so nobody else knows of it.</summary>
	/// <param name="documentKey">The key of the document.</param>
	internal bool HasOpened(DocumentKey documentKey) => _opened.Contains(documentKey);

	/// <summary>Closes the documents that the action opened, once it is done with them.</summary>
	internal async Task CloseAsync()
	{
		foreach (DocumentKey documentKey in _opened)
		{
			if (
				coordinator.Documents.TryGetSnapshot(documentKey, out DocumentSnapshot? current)
				&& !current.IsDirty
				&& coordinator.GetAttachedViews(current.DocumentUri).Count == 0
			)
			{
				_ = await coordinator.CloseWhenFreeAsync(current, CancellationToken.None).ConfigureAwait(false);
			}
		}

		_opened.Clear();
	}
}
