namespace Nickelony.Lsp.Provider.Tests;

public sealed partial class MirroredDocumentTrackerTests
{
	[TestMethod]
	public void GetHostVersion_ReturnsTheVersionTheHostStatedForEachTrackedVersion()
	{
		string filePath = TestPaths.Script("host-versions.ext");

		var tracker = new MirroredDocumentTracker();

		Assert.AreEqual(1, tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10)?.Document.Version);
		Assert.AreEqual(2, tracker.Synchronize(filePath, "return 2", hostVersion: 11)?.Document.Version);
		Assert.AreEqual(3, tracker.Synchronize(filePath, "return 3", hostVersion: 12)?.Document.Version);

		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 1));
		Assert.AreEqual(11L, tracker.GetHostVersion(filePath, version: 2));
		Assert.AreEqual(12L, tracker.GetHostVersion(filePath, version: 3));
	}

	[TestMethod]
	public void GetHostVersion_ForAVersionOlderThanTheHistory_ReturnsTheUnmappedVersionAndKeepsTheRecentOnes()
	{
		string filePath = TestPaths.Script("host-versions-history.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "return 0", leases: DocumentLeaseKinds.Open, hostVersion: 100);

		for (int step = 1; step <= 70; step++)
			tracker.Synchronize(filePath, $"return {step}", hostVersion: 100 + step);

		Assert.AreEqual(TrackedDocumentState.UnmappedHostVersion, tracker.GetHostVersion(filePath, version: 1));
		Assert.AreEqual(TrackedDocumentState.UnmappedHostVersion, tracker.GetHostVersion(filePath, version: 7));
		Assert.AreEqual(107L, tracker.GetHostVersion(filePath, version: 8));
		Assert.AreEqual(170L, tracker.GetHostVersion(filePath, version: 71));
	}

	[TestMethod]
	public void GetHostVersion_ForATextTheHostStatedNoVersionFor_ReturnsTheUnmappedVersion()
	{
		string filePath = TestPaths.Script("host-versions-none.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);

		// A request carries the text of the editor, which the host has not numbered.
		Assert.AreEqual(2, tracker.Synchronize(filePath, "return 2")?.Document.Version);

		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 1));
		Assert.AreEqual(TrackedDocumentState.UnmappedHostVersion, tracker.GetHostVersion(filePath, version: 2));
	}

	[TestMethod]
	public void GetHostVersion_ForADocumentTheHostNeverNumbered_ReturnsNull()
	{
		string filePath = TestPaths.Script("host-versions-never.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Open);
		tracker.Synchronize(filePath, "return 2");

		Assert.IsNull(tracker.GetHostVersion(filePath, version: 1));
		Assert.IsNull(tracker.GetHostVersion(filePath, version: 2));
	}

	[TestMethod]
	public void GetHostVersion_ForAVersionTheTrackerNeverHeldOrADocumentItDoesNotTrack_ReturnsTheUnmappedVersionOrNull()
	{
		string filePath = TestPaths.Script("host-versions-unknown.ext");

		var tracker = new MirroredDocumentTracker();

		Assert.IsNull(tracker.GetHostVersion(filePath, version: 1));

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);

		Assert.AreEqual(TrackedDocumentState.UnmappedHostVersion, tracker.GetHostVersion(filePath, version: 7));
	}

	[TestMethod]
	public void Synchronize_TheTextTheTrackerAlreadyHolds_RestatesTheHostVersionWithoutAdvancingTheVersion()
	{
		string filePath = TestPaths.Script("host-versions-restated.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);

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
		string filePath = TestPaths.Script("host-versions-kept.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);

		Assert.IsNull(
			tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Request, requestLease: new DocumentRequestLease())
		);

		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 1));
	}

	[TestMethod]
	public void ReopenAfterRestart_KeepsTheHostVersionOfTheTrackedText()
	{
		string filePath = TestPaths.Script("host-versions-restart.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);
		tracker.PrepareForRestart();

		DocumentReopenDirective? reopened = tracker.ReopenAfterRestart(filePath);

		Assert.AreEqual(2, reopened?.Synchronization.Document.Version);
		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 2));
		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 1));
	}

	[TestMethod]
	public void Synchronize_AfterMarkServerContentUnknown_KeepsTheHostVersionOfTheTextItSendsAgain()
	{
		string filePath = TestPaths.Script("host-versions-unknown.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);
		Assert.IsTrue(tracker.MarkServerContentUnknown(filePath));

		DocumentSynchronizationDirective? resend = tracker.Synchronize(filePath, "return 1");

		Assert.AreEqual(DocumentSynchronizationKind.Change, resend?.Kind);
		Assert.AreEqual(2, resend?.Document.Version);
		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 2));
		Assert.AreEqual(10L, tracker.GetHostVersion(filePath, version: 1));
	}

	[TestMethod]
	public void Synchronize_AClosedDocumentTheHostReopensWithOtherText_StatesTheVersionOfTheNewText()
	{
		string filePath = TestPaths.Script("host-versions-reopened.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);
		Assert.IsTrue(tracker.InvalidateServerSynchronization(filePath));

		DocumentSynchronizationDirective? reopened = tracker.Synchronize(filePath, "return 2", hostVersion: 11);

		Assert.AreEqual(DocumentSynchronizationKind.Open, reopened?.Kind);
		Assert.AreEqual(2, reopened?.Document.Version);
		Assert.AreEqual(11L, tracker.GetHostVersion(filePath, version: 2));
	}

	[TestMethod]
	public void Rename_CarriesTheHostVersionsAndStatesTheVersionOfChangedContent()
	{
		string oldPath = TestPaths.Script("host-versions-old.ext");
		string newPath = TestPaths.Script("host-versions-new.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath: oldPath, content: "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);

		Assert.AreEqual(
			MirroredDocumentRenameOutcome.Renamed,
			tracker.Rename(oldFilePath: oldPath, newFilePath: newPath, content: "return 2", hostVersion: 11).Outcome
		);

		Assert.AreEqual(10L, tracker.GetHostVersion(newPath, version: 1));
		Assert.AreEqual(11L, tracker.GetHostVersion(newPath, version: 2));
	}

	[TestMethod]
	public void Rename_WithUnchangedContent_RestatesTheHostVersionOfTheCurrentText()
	{
		string oldPath = TestPaths.Script("host-versions-restate-old.ext");
		string newPath = TestPaths.Script("host-versions-restate-new.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath: oldPath, content: "return 1", leases: DocumentLeaseKinds.Open, hostVersion: 10);

		Assert.AreEqual(
			MirroredDocumentRenameOutcome.Renamed,
			tracker.Rename(oldFilePath: oldPath, newFilePath: newPath, content: "return 1", hostVersion: 11).Outcome
		);

		Assert.AreEqual(1, tracker.GetDocumentSnapshot(newPath)?.Version);
		Assert.AreEqual(11L, tracker.GetHostVersion(newPath, version: 1));
	}
}
