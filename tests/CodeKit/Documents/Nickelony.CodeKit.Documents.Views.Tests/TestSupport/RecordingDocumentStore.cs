using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// A document store that forwards every member to another store and reports the name of each member it serves.
/// </summary>
/// <remarks>
/// <see cref="OnMember"/> runs before the member, on the thread and in the asynchronous flow of the caller, so a test
/// sees where in an operation of the coordinator the store is reached.
/// </remarks>
internal sealed class RecordingDocumentStore(IDocumentStore inner) : IDocumentStore
{
	/// <summary>A callback that receives the name of each member the store serves, before the member runs.</summary>
	public Action<string>? OnMember { get; set; }

	public DocumentStoreOptions Options => inner.Options;

	public IReadOnlyList<DocumentSnapshot> GetSnapshotsUnderDirectory(string? directoryPath)
	{
		Visit(nameof(GetSnapshotsUnderDirectory));
		return inner.GetSnapshotsUnderDirectory(directoryPath);
	}

	public IReadOnlyList<DocumentSnapshot> GetSnapshots()
	{
		Visit(nameof(GetSnapshots));
		return inner.GetSnapshots();
	}

	public bool TryGetSnapshot(DocumentUri? documentUri, [NotNullWhen(true)] out DocumentSnapshot? snapshot)
	{
		Visit(nameof(TryGetSnapshot));
		return inner.TryGetSnapshot(documentUri, out snapshot);
	}

	public Task<DocumentOpenResult> OpenAsync(string? filePath, DocumentOpenOptions? options = null, CancellationToken cancellationToken = default)
	{
		Visit(nameof(OpenAsync));
		return inner.OpenAsync(filePath, options, cancellationToken);
	}

	public DocumentOpenResult CreateUntitled(string initialText = "", DocumentOpenOptions? options = null)
	{
		Visit(nameof(CreateUntitled));
		return inner.CreateUntitled(initialText, options);
	}

	public Task<DocumentCommitResult> CommitAsync(DocumentCommitRequest request, CancellationToken cancellationToken = default)
	{
		Visit(nameof(CommitAsync));
		return inner.CommitAsync(request, cancellationToken);
	}

	public Task<DocumentReloadResult> ReloadAsync(DocumentReloadRequest request, CancellationToken cancellationToken = default)
	{
		Visit(nameof(ReloadAsync));
		return inner.ReloadAsync(request, cancellationToken);
	}

	public Task<DocumentConflictResolutionResult> ResolveExternalConflictAsync(
		DocumentConflictResolutionRequest request,
		CancellationToken cancellationToken = default
	)
	{
		Visit(nameof(ResolveExternalConflictAsync));
		return inner.ResolveExternalConflictAsync(request, cancellationToken);
	}

	public DocumentMutationResult Replace(DocumentReplaceRequest request)
	{
		Visit(nameof(Replace));
		return inner.Replace(request);
	}

	public DocumentMutationResult Discard(DocumentDiscardRequest request)
	{
		Visit(nameof(Discard));
		return inner.Discard(request);
	}

	public DocumentReleaseResult Release(DocumentReleaseRequest request)
	{
		Visit(nameof(Release));
		return inner.Release(request);
	}

	public Task<DocumentRenameResult> RenameAsync(DocumentRenameRequest request, CancellationToken cancellationToken = default)
	{
		Visit(nameof(RenameAsync));
		return inner.RenameAsync(request, cancellationToken);
	}

	public Task<DocumentSaveAsResult> SaveAsAsync(DocumentSaveAsRequest request, CancellationToken cancellationToken = default)
	{
		Visit(nameof(SaveAsAsync));
		return inner.SaveAsAsync(request, cancellationToken);
	}

	public Task<DocumentDeleteResult> DeleteAsync(DocumentDeleteRequest request, CancellationToken cancellationToken = default)
	{
		Visit(nameof(DeleteAsync));
		return inner.DeleteAsync(request, cancellationToken);
	}

	public Task<DocumentDirectoryRenameResult> RenameDirectoryAsync(
		DocumentDirectoryRenameRequest request,
		CancellationToken cancellationToken = default
	)
	{
		Visit(nameof(RenameDirectoryAsync));
		return inner.RenameDirectoryAsync(request, cancellationToken);
	}

	public Task<DocumentDirectoryDeleteResult> DeleteDirectoryAsync(
		DocumentDirectoryDeleteRequest request,
		CancellationToken cancellationToken = default
	)
	{
		Visit(nameof(DeleteDirectoryAsync));
		return inner.DeleteDirectoryAsync(request, cancellationToken);
	}

	public ValueTask DisposeAsync() => inner.DisposeAsync();

	private void Visit(string member) => OnMember?.Invoke(member);
}
