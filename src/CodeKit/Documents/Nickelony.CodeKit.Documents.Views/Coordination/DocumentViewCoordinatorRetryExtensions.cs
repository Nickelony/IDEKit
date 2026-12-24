namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Runs the operations of a coordinator for a caller whose action has several of them, so one that meets the reload of a
/// file watcher waits for it and does not leave the action halfway.
/// </summary>
/// <remarks>
/// Each method waits as <see cref="DocumentOperationRetry"/> does and returns the last result. A request for one document
/// names the version that it was made for, so one that waited does not write over a newer text.
/// </remarks>
internal static class DocumentViewCoordinatorRetryExtensions
{
	/// <inheritdoc cref="IDocumentViewCoordinator.CloseAsync"/>
	internal static Task<DocumentViewCoordinatorDocumentResult<DocumentCloseResult>> CloseWhenFreeAsync(
		this IDocumentViewCoordinator coordinator,
		DocumentCloseRequest request,
		CancellationToken cancellationToken
	)
	{
		return DocumentOperationRetry.WhileInProgressAsync(
			token => coordinator.CloseAsync(request, token),
			result => result.StoreResult is { Outcome: DocumentCloseOutcome.OperationInProgress },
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

	/// <inheritdoc cref="IDocumentViewCoordinator.SaveAsync"/>
	internal static Task<DocumentViewCoordinatorDocumentResult<DocumentSaveResult>> SaveWhenFreeAsync(
		this IDocumentViewCoordinator coordinator,
		DocumentSaveRequest request,
		CancellationToken cancellationToken
	)
	{
		return DocumentOperationRetry.WhileInProgressAsync(
			token => coordinator.SaveAsync(request, token),
			result => result.StoreResult is { Outcome: DocumentSaveOutcome.OperationInProgress },
			cancellationToken: cancellationToken
		);
	}
}
