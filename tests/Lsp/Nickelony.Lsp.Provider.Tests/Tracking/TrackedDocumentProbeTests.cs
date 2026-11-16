namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class TrackedDocumentProbeTests
{
	[TestMethod]
	public void IsTracked_BeforeATrackerIsAttached_TracksNoDocument()
	{
		var probe = new TrackedDocumentProbe();
		Assert.IsFalse(probe.IsTracked(TestDocumentUris.NonFile));
	}

	[TestMethod]
	public void IsTracked_AfterATrackerIsAttached_FollowsThatTracker()
	{
		var documents = new MirroredDocumentTracker();
		var probe = new TrackedDocumentProbe();

		probe.Attach(documents);

		Assert.IsFalse(probe.IsTracked(TestDocumentUris.NonFile));

		documents.Synchronize(
			documentUri: TestDocumentUris.NonFile,
			content: "text",
			leases: DocumentLeaseKinds.Open,
			includeChangeRange: false,
			requestLease: null
		);

		Assert.IsTrue(probe.IsTracked(TestDocumentUris.NonFile));
	}
}
