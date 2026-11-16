using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

// A directory rename brings files to its destination, so an open of a path there must not track a missing file that the move fills.
public sealed partial class DocumentStoreTests
{
	[TestMethod]
	[Timeout(20000, CooperativeCancellation = true)]
	public async Task RenameDirectory_WhileAnOpenOfADestinationPathLoads_NeverLeavesAMissingDocumentWhereTheMoveBroughtAFile()
	{
		using var temp = new TemporaryDirectory();

		string source = Path.Combine(temp.Path, "src");
		string destination = Path.Combine(temp.Path, "dest");
		string late = Path.Combine(destination, "late.txt");

		Directory.CreateDirectory(source);

		File.WriteAllText(Path.Combine(source, "tracked.txt"), "tracked");
		File.WriteAllText(Path.Combine(source, "late.txt"), "late text");

		var fileSystem = new GatedFileSystem { ReadGatePath = late };
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(Path.Combine(source, "tracked.txt"), s_openOptions, TestContext.CancellationToken);

		// The load of a path that does not exist yet has read it as missing and waits before it tracks a new document.
		Task<DocumentOpenResult> open = store.OpenAsync(late, s_openOptions with { CreateIfMissing = true }, TestContext.CancellationToken);

		await fileSystem.ReadGateReached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

		Task<DocumentDirectoryRenameResult> rename = store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(source, destination),
			TestContext.CancellationToken
		);

		fileSystem.ReadGate.SetResult();

		await open.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
		await rename.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

		bool fileExists = File.Exists(late);
		bool tracked = store.TryGetSnapshot(TestDocumentUris.Of(late), out DocumentSnapshot? snapshot);

		Assert.IsTrue(!tracked || snapshot!.ExistsOnDisk == fileExists, "A tracked document must not claim a missing file where one exists.");
	}

	[TestMethod]
	[Timeout(20000, CooperativeCancellation = true)]
	public async Task RenameDirectory_AnOpenOfADestinationPathThatStartsDuringTheMove_ReadsTheFileTheMoveBrought()
	{
		using var temp = new TemporaryDirectory();

		string source = Path.Combine(temp.Path, "src");
		string destination = Path.Combine(temp.Path, "dest");

		Directory.CreateDirectory(source);

		File.WriteAllText(Path.Combine(source, "tracked.txt"), "tracked");
		File.WriteAllText(Path.Combine(source, "late.txt"), "late text");

		var fileSystem = new GatedFileSystem { HoldMove = true };
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(Path.Combine(source, "tracked.txt"), s_openOptions, TestContext.CancellationToken);

		Task<DocumentDirectoryRenameResult> rename = store.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(source, destination),
			TestContext.CancellationToken
		);

		await fileSystem.MoveReached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

		// The destination does not exist while the move is held, so a load that started now would read the path as missing.
		Task<DocumentOpenResult> open = store.OpenAsync(Path.Combine(destination, "late.txt"), s_openOptions, TestContext.CancellationToken);

		Assert.IsFalse(open.IsCompleted, "The open waits for the move.");

		fileSystem.MoveGate.SetResult();

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, (await rename.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken)).Outcome);

		DocumentOpenResult opened = await open.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, opened.Outcome);
		Assert.AreEqual("late text", opened.Snapshot!.Content);
		Assert.IsTrue(opened.Snapshot.ExistsOnDisk);
	}

	// Holds the read of one path, or the directory move, until a test releases it.
	private sealed class GatedFileSystem : DocumentFileSystemDecorator
	{
		public GatedFileSystem()
			: base(new LocalDocumentFileSystem()) { }

		public string? ReadGatePath { get; init; }

		public bool HoldMove { get; init; }

		public TaskCompletionSource ReadGateReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public TaskCompletionSource ReadGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public TaskCompletionSource MoveReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public TaskCompletionSource MoveGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public override async Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken = default)
		{
			FileReadResult result = await base.ReadAsync(path, cancellationToken).ConfigureAwait(false);

			if (ReadGatePath is not null && string.Equals(path, ReadGatePath, StringComparison.Ordinal))
			{
				ReadGateReached.TrySetResult();
				await ReadGate.Task.ConfigureAwait(false);
			}

			return result;
		}

		public override async Task<FileMoveResult> MoveDirectoryAsync(
			string sourcePath,
			string destinationPath,
			DocumentIdentityPolicy identity,
			CancellationToken cancellationToken = default
		)
		{
			if (HoldMove)
			{
				MoveReached.TrySetResult();
				await MoveGate.Task.ConfigureAwait(false);
			}

			return await base.MoveDirectoryAsync(sourcePath, destinationPath, identity, cancellationToken).ConfigureAwait(false);
		}
	}
}
