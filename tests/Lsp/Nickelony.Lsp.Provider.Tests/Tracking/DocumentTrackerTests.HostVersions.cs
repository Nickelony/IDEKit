namespace Nickelony.Lsp.Provider.Tests;

public sealed partial class DocumentTrackerTests
{
	[TestMethod]
	public void GetHostVersion_ReturnsTheVersionTheHostStatedForEachTrackedVersion()
	{
		const string filePath = @"C:\Workspace\Scripts\host-versions.ext";

		var tracker = new DocumentTracker();

		Assert.AreEqual(1, tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10)?.Document.Version);
		Assert.AreEqual(2, tracker.Synchronize(filePath, "return 2", hostVersion: 11)?.Document.Version);
		Assert.AreEqual(3, tracker.Synchronize(filePath, "return 3", hostVersion: 12)?.Document.Version);

		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 1));
		Assert.AreEqual(11L, tracker.GetHostVersion(filePath, version: 2));
		Assert.AreEqual(12L, tracker.GetHostVersion(filePath, version: 3));
	}

	[TestMethod]
	public void GetHostVersion_ForATextTheHostStatedNoVersionFor_ReturnsNull()
	{
		const string filePath = @"C:\Workspace\Scripts\host-versions-none.ext";

		var tracker = new DocumentTracker();

		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);

		// A request carries the text of the editor, which the host has not numbered.
		Assert.AreEqual(2, tracker.Synchronize(filePath, "return 2")?.Document.Version);

		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 1));
		Assert.IsNull(tracker.GetHostVersion(filePath, version: 2));
	}

	[TestMethod]
	public void GetHostVersion_ForAVersionTheTrackerNeverHeldOrADocumentItDoesNotTrack_ReturnsNull()
	{
		const string filePath = @"C:\Workspace\Scripts\host-versions-unknown.ext";

		var tracker = new DocumentTracker();

		Assert.IsNull(tracker.GetHostVersion(filePath, version: 1));

		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);

		Assert.IsNull(tracker.GetHostVersion(filePath, version: 7));
	}

	[TestMethod]
	public void Synchronize_TheTextTheTrackerAlreadyHolds_RestatesTheHostVersionWithoutAdvancingTheVersion()
	{
		const string filePath = @"C:\Workspace\Scripts\host-versions-restated.ext";

		var tracker = new DocumentTracker();

		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);

		// The editor text reached the server through a request, and the host's own update of the same text follows it.
		Assert.AreEqual(2, tracker.Synchronize(filePath, "return 2")?.Document.Version);
		Assert.IsNull(tracker.Synchronize(filePath, "return 2", hostVersion: 11));

		Assert.AreEqual(2, tracker.GetDocumentSnapshot(filePath)?.Version);
		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 1));
		Assert.AreEqual(11L, tracker.GetHostVersion(filePath, version: 2));
	}

	[TestMethod]
	public void Synchronize_AHostThatStatesNoVersionForTheHeldText_KeepsTheVersionItStated()
	{
		const string filePath = @"C:\Workspace\Scripts\host-versions-kept.ext";

		var tracker = new DocumentTracker();

		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);
		Assert.IsNull(tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Request, requestLease: new DocumentRequestLease()));

		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 1));
	}

	[TestMethod]
	public void ReopenAfterRestart_KeepsTheHostVersionOfTheTrackedText()
	{
		const string filePath = @"C:\Workspace\Scripts\host-versions-restart.ext";

		var tracker = new DocumentTracker();

		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);
		tracker.PrepareForRestart();

		DocumentSynchronizationDirective? reopened = tracker.ReopenAfterRestart(filePath);

		Assert.AreEqual(2, reopened?.Document.Version);
		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 2));
		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 1));
	}

	[TestMethod]
	public void Synchronize_AClosedDocumentTheHostReopensWithOtherText_StatesTheVersionOfTheNewText()
	{
		const string filePath = @"C:\Workspace\Scripts\host-versions-reopened.ext";

		var tracker = new DocumentTracker();

		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);
		Assert.IsTrue(tracker.InvalidateServerSynchronization(filePath));

		DocumentSynchronizationDirective? reopened = tracker.Synchronize(filePath, "return 2", hostVersion: 11);

		Assert.AreEqual(DocumentSynchronizationKind.Open, reopened?.Kind);
		Assert.AreEqual(2, reopened?.Document.Version);
		Assert.AreEqual(11L, tracker.GetHostVersion(filePath, version: 2));
	}

	[TestMethod]
	public void Rename_CarriesTheHostVersionsAndStatesTheVersionOfChangedContent()
	{
		const string oldPath = @"C:\Workspace\Scripts\host-versions-old.ext";
		const string newPath = @"C:\Workspace\Scripts\host-versions-new.ext";

		var tracker = new DocumentTracker();

		tracker.Synchronize(oldPath, "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, tracker.Rename(oldPath, newPath, "return 2", hostVersion: 11).Outcome);

		Assert.AreEqual(10L, tracker.GetHostVersion(newPath, version: 1));
		Assert.AreEqual(11L, tracker.GetHostVersion(newPath, version: 2));
	}

	[TestMethod]
	public void Rename_WithUnchangedContent_RestatesTheHostVersionOfTheCurrentText()
	{
		const string oldPath = @"C:\Workspace\Scripts\host-versions-restate-old.ext";
		const string newPath = @"C:\Workspace\Scripts\host-versions-restate-new.ext";

		var tracker = new DocumentTracker();

		tracker.Synchronize(oldPath, "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, tracker.Rename(oldPath, newPath, "return 1", hostVersion: 11).Outcome);

		Assert.AreEqual(1, tracker.GetDocumentSnapshot(newPath)?.Version);
		Assert.AreEqual(11L, tracker.GetHostVersion(newPath, version: 1));
	}
}
