using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Holds a commit of a dirty document at the instant a platform replace leaves no file at the destination, and checks that a reload
/// of the same document does not read that state.
/// </summary>
[TestClass]
public sealed class DocumentStoreReloadRaceTests
{
	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Reload_DirtyDocumentWhileItsCommitIsBetweenTheWriteAndTheMove_ReportsOperationInProgressAndLeavesTheCommitAlone()
	{
		using var temp = new TemporaryDirectory("reload-race-");
		string path = Path.Combine(temp.Path, "doc.txt");
		await File.WriteAllTextAsync(path, "original", TestContext.CancellationToken);

		var reached = new TestSignal();
		using var release = new ManualResetEventSlim();

		// The commit has written its temporary file; this replace unlinks the destination and stops before it links the new file.
		var primitives = new FileSystemPrimitives(
			Atomic: new AtomicFilePrimitives
			{
				ReplaceFile = (source, target, _) =>
				{
					File.Delete(target);
					reached.Advance();
					release.Wait(TestContext.CancellationToken);
					File.Move(source, target);
				},
			},

			MoveDirectory: FileSystemPrimitives.Default.MoveDirectory
		);

		await using var store = new DocumentStore(new LocalDocumentFileSystem(documentIdentity: null, primitives));

		DocumentSnapshot initial = (await store.OpenAsync(path, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot dirty = store
			.Replace(new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat))
			.Snapshot!;

		Task<DocumentCommitResult> commit = Task.Run(
			() =>
				store.CommitAsync(
					new DocumentCommitRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version), dirty.OnDiskStamp),
					TestContext.CancellationToken
				),

			TestContext.CancellationToken
		);

		DocumentReloadResult reload;

		try
		{
			await reached.WhenReachedAsync(1);

			// Without the commit's disk gate, the reload would read a missing destination and report an external deletion.
			reload = await store.ReloadAsync(
				new DocumentReloadRequest(new(dirty.DocumentKey, dirty.DocumentUri, dirty.Version)),
				TestContext.CancellationToken
			);
		}
		finally
		{
			release.Set();
		}

		Assert.AreEqual(DocumentReloadOutcome.OperationInProgress, reload.Outcome);
		Assert.IsTrue(reload.Snapshot!.IsDirty);
		Assert.AreEqual("logical", reload.Snapshot.Content);

		DocumentCommitResult committed = await commit;

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);
		Assert.AreEqual("logical", await File.ReadAllTextAsync(path, TestContext.CancellationToken));
	}
}
