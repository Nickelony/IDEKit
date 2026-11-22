using System.Globalization;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.FileOperations;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.FileOperations;

/// <summary>
/// Refuses a delete from the file operations of a tree list when it would lose unsaved text, and tells the host
/// what each create, move and delete did.
/// </summary>
/// <remarks>
/// <para>
/// A delete of a file, or of a folder with a document below it, is refused while a document it would take
/// away has unsaved changes. The refusal stops the operation with the name of the document, so the host can offer
/// to save first. A pending edit of a view counts as unsaved, because the participant asks the view coordinator
/// to publish it before it looks.
/// </para>
/// <para>
/// The participant changes no document. A move and a delete re-key and close
/// the documents through <see cref="DocumentWritableFileTreeFileSystem"/>, which a service built with this participant
/// uses as its file system.
/// </para>
/// </remarks>
public sealed class DocumentFileOperationParticipant : IFileOperationParticipant
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly DocumentFileOperationHooks _hooks;
	private readonly DocumentFileOperationMessages _messages;

	/// <summary>Creates a participant over the documents of a coordinator.</summary>
	/// <param name="coordinator">The view coordinator whose store holds the documents.</param>
	/// <param name="hooks">The follow-ups of the host, or <see langword="null"/> for none.</param>
	/// <param name="messages">
	/// The texts of its refusals, or <see langword="null"/> for <see cref="DocumentFileOperationMessages.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="coordinator"/> is <see langword="null"/>.</exception>
	public DocumentFileOperationParticipant(
		IDocumentViewCoordinator coordinator,
		DocumentFileOperationHooks? hooks = null,
		DocumentFileOperationMessages? messages = null
	)
	{
		ArgumentNullException.ThrowIfNull(coordinator);

		_coordinator = coordinator;
		_hooks = hooks ?? new DocumentFileOperationHooks();
		_messages = messages ?? DocumentFileOperationMessages.Default;
	}

	/// <inheritdoc/>
	public async ValueTask<string?> PrepareAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(operationStep);

		if (operationStep.Kind != FileOperationKind.Delete)
			return null;

		if (await DescribeUnsavedAsync(operationStep.FilePath, cancellationToken).ConfigureAwait(false) is { } refusal)
			return refusal;

		if (_hooks.Deleting is { } deleting)
			await deleting(operationStep, cancellationToken).ConfigureAwait(false);

		return null;
	}

	/// <inheritdoc/>
	public async ValueTask CompleteAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(operationStep);

		Func<FileOperationStep, CancellationToken, ValueTask>? hook = operationStep.Kind switch
		{
			FileOperationKind.CreateFile => _hooks.Created,
			FileOperationKind.Move => _hooks.Moved,
			FileOperationKind.Delete => _hooks.Deleted,
			_ => null,
		};

		if (hook is not null)
			await hook(operationStep, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask FailedAsync(FileOperationStep operationStep, Exception failure, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(operationStep);

		if (operationStep.Kind == FileOperationKind.Delete && _hooks.DeleteFailed is { } deleteFailed)
			await deleteFailed(operationStep, failure, cancellationToken).ConfigureAwait(false);
	}

	// Names the documents at or below a path that hold text the disk lacks, or returns null when there are none.
	private async Task<string?> DescribeUnsavedAsync(string path, CancellationToken cancellationToken)
	{
		List<string> unsaved = [];

		foreach (DocumentSnapshot tracked in _coordinator.Documents.GetSnapshotsUnderFolder(path))
		{
			// A view holds edits it has not handed to the store, which the delete would lose as well.
			_ = await _coordinator.PublishPendingEditsAsync(tracked.DocumentUri, cancellationToken).ConfigureAwait(false);

			if (_coordinator.Documents.TryGetSnapshot(tracked.DocumentUri, out DocumentSnapshot? current) && current.IsDirty)
				unsaved.Add(Path.GetFileName(current.DocumentUri.LocalPath ?? current.DisplayName));
		}

		return unsaved.Count switch
		{
			0 => null,
			1 => string.Format(CultureInfo.CurrentCulture, _messages.UnsavedFormat, unsaved[0]),
			_ => string.Format(CultureInfo.CurrentCulture, _messages.UnsavedManyFormat, unsaved[0], unsaved.Count - 1),
		};
	}
}
