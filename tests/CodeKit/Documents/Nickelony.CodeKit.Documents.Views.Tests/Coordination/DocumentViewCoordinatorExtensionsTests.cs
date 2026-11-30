using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class DocumentViewCoordinatorExtensionsTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task IsDocumentDirty_ADocumentWithSavedTextAndNoPendingEdits_IsFalse()
	{
		await using var host = new CoordinatorTestHost();

		DocumentSnapshot snapshot = await host.OpenViewAsync();

		Assert.IsFalse(host.Coordinator.IsDocumentDirty(snapshot.DocumentUri));
	}

	[TestMethod]
	public async Task IsDocumentDirty_ADocumentWithUnsavedChangesInTheStore_IsTrue()
	{
		await using var host = new CoordinatorTestHost();

		DocumentSnapshot snapshot = await host.OpenViewAsync();

		await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot.Identity, "typed", snapshot.FileFormat),
			TestContext.CancellationToken
		);

		Assert.IsTrue(host.Coordinator.IsDocumentDirty(snapshot.DocumentUri));
	}

	[TestMethod]
	public async Task IsDocumentDirty_ADocumentWhoseViewHoldsPendingEdits_IsTrue()
	{
		await using var host = new CoordinatorTestHost();

		var view = new FakeDocumentView("view");

		DocumentViewCoordinatorOpenResult created = await host.Coordinator.CreateUntitledWithViewAsync(string.Empty, options: null, view);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, created.Outcome);

		DocumentUri documentUri = created.Snapshot!.DocumentUri;

		Assert.IsFalse(host.Coordinator.IsDocumentDirty(documentUri));

		// A view that holds pending edits cannot attach, so the edits come after the attach.
		view.HasPendingEdits = true;

		Assert.IsTrue(host.Coordinator.IsDocumentDirty(documentUri));
	}

	[TestMethod]
	public async Task IsDocumentDirty_AnUntrackedDocument_IsFalse()
	{
		await using var host = new CoordinatorTestHost();

		Assert.IsFalse(host.Coordinator.IsDocumentDirty(DocumentUri.Untitled("nothing")));
	}

	[TestMethod]
	public void IsDocumentDirty_ANullCoordinator_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentViewCoordinatorExtensions.IsDocumentDirty(null!, DocumentUri.Untitled("a")));
}
