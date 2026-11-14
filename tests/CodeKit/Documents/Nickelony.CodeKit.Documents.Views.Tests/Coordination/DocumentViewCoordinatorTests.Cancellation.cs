using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentViewCoordinatorTests
{
	// An operation whose result states how it ended reports the token that its caller canceled as that result's Canceled outcome, and never throws
	// for it. The table names the operations, so a new one has a row to add.
	[TestMethod]
	public async Task EveryOperation_WithACanceledToken_ReportsCanceledAndDoesNotThrow()
	{
		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		CancellationToken canceled = cancellation.Token;
		string missingDirectory = "missing";

		var operations = new (string Name, Func<CoordinatorTestHost, DocumentSnapshot, Task<bool>> ReportsCanceled)[]
		{
			(
				"OpenAsync",

				async (host, _) =>
					(await host.Coordinator.OpenAsync(await UntrackedFileAsync(host), s_openOptions, canceled)).Outcome
					== DocumentViewCoordinatorOpenOutcome.Canceled
			),

			(
				"OpenWithViewAsync",

				async (host, _) =>
					(
						await host.Coordinator.OpenWithViewAsync(
							filePath: await UntrackedFileAsync(host),
							options: s_openOptions,
							view: new FakeCoordinatorView(host, "second"),
							cancellationToken: canceled
						)
					).Outcome == DocumentViewCoordinatorOpenOutcome.Canceled
			),

			(
				"DiscardAsync",

				async (host, snapshot) =>
					(await host.Coordinator.DiscardAsync(new DocumentDiscardRequest(snapshot.Identity), canceled)).StoreResult.Outcome
					== DocumentMutationOutcome.Canceled
			),

			(
				"ReplaceAsync",

				async (host, snapshot) =>
					(await host.Coordinator.ReplaceAsync(ReplaceRequest(snapshot), canceled)).StoreResult?.Outcome == DocumentMutationOutcome.Canceled
			),

			(
				"RenameAsync",

				async (host, snapshot) =>
					(
						await host.Coordinator.RenameAsync(
							new DocumentRenameRequest(snapshot.Identity, snapshot.OnDiskStamp, Path.Combine(host.DirectoryPath, "renamed.txt")),
							canceled
						)
					)
						.StoreResult
						.Outcome == DocumentRenameOutcome.Canceled
			),

			(
				"SaveAsAsync",

				async (host, snapshot) =>
					(
						await host.Coordinator.SaveAsAsync(
							new DocumentSaveAsRequest(snapshot.Identity, snapshot.OnDiskStamp, Path.Combine(host.DirectoryPath, "saved.txt")),
							canceled
						)
					)
						.StoreResult
						.Outcome == DocumentSaveAsOutcome.Canceled
			),

			(
				"DeleteAsync",

				async (host, snapshot) =>
					(await host.Coordinator.DeleteAsync(new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp), canceled))
						.StoreResult
						?.Outcome == DocumentDeleteOutcome.Canceled
			),

			(
				"RenameDirectoryAsync",

				async (host, _) =>
					(
						await host.Coordinator.RenameDirectoryAsync(
							new DocumentDirectoryRenameRequest(
								Path.Combine(host.DirectoryPath, missingDirectory),
								Path.Combine(host.DirectoryPath, "moved")
							),

							canceled
						)
					)
						.StoreResult
						?.Outcome == DocumentDirectoryRenameOutcome.Canceled
			),

			(
				"DeleteDirectoryAsync",

				async (host, _) =>
					(
						await host.Coordinator.DeleteDirectoryAsync(
							new DocumentDirectoryDeleteRequest(Path.Combine(host.DirectoryPath, missingDirectory)),
							canceled
						)
					)
						.StoreResult
						?.Outcome == DocumentDirectoryDeleteOutcome.Canceled
			),

			(
				"ReleaseAsync",

				async (host, snapshot) =>
					(await host.Coordinator.ReleaseAsync(new DocumentReleaseRequest(snapshot.Identity), canceled)).StoreResult?.Outcome
					== DocumentReleaseOutcome.Canceled
			),

			(
				"CommitAsync",

				async (host, snapshot) =>
					(await host.Coordinator.CommitAsync(new DocumentCommitRequest(snapshot.Identity, snapshot.OnDiskStamp), canceled))
						.StoreResult
						?.Outcome == DocumentCommitOutcome.Canceled
			),

			(
				"ReloadAsync",

				async (host, snapshot) =>
					(await host.Coordinator.ReloadAsync(new DocumentReloadRequest(snapshot.Identity), canceled)).StoreResult?.Outcome
					== DocumentReloadOutcome.Canceled
			),

			(
				"ResolveExternalConflictAsync",

				async (host, snapshot) =>
					(
						await host.Coordinator.ResolveExternalConflictAsync(
							new DocumentConflictResolutionRequest(
								snapshot.Identity,
								snapshot.OnDiskStamp,
								DocumentConflictResolutionMode.ResolveWithDisk
							),

							canceled
						)
					)
						.StoreResult
						?.Outcome == DocumentConflictResolutionOutcome.Canceled
			),

			(
				"PublishPendingEditsAsync",

				async (host, _) =>
					(await host.Coordinator.PublishPendingEditsAsync(TestDocumentUris.Of(host.DocumentPath), canceled)).ViewSynchronization.Outcome
					== DocumentViewSynchronizationOutcome.Canceled
			),
		};

		foreach ((string name, Func<CoordinatorTestHost, DocumentSnapshot, Task<bool>> reportsCanceled) in operations)
		{
			await using var host = new CoordinatorTestHost();
			DocumentSnapshot snapshot = await host.OpenViewAsync();

			Assert.IsTrue(await reportsCanceled(host, snapshot), $"{name} did not report Canceled.");
		}
	}

	// A document the store tracks opens again without reading its file, so an open that a canceled token ends needs a path that no document tracks.
	private async Task<string> UntrackedFileAsync(CoordinatorTestHost host)
	{
		string path = Path.Combine(host.DirectoryPath, "untracked.txt");
		await File.WriteAllTextAsync(path, "untracked", TestContext.CancellationToken);

		return path;
	}
}
