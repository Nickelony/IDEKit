using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.TextFiles;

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
				DocumentSnapshot current = coordinator.Documents.TryGetSnapshot(document.DocumentKey, out DocumentSnapshot? latest) ? latest : document;

				return coordinator.CloseAsync(new DocumentCloseRequest(current.Identity), token);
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

	/// <summary>Replaces the text of a document and writes it to its file.</summary>
	/// <remarks>
	/// The document gets its text back when the file could not be written, so a write that failed left both as they were and
	/// no document keeps a text that neither the file nor a view shows.
	/// </remarks>
	internal static async Task<DocumentWriteResult> WriteWhenFreeAsync(
		this IDocumentViewCoordinator coordinator,
		DocumentSnapshot document,
		string content,
		TextFileFormat fileFormat,
		CancellationToken cancellationToken
	)
	{
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await coordinator
			.ReplaceWhenFreeAsync(new DocumentReplaceRequest(document.Identity, content, fileFormat), cancellationToken)
			.ConfigureAwait(false);

		if (replaced.StoreResult is not { Applied: true, Snapshot: { } changed })
			return new DocumentWriteResult(Written: null, DescribeFailure(document, replaced, replaced.StoreResult?.Outcome), HasChanged: false);

		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saved = await coordinator
			.SaveWhenFreeAsync(changed, cancellationToken)
			.ConfigureAwait(false);

		if (saved.StoreResult is { Outcome: DocumentSaveOutcome.Saved, Snapshot: { ExistsOnDisk: true } written })
			return new DocumentWriteResult(written, Failure: null, HasChanged: true);

		DocumentOperationFailure failure = saved.StoreResult?.Failure ?? DescribeFailure(document, saved, saved.StoreResult?.Outcome);

		// The file can hold the new text already, and then the document that has it too tells the truth.
		if (saved.StoreResult is { Outcome: DocumentSaveOutcome.Saved or DocumentSaveOutcome.ReplacementStateUnknown })
			return new DocumentWriteResult(Written: null, failure, HasChanged: true);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> restored = await coordinator
			.ReplaceWhenFreeAsync(new DocumentReplaceRequest(changed.Identity, document.Content, document.FileFormat), CancellationToken.None)
			.ConfigureAwait(false);

		return new DocumentWriteResult(Written: null, failure, HasChanged: restored.StoreResult is not { Applied: true });
	}

	// A result with no store result was blocked by views that hold edits the store does not have.
	private static DocumentOperationFailure DescribeFailure<T>(DocumentSnapshot document, DocumentViewCoordinatorResult<T> result, Enum? outcome)
		where T : class
	{
		return outcome is null
			? DescribeBlockingViews(result, verb: "written")
			: new DocumentOperationFailure(outcome.ToString(), $"'{document.DisplayName}' was not written.");
	}

	/// <summary>Describes an operation that the views of its document kept from the store.</summary>
	internal static DocumentOperationFailure DescribeBlockingViews<T>(DocumentViewCoordinatorResult<T> blocked, string verb)
		where T : class
	{
		string viewIds = string.Join(", ", blocked.ViewSynchronization.Issues.Select(static issue => issue.ViewId));

		return new DocumentOperationFailure(
			DocumentViewOperationFailureCodes.ViewHoldsPendingEdits,
			$"The views {viewIds} hold edits the store does not have, so the file was not {verb}."
		);
	}
}
