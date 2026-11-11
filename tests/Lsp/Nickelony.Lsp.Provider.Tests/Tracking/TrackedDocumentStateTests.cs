namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class TrackedDocumentStateTests
{
	// The concurrent-move test reads these in a tight loop, so each is built once.
	private static readonly DocumentUri s_documentA = DocumentUri.FromLocalPath(TestPaths.Script("a.ext"));
	private static readonly DocumentUri s_documentB = DocumentUri.FromLocalPath(TestPaths.Script("b.ext"));

	[TestMethod]
	public void CreateSnapshot_CapturesCurrentDocumentState()
	{
		var state = new TrackedDocumentState(
			new TrackedDocumentDescriptor(
				DocumentUri: DocumentUri.FromLocalPath(TestPaths.Script("start.ext")),
				Content: "return 1",
				Version: 4,
				IsOpen: true,
				OpenLeaseCount: 1,
				RequestLeaseCount: 2,
				LastAccessStamp: 3
			)
		);

		MirroredDocumentSnapshot initialSnapshot = state.CreateSnapshot();

		state.RenameDocument(DocumentUri.FromLocalPath(TestPaths.Script("renamed.ext")));
		string previousContent = state.ReplaceContent("return 2");
		state.MarkDocumentClosed();

		MirroredDocumentSnapshot updatedSnapshot = state.CreateSnapshot();

		Assert.AreEqual(TestPaths.Script("start.ext"), initialSnapshot.DocumentUri.LocalPath);
		Assert.AreEqual(FileUri("start.ext"), initialSnapshot.DocumentUri.ToString());
		Assert.AreEqual("return 1", initialSnapshot.Content);
		Assert.AreEqual(4, initialSnapshot.Version);
		Assert.AreEqual("return 1", previousContent);
		Assert.AreEqual(TestPaths.Script("renamed.ext"), updatedSnapshot.DocumentUri.LocalPath);
		Assert.AreEqual(FileUri("renamed.ext"), updatedSnapshot.DocumentUri.ToString());
		Assert.AreEqual("return 2", updatedSnapshot.Content);
		Assert.AreEqual(5, updatedSnapshot.Version);
		Assert.IsFalse(state.IsOpen);
	}

	[TestMethod]
	public void MarkServerContentUnknown_ForAnOpenRecord_KeepsItOpenUntilAFullTextReplacementOrARenameEndsIt()
	{
		TrackedDocumentState state = CreateOpenState();

		state.MarkServerContentUnknown();

		Assert.IsTrue(state.IsOpen);
		Assert.IsTrue(state.IsServerContentUnknown);

		state.ReplaceContent("return 2");

		Assert.IsFalse(state.IsServerContentUnknown);

		state.MarkServerContentUnknown();
		state.RenameDocument(s_documentB);

		Assert.IsFalse(state.IsServerContentUnknown);
		Assert.IsTrue(state.IsOpen);
	}

	[TestMethod]
	public void MarkServerContentUnknown_ForAClosedRecord_LeavesItClosedAndKnown()
	{
		TrackedDocumentState state = CreateOpenState();

		state.MarkDocumentClosed();
		state.MarkServerContentUnknown();

		Assert.IsFalse(state.IsOpen);
		Assert.IsFalse(state.IsServerContentUnknown);
	}

	[TestMethod]
	public void MarkDocumentClosed_AndReopenDocument_EndAnUnknownServerContent()
	{
		TrackedDocumentState state = CreateOpenState();

		state.MarkServerContentUnknown();
		state.MarkDocumentClosed();

		Assert.IsFalse(state.IsServerContentUnknown);

		state.ReopenDocument("return 1");
		state.MarkServerContentUnknown();
		state.ReopenDocument("return 1");

		Assert.IsFalse(state.IsServerContentUnknown);
		Assert.IsTrue(state.IsOpen);
	}

	[TestMethod]
	public void GetHostVersion_ForAVersionFarOlderThanTheCurrentOne_ReturnsTheUnmappedVersionAndKeepsTheRecentOnes()
	{
		var state = new TrackedDocumentState(
			new TrackedDocumentDescriptor(
				DocumentUri: DocumentUri.FromLocalPath(TestPaths.Script("history.ext")),
				Content: "return 1",
				Version: 1,
				IsOpen: true,
				OpenLeaseCount: 1,
				RequestLeaseCount: 0,
				LastAccessStamp: 0,
				HostVersion: 1000
			)
		);

		// The host numbers each text one above the tracked version, so a mapped version tells which tracked version it belongs to.
		for (int version = 2; version <= 500; version++)
			state.ReplaceContent($"return {version}", hostVersion: 1000 + version - 1);

		Assert.AreEqual(TrackedDocumentState.UnmappedHostVersion, state.GetHostVersion(1));
		Assert.AreEqual(1000L + 498, state.GetHostVersion(499));
		Assert.AreEqual(1000L + 499, state.GetHostVersion(500));
	}

	[TestMethod]
	public async Task CreateSnapshot_DoesNotMixTheTwoUrisDuringConcurrentMove()
	{
		var state = new TrackedDocumentState(
			new TrackedDocumentDescriptor(
				DocumentUri: s_documentA,
				Content: "return 'a'",
				Version: 1,
				IsOpen: true,
				OpenLeaseCount: 0,
				RequestLeaseCount: 0,
				LastAccessStamp: 0
			)
		);

		var mismatchMessages = new List<string>();
		int writerFinished = 0;

		// Iteration-based stress loop: coverage does not depend on wall-clock time.
		var writerTask = Task.Run(
			() =>
			{
				for (int i = 0; i < 10_000; i++)
				{
					state.RenameDocument(s_documentA);
					state.ReplaceContent("return 'a'");
					state.RenameDocument(s_documentB);
					state.ReplaceContent("return 'b'");
				}

				Volatile.Write(ref writerFinished, 1);
			},

			TestContext.CancellationToken
		);

		var readerTask = Task.Run(
			() =>
			{
				while (Volatile.Read(ref writerFinished) == 0)
					CheckSnapshotPairing(state, mismatchMessages);

				CheckSnapshotPairing(state, mismatchMessages);
			},

			TestContext.CancellationToken
		);

		await Task.WhenAll(writerTask, readerTask).ConfigureAwait(false);

		Assert.IsEmpty(mismatchMessages, "Snapshots should keep the tracked URI paired with the host URI: " + string.Join(", ", mismatchMessages));
	}

	private static void CheckSnapshotPairing(TrackedDocumentState state, List<string> mismatchMessages)
	{
		MirroredDocumentSnapshot snapshot = state.CreateSnapshot();

		// A rename sets both URIs, so a snapshot that read them apart would show one of each document.
		bool isA = ReferenceEquals(snapshot.DocumentUri, s_documentA) && ReferenceEquals(snapshot.HostDocumentUri, s_documentA);
		bool isB = ReferenceEquals(snapshot.DocumentUri, s_documentB) && ReferenceEquals(snapshot.HostDocumentUri, s_documentB);

		if (!isA && !isB)
		{
			lock (mismatchMessages)
				mismatchMessages.Add(snapshot.DocumentUri.LocalPath + " | " + snapshot.HostDocumentUri.LocalPath);
		}
	}

	private static string FileUri(string fileName) => FileUriConversion.FromPath(TestPaths.Script(fileName));

	private static TrackedDocumentState CreateOpenState()
	{
		return new(
			new TrackedDocumentDescriptor(
				DocumentUri: s_documentA,
				Content: "return 1",
				Version: 1,
				IsOpen: true,
				OpenLeaseCount: 1,
				RequestLeaseCount: 0,
				LastAccessStamp: 0
			)
		);
	}

	public required TestContext TestContext { get; set; }
}
