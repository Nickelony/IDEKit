using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.FileOperations.Tests;

// Owns a temporary folder, a document store over the local disk and a view coordinator over it, with the file system and the participant under test.
internal sealed class DocumentFileTestHost : IAsyncDisposable
{
	private readonly TemporaryFolder _directory = new("document-tree-");

	public DocumentFileTestHost(
		DocumentFileOperationHooks? hooks = null,
		DocumentFileOperationMessages? messages = null,
		IDocumentFileSystem? documentFileSystem = null
	)
	{
		Store = new DocumentStore(documentFileSystem ?? new LocalDocumentFileSystem());
		Coordinator = new DocumentViewCoordinator(Store, new FakeUiDispatcher());
		FileSystem = new DocumentWritableFileTreeFileSystem(Coordinator, messages: messages);
		Participant = new DocumentFileOperationParticipant(Coordinator, hooks, messages);
	}

	public string Folder => _directory.Path;

	public DocumentStore Store { get; }

	public DocumentViewCoordinator Coordinator { get; }

	public DocumentWritableFileTreeFileSystem FileSystem { get; }

	public DocumentFileOperationParticipant Participant { get; }

	public string Write(string relativePath, string text)
	{
		string path = Path.Combine(Folder, relativePath);

		_ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, text);

		return path;
	}

	public bool IsTracked(string path) => Store.TryGetSnapshot(DocumentUri.FromLocalPath(path), out _);

	public async Task<DocumentSnapshot> OpenAsync(string path, FakePublishingView? view = null)
	{
		DocumentViewCoordinatorOpenResult opened = view is null
			? await Coordinator.OpenAsync(path)
			: await Coordinator.OpenWithViewAsync(path, view);

		return opened.Snapshot ?? throw new InvalidOperationException($"The document of {path} did not open: {opened.Outcome}.");
	}

	// Gives the document text the disk lacks, as an edit that nobody saved does.
	public async Task MakeUnsavedAsync(string path, string text)
	{
		Store.TryGetSnapshot(DocumentUri.FromLocalPath(path), out DocumentSnapshot? snapshot);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot!.Identity, text, snapshot.FileFormat)
		);

		Assert.IsTrue(replaced.StoreResult!.Applied, "The edit did not reach the document.");
	}

	public async ValueTask DisposeAsync()
	{
		await Coordinator.DisposeAsync();
		await Store.DisposeAsync();

		_directory.Dispose();
	}
}
