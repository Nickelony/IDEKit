namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Runs the operations of a coordinator for a caller whose action has several of them, so one that meets the reload of a
/// file watcher waits for it and does not leave the action halfway.
/// </summary>
/// <remarks>
/// Each method waits as <see cref="DocumentOperationRetry"/> does and returns the last result. A request names the
/// versions that it was made for, so one that waited does not write over or delete a newer text. A folder rename takes
/// the newer text along, and a close loses none, so these two name no version.
/// </remarks>
internal static class DocumentViewCoordinatorRetryExtensions
{
	/// <summary>
	/// Closes a document that has no unsaved changes, whatever its version is by then, because the text is in the file.
	/// </summary>
	/// <remarks>
	/// A document that a view shows or that has unsaved changes stays tracked, as the result says.
	/// </remarks>
	internal static Task<DocumentViewCoordinatorDocumentResult<DocumentCloseResult>> CloseWhenFreeAsync(
		this IDocumentViewCoordinator coordinator,
		DocumentSnapshot document,
		CancellationToken cancellationToken
	)
	{
		return DocumentOperationRetry.WhileInProgressAsync(
			token =>
			{
				DocumentSnapshot latest =
					coordinator.Documents.GetSnapshots().FirstOrDefault(snapshot => snapshot.DocumentKey == document.DocumentKey) ?? document;

				return coordinator.CloseAsync(new DocumentCloseRequest(latest.Identity), token);
			},

			result => result.StoreResult is { Outcome: DocumentCloseOutcome.OperationInProgress or DocumentCloseOutcome.StaleVersion },
			cancellationToken: cancellationToken
		);
	}

	/// <inheritdoc cref="IDocumentViewCoordinator.DeleteAsync"/>
	internal static Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> DeleteWhenFreeAsync(
		this IDocumentViewCoordinator coordinator,
		DocumentDeleteRequest request,
		CancellationToken cancellationToken
	)
	{
		return DocumentOperationRetry.WhileInProgressAsync(
			token => coordinator.DeleteAsync(request, token),
			result => result.StoreResult is { Outcome: DocumentDeleteOutcome.OperationInProgress },
			cancellationToken: cancellationToken
		);
	}

	/// <inheritdoc cref="IDocumentViewCoordinator.DeleteFolderAsync"/>
	internal static Task<DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult>> DeleteFolderWhenFreeAsync(
		this IDocumentViewCoordinator coordinator,
		DocumentFolderDeleteRequest request,
		CancellationToken cancellationToken
	)
	{
		return DocumentOperationRetry.WhileInProgressAsync(
			token => coordinator.DeleteFolderAsync(request, token),
			result => result.StoreResult is { Outcome: DocumentFolderDeleteOutcome.OperationInProgress },
			cancellationToken: cancellationToken
		);
	}

	/// <inheritdoc cref="IDocumentViewCoordinator.RenameAsync"/>
	internal static Task<DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>> RenameWhenFreeAsync(
		this IDocumentViewCoordinator coordinator,
		DocumentRenameRequest request,
		CancellationToken cancellationToken
	)
	{
		return DocumentOperationRetry.WhileInProgressAsync(
			token => coordinator.RenameAsync(request, token),
			result => result.StoreResult is { Outcome: DocumentRenameOutcome.OperationInProgress },
			cancellationToken: cancellationToken
		);
	}

	/// <inheritdoc cref="IDocumentViewCoordinator.RenameFolderAsync"/>
	internal static Task<DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult>> RenameFolderWhenFreeAsync(
		this IDocumentViewCoordinator coordinator,
		DocumentFolderRenameRequest request,
		CancellationToken cancellationToken
	)
	{
		return DocumentOperationRetry.WhileInProgressAsync(
			token => coordinator.RenameFolderAsync(request, token),
			result => result.StoreResult is { Outcome: DocumentFolderRenameOutcome.OperationInProgress },
			cancellationToken: cancellationToken
		);
	}

	/// <inheritdoc cref="IDocumentViewCoordinator.ReplaceAsync"/>
	internal static Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> ReplaceWhenFreeAsync(
		this IDocumentViewCoordinator coordinator,
		DocumentReplaceRequest request,
		CancellationToken cancellationToken
	)
	{
		return DocumentOperationRetry.WhileInProgressAsync(
			token => coordinator.ReplaceAsync(request, token),
			result => result.StoreResult is { Outcome: DocumentMutationOutcome.OperationInProgress },
			cancellationToken: cancellationToken
		);
	}

	/// <summary>Writes a version of a document to its file.</summary>
	/// <remarks>
	/// A save that this one waited for can have written the same version, which is no conflict, so each attempt expects the
	/// file that the store knows for the version.
	/// </remarks>
	internal static Task<DocumentViewCoordinatorDocumentResult<DocumentSaveResult>> SaveWhenFreeAsync(
		this IDocumentViewCoordinator coordinator,
		DocumentSnapshot document,
		CancellationToken cancellationToken
	)
	{
		return DocumentOperationRetry.WhileInProgressAsync(
			token =>
			{
				DocumentSnapshot known =
					coordinator.Documents.TryGetSnapshot(document.DocumentUri, out DocumentSnapshot? latest) && latest.Identity == document.Identity
						? latest
						: document;

				return coordinator.SaveAsync(new DocumentSaveRequest(document.Identity, known.OnDiskStamp), token);
			},

			result => result.StoreResult is { Outcome: DocumentSaveOutcome.OperationInProgress },
			cancellationToken: cancellationToken
		);
	}
}
