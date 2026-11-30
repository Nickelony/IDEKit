using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Answers whether the documents that a view coordinator coordinates have unsaved changes.</summary>
public static class DocumentViewCoordinatorExtensions
{
	/// <summary>
	/// Determines whether a document has unsaved changes, in its tracked snapshot or in an attached view.
	/// </summary>
	/// <param name="coordinator">The coordinator that tracks the document and its views.</param>
	/// <param name="documentUri">The URI of the document; an untracked document has no unsaved changes.</param>
	/// <returns>
	/// <see langword="true"/> when the snapshot of the document has unsaved changes or an attached view holds pending
	/// edits; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="coordinator"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The method waits for nothing and reads no view member except <see cref="IDocumentView.HasPendingEdits"/>, so it is
	/// the <c>isDirty</c> hook of the <c>EditorTabCloser</c> in <c>Nickelony.Toolkit.EditorGroups</c>:
	/// <c>new EditorTabCloser(layout, coordinator.IsDocumentDirty, confirmCloseAsync, dispatcher)</c>.
	/// </remarks>
	public static bool IsDocumentDirty(this IDocumentViewCoordinator coordinator, DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(coordinator);

		return (coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? snapshot) && snapshot.IsDirty)
			|| coordinator.GetAttachedViews(documentUri).Any(static view => view.HasPendingEdits);
	}
}
