using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class DocumentFileSystemDecoratorTests
{
	[TestMethod]
	public void Constructor_NullInner_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new TrashFileSystem(null!));

	[TestMethod]
	public async Task DefaultMembers_ForwardToTheInnerFileSystem()
	{
		var inner = new RecordingFileSystem();
		var decorator = new TrashFileSystem(inner);

		FileReadResult read = await decorator.ReadAsync("script.lua", CancellationToken.None);
		FileStamp stamp = await decorator.CaptureStampAsync("script.lua", CancellationToken.None);

		FileWriteResult written = await decorator.WriteAsync(
			path: "script.lua",
			content: new byte[] { 1 },
			expectedStamp: FileStamp.Missing,
			cancellationToken: CancellationToken.None
		);

		var identity = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive };

		FileMoveResult moved = await decorator.MoveAsync(
			sourcePath: "source.lua",
			destinationPath: "destination.lua",
			expectedSourceStamp: FileStamp.Missing,
			identity,
			cancellationToken: CancellationToken.None
		);

		FileMoveResult directoryMoved = await decorator.MoveDirectoryAsync(
			sourcePath: "source",
			destinationPath: "destination",
			identity,
			cancellationToken: CancellationToken.None
		);

		FileDeleteResult directoryDeleted = await decorator.DeleteDirectoryAsync("folder", CancellationToken.None);
		FileDirectoryCreationResult directoryCreated = await decorator.CreateDirectoryAsync("folder", CancellationToken.None);

		// Every member the decorator does not override forwards to the inner file system.
		Assert.AreEqual("content", read.Content);
		Assert.AreEqual(FileStamp.Missing, stamp);
		Assert.AreEqual(FileWriteOutcome.Replaced, written.Outcome);
		Assert.AreEqual(FileMoveOutcome.Moved, moved.Outcome);
		Assert.AreEqual(FileMoveOutcome.Moved, directoryMoved.Outcome);
		Assert.AreEqual(FileDeleteOutcome.Deleted, directoryDeleted.Outcome);
		Assert.AreEqual(FileDirectoryCreationOutcome.Created, directoryCreated.Outcome);
		Assert.AreEqual(1, inner.CreateDirectoryCount);
		Assert.AreEqual(1, inner.ReadCount);
		Assert.AreEqual(1, inner.CaptureCount);
		Assert.AreEqual(1, inner.WriteCount);
		Assert.AreEqual(1, inner.MoveCount);
		Assert.AreEqual(1, inner.MoveDirectoryCount);
		Assert.AreSame(identity, inner.LastIdentityPolicy);
		Assert.AreSame(identity, inner.LastDirectoryIdentity);
		Assert.AreEqual(1, inner.DeleteDirectoryCount);
	}

	[TestMethod]
	public async Task DefaultDelete_ForwardsToTheInnerFileSystem()
	{
		var inner = new RecordingFileSystem();
		var decorator = new PassThroughFileSystem(inner);

		FileDeleteResult deleted = await decorator.DeleteAsync("script.lua", FileStamp.Missing, CancellationToken.None);

		// A decorator without a delete override forwards the delete to the inner file system.
		Assert.AreEqual(FileDeleteOutcome.Deleted, deleted.Outcome);
		Assert.AreEqual(1, inner.DeleteCount);
	}

	[TestMethod]
	public async Task OverriddenMember_UsesHostPolicyWhileOthersForward()
	{
		var inner = new RecordingFileSystem();
		var decorator = new TrashFileSystem(inner);

		FileDeleteResult deleted = await decorator.DeleteAsync("script.lua", FileStamp.Missing, CancellationToken.None);
		FileReadResult read = await decorator.ReadAsync("script.lua", CancellationToken.None);

		// The overridden delete routes through the host policy while the remaining members keep
		// forwarding to the inner file system.
		Assert.AreEqual(FileDeleteOutcome.Deleted, deleted.Outcome);
		Assert.AreSequenceEqual(["script.lua"], [.. decorator.TrashedPaths]);
		Assert.AreEqual(0, inner.DeleteCount);
		Assert.AreEqual("content", read.Content);
		Assert.AreEqual(1, inner.ReadCount);
	}

	/// <summary>The trash decorator that the Workspace guide shows under "A trash decorator".</summary>
	private sealed class TrashFileSystem(IDocumentFileSystem inner) : DocumentFileSystemDecorator(inner)
	{
		public ConcurrentQueue<string> TrashedPaths { get; } = new();

		public override async Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken = default)
		{
			FileStamp actual = await Inner.CaptureStampAsync(path, cancellationToken).ConfigureAwait(false);

			if (actual != expectedStamp)
				return new FileDeleteResult(FileDeleteOutcome.ExternalFileConflict, actual);

			TrashedPaths.Enqueue(path); // a host moves the file to its trash or recycle bin here

			return new FileDeleteResult(FileDeleteOutcome.Deleted);
		}
	}

	[TestMethod]
	public async Task OverriddenDelete_WhenTheFileChangedSinceTheStamp_ReportsAConflictAndTrashesNothing()
	{
		var inner = new RecordingFileSystem();
		var decorator = new TrashFileSystem(inner);

		// The inner file system reports the file as missing, so a stamp of an existing file is stale.
		var staleStamp = new FileStamp(Exists: true, Length: 1, LastWriteTimeUtc: DateTime.UnixEpoch, ContentHash: "stale");

		FileDeleteResult deleted = await decorator.DeleteAsync("script.lua", staleStamp, CancellationToken.None);

		Assert.AreEqual(FileDeleteOutcome.ExternalFileConflict, deleted.Outcome);
		Assert.AreEqual(FileStamp.Missing, deleted.ObservedOnDiskStamp);
		Assert.IsEmpty(decorator.TrashedPaths);
		Assert.AreEqual(0, inner.DeleteCount);
	}

	private sealed class PassThroughFileSystem : DocumentFileSystemDecorator
	{
		public PassThroughFileSystem(IDocumentFileSystem inner)
			: base(inner) { }
	}

	private sealed class RecordingFileSystem : IDocumentFileSystem
	{
		public int ReadCount { get; private set; }

		public int CaptureCount { get; private set; }

		public int WriteCount { get; private set; }

		public int MoveCount { get; private set; }

		public DocumentIdentityPolicy? LastIdentityPolicy { get; private set; }

		public DocumentIdentityPolicy? LastDirectoryIdentity { get; private set; }

		public int MoveDirectoryCount { get; private set; }

		public int DeleteCount { get; private set; }

		public int DeleteDirectoryCount { get; private set; }

		public int CreateDirectoryCount { get; private set; }

		public Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken)
		{
			ReadCount++;
			return Task.FromResult(FileReadResult.FromContent("content", default, FileStamp.Missing));
		}

		public Task<FileStamp> CaptureStampAsync(string path, CancellationToken cancellationToken)
		{
			CaptureCount++;
			return Task.FromResult(FileStamp.Missing);
		}

		public Task<FileWriteResult> WriteAsync(
			string path,
			ReadOnlyMemory<byte> content,
			FileStamp expectedStamp,
			CancellationToken cancellationToken
		)
		{
			WriteCount++;
			return Task.FromResult(new FileWriteResult(FileWriteOutcome.Replaced));
		}

		public Task<FileMoveResult> MoveAsync(
			string sourcePath,
			string destinationPath,
			FileStamp expectedSourceStamp,
			DocumentIdentityPolicy identityPolicy,
			CancellationToken cancellationToken
		)
		{
			MoveCount++;
			LastIdentityPolicy = identityPolicy;

			return Task.FromResult(new FileMoveResult(FileMoveOutcome.Moved));
		}

		public Task<FileMoveResult> MoveDirectoryAsync(
			string sourcePath,
			string destinationPath,
			DocumentIdentityPolicy identityPolicy,
			CancellationToken cancellationToken
		)
		{
			MoveDirectoryCount++;
			LastDirectoryIdentity = identityPolicy;

			return Task.FromResult(new FileMoveResult(FileMoveOutcome.Moved));
		}

		public Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken)
		{
			DeleteCount++;
			return Task.FromResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		}

		public Task<FileDirectoryCreationResult> CreateDirectoryAsync(string path, CancellationToken cancellationToken)
		{
			CreateDirectoryCount++;
			return Task.FromResult(new FileDirectoryCreationResult(FileDirectoryCreationOutcome.Created));
		}

		public Task<FileDeleteResult> DeleteDirectoryAsync(string path, CancellationToken cancellationToken)
		{
			DeleteDirectoryCount++;
			return Task.FromResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		}
	}
}
