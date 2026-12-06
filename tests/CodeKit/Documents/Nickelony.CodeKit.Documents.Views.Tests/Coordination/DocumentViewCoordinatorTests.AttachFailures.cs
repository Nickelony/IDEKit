using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// A call that loaded a document and ends without a view attached leaves nothing tracked, and a detach never faults its caller.
public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task OpenWithView_AViewThatRefusesTheDocument_LeavesNothingTrackedSoALaterOpenReadsTheFile()
	{
		await using var fixture = new CoordinatorTestHost();
		var refusing = new FakeCoordinatorView(fixture, "refusing") { OpenOutcome = DocumentViewOpenOutcome.Unavailable };

		DocumentViewCoordinatorOpenResult first = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			view: refusing,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewRejected, first.Outcome);
		Assert.IsEmpty(fixture.Store.GetSnapshots());

		File.WriteAllText(fixture.DocumentPath, "changed by another program");

		DocumentViewCoordinatorOpenResult second = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			view: fixture.View,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, second.Outcome);
		Assert.AreEqual("changed by another program", second.Snapshot?.Content);
	}

	[TestMethod]
	public async Task OpenWithView_AViewThatThrowsOnOpen_LeavesNothingTracked()
	{
		await using var fixture = new CoordinatorTestHost();
		var throwing = new FakeCoordinatorView(fixture, "throwing") { ThrowOnOpen = true };

		DocumentViewCoordinatorOpenResult result = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			view: throwing,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.OpenFailed, result.Outcome);
		Assert.IsEmpty(fixture.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task OpenWithView_AViewThatRefusesADocumentAnotherCallerOpened_LeavesItTracked()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentOpenResult opened = await fixture.Store.OpenAsync(fixture.DocumentPath, s_openOptions, TestContext.CancellationToken);
		var refusing = new FakeCoordinatorView(fixture, "refusing") { OpenOutcome = DocumentViewOpenOutcome.Unavailable };

		DocumentViewCoordinatorOpenResult result = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			view: refusing,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewRejected, result.Outcome);
		Assert.AreEqual(opened.Snapshot!.DocumentKey, Assert.ContainsSingle(fixture.Store.GetSnapshots()).DocumentKey);
	}

	[TestMethod]
	public async Task DetachView_WhileTheDispatcherFaults_DoesNotThrowAndStillDetaches()
	{
		await using var fixture = new CoordinatorTestHost();
		await fixture.OpenViewAsync();
		fixture.FailDispatch = true;

		fixture.Coordinator.DetachView(fixture.View);
		fixture.FailDispatch = false;

		Assert.IsFalse(fixture.Coordinator.IsViewAttached(fixture.View));
	}
}
