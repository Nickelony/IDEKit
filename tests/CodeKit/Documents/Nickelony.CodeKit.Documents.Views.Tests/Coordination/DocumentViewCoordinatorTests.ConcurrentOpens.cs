using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// Two callers that open one file at the same time, where the one that loaded the document ends without a view.
public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task OpenWithView_ADocumentTheLoadingCallerReleasedBeforeTheViewRegistered_IsLoadedAgainAndAttached()
	{
		CoordinatorTestHost? fixture = null;

		FakeCoordinatorView? refusing = null;
		FakeCoordinatorView? good = null;

		Task<DocumentViewCoordinatorOpenResult>? second = null;

		Action? deferred = null;

		TaskCompletionSource? deferredDone = null;

		bool inSecond = false;
		bool fired = false;

		int secondDispatches = 0;

		Task Dispatch(Action action)
		{
			if (inSecond)
			{
				// The second caller's first action checks its claim and the next one registers its view, which is held back.
				if (secondDispatches++ == 1)
				{
					deferred = action;
					deferredDone = new TaskCompletionSource();

					return deferredDone.Task;
				}

				action();
				return Task.CompletedTask;
			}

			if (!fired && refusing is { OpenCount: > 0, CloseCount: > 0 })
			{
				// The action about to run is the release of the document that the refused attach loaded.
				fired = true;
				inSecond = true;

				second = fixture!.Coordinator.OpenWithViewAsync(
					filePath: fixture.DocumentPath,
					options: s_openOptions,
					view: good!,
					cancellationToken: TestContext.CancellationToken
				);

				inSecond = false;
			}

			action();
			return Task.CompletedTask;
		}

		fixture = new CoordinatorTestHost(customDispatch: Dispatch);
		refusing = new FakeCoordinatorView(fixture, "refusing") { OpenOutcome = DocumentViewOpenOutcome.Unavailable };
		good = new FakeCoordinatorView(fixture, "good");

		DocumentViewCoordinatorOpenResult first = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view: refusing,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewRejected, first.Outcome);
		Assert.IsNotNull(deferred, "The second call reached its registration while the first one released the document.");

		inSecond = true;
		deferred();
		deferredDone!.SetResult();

		DocumentViewCoordinatorOpenResult result = await second!;

		inSecond = false;

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual(DocumentOpenOutcome.Opened, result.StoreResult!.Outcome, "The retry read the file again.");
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(good));
		Assert.AreEqual(result.Snapshot!.DocumentKey, Assert.ContainsSingle(fixture.Store.GetSnapshots()).DocumentKey);

		await fixture.DisposeAsync();
	}

	[TestMethod]
	public async Task OpenWithView_AViewThatRefusesADocumentACallerWithoutAViewOpenedMeanwhile_LeavesItTracked()
	{
		CoordinatorTestHost? fixture = null;
		FakeCoordinatorView? refusing = null;
		DocumentViewCoordinatorOpenResult? holder = null;
		bool fired = false;

		Task Dispatch(Action action)
		{
			if (!fired && refusing is { OpenCount: > 0 })
			{
				// Another part of the host opens the same file without a view, after the load and before the release.
				fired = true;
				holder = fixture!.Coordinator.OpenAsync(fixture.DocumentPath, s_openOptions, TestContext.CancellationToken).GetAwaiter().GetResult();
			}

			action();
			return Task.CompletedTask;
		}

		fixture = new CoordinatorTestHost(customDispatch: Dispatch);
		refusing = new FakeCoordinatorView(fixture, "refusing") { OpenOutcome = DocumentViewOpenOutcome.Unavailable };

		DocumentViewCoordinatorOpenResult first = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view: refusing,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewRejected, first.Outcome);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, holder!.Outcome);

		DocumentSnapshot held = holder.Snapshot!;
		DocumentMutationResult edit = fixture.Store.Replace(new DocumentReplaceRequest(held.Identity, "the holder's edit", held.FileFormat));

		Assert.AreEqual("the holder's edit", edit.Snapshot!.Content, "The holder's document is still tracked.");

		await fixture.DisposeAsync();
	}

	[TestMethod]
	public async Task OpenWithView_AViewThatRefusesADocumentNoOneElseOpened_StillReleasesIt()
	{
		await using var fixture = new CoordinatorTestHost();

		// A reopen of another document does not hold this one.
		string other = Path.Combine(fixture.DirectoryPath, "other.txt");

		File.WriteAllText(other, "other");

		var refusing = new FakeCoordinatorView(fixture, "refusing") { OpenOutcome = DocumentViewOpenOutcome.Unavailable };

		await fixture.Coordinator.OpenAsync(other, s_openOptions, TestContext.CancellationToken);
		await fixture.Coordinator.OpenAsync(other, s_openOptions, TestContext.CancellationToken);

		await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view: refusing,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(other, Assert.ContainsSingle(fixture.Store.GetSnapshots()).DocumentUri.LocalPath);
	}
}
