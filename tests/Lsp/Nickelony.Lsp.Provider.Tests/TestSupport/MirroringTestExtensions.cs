namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Drives the mirroring collaborators by local file paths, naming each document by the file URI the provider uses
/// for the path.
/// </summary>
internal static class MirroringTestExtensions
{
	internal static void Open(this MirroredDocumentSynchronizer synchronizer, string filePath, string content, long? hostVersion = null) =>
		synchronizer.Open(DocumentUri.FromLocalPath(filePath), content, hostVersion);

	internal static void Update(this MirroredDocumentSynchronizer synchronizer, string filePath, string content, long? hostVersion = null) =>
		synchronizer.Update(DocumentUri.FromLocalPath(filePath), content, hostVersion);

	internal static void Close(this MirroredDocumentSynchronizer synchronizer, string filePath) =>
		synchronizer.Close(DocumentUri.FromLocalPath(filePath));

	internal static void Save(this MirroredDocumentSynchronizer synchronizer, string filePath) =>
		synchronizer.Save(DocumentUri.FromLocalPath(filePath));

	internal static void Rename(
		this MirroredDocumentSynchronizer synchronizer,
		string oldFilePath,
		string newFilePath,
		string content,
		long? hostVersion = null
	)
	{
		synchronizer.Rename(
			oldDocumentUri: DocumentUri.FromLocalPath(oldFilePath),
			newDocumentUri: DocumentUri.FromLocalPath(newFilePath),
			content,
			hostVersion
		);
	}

	internal static Task<bool> SynchronizeForRequestAsync(
		this MirroredDocumentSynchronizer synchronizer,
		string filePath,
		string content,
		DocumentRequestLease requestLease,
		CancellationToken cancellationToken
	)
	{
		return synchronizer.SynchronizeForRequestAsync(documentUri: DocumentUri.FromLocalPath(filePath), content, requestLease, cancellationToken);
	}

	internal static void MarkPending(this PendingCloseTracker tracker, string filePath) => tracker.MarkPending(DocumentUri.FromLocalPath(filePath));

	internal static bool IsPending(this PendingCloseTracker tracker, string filePath) => tracker.IsPending(DocumentUri.FromLocalPath(filePath));

	internal static void Cancel(this PendingCloseTracker tracker, string filePath) => tracker.Cancel(DocumentUri.FromLocalPath(filePath));

	internal static bool TryClaim(this PendingCloseTracker tracker, string filePath) => tracker.TryClaim(DocumentUri.FromLocalPath(filePath));

	internal static void Rename(this PendingCloseTracker tracker, string oldFilePath, string newFilePath) =>
		tracker.Rename(DocumentUri.FromLocalPath(oldFilePath), DocumentUri.FromLocalPath(newFilePath));

	internal static Task CloseDocumentAsync(this DocumentCloser closer, string filePath, CancellationToken cancellationToken) =>
		closer.CloseDocumentAsync(DocumentUri.FromLocalPath(filePath), cancellationToken);

	internal static Task CompletePendingDocumentCloseAsync(this DocumentCloser closer, string filePath) =>
		closer.CompletePendingDocumentCloseAsync(DocumentUri.FromLocalPath(filePath));

	internal static Task<bool> RenameAsync(
		this DocumentRenameCoordinator renamer,
		string oldFilePath,
		string newFilePath,
		string content,
		CancellationToken cancellationToken,
		long? hostVersion = null
	)
	{
		return renamer.RenameAsync(
			oldDocumentUri: DocumentUri.FromLocalPath(oldFilePath),
			newDocumentUri: DocumentUri.FromLocalPath(newFilePath),
			content,
			cancellationToken,
			hostVersion
		);
	}

	internal static void Cancel(this DocumentRefreshDebouncer debouncer, string filePath) => debouncer.Cancel(DocumentUri.FromLocalPath(filePath));

	internal static void Cancel(this DiagnosticsSource source, string filePath) => source.Cancel(DocumentUri.FromLocalPath(filePath));

	internal static void RaiseChangedForRename(this DiagnosticsSource source, string filePath) =>
		source.RaiseChangedForRename(DocumentUri.FromLocalPath(filePath));

	internal static void RaiseChangedForRename(this SemanticTokensSource source, string filePath) =>
		source.RaiseChangedForRename(DocumentUri.FromLocalPath(filePath));

	internal static void Cancel(this PerDocumentRequestCoordinator coordinator, string filePath) =>
		coordinator.Cancel(DocumentUri.FromLocalPath(filePath));
}
