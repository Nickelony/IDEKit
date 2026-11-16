using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the snapshot reader directly: the lookup by path, the full and the subtree listing and their order.
/// </summary>
[TestClass]
public sealed class DocumentSnapshotReaderTests
{
	private static readonly string s_root = Path.Combine(Path.GetTempPath(), "reader-tests");

	private static string PathOf(params string[] segments) => Path.Combine([s_root, .. segments]);

	[TestMethod]
	public void TryGetSnapshot_ForATrackedPath_ReturnsTheSnapshot()
	{
		var host = new StoreCollaboratorsTestHost();
		host.AddDocument(PathOf("a.txt"));

		bool found = host.Reader.TryGetSnapshot(TestDocumentUris.Of(PathOf("a.txt")), out DocumentSnapshot? snapshot);

		Assert.IsTrue(found);
		Assert.AreEqual(PathOf("a.txt"), snapshot?.DocumentUri.LocalPath);
	}

	[TestMethod]
	public void TryGetSnapshot_ForAnUntrackedOrMissingUri_ReturnsFalse()
	{
		var host = new StoreCollaboratorsTestHost();

		Assert.IsFalse(host.Reader.TryGetSnapshot(TestDocumentUris.Of(PathOf("missing.txt")), out DocumentSnapshot? missing));
		Assert.IsNull(missing);
		Assert.IsFalse(host.Reader.TryGetSnapshot(TestDocumentUris.NonFile, out _));
		Assert.IsFalse(host.Reader.TryGetSnapshot(null, out _));
	}

	[TestMethod]
	public void GetSnapshotsUnderDirectory_ReturnsTheDirectoryAndItsDescendantsInIdOrder()
	{
		var host = new StoreCollaboratorsTestHost();

		host.AddDocument(PathOf("src", "b.txt"));
		host.AddDocument(PathOf("src", "sub", "c.txt"));
		host.AddDocument(PathOf("src", "a.txt"));
		host.AddDocument(PathOf("srcother", "d.txt"));

		IReadOnlyList<DocumentSnapshot> snapshots = host.Reader.GetSnapshotsUnderDirectory(PathOf("src"));

		Assert.AreSequenceEqual(
			[PathOf("src", "a.txt"), PathOf("src", "b.txt"), PathOf("src", "sub", "c.txt")],
			snapshots.Select(snapshot => snapshot.DocumentUri.LocalPath)
		);
	}

	[TestMethod]
	public void GetSnapshotsUnderDirectory_ReadsEachDocumentByTheCaseRuleOfItsVolume()
	{
		var identity = new DocumentIdentityPolicy
		{
			FileDefault = LocalPathComparisonPolicy.CaseInsensitive,
			Volumes = new Dictionary<string, LocalPathComparisonPolicy> { [PathOf("src", "cs")] = LocalPathComparisonPolicy.CaseSensitive },
		};

		var host = new StoreCollaboratorsTestHost(identity);

		host.AddDocument(PathOf("src", "a.txt"));
		host.AddDocument(PathOf("src", "cs", "Sub", "b.txt"));
		host.AddDocument(PathOf("src", "cs", "SUB", "c.txt"));
		host.AddDocument(PathOf("srcother", "d.txt"));

		// The folder above the volume is read by the default rule, so its spelling in another case still holds the volume.
		Assert.AreSequenceEqual(
			[PathOf("src", "a.txt"), PathOf("src", "cs", "SUB", "c.txt"), PathOf("src", "cs", "Sub", "b.txt")],
			host.Reader.GetSnapshotsUnderDirectory(PathOf("SRC")).Select(snapshot => snapshot.DocumentUri.LocalPath).Order(StringComparer.Ordinal)
		);

		// Inside the volume the directory is read by the rule of the volume, which tells the two spellings of Sub apart.
		Assert.AreEqual(
			PathOf("src", "cs", "Sub", "b.txt"),
			Assert.ContainsSingle(host.Reader.GetSnapshotsUnderDirectory(PathOf("SRC", "CS", "Sub"))).DocumentUri.LocalPath
		);

		Assert.IsEmpty(host.Reader.GetSnapshotsUnderDirectory(PathOf("src", "CS", "sub")));
	}

	[TestMethod]
	public void GetSnapshots_ReturnsEveryTrackedDocumentInIdOrderWhateverItsDirectory()
	{
		var host = new StoreCollaboratorsTestHost();

		host.AddDocument(PathOf("src", "b.txt"));
		host.AddDocument(PathOf("other", "c.txt"));
		host.AddDocument(PathOf("a.txt"));

		IReadOnlyList<DocumentSnapshot> snapshots = host.Reader.GetSnapshots();

		Assert.AreSequenceEqual(
			[PathOf("a.txt"), PathOf("other", "c.txt"), PathOf("src", "b.txt")],
			snapshots.Select(snapshot => snapshot.DocumentUri.LocalPath)
		);
	}

	[TestMethod]
	public void GetSnapshots_HoldsAnUntitledDocument_ButTheSubtreeListingLeavesItOut()
	{
		var host = new StoreCollaboratorsTestHost();

		host.AddDocument(PathOf("src", "a.txt"));
		host.AddUntitledDocument();

		Assert.AreSequenceEqual(
			["file", "untitled"],
			host.Reader.GetSnapshots().Select(snapshot => snapshot.DocumentUri.Scheme).Order(StringComparer.Ordinal)
		);

		Assert.AreEqual(PathOf("src", "a.txt"), Assert.ContainsSingle(host.Reader.GetSnapshotsUnderDirectory(PathOf("src"))).DocumentUri.LocalPath);
		Assert.AreEqual(PathOf("src", "a.txt"), Assert.ContainsSingle(host.Reader.GetSnapshotsUnderDirectory(s_root)).DocumentUri.LocalPath);
	}

	[TestMethod]
	public void TryGetSnapshot_ForAnUntitledDocument_ReturnsItsSnapshot()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument untitled = host.AddUntitledDocument();

		bool found = host.Reader.TryGetSnapshot(DocumentUri.Untitled("Untitled-1"), out DocumentSnapshot? snapshot);

		Assert.IsTrue(found);
		Assert.AreEqual(untitled.DocumentKey, snapshot?.DocumentKey);
		Assert.AreEqual("Untitled-1", snapshot?.DisplayName);
	}

	[TestMethod]
	public void GetSnapshots_WithoutATrackedDocument_ReturnsNothing()
	{
		var host = new StoreCollaboratorsTestHost();
		Assert.IsEmpty(host.Reader.GetSnapshots());
	}

	[TestMethod]
	public void GetSnapshotsUnderDirectory_ForABlankPath_ReturnsNothing()
	{
		var host = new StoreCollaboratorsTestHost();
		host.AddDocument(PathOf("a.txt"));

		Assert.IsEmpty(host.Reader.GetSnapshotsUnderDirectory(null));
		Assert.IsEmpty(host.Reader.GetSnapshotsUnderDirectory(" "));
	}

	[TestMethod]
	public void Members_AfterTheStopBegan_ThrowObjectDisposedBeforeLookingAtTheArgument()
	{
		var host = new StoreCollaboratorsTestHost();
		host.Stop();

		Assert.ThrowsExactly<ObjectDisposedException>(() => host.Reader.TryGetSnapshot(null, out _));
		Assert.ThrowsExactly<ObjectDisposedException>(host.Reader.GetSnapshots);
		Assert.ThrowsExactly<ObjectDisposedException>(() => host.Reader.GetSnapshotsUnderDirectory(" "));
	}
}
