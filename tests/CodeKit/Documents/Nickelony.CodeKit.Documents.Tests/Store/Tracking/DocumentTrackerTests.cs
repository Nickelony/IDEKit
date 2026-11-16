using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the document tracker's table, its reservations and its lock-ordered steps directly, without a store.
/// </summary>
[TestClass]
public sealed class DocumentTrackerTests
{
	private static readonly string s_root = Path.Combine(Path.GetTempPath(), "document-tracker-tests");

	private sealed class TestHost
	{
		internal TestHost(LocalPathComparisonPolicy? pathComparison = null)
			: this(new DocumentIdentityPolicy { FileDefault = pathComparison ?? LocalPathComparisonPolicy.CaseSensitive }) { }

		internal TestHost(DocumentIdentityPolicy identity) =>
			Tracker = new DocumentTracker(SyncRoot, new DocumentStoreOptions { DocumentIdentity = identity });

		internal object SyncRoot { get; } = new();

		internal DocumentTracker Tracker { get; }

		/// <summary>Runs a step under the store lock, as the store does.</summary>
		internal TResult Locked<TResult>(Func<DocumentTracker, TResult> step)
		{
			lock (SyncRoot)
				return step(Tracker);
		}

		/// <summary>Runs a step under the store lock, as the store does.</summary>
		internal void Locked(Action<DocumentTracker> step)
		{
			lock (SyncRoot)
				step(Tracker);
		}
	}

	public required TestContext TestContext { get; set; }

	private static string PathOf(params string[] segments) => Path.Combine([s_root, .. segments]);

	private static LogicalDocument CreateDocument(string documentId, object? syncRoot = null)
	{
		return new LogicalDocument(
			syncRoot: syncRoot ?? new object(),
			documentKey: new DocumentKey(Guid.NewGuid()),
			documentUri: TestDocumentUris.Of(documentId),
			displayName: documentId,
			content: string.Empty,
			fileFormat: TestSnapshots.FileFormat,
			onDiskStamp: FileStamp.Missing,
			noBomEncodings: [TextEncoding.Utf8]
		);
	}

	private static DocumentOpenResult Opened() => new(DocumentOpenOutcome.Opened, null);

	[TestMethod]
	public void AddDocument_ThenTryGetDocument_ReturnsTheTrackedDocument()
	{
		var fixture = new TestHost();

		string documentId = PathOf("a.lua");
		LogicalDocument document = CreateDocument(documentId);

		fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), document));

		Assert.AreSame(
			document,
			fixture.Locked(tracker => tracker.TryGetDocument(TestDocumentUris.Of(documentId), out LogicalDocument? tracked) ? tracked : null)
		);

		Assert.AreSame(document, Assert.ContainsSingle(fixture.Locked(tracker => tracker.Documents.ToList())));
	}

	[TestMethod]
	public void AddDocument_ForATrackedId_Throws()
	{
		var fixture = new TestHost();
		string documentId = PathOf("a.lua");

		fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), CreateDocument(documentId)));

		Assert.ThrowsExactly<ArgumentException>(() =>
			fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), CreateDocument(documentId)))
		);
	}

	[TestMethod]
	public void RemoveDocument_StopsTrackingTheId()
	{
		var fixture = new TestHost();

		string documentId = PathOf("a.lua");

		fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), CreateDocument(documentId)));
		fixture.Locked(tracker => tracker.RemoveDocument(TestDocumentUris.Of(documentId)));

		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDocument(TestDocumentUris.Of(documentId), out _)));
	}

	[TestMethod]
	public void ReplaceDocuments_ReplacesTheWholeTable()
	{
		var fixture = new TestHost();

		string oldId = PathOf("old.lua");
		string newId = PathOf("new.lua");

		LogicalDocument moved = CreateDocument(newId);

		fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(oldId), CreateDocument(oldId)));
		fixture.Locked(tracker => tracker.ReplaceDocuments(new Dictionary<DocumentUri, LogicalDocument> { [TestDocumentUris.Of(newId)] = moved }));

		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDocument(TestDocumentUris.Of(oldId), out _)));
		Assert.AreSame(moved, Assert.ContainsSingle(fixture.Locked(tracker => tracker.Documents.ToList())));
	}

	[TestMethod]
	public void CollectDescendants_ReturnsTheDirectoryItselfAndEveryDocumentBelowItInIdOrder()
	{
		var fixture = new TestHost();

		string nested = PathOf("dir", "sub", "z.lua");
		string direct = PathOf("dir", "b.lua");
		string same = PathOf("dir");
		string prefixOnly = PathOf("directory", "c.lua");
		string elsewhere = PathOf("other", "d.lua");

		foreach (string documentId in new[] { nested, prefixOnly, direct, elsewhere, same })
			fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), CreateDocument(documentId)));

		List<string> collected = fixture
			.Locked(tracker => tracker.CollectDescendants(PathOf("dir")))
			.ConvertAll(document => document.DocumentUri.LocalPath!);

		Assert.AreSequenceEqual([same, direct, nested], collected);
	}

	[TestMethod]
	public void CollectDescendants_UsesThePathComparisonPolicy()
	{
		var fixture = new TestHost(LocalPathComparisonPolicy.CaseInsensitive);

		string documentId = PathOf("Dir", "A.lua");

		fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), CreateDocument(documentId)));

		Assert.AreEqual(
			documentId,
			Assert.ContainsSingle(fixture.Locked(tracker => tracker.CollectDescendants(PathOf("dIR")))).DocumentUri.LocalPath
		);
	}

	[TestMethod]
	public void CollectDescendants_OfADirectoryAboveANestedVolume_HoldsTheDocumentsOfBothVolumes()
	{
		var fixture = new TestHost(SensitiveVolumeBelowInsensitiveDefault());

		string[] documentIds =
		[
			PathOf("Tree", "root.lua"),
			PathOf("Tree", "cs", "B.lua"),
			PathOf("Tree", "cs", "b.lua"),
			PathOf("elsewhere", "c.lua"),
		];

		foreach (string documentId in documentIds)
			fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), CreateDocument(documentId)));

		// The directory is spelled in the case of the default rule, which reads the name of the nested volume however it is written, and the two
		// documents of the volume that differ only by case are two documents there.
		string[] found =
		[
			.. fixture.Locked(tracker => tracker.CollectDescendants(PathOf("TREE"))).Select(document => document.DocumentUri.GetFilePath()),
		];

		Assert.HasCount(3, found);
		Assert.Contains(PathOf("Tree", "cs", "B.lua"), found);
		Assert.Contains(PathOf("Tree", "cs", "b.lua"), found);
		Assert.DoesNotContain(PathOf("elsewhere", "c.lua"), found);
	}

	[TestMethod]
	public void CollectDescendants_OfADirectoryInsideACaseSensitiveVolume_LeavesTheCaseVariantAlone()
	{
		var fixture = new TestHost(SensitiveVolumeBelowInsensitiveDefault());

		string inside = PathOf("Tree", "cs", "Src", "a.lua");
		string variant = PathOf("Tree", "cs", "SRC", "b.lua");

		foreach (string documentId in new[] { inside, variant })
			fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), CreateDocument(documentId)));

		Assert.AreEqual(
			inside,
			Assert.ContainsSingle(fixture.Locked(tracker => tracker.CollectDescendants(PathOf("TREE", "cs", "Src")))).DocumentUri.GetFilePath()
		);

		Assert.AreEqual(
			variant,
			Assert.ContainsSingle(fixture.Locked(tracker => tracker.CollectDescendants(PathOf("Tree", "CS", "SRC")))).DocumentUri.GetFilePath()
		);
	}

	[TestMethod]
	public void CollectDescendants_OfADirectoryInsideACaseInsensitiveVolume_HoldsTheCaseVariantSpellings()
	{
		var fixture = new TestHost(InsensitiveVolumeBelowSensitiveDefault());

		foreach (
			string documentId in new[]
			{
				PathOf("ci", "Src", "a.lua"),
				PathOf("ci", "SRC", "b.lua"),
				PathOf("plain", "Src", "a.lua"),
				PathOf("plain", "SRC", "b.lua"),
			}
		)
		{
			fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), CreateDocument(documentId)));
		}

		Assert.HasCount(2, fixture.Locked(tracker => tracker.CollectDescendants(PathOf("ci", "src"))));

		// The default rule is case-sensitive, so the same two spellings outside the volume are two folders.
		Assert.AreEqual(
			PathOf("plain", "Src", "a.lua"),
			Assert.ContainsSingle(fixture.Locked(tracker => tracker.CollectDescendants(PathOf("plain", "Src")))).DocumentUri.GetFilePath()
		);
	}

	[TestMethod]
	public void CollectDescendants_LeavesADocumentWithoutAFileOut()
	{
		var fixture = new TestHost();
		string documentId = PathOf("Dir", "A.lua");

		fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), CreateDocument(documentId)));
		fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of("Untitled-1"), CreateDocument("Untitled-1")));

		Assert.AreEqual(
			documentId,
			Assert.ContainsSingle(fixture.Locked(tracker => tracker.CollectDescendants(PathOf("Dir")))).DocumentUri.LocalPath
		);

		Assert.HasCount(2, fixture.Locked(tracker => tracker.Documents.ToList()));
	}

	[TestMethod]
	public void FindDirectoryOperationUnder_ReadsEachPathByTheCaseRuleOfItsVolume()
	{
		var fixture = new TestHost(SensitiveVolumeBelowInsensitiveDefault());
		DirectoryOperationReservation operation = CreateDirectoryOperation("Tree");

		fixture.Locked(tracker => tracker.BeginDirectoryOperation(operation, []));

		Assert.AreSame(operation, fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("tree", "OTHER", "a.lua"))));
		Assert.AreSame(operation, fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("tree", "CS", "a.lua"))));

		var inside = new TestHost(SensitiveVolumeBelowInsensitiveDefault());
		DirectoryOperationReservation insideOperation = new(PathOf("Tree", "cs", "Src"));

		inside.Locked(tracker => tracker.BeginDirectoryOperation(insideOperation, []));

		Assert.AreSame(insideOperation, inside.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("TREE", "CS", "Src", "a.lua"))));
		Assert.IsNull(inside.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("Tree", "cs", "SRC", "a.lua"))));
	}

	[TestMethod]
	public void BeginDirectoryOperation_CollectsTheReservationsOfEachVolumeByItsOwnRule()
	{
		var fixture = new TestHost(SensitiveVolumeBelowInsensitiveDefault());

		OpenReservation inside = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("Tree", "cs", "Src", "a.lua"))));

		DestinationReservation destinationInside = fixture.Locked(tracker =>
			tracker.ReserveDestination(TestDocumentUris.Of(PathOf("Tree", "cs", "Src", "b.lua")))
		);

		DestinationReservation variant = fixture.Locked(tracker =>
			tracker.ReserveDestination(TestDocumentUris.Of(PathOf("Tree", "cs", "SRC", "c.lua")))
		);

		OpenReservation outside = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("Tree", "other", "d.lua"))));

		var pending = new List<Task>();

		fixture.Locked(tracker => tracker.BeginDirectoryOperation(new DirectoryOperationReservation(PathOf("Tree", "cs", "Src")), pending));

		Assert.HasCount(2, pending);
		Assert.Contains(inside.Completion.Task, pending);
		Assert.Contains(destinationInside.Completion.Task, pending);
		Assert.DoesNotContain(variant.Completion.Task, pending);
		Assert.DoesNotContain(outside.Completion.Task, pending);
	}

	[TestMethod]
	public void CollectDescendants_OfADirectoryWithoutDocuments_ReturnsNothing()
	{
		var fixture = new TestHost();

		string documentId = PathOf("dir", "a.lua");

		fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), CreateDocument(documentId)));

		Assert.IsEmpty(fixture.Locked(tracker => tracker.CollectDescendants(PathOf("empty"))));
	}

	[TestMethod]
	public void TheTables_FollowThePathComparisonPolicy()
	{
		var fixture = new TestHost(LocalPathComparisonPolicy.CaseInsensitive);

		string documentId = PathOf("Doc.lua");
		string openId = PathOf("Open.lua");
		string destinationId = PathOf("Dest.lua");

		fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), CreateDocument(documentId)));
		fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(openId)));
		fixture.Locked(tracker => tracker.ReserveDestination(TestDocumentUris.Of(destinationId)));

		Assert.IsTrue(fixture.Locked(tracker => tracker.TryGetDocument(TestDocumentUris.Of(documentId.ToUpperInvariant()), out _)));
		Assert.IsTrue(fixture.Locked(tracker => tracker.TryGetOpenReservation(TestDocumentUris.Of(openId.ToUpperInvariant()), out _)));
		Assert.IsTrue(fixture.Locked(tracker => tracker.TryGetDestinationReservation(TestDocumentUris.Of(destinationId.ToUpperInvariant()), out _)));
	}

	[TestMethod]
	public void ReserveOpen_RegistersThePathUntilItIsCompleted()
	{
		var fixture = new TestHost();
		string documentId = PathOf("a.lua");

		OpenReservation reservation = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(documentId)));

		Assert.IsTrue(fixture.Locked(tracker => tracker.HasOpenOrDestinationReservation(TestDocumentUris.Of(documentId))));

		Assert.IsTrue(
			fixture.Locked(tracker =>
				tracker.TryGetOpenReservation(TestDocumentUris.Of(documentId), out OpenReservation? found) && ReferenceEquals(found, reservation)
			)
		);

		fixture.Locked(tracker => tracker.CompleteOpenReservation(TestDocumentUris.Of(documentId), reservation, Opened()));

		Assert.IsFalse(fixture.Locked(tracker => tracker.HasOpenOrDestinationReservation(TestDocumentUris.Of(documentId))));
		Assert.AreEqual(DocumentOpenOutcome.Opened, reservation.Completion.Task.Result.Outcome);
	}

	[TestMethod]
	public void CompleteOpenReservation_WithAStaleReservation_KeepsTheNewerOne()
	{
		var fixture = new TestHost();
		string documentId = PathOf("a.lua");

		OpenReservation stale = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(documentId)));

		fixture.Locked(tracker => tracker.CompleteOpenReservation(TestDocumentUris.Of(documentId), stale, Opened()));

		OpenReservation current = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(documentId)));

		fixture.Locked(tracker => tracker.CompleteOpenReservation(TestDocumentUris.Of(documentId), stale, Opened()));

		Assert.IsTrue(
			fixture.Locked(tracker =>
				tracker.TryGetOpenReservation(TestDocumentUris.Of(documentId), out OpenReservation? found) && ReferenceEquals(found, current)
			)
		);

		Assert.IsFalse(current.Completion.Task.IsCompleted);
	}

	[TestMethod]
	public void ReserveDestination_RegistersThePathUntilItIsCompleted()
	{
		var fixture = new TestHost();
		string destinationId = PathOf("b.lua");

		DestinationReservation reservation = fixture.Locked(tracker => tracker.ReserveDestination(TestDocumentUris.Of(destinationId)));

		Assert.IsTrue(
			fixture.Locked(tracker =>
				tracker.TryGetDestinationReservation(TestDocumentUris.Of(destinationId), out DestinationReservation? found)
				&& ReferenceEquals(found, reservation)
			)
		);

		Assert.IsTrue(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(destinationId))));

		fixture.Locked(tracker => tracker.CompleteDestinationReservation(reservation));

		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(destinationId))));
		Assert.IsTrue(reservation.Completion.Task.IsCompletedSuccessfully);
	}

	[TestMethod]
	public void CompleteDestinationReservation_WithAStaleReservation_KeepsTheNewerOne()
	{
		var fixture = new TestHost();
		string destinationId = PathOf("b.lua");

		DestinationReservation stale = fixture.Locked(tracker => tracker.ReserveDestination(TestDocumentUris.Of(destinationId)));

		fixture.Locked(tracker => tracker.CompleteDestinationReservation(stale));

		DestinationReservation current = fixture.Locked(tracker => tracker.ReserveDestination(TestDocumentUris.Of(destinationId)));

		fixture.Locked(tracker => tracker.CompleteDestinationReservation(stale));

		Assert.IsTrue(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(destinationId))));
		Assert.IsFalse(current.Completion.Task.IsCompleted);
	}

	[TestMethod]
	public void IsDestinationUnavailable_ReadsTheReservationsAndTheDirectoryOperationsTogether()
	{
		var fixture = new TestHost();

		string freeId = PathOf("free", "a.lua");
		string openId = PathOf("open.lua");
		string insideDirectoryId = PathOf("moving", "inner", "b.lua");

		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(freeId))));

		fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(openId)));
		fixture.Locked(tracker => tracker.BeginDirectoryOperation(CreateDirectoryOperation("moving"), []));

		Assert.IsTrue(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(openId))));
		Assert.IsTrue(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(insideDirectoryId))));
		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(freeId))));
	}

	[TestMethod]
	public void FindDirectoryOperationUnder_CoversTheDirectoryAndItsDescendantsOnly()
	{
		var fixture = new TestHost();
		DirectoryOperationReservation operation = CreateDirectoryOperation("dir");

		fixture.Locked(tracker => tracker.BeginDirectoryOperation(operation, []));

		Assert.AreSame(operation, fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("dir"))));
		Assert.AreSame(operation, fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("dir", "nested", "a.lua"))));
		Assert.IsNull(fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("dir2", "a.lua"))));
		Assert.IsNull(fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("other", "dir", "a.lua"))));
	}

	[TestMethod]
	public void BeginDirectoryOperation_CollectsTheReservationsInsideTheSubtreeInOneStep()
	{
		var fixture = new TestHost();

		OpenReservation openInside = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("dir", "a.lua"))));

		DestinationReservation destinationInside = fixture.Locked(tracker =>
			tracker.ReserveDestination(TestDocumentUris.Of(PathOf("dir", "deep", "b.lua")))
		);

		OpenReservation openOutside = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("dir2", "c.lua"))));

		DestinationReservation destinationOutside = fixture.Locked(tracker =>
			tracker.ReserveDestination(TestDocumentUris.Of(PathOf("elsewhere", "d.lua")))
		);

		var pending = new List<Task>();

		fixture.Locked(tracker => tracker.BeginDirectoryOperation(CreateDirectoryOperation("dir"), pending));

		Assert.HasCount(2, pending);
		Assert.Contains(openInside.Completion.Task, pending);
		Assert.Contains(destinationInside.Completion.Task, pending);
		Assert.DoesNotContain(openOutside.Completion.Task, pending);
		Assert.DoesNotContain(destinationOutside.Completion.Task, pending);
	}

	[TestMethod]
	public void CompleteDirectoryOperation_RemovesTheOperationAndReleasesItsWaiters()
	{
		var fixture = new TestHost();

		DirectoryOperationReservation operation = CreateDirectoryOperation("dir");

		fixture.Locked(tracker => tracker.BeginDirectoryOperation(operation, []));
		fixture.Locked(tracker => tracker.CompleteDirectoryOperation(operation));

		Assert.IsNull(fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("dir", "a.lua"))));
		Assert.IsTrue(operation.Completion.Task.IsCompletedSuccessfully);
	}

	[TestMethod]
	public void GetOpenReservationTasks_SnapshotsTheOpensInFlight()
	{
		var fixture = new TestHost();

		OpenReservation first = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("a.lua"))));
		OpenReservation second = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("b.lua"))));

		fixture.Locked(tracker => tracker.ReserveDestination(TestDocumentUris.Of(PathOf("c.lua"))));

		Task[] tasks = fixture.Locked(tracker => tracker.GetOpenReservationTasks());

		Assert.HasCount(2, tasks);
		Assert.Contains(first.Completion.Task, tasks);
		Assert.Contains(second.Completion.Task, tasks);
	}

	[TestMethod]
	public void ClearAfterDisposal_DisposesEveryDiskGateAndEmptiesTheTables()
	{
		var fixture = new TestHost();

		string documentId = PathOf("a.lua");
		LogicalDocument document = CreateDocument(documentId);

		fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), document));
		fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("b.lua"))));
		fixture.Locked(tracker => tracker.ReserveDestination(TestDocumentUris.Of(PathOf("c.lua"))));

		fixture.Locked(tracker => tracker.ClearAfterDisposal());

		Assert.ThrowsExactly<ObjectDisposedException>(() => document.DiskOperationGate.Wait(0));
		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDocument(TestDocumentUris.Of(documentId), out _)));
		Assert.IsEmpty(fixture.Locked(tracker => tracker.GetOpenReservationTasks()));
		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(PathOf("c.lua")))));
	}

	[TestMethod]
	public void ClearAfterDisposal_LeavesTheGateOfADocumentThatLeftTrackingUndisposed()
	{
		var fixture = new TestHost();

		string documentId = PathOf("a.lua");
		LogicalDocument removed = CreateDocument(documentId);

		fixture.Locked(tracker => tracker.AddDocument(TestDocumentUris.Of(documentId), removed));
		fixture.Locked(tracker => tracker.RemoveDocument(TestDocumentUris.Of(documentId)));
		fixture.Locked(tracker => tracker.ClearAfterDisposal());

		Assert.IsTrue(removed.DiskOperationGate.Wait(0));
	}

	[TestMethod]
	public void ReserveDelete_MarksOnlyThatDocumentAsDeleteActiveAndExposesTheReservation()
	{
		var fixture = new TestHost();

		LogicalDocument document = CreateDocument(PathOf("a.lua"));
		LogicalDocument other = CreateDocument(PathOf("b.lua"));

		DeleteReservation reservation = fixture.Locked(tracker => tracker.ReserveDelete(document));

		Assert.IsTrue(fixture.Locked(tracker => tracker.IsDeleteActive(document)));
		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDeleteActive(other)));

		Assert.IsTrue(
			fixture.Locked(tracker => tracker.TryGetDeleteReservation(document, out DeleteReservation? found) && ReferenceEquals(found, reservation))
		);

		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDeleteReservation(other, out _)));
		Assert.IsFalse(reservation.Completion.Task.IsCompleted);
	}

	[TestMethod]
	public void ReserveDelete_ForADocumentThatAlreadyHasOne_Throws()
	{
		var fixture = new TestHost();
		LogicalDocument document = CreateDocument(PathOf("a.lua"));

		fixture.Locked(tracker => tracker.ReserveDelete(document));

		Assert.ThrowsExactly<ArgumentException>(() => fixture.Locked(tracker => tracker.ReserveDelete(document)));
	}

	[TestMethod]
	public void CompleteDelete_RemovesTheReservationAndCompletesTheWaiter()
	{
		var fixture = new TestHost();

		LogicalDocument document = CreateDocument(PathOf("a.lua"));
		DeleteReservation reservation = fixture.Locked(tracker => tracker.ReserveDelete(document));

		fixture.Locked(tracker => tracker.CompleteDelete(document));

		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDeleteActive(document)));
		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDeleteReservation(document, out _)));
		Assert.IsTrue(reservation.Completion.Task.IsCompletedSuccessfully);
	}

	[TestMethod]
	public void CompleteDelete_CalledTwice_LeavesNoReservationAndAllowsTheNextOne()
	{
		var fixture = new TestHost();

		LogicalDocument document = CreateDocument(PathOf("a.lua"));

		fixture.Locked(tracker => tracker.ReserveDelete(document));
		fixture.Locked(tracker => tracker.CompleteDelete(document));
		fixture.Locked(tracker => tracker.CompleteDelete(document));

		DeleteReservation next = fixture.Locked(tracker => tracker.ReserveDelete(document));

		Assert.IsFalse(next.Completion.Task.IsCompleted);
		Assert.IsTrue(fixture.Locked(tracker => tracker.IsDeleteActive(document)));
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task CompletingAReservation_ResumesItsWaitersOutsideTheLock()
	{
		var fixture = new TestHost();

		LogicalDocument document = CreateDocument(PathOf("a.lua"));

		var directory = new DirectoryOperationReservation(PathOf("dir"));

		OpenReservation open = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("open.lua"))));
		DestinationReservation destination = fixture.Locked(tracker => tracker.ReserveDestination(TestDocumentUris.Of(PathOf("destination.lua"))));
		DeleteReservation delete = fixture.Locked(tracker => tracker.ReserveDelete(document));

		fixture.Locked(tracker => tracker.BeginDirectoryOperation(directory, []));

		Task<bool>[] resumedUnderLock =
		[
			TestContinuations.RunsUnderLock(open.Completion.Task, fixture.SyncRoot),
			TestContinuations.RunsUnderLock(destination.Completion.Task, fixture.SyncRoot),
			TestContinuations.RunsUnderLock(delete.Completion.Task, fixture.SyncRoot),
			TestContinuations.RunsUnderLock(directory.Completion.Task, fixture.SyncRoot),
		];

		fixture.Locked(tracker =>
		{
			tracker.CompleteOpenReservation(TestDocumentUris.Of(PathOf("open.lua")), open, Opened());
			tracker.CompleteDestinationReservation(destination);
			tracker.CompleteDelete(document);
			tracker.CompleteDirectoryOperation(directory);
		});

		bool[] results = await Task.WhenAll(resumedUnderLock).WaitAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.DoesNotContain(true, results);
	}

	[TestMethod]
	public void CompleteDelete_ForADocumentWithoutAReservation_DoesNothing()
	{
		var fixture = new TestHost();
		LogicalDocument document = CreateDocument(PathOf("a.lua"));

		fixture.Locked(tracker => tracker.CompleteDelete(document));

		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDeleteActive(document)));
	}

	[TestMethod]
	public void ClearAfterDisposal_DropsTheDeleteReservations()
	{
		var fixture = new TestHost();

		LogicalDocument document = CreateDocument(PathOf("a.lua"));

		fixture.Locked(tracker => tracker.ReserveDelete(document));
		fixture.Locked(tracker => tracker.ClearAfterDisposal());

		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDeleteActive(document)));
	}

	private static DirectoryOperationReservation CreateDirectoryOperation(string directoryName) => new(PathOf(directoryName));

	// A case-insensitive default over a tree that holds a case-sensitive volume.
	private static DocumentIdentityPolicy SensitiveVolumeBelowInsensitiveDefault()
	{
		return new()
		{
			FileDefault = LocalPathComparisonPolicy.CaseInsensitive,
			Volumes = new Dictionary<string, LocalPathComparisonPolicy> { [PathOf("Tree", "cs")] = LocalPathComparisonPolicy.CaseSensitive },
		};
	}

	// A case-sensitive default over a folder that holds a case-insensitive volume.
	private static DocumentIdentityPolicy InsensitiveVolumeBelowSensitiveDefault()
	{
		return new()
		{
			FileDefault = LocalPathComparisonPolicy.CaseSensitive,
			Volumes = new Dictionary<string, LocalPathComparisonPolicy> { [PathOf("ci")] = LocalPathComparisonPolicy.CaseInsensitive },
		};
	}
}
