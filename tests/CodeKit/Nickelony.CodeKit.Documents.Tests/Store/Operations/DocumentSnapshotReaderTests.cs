using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>Covers the snapshot reader directly: the lookup by path, the full and the subtree listing and their order.</summary>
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
