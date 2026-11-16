using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the directory runner directly: the reservation order, the validation, the gates and the release
/// on every exit.
/// </summary>
[TestClass]
public sealed class DirectoryOperationRunnerTests
{
	private static readonly string s_root = Path.Combine(Path.GetTempPath(), "directory-driver-tests");

	private sealed class TestHost : StoreTestHost
	{
		internal TestHost(LocalPathComparisonPolicy? pathComparison = null)
			: this(new DocumentIdentityPolicy { FileDefault = pathComparison ?? LocalPathComparisonPolicy.CaseSensitive }) { }

		internal TestHost(DocumentIdentityPolicy identity)
			: base(identity)
		{
			Lifetime = new StoreLifetime();
			Hooks = new DocumentStoreTestHooks();

			// The folders above a tracked document exist on disk unless a test scripts otherwise.
			FileSystem.OnCaptureStamp = (path, _) => Task.FromResult(IsFolderOfADocument(path) ? FileStamp.Directory : FileStamp.Missing);

			Runner = new DirectoryOperationRunner(
				SyncRoot,
				Tracker,
				OperationGate,
				testHooks: Hooks,
				Options,
				FileSystem,
				io: new StampedFileWorker(FileSystem, Lifetime),
				Lifetime
			);
		}

		private readonly HashSet<string> _documentPaths = new(StringComparer.Ordinal);

		internal ScriptedDocumentFileSystem FileSystem { get; } = new();

		internal StoreLifetime Lifetime { get; }

		internal DocumentStoreTestHooks Hooks { get; }

		internal DirectoryOperationRunner Runner { get; }

		internal LogicalDocument Add(string firstSegment, params string[] segments) => Track(PathOf([firstSegment, .. segments]), stamp: null);

		internal LogicalDocument AddStamped(FileStamp stamp, string firstSegment, params string[] segments) =>
			Track(PathOf([firstSegment, .. segments]), stamp);

		private bool IsFolderOfADocument(string path) =>
			_documentPaths.Any(documentPath => documentPath.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.Ordinal));

		private LogicalDocument Track(string path, FileStamp? stamp)
		{
			_documentPaths.Add(path);
			return AddDocument(path, stamp);
		}

		// Asserts that an exit released everything the operation published: its gates, its delete reservations, its directory reservation
		// and its registration with the stop gate.
		internal void AssertReleased(string directory, params LogicalDocument[] documents)
		{
			foreach (LogicalDocument document in documents)
			{
				Assert.AreEqual(1, document.DiskOperationGate.CurrentCount, document.DocumentUri.LocalPath!);
				Assert.IsFalse(Locked(tracker => tracker.IsDeleteActive(document)), document.DocumentUri.ToString());
			}

			Assert.IsNull(Locked(tracker => tracker.FindDirectoryOperationUnder(directory)));
			Assert.IsEmpty(Stop());
		}
	}

	public required TestContext TestContext { get; set; }

	private static string PathOf(params string[] segments) => Path.Combine([s_root, .. segments]);

	// A case-insensitive default over a tree that holds a case-sensitive volume.
	private static DocumentIdentityPolicy SensitiveVolumeBelowInsensitiveDefault()
	{
		return new()
		{
			FileDefault = LocalPathComparisonPolicy.CaseInsensitive,
			Volumes = new Dictionary<string, LocalPathComparisonPolicy> { [PathOf("tree", "cs")] = LocalPathComparisonPolicy.CaseSensitive },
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

	private static FileStamp StampOf(string hash) => new(Exists: true, Length: 1, LastWriteTimeUtc: DateTime.UnixEpoch, ContentHash: hash);

	private Task<DocumentDirectoryRenameResult> RenameAsync(TestHost fixture, string source, string destination) =>
		fixture.Runner.RenameAsync(new DocumentDirectoryRenameRequest(PathOf(source), PathOf(destination)), TestContext.CancellationToken);

	private Task<DocumentDirectoryDeleteResult> DeleteAsync(TestHost fixture, string directory) =>
		fixture.Runner.DeleteAsync(new DocumentDirectoryDeleteRequest(PathOf(directory)), TestContext.CancellationToken);

	[TestMethod]
	public async Task RenameAsync_MovesTheTreeAndRebasesEveryDescendant()
	{
		var fixture = new TestHost();

		LogicalDocument first = fixture.Add("src", "a.txt");
		LogicalDocument nested = fixture.Add("src", "sub", "b.txt");
		LogicalDocument sibling = fixture.Add("srcother", "c.txt");

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);

		Assert.AreSequenceEqual(
			[PathOf("dest", "a.txt"), PathOf("dest", "sub", "b.txt")],
			result.Snapshots.Select(snapshot => snapshot.DocumentUri.LocalPath)
		);

		Assert.AreEqual(PathOf("dest", "a.txt"), first.DocumentUri.LocalPath);
		Assert.AreEqual(PathOf("dest", "sub", "b.txt"), nested.DocumentUri.LocalPath);
		Assert.AreEqual(PathOf("srcother", "c.txt"), sibling.DocumentUri.LocalPath);
		Assert.AreEqual(1, first.Version);
		Assert.AreEqual(0, sibling.Version);

		Assert.IsTrue(
			fixture.Locked(tracker =>
				tracker.TryGetDocument(TestDocumentUris.Of(PathOf("dest", "a.txt")), out LogicalDocument? tracked) && ReferenceEquals(tracked, first)
			)
		);

		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDocument(TestDocumentUris.Of(PathOf("src", "a.txt")), out _)));

		fixture.AssertReleased(PathOf("src"), first, nested, sibling);
	}

	[TestMethod]
	public async Task RenameAsync_ScansTheDescendantsBeforeTheMoveAndCapturesTheMovedStampsAfterIt()
	{
		var fixture = new TestHost();

		fixture.Add("src", "a.txt");
		fixture.Add("src", "sub", "b.txt");

		await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		string[] expected =
		[
			$"Capture:{PathOf("src", "a.txt")}",
			$"Capture:{PathOf("src", "sub", "b.txt")}",
			$"Capture:{PathOf("src")}",
			$"MoveDirectory:{PathOf("src")}",
			$"Capture:{PathOf("dest", "a.txt")}",
			$"Capture:{PathOf("dest", "sub", "b.txt")}",
		];

		Assert.AreSequenceEqual(expected, fixture.FileSystem.Calls);
	}

	[TestMethod]
	public async Task RenameAsync_HandsTheNormalizedDirectoryIdsToTheFileSystemAndKeepsTheCallersSpellingForTheDisplayName()
	{
		var fixture = new TestHost();

		LogicalDocument document = fixture.Add("src", "a.txt");

		string movedSource = null!;
		string movedDestination = null!;

		fixture.FileSystem.OnMoveDirectory = (source, destination, _) =>
		{
			movedSource = source;
			movedDestination = destination;

			return Task.FromResult(new FileMoveResult(FileMoveOutcome.Moved));
		};

		string spelledDestination = Path.Combine(PathOf("dest"), ".");

		await fixture
			.Runner.RenameAsync(
				new DocumentDirectoryRenameRequest(PathOf("src") + Path.DirectorySeparatorChar, spelledDestination),
				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.AreEqual(PathOf("src"), movedSource);
		Assert.AreEqual(PathOf("dest"), movedDestination);
		Assert.AreEqual(Path.Combine(spelledDestination, "a.txt"), document.DisplayName);
	}

	[TestMethod]
	public async Task RenameAsync_HandsTheIdentityPolicyOfTheStoreToTheFileSystem()
	{
		var identity = new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseInsensitive };
		var fixture = new TestHost(identity);

		fixture.Add("src", "a.txt");

		await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreSame(identity, Assert.ContainsSingle(fixture.FileSystem.MoveDirectoryIdentities));
	}

	[TestMethod]
	public async Task RenameAsync_ToTheSameNormalizedDirectory_ReportsNoChangeWithTheCurrentSnapshotsAndTouchesNothing()
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.Add("src", "a.txt");

		DocumentDirectoryRenameResult result = await fixture
			.Runner.RenameAsync(
				new DocumentDirectoryRenameRequest(PathOf("src"), PathOf("src") + Path.DirectorySeparatorChar),
				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.NoChange, result.Outcome);
		Assert.AreEqual(document.DocumentUri, result.Snapshots.Single().DocumentUri);
		Assert.IsEmpty(fixture.FileSystem.Calls);

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task RenameAsync_WithAnUnnormalizablePath_ReportsInvalidPath()
	{
		var fixture = new TestHost();

		DocumentDirectoryRenameResult result = await fixture
			.Runner.RenameAsync(new DocumentDirectoryRenameRequest("relative", PathOf("dest")), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.InvalidPath, result.Outcome);
		Assert.IsEmpty(result.Snapshots);
		Assert.IsEmpty(fixture.FileSystem.Calls);
	}

	[TestMethod]
	public async Task RenameAsync_WithAPreCanceledToken_ReportsCanceledWithTheCurrentSnapshotsBeforePublishingAReservation()
	{
		var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		bool reservationPublished = false;

		LogicalDocument document = fixture.Add("src", "a.txt");

		fixture.Hooks.DirectoryOperationBeforeLifetimeLink = () => reservationPublished = true;

		await cancellation.CancelAsync().ConfigureAwait(false);

		DocumentDirectoryRenameResult result = await fixture
			.Runner.RenameAsync(new DocumentDirectoryRenameRequest(PathOf("src"), PathOf("dest")), cancellation.Token)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Canceled, result.Outcome);
		Assert.AreEqual(document.DocumentUri, result.Snapshots.Single().DocumentUri);
		Assert.IsFalse(reservationPublished);
		Assert.IsEmpty(fixture.FileSystem.Calls);

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task RenameAsync_WithAPreCanceledTokenAfterTheStoreBeganStopping_Throws()
	{
		var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		fixture.Add("src", "a.txt");
		fixture.Stop();

		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert
			.ThrowsExactlyAsync<ObjectDisposedException>(() =>
				fixture.Runner.RenameAsync(new DocumentDirectoryRenameRequest(PathOf("src"), PathOf("dest")), cancellation.Token)
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RenameAsync_WhenADocumentOutsideTheMovingSetIsTrackedUnderTheDestination_ReportsDestinationInUse()
	{
		var fixture = new TestHost();

		LogicalDocument moving = fixture.Add("src", "a.txt");
		LogicalDocument occupant = fixture.Add("dest", "other.txt");

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.DestinationInUse, result.Outcome);
		Assert.AreEqual(moving.DocumentUri, result.Snapshots.Single().DocumentUri);
		Assert.IsEmpty(fixture.FileSystem.Calls);

		fixture.AssertReleased(PathOf("src"), moving, occupant);
	}

	[TestMethod]
	public async Task RenameAsync_WhenAnotherDirectoryOperationCoversTheDestination_ReportsDestinationBusy()
	{
		var fixture = new TestHost();
		LogicalDocument moving = fixture.Add("src", "a.txt");
		var other = new DirectoryOperationReservation(PathOf("dest"));

		fixture.Locked(tracker => tracker.BeginDirectoryOperation(other, []));

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.DestinationBusy, result.Outcome);
		Assert.IsEmpty(fixture.FileSystem.Calls);
		Assert.AreEqual(1, moving.DiskOperationGate.CurrentCount);
		Assert.AreSame(other, fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("dest"))));
	}

	[TestMethod]
	public async Task RenameAsync_OfADirectoryWithoutTrackedDocuments_WhenAnotherDirectoryOperationCoversTheDestination_ReportsDestinationBusy()
	{
		var fixture = new TestHost();
		var other = new DirectoryOperationReservation(PathOf("dest"));

		fixture.Locked(tracker => tracker.BeginDirectoryOperation(other, []));

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.DestinationBusy, result.Outcome);
		Assert.IsEmpty(fixture.FileSystem.Calls);
	}

	[TestMethod]
	public async Task RenameAsync_WhenARebasedPathIsReserved_ReportsDestinationBusy()
	{
		var fixture = new TestHost();
		LogicalDocument moving = fixture.Add("src", "a.txt");

		fixture.Locked(tracker => tracker.ReserveDestination(TestDocumentUris.Of(PathOf("dest", "a.txt"))));

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.DestinationBusy, result.Outcome);
		Assert.IsEmpty(fixture.FileSystem.Calls);
		Assert.AreEqual(1, moving.DiskOperationGate.CurrentCount);
	}

	[TestMethod]
	public async Task RenameAsync_IntoItsOwnSubtree_IgnoresItsOwnReservation()
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.Add("src", "a.txt");

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", Path.Combine("src", "inner")).ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(PathOf("src", "inner", "a.txt"), document.DocumentUri.LocalPath);

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task RenameAsync_WhenADescendantGateIsHeld_ReportsOperationInProgressAndReleasesTheGatesItTook()
	{
		var fixture = new TestHost();

		LogicalDocument first = fixture.Add("src", "a.txt");
		LogicalDocument second = fixture.Add("src", "b.txt");

		Assert.IsTrue(second.DiskOperationGate.Wait(0));

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.OperationInProgress, result.Outcome);
		Assert.AreEqual(1, first.DiskOperationGate.CurrentCount);
		Assert.AreEqual(0, second.DiskOperationGate.CurrentCount);
		Assert.IsEmpty(fixture.FileSystem.Calls);
		Assert.IsNull(fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("src"))));
		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(PathOf("dest", "a.txt")))));
	}

	[TestMethod]
	public async Task RenameAsync_WhenADescendantChangedOnDisk_ReportsExternalFileConflictNamingTheDescendant()
	{
		var fixture = new TestHost();

		LogicalDocument first = fixture.AddStamped(StampOf("tracked"), "src", "a.txt");
		LogicalDocument second = fixture.AddStamped(StampOf("tracked"), "src", "b.txt");

		fixture.FileSystem.OnCaptureStamp = (path, _) =>
			Task.FromResult(path == second.DocumentUri.LocalPath ? StampOf("changed") : StampOf("tracked"));

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ExternalFileConflict, result.Failure?.Code);
		Assert.IsNotNull(result.Failure);
		Assert.Contains(second.DocumentUri.GetFilePath(), result.Failure.Message);
		Assert.DoesNotContain("MoveDirectory", string.Join(' ', fixture.FileSystem.Calls));

		fixture.AssertReleased(PathOf("src"), first, second);
	}

	[TestMethod]
	[DataRow(FileMoveOutcome.DestinationExists, DocumentDirectoryRenameOutcome.DestinationExists)]
	[DataRow(FileMoveOutcome.ExternalFileConflict, DocumentDirectoryRenameOutcome.ExternalFileConflict)]
	[DataRow(FileMoveOutcome.Canceled, DocumentDirectoryRenameOutcome.Canceled)]
	[DataRow(FileMoveOutcome.MoveStateUnknown, DocumentDirectoryRenameOutcome.MoveStateUnknown)]
	[DataRow(FileMoveOutcome.MoveFailed, DocumentDirectoryRenameOutcome.MoveFailed)]
	public async Task RenameAsync_WhenTheFileSystemDoesNotMove_MapsTheOutcomeKeepsTheDocumentsAndReleasesEverything(
		FileMoveOutcome moveOutcome,
		DocumentDirectoryRenameOutcome expected
	)
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.Add("src", "a.txt");
		var failure = new DocumentOperationFailure(DocumentOperationFailureCodes.MoveFailed, "The move failed.");

		fixture.FileSystem.OnMoveDirectory = (_, _, _) => Task.FromResult(new FileMoveResult(moveOutcome, Failure: failure));

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(expected, result.Outcome);
		Assert.AreSame(failure, result.Failure);
		Assert.AreEqual(PathOf("src", "a.txt"), document.DocumentUri.LocalPath);
		Assert.AreEqual(0, document.Version);

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task RenameAsync_WhenTheMovedStampCannotBeCaptured_KeepsTheTrackedStamp()
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.AddStamped(StampOf("tracked"), "src", "a.txt");

		fixture.FileSystem.OnCaptureStamp = (path, _) =>
			path == document.DocumentUri.LocalPath ? Task.FromResult(StampOf("tracked")) : throw new IOException("The destination is unreadable.");

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(StampOf("tracked"), document.OnDiskStamp);
	}

	[TestMethod]
	public async Task RenameAsync_RecapturesTheStampOfEveryMovedDescendant()
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.AddStamped(StampOf("tracked"), "src", "a.txt");

		fixture.FileSystem.OnCaptureStamp = (path, _) =>
			Task.FromResult(path.StartsWith(PathOf("dest"), StringComparison.Ordinal) ? StampOf("moved") : StampOf("tracked"));

		await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(StampOf("moved"), document.OnDiskStamp);
	}

	[TestMethod]
	public async Task RenameAsync_WhenTheFileSystemThrows_ReportsMoveFailedAndAccessDeniedForAPermissionFailure()
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.Add("src", "a.txt");
		var exception = new IOException("The disk failed.");

		fixture.FileSystem.OnMoveDirectory = (_, _, _) => throw exception;

		DocumentDirectoryRenameResult failed = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.MoveFailed, failed.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.MoveFailed, failed.Failure?.Code);
		Assert.AreSame(exception, failed.Failure?.Exception);

		fixture.FileSystem.OnMoveDirectory = (_, _, _) => throw new UnauthorizedAccessException("Denied.");

		DocumentDirectoryRenameResult denied = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, denied.Failure?.Code);
		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task RenameAsync_WhenTheLifetimeEndsBeforeTheOperationLinksToIt_ReportsCanceledWithoutSnapshots()
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.Add("src", "a.txt");

		fixture.Hooks.DirectoryOperationBeforeLifetimeLink = fixture.Lifetime.Dispose;

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(result.Snapshots);
		Assert.IsEmpty(fixture.FileSystem.Calls);

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task RenameAsync_WhenThePostGateSetupThrows_ReleasesTheGatesAndReportsMoveFailed()
	{
		var fixture = new TestHost();

		LogicalDocument first = fixture.Add("src", "a.txt");
		LogicalDocument second = fixture.Add("src", "b.txt");

		fixture.Hooks.DirectoryOperationPostGateSetup = () => throw new InvalidOperationException("The setup failed.");

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.MoveFailed, result.Outcome);
		Assert.AreEqual("The setup failed.", result.Failure?.Message);
		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(PathOf("dest", "a.txt")))));

		fixture.AssertReleased(PathOf("src"), first, second);
	}

	[TestMethod]
	public async Task RenameAsync_AfterTheStoreBeganStopping_Throws()
	{
		var fixture = new TestHost();

		fixture.Add("src", "a.txt");
		fixture.Stop();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => RenameAsync(fixture, "src", "dest")).ConfigureAwait(false);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameAsync_WaitsForAnInFlightOpenInTheSubtreeBeforeMoving()
	{
		var fixture = new TestHost();

		LogicalDocument document = fixture.Add("src", "a.txt");
		OpenReservation open = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("src", "new.txt"))));

		Task<DocumentDirectoryRenameResult> rename = RenameAsync(fixture, "src", "dest");

		Task finishedFirst = await Task.WhenAny(rename, Task.Delay(250, TestContext.CancellationToken)).ConfigureAwait(false);

		Assert.AreNotSame(rename, finishedFirst);
		Assert.DoesNotContain("MoveDirectory", string.Join(' ', fixture.FileSystem.Calls));

		fixture.Locked(tracker =>
			tracker.CompleteOpenReservation(
				TestDocumentUris.Of(PathOf("src", "new.txt")),
				open,
				new DocumentOpenResult(DocumentOpenOutcome.Canceled, null)
			)
		);

		DocumentDirectoryRenameResult result = await rename.WaitAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task RenameAsync_PublishesItsDirectoryReservationBeforeAnythingElseRuns()
	{
		var fixture = new TestHost();
		DirectoryOperationReservation? observed = null;

		fixture.Add("src", "a.txt");

		fixture.Hooks.DirectoryOperationBeforeLifetimeLink = () =>
			observed = fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("src", "a.txt")));

		await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.IsNotNull(observed);
		Assert.AreEqual(PathOf("src"), observed.DirectoryId);
	}

	[TestMethod]
	public async Task RenameAsync_WhileTheFileSystemMoves_KeepsTheDirectoryAndDestinationReservations()
	{
		var fixture = new TestHost();

		bool sourceReserved = false;
		bool destinationReserved = false;

		fixture.Add("src", "a.txt");

		fixture.FileSystem.OnMoveDirectory = (_, _, _) =>
		{
			sourceReserved = fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("src", "a.txt")) is not null);
			destinationReserved = fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(PathOf("dest", "a.txt"))));

			return Task.FromResult(new FileMoveResult(FileMoveOutcome.Moved));
		};

		await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.IsTrue(sourceReserved);
		Assert.IsTrue(destinationReserved);
		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(PathOf("dest", "a.txt")))));
	}

	[TestMethod]
	public async Task RenameAsync_ThatChangesOnlyTheCaseUnderACaseInsensitiveComparison_IsHandedToTheFileSystem()
	{
		var fixture = new TestHost(LocalPathComparisonPolicy.CaseInsensitive);

		LogicalDocument document = fixture.Add("src", "a.txt");

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "src", "SRC").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(PathOf("SRC", "a.txt"), document.DocumentUri.LocalPath);
		Assert.Contains($"MoveDirectory:{PathOf("src")}", fixture.FileSystem.Calls);

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task RenameAsync_OfADirectoryAboveANestedCaseSensitiveVolume_RebasesTheDocumentsOfBothVolumes()
	{
		var fixture = new TestHost(SensitiveVolumeBelowInsensitiveDefault());

		LogicalDocument outside = fixture.Add("tree", "a.txt");
		LogicalDocument inside = fixture.Add("tree", "cs", "B.txt");
		LogicalDocument sibling = fixture.Add("treeother", "c.txt");

		// The request spells the folder in another case, which the default rule reads as the same folder, and the volume keeps the case of the document.
		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "TREE", "moved").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(PathOf("moved", "a.txt"), outside.DocumentUri.LocalPath);
		Assert.AreEqual(PathOf("moved", "cs", "B.txt"), inside.DocumentUri.LocalPath);
		Assert.AreEqual(PathOf("treeother", "c.txt"), sibling.DocumentUri.LocalPath);

		fixture.AssertReleased(PathOf("TREE"), outside, inside, sibling);
	}

	[TestMethod]
	public async Task RenameAsync_OfADirectoryInsideACaseSensitiveVolume_LeavesTheCaseVariantSiblingWhereItIs()
	{
		var fixture = new TestHost(SensitiveVolumeBelowInsensitiveDefault());

		LogicalDocument moving = fixture.Add("tree", "cs", "Src", "a.txt");
		LogicalDocument variant = fixture.Add("tree", "cs", "SRC", "b.txt");

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, Path.Combine("tree", "cs", "Src"), Path.Combine("tree", "cs", "dest"))
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(PathOf("tree", "cs", "dest", "a.txt"), moving.DocumentUri.LocalPath);
		Assert.AreEqual(PathOf("tree", "cs", "SRC", "b.txt"), variant.DocumentUri.LocalPath);
		Assert.AreEqual(moving.DocumentUri, Assert.ContainsSingle(result.Snapshots).DocumentUri);

		fixture.AssertReleased(PathOf("tree", "cs", "Src"), moving, variant);
	}

	[TestMethod]
	public async Task RenameAsync_OfADirectoryInsideACaseInsensitiveVolume_MovesEverySpellingOfTheFolder()
	{
		var fixture = new TestHost(InsensitiveVolumeBelowSensitiveDefault());

		LogicalDocument first = fixture.Add("ci", "Src", "a.txt");
		LogicalDocument second = fixture.Add("ci", "SRC", "b.txt");
		LogicalDocument outside = fixture.Add("plain", "Src", "c.txt");
		LogicalDocument outsideVariant = fixture.Add("plain", "SRC", "d.txt");

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, Path.Combine("ci", "src"), Path.Combine("ci", "dest"))
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(PathOf("ci", "dest", "a.txt"), first.DocumentUri.LocalPath);
		Assert.AreEqual(PathOf("ci", "dest", "b.txt"), second.DocumentUri.LocalPath);
		Assert.AreEqual(PathOf("plain", "Src", "c.txt"), outside.DocumentUri.LocalPath);
		Assert.AreEqual(PathOf("plain", "SRC", "d.txt"), outsideVariant.DocumentUri.LocalPath);

		fixture.AssertReleased(PathOf("ci", "src"), first, second, outside, outsideVariant);
	}

	[TestMethod]
	public async Task RenameAsync_WhenTwoDocumentsWouldTakeOneIdentityInTheVolumeOfTheDestination_ReportsDestinationInUse()
	{
		var fixture = new TestHost(InsensitiveVolumeBelowSensitiveDefault());

		// The default rule tells the two spellings apart, and the case-insensitive volume that receives them does not.
		LogicalDocument lower = fixture.Add("plain", "Src", "a.txt");
		LogicalDocument upper = fixture.Add("plain", "Src", "A.txt");

		DocumentDirectoryRenameResult result = await RenameAsync(fixture, "plain", Path.Combine("ci", "moved")).ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.DestinationInUse, result.Outcome);
		Assert.HasCount(2, result.Snapshots);
		Assert.IsEmpty(fixture.FileSystem.Calls);
		Assert.AreEqual(PathOf("plain", "Src", "a.txt"), lower.DocumentUri.LocalPath);
		Assert.AreEqual(PathOf("plain", "Src", "A.txt"), upper.DocumentUri.LocalPath);

		fixture.AssertReleased(PathOf("plain"), lower, upper);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameAsync_WhenTheCallerCancelsWhileWaitingForAnOpen_ReportsCanceledWithTheTrackedDescendants()
	{
		var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		LogicalDocument document = fixture.Add("src", "a.txt");

		fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("src", "new.txt"))));

		Task<DocumentDirectoryRenameResult> rename = fixture.Runner.RenameAsync(
			new DocumentDirectoryRenameRequest(PathOf("src"), PathOf("dest")),
			cancellation.Token
		);

		await cancellation.CancelAsync().ConfigureAwait(false);

		DocumentDirectoryRenameResult result = await rename.WaitAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Canceled, result.Outcome);
		Assert.AreEqual(document.DocumentUri, result.Snapshots.Single().DocumentUri);
		Assert.IsEmpty(fixture.FileSystem.Calls);
		Assert.IsNull(fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("src"))));
	}

	[TestMethod]
	public async Task RenameAsync_WhenTheCallerCancelsBeforeTheOperationLinksToIt_ReportsCanceledWithoutMoving()
	{
		var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		LogicalDocument document = fixture.Add("src", "a.txt");

		fixture.Hooks.DirectoryOperationBeforeLifetimeLink = cancellation.Cancel;

		DocumentDirectoryRenameResult result = await fixture
			.Runner.RenameAsync(new DocumentDirectoryRenameRequest(PathOf("src"), PathOf("dest")), cancellation.Token)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Canceled, result.Outcome);
		Assert.AreEqual(document.DocumentUri, result.Snapshots.Single().DocumentUri);
		Assert.IsEmpty(fixture.FileSystem.Calls);

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task RenameAsync_ToTheSameDirectoryAfterTheStoreBeganStopping_Throws()
	{
		var fixture = new TestHost();

		fixture.Add("src", "a.txt");
		fixture.Stop();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => RenameAsync(fixture, "src", "src")).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RenameAsync_WhenTheCallerCancelsWhileTheFileSystemMoves_ReportsCanceledAndKeepsTheDocuments()
	{
		var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		LogicalDocument document = fixture.Add("src", "a.txt");

		fixture.FileSystem.OnMoveDirectory = (_, _, token) =>
		{
			cancellation.Cancel();
			token.ThrowIfCancellationRequested();

			return Task.FromResult(new FileMoveResult(FileMoveOutcome.Moved));
		};

		DocumentDirectoryRenameResult result = await fixture
			.Runner.RenameAsync(new DocumentDirectoryRenameRequest(PathOf("src"), PathOf("dest")), cancellation.Token)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Canceled, result.Outcome);
		Assert.AreEqual(document.DocumentUri, result.Snapshots.Single().DocumentUri);
		Assert.AreEqual(PathOf("src", "a.txt"), document.DocumentUri.LocalPath);

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task RenameAsync_WhenTheCallerCancelsAfterTheFileSystemMoved_StillRebasesTheDocuments()
	{
		var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		LogicalDocument document = fixture.AddStamped(StampOf("tracked"), "src", "a.txt");

		fixture.FileSystem.OnCaptureStamp = (_, token) =>
		{
			token.ThrowIfCancellationRequested();
			return Task.FromResult(StampOf("tracked"));
		};

		fixture.FileSystem.OnMoveDirectory = (_, _, _) =>
		{
			cancellation.Cancel();
			return Task.FromResult(new FileMoveResult(FileMoveOutcome.Moved));
		};

		DocumentDirectoryRenameResult result = await fixture
			.Runner.RenameAsync(new DocumentDirectoryRenameRequest(PathOf("src"), PathOf("dest")), cancellation.Token)
			.ConfigureAwait(false);

		// The tree already moved, so Canceled would leave the documents at paths that are gone.
		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(PathOf("dest", "a.txt"), document.DocumentUri.LocalPath);
		Assert.AreEqual(StampOf("tracked"), document.OnDiskStamp);

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task RenameAsync_WhenReleasingTheOperationThrows_StillCompletesTheDirectoryReservation()
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.Add("src", "a.txt");

		// A gate released twice makes the release of the operation's registration throw SemaphoreFullException, which no caller can cause.
		fixture.FileSystem.OnMoveDirectory = (_, _, _) =>
		{
			document.DiskOperationGate.Release();
			return Task.FromResult(new FileMoveResult(FileMoveOutcome.Moved));
		};

		await Assert.ThrowsExactlyAsync<SemaphoreFullException>(() => RenameAsync(fixture, "src", "dest")).ConfigureAwait(false);

		Assert.IsNull(fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("src"))));
		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(PathOf("dest", "a.txt")))));
		Assert.IsEmpty(fixture.Stop());
	}

	[TestMethod]
	public async Task RenameAsync_PublishesNoDestinationReservationUntilEveryGateIsHeld()
	{
		var fixture = new TestHost();

		bool gatesHeld = false;
		bool destinationReserved = true;

		LogicalDocument first = fixture.Add("src", "a.txt");
		LogicalDocument second = fixture.Add("src", "b.txt");

		fixture.Hooks.DirectoryOperationPostGateSetup = () =>
		{
			gatesHeld = first.DiskOperationGate.CurrentCount == 0 && second.DiskOperationGate.CurrentCount == 0;

			// The directory reservation covers the destination subtree from the start, so only the reservation of each rebased path shows the setup.
			destinationReserved = fixture.Locked(tracker =>
				tracker.TryGetDestinationReservation(TestDocumentUris.Of(PathOf("dest", "a.txt")), out _)
				|| tracker.TryGetDestinationReservation(TestDocumentUris.Of(PathOf("dest", "b.txt")), out _)
			);
		};

		await RenameAsync(fixture, "src", "dest").ConfigureAwait(false);

		Assert.IsTrue(gatesHeld);
		Assert.IsFalse(destinationReserved);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task RenameAsync_WhenTheStopBeginsWhileItWaitsForAnOpen_ReportsCanceledWithoutMoving()
	{
		var fixture = new TestHost();

		LogicalDocument document = fixture.Add("src", "a.txt");
		OpenReservation open = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("src", "new.txt"))));

		Task<DocumentDirectoryRenameResult> rename = RenameAsync(fixture, "src", "dest");

		fixture.Stop();

		fixture.Locked(tracker =>
			tracker.CompleteOpenReservation(
				TestDocumentUris.Of(PathOf("src", "new.txt")),
				open,
				new DocumentOpenResult(DocumentOpenOutcome.Canceled, null)
			)
		);

		DocumentDirectoryRenameResult result = await rename.WaitAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(result.Snapshots);
		Assert.IsEmpty(fixture.FileSystem.Calls);
		Assert.AreEqual(PathOf("src", "a.txt"), document.DocumentUri.LocalPath);
		Assert.IsNull(fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("src"))));
	}

	[TestMethod]
	public async Task DeleteAsync_RemovesEveryDescendantFromTracking()
	{
		var fixture = new TestHost();

		LogicalDocument first = fixture.Add("src", "a.txt");
		LogicalDocument nested = fixture.Add("src", "sub", "b.txt");
		LogicalDocument sibling = fixture.Add("srcother", "c.txt");

		DocumentDirectoryDeleteResult result = await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, result.Outcome);

		Assert.AreSequenceEqual(
			[first.DocumentUri.GetFilePath(), nested.DocumentUri.GetFilePath()],
			result.Snapshots.Select(snapshot => snapshot.DocumentUri.LocalPath)
		);

		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDocument(first.DocumentUri, out _)));
		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDocument(nested.DocumentUri, out _)));
		Assert.IsTrue(fixture.Locked(tracker => tracker.TryGetDocument(sibling.DocumentUri, out _)));

		string[] expectedCalls =
		[
			$"Capture:{first.DocumentUri.GetFilePath()}",
			$"Capture:{nested.DocumentUri.GetFilePath()}",
			$"DeleteDirectory:{PathOf("src")}",
		];

		Assert.AreSequenceEqual(expectedCalls, fixture.FileSystem.Calls);

		fixture.AssertReleased(PathOf("src"), first, nested, sibling);
	}

	[TestMethod]
	public async Task DeleteAsync_OfADirectoryAboveANestedCaseSensitiveVolume_RemovesTheDocumentsOfBothVolumes()
	{
		var fixture = new TestHost(SensitiveVolumeBelowInsensitiveDefault());

		LogicalDocument outside = fixture.Add("tree", "a.txt");
		LogicalDocument inside = fixture.Add("tree", "cs", "B.txt");
		LogicalDocument insideVariant = fixture.Add("tree", "cs", "b.txt");
		LogicalDocument sibling = fixture.Add("treeother", "c.txt");

		DocumentDirectoryDeleteResult result = await DeleteAsync(fixture, "TREE").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, result.Outcome);
		Assert.HasCount(3, result.Snapshots);
		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDocument(inside.DocumentUri, out _)));
		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDocument(insideVariant.DocumentUri, out _)));
		Assert.IsTrue(fixture.Locked(tracker => tracker.TryGetDocument(sibling.DocumentUri, out _)));

		fixture.AssertReleased(PathOf("TREE"), outside, inside, insideVariant, sibling);
	}

	[TestMethod]
	public async Task DeleteAsync_OfADirectoryInsideACaseSensitiveVolume_KeepsTheCaseVariantSibling()
	{
		var fixture = new TestHost(SensitiveVolumeBelowInsensitiveDefault());

		LogicalDocument deleted = fixture.Add("tree", "cs", "Src", "a.txt");
		LogicalDocument variant = fixture.Add("tree", "cs", "SRC", "b.txt");

		DocumentDirectoryDeleteResult result = await DeleteAsync(fixture, Path.Combine("tree", "cs", "Src")).ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, result.Outcome);
		Assert.AreEqual(deleted.DocumentUri, Assert.ContainsSingle(result.Snapshots).DocumentUri);
		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDocument(deleted.DocumentUri, out _)));
		Assert.IsTrue(fixture.Locked(tracker => tracker.TryGetDocument(variant.DocumentUri, out _)));

		fixture.AssertReleased(PathOf("tree", "cs", "Src"), deleted, variant);
	}

	[TestMethod]
	public async Task DeleteAsync_WithAnUnnormalizablePath_ReportsInvalidPath()
	{
		var fixture = new TestHost();

		DocumentDirectoryDeleteResult result = await fixture
			.Runner.DeleteAsync(new DocumentDirectoryDeleteRequest("relative"), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.InvalidPath, result.Outcome);
		Assert.IsEmpty(fixture.FileSystem.Calls);
	}

	[TestMethod]
	public async Task DeleteAsync_WithAPreCanceledToken_ReportsCanceledWithTheCurrentSnapshotsAndDeletesNothing()
	{
		var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		bool reservationPublished = false;

		LogicalDocument document = fixture.Add("src", "a.txt");

		fixture.Hooks.DirectoryOperationBeforeLifetimeLink = () => reservationPublished = true;

		await cancellation.CancelAsync().ConfigureAwait(false);

		DocumentDirectoryDeleteResult result = await fixture
			.Runner.DeleteAsync(new DocumentDirectoryDeleteRequest(PathOf("src")), cancellation.Token)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Canceled, result.Outcome);
		Assert.AreEqual(document.DocumentUri, result.Snapshots.Single().DocumentUri);
		Assert.IsFalse(reservationPublished);
		Assert.IsEmpty(fixture.FileSystem.Calls);
	}

	[TestMethod]
	public async Task DeleteAsync_WithAPreCanceledTokenAfterTheStoreBeganStopping_Throws()
	{
		var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		fixture.Add("src", "a.txt");
		fixture.Stop();

		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert
			.ThrowsExactlyAsync<ObjectDisposedException>(() =>
				fixture.Runner.DeleteAsync(new DocumentDirectoryDeleteRequest(PathOf("src")), cancellation.Token)
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenADescendantReservationCannotBePublished_CompletesOnlyTheReservationsItMade()
	{
		var fixture = new TestHost();

		LogicalDocument first = fixture.Add("src", "a.txt");
		LogicalDocument second = fixture.Add("src", "b.txt");

		// A reservation that no gate protects makes the second reservation throw, which no caller that holds the gate can cause.
		DeleteReservation foreign = fixture.Locked(tracker => tracker.ReserveDelete(second));

		DocumentDirectoryDeleteResult result = await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDeleteActive(first)));
		Assert.IsTrue(fixture.Locked(tracker => tracker.IsDeleteActive(second)));
		Assert.IsFalse(foreign.Completion.Task.IsCompleted);
		Assert.AreEqual(1, first.DiskOperationGate.CurrentCount);
		Assert.AreEqual(1, second.DiskOperationGate.CurrentCount);
	}

	[TestMethod]
	public async Task DeleteAsync_PublishesTheDeleteReservationsOnlyAfterEveryGateIsAcquired()
	{
		var fixture = new TestHost();

		LogicalDocument first = fixture.Add("src", "a.txt");
		LogicalDocument second = fixture.Add("src", "b.txt");

		Assert.IsTrue(second.DiskOperationGate.Wait(0));

		DocumentDirectoryDeleteResult result = await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.OperationInProgress, result.Outcome);
		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDeleteActive(first)));
		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDeleteActive(second)));
		Assert.AreEqual(1, first.DiskOperationGate.CurrentCount);
		Assert.DoesNotContain("DeleteDirectory", string.Join(' ', fixture.FileSystem.Calls));
	}

	[TestMethod]
	public async Task DeleteAsync_ThatLosesTheGateRace_LeavesTheDeleteReservationOfTheOperationHoldingTheGate()
	{
		var fixture = new TestHost();

		LogicalDocument first = fixture.Add("src", "a.txt");
		LogicalDocument second = fixture.Add("src", "b.txt");

		// A file delete holds the second document: its gate and its reservation.
		Assert.IsTrue(second.DiskOperationGate.Wait(0));

		DeleteReservation owned = fixture.Locked(tracker => tracker.ReserveDelete(second));

		DocumentDirectoryDeleteResult result = await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.OperationInProgress, result.Outcome);
		Assert.IsTrue(fixture.Locked(tracker => tracker.IsDeleteActive(second)));
		Assert.IsFalse(owned.Completion.Task.IsCompleted);
		Assert.AreEqual(1, first.DiskOperationGate.CurrentCount);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DeleteAsync_WhileTheFileSystemDeletes_KeepsEveryDescendantReserved()
	{
		var fixture = new TestHost();

		LogicalDocument first = fixture.Add("src", "a.txt");
		LogicalDocument second = fixture.Add("src", "b.txt");

		var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fixture.FileSystem.OnDeleteDirectory = (_, _) =>
		{
			started.SetResult();
			return release.Task;
		};

		Task<DocumentDirectoryDeleteResult> delete = DeleteAsync(fixture, "src");

		await started.Task.WaitAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(fixture.Locked(tracker => tracker.IsDeleteActive(first)));
		Assert.IsTrue(fixture.Locked(tracker => tracker.IsDeleteActive(second)));
		Assert.AreEqual(0, first.DiskOperationGate.CurrentCount);

		release.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		DocumentDirectoryDeleteResult result = await delete.WaitAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, result.Outcome);
		fixture.AssertReleased(PathOf("src"), first, second);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenADescendantChangedOnDisk_ReportsExternalFileConflictAndDeletesNothing()
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.AddStamped(StampOf("tracked"), "src", "a.txt");

		fixture.FileSystem.OnCaptureStamp = (_, _) => Task.FromResult(StampOf("changed"));

		DocumentDirectoryDeleteResult result = await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.ExternalFileConflict, result.Outcome);
		Assert.IsNotNull(result.Failure);
		Assert.Contains(document.DocumentUri.GetFilePath(), result.Failure.Message);
		Assert.DoesNotContain("DeleteDirectory", string.Join(' ', fixture.FileSystem.Calls));

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	[DataRow(FileDeleteOutcome.ExternalFileConflict, DocumentDirectoryDeleteOutcome.ExternalFileConflict)]
	[DataRow(FileDeleteOutcome.Canceled, DocumentDirectoryDeleteOutcome.Canceled)]
	[DataRow(FileDeleteOutcome.DeleteFailed, DocumentDirectoryDeleteOutcome.DeleteFailed)]
	public async Task DeleteAsync_WhenTheFileSystemDoesNotDelete_MapsTheOutcomeKeepsTheDocumentsAndReleasesEverything(
		FileDeleteOutcome deleteOutcome,
		DocumentDirectoryDeleteOutcome expected
	)
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.Add("src", "a.txt");
		var failure = new DocumentOperationFailure(DocumentOperationFailureCodes.DeleteFailed, "The delete failed.");

		fixture.FileSystem.OnDeleteDirectory = (_, _) => Task.FromResult(new FileDeleteResult(deleteOutcome, Failure: failure));

		DocumentDirectoryDeleteResult result = await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.AreEqual(expected, result.Outcome);
		Assert.AreSame(failure, result.Failure);
		Assert.IsTrue(fixture.Locked(tracker => tracker.TryGetDocument(document.DocumentUri, out _)));

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheFileSystemThrows_ReportsDeleteFailedAndAccessDeniedForAPermissionFailure()
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.Add("src", "a.txt");

		fixture.FileSystem.OnDeleteDirectory = (_, _) => throw new IOException("The disk failed.");

		DocumentDirectoryDeleteResult failed = await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.DeleteFailed, failed.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.DeleteFailed, failed.Failure?.Code);

		fixture.FileSystem.OnDeleteDirectory = (_, _) => throw new UnauthorizedAccessException("Denied.");

		DocumentDirectoryDeleteResult denied = await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, denied.Failure?.Code);
		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task DeleteAsync_PublishesItsDirectoryReservationBeforeAnythingElseRuns()
	{
		var fixture = new TestHost();
		DirectoryOperationReservation? observed = null;

		fixture.Add("src", "a.txt");

		fixture.Hooks.DirectoryOperationBeforeLifetimeLink = () =>
			observed = fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("src", "a.txt")));

		await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.IsNotNull(observed);
		Assert.AreEqual(PathOf("src"), observed.DirectoryId);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheCallerCancelsBeforeTheOperationLinksToIt_ReportsCanceledWithoutDeleting()
	{
		var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		LogicalDocument document = fixture.Add("src", "a.txt");

		fixture.Hooks.DirectoryOperationBeforeLifetimeLink = cancellation.Cancel;

		DocumentDirectoryDeleteResult result = await fixture
			.Runner.DeleteAsync(new DocumentDirectoryDeleteRequest(PathOf("src")), cancellation.Token)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Canceled, result.Outcome);
		Assert.AreEqual(document.DocumentUri, result.Snapshots.Single().DocumentUri);
		Assert.IsEmpty(fixture.FileSystem.Calls);

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task DeleteAsync_AfterTheStoreBeganStopping_Throws()
	{
		var fixture = new TestHost();

		fixture.Add("src", "a.txt");
		fixture.Stop();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => DeleteAsync(fixture, "src")).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheCallerCancelsWhileTheFileSystemDeletes_ReportsCanceledAndKeepsTheDocuments()
	{
		var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		LogicalDocument document = fixture.Add("src", "a.txt");

		fixture.FileSystem.OnDeleteDirectory = (_, token) =>
		{
			cancellation.Cancel();
			token.ThrowIfCancellationRequested();

			return Task.FromResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		};

		DocumentDirectoryDeleteResult result = await fixture
			.Runner.DeleteAsync(new DocumentDirectoryDeleteRequest(PathOf("src")), cancellation.Token)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Canceled, result.Outcome);
		Assert.AreEqual(document.DocumentUri, result.Snapshots.Single().DocumentUri);
		Assert.IsTrue(fixture.Locked(tracker => tracker.TryGetDocument(document.DocumentUri, out _)));

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheCallerCancelsAfterTheFileSystemDeleted_StillRemovesTheDocuments()
	{
		var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		LogicalDocument document = fixture.Add("src", "a.txt");

		fixture.FileSystem.OnDeleteDirectory = (_, _) =>
		{
			cancellation.Cancel();
			return Task.FromResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		};

		DocumentDirectoryDeleteResult result = await fixture
			.Runner.DeleteAsync(new DocumentDirectoryDeleteRequest(PathOf("src")), cancellation.Token)
			.ConfigureAwait(false);

		// The tree is already gone, so Canceled would leave the documents tracked at paths that are gone.
		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, result.Outcome);
		Assert.IsFalse(fixture.Locked(tracker => tracker.TryGetDocument(document.DocumentUri, out _)));

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenReleasingTheOperationThrows_StillCompletesTheDirectoryReservation()
	{
		var fixture = new TestHost();
		LogicalDocument document = fixture.Add("src", "a.txt");

		// A gate released twice makes the release of the operation's registration throw SemaphoreFullException, which no caller can cause.
		fixture.FileSystem.OnDeleteDirectory = (_, _) =>
		{
			document.DiskOperationGate.Release();
			return Task.FromResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		};

		await Assert.ThrowsExactlyAsync<SemaphoreFullException>(() => DeleteAsync(fixture, "src")).ConfigureAwait(false);

		Assert.IsNull(fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("src"))));
		Assert.IsFalse(fixture.Locked(tracker => tracker.IsDeleteActive(document)));
		Assert.IsEmpty(fixture.Stop());
	}

	[TestMethod]
	public async Task DeleteAsync_PublishesNoDeleteReservationUntilEveryGateIsHeld()
	{
		var fixture = new TestHost();

		bool gatesHeld = false;
		bool anyReserved = true;

		LogicalDocument first = fixture.Add("src", "a.txt");
		LogicalDocument second = fixture.Add("src", "b.txt");

		fixture.Hooks.DirectoryOperationPostGateSetup = () =>
		{
			gatesHeld = first.DiskOperationGate.CurrentCount == 0 && second.DiskOperationGate.CurrentCount == 0;
			anyReserved = fixture.Locked(tracker => tracker.IsDeleteActive(first) || tracker.IsDeleteActive(second));
		};

		await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.IsTrue(gatesHeld);
		Assert.IsFalse(anyReserved);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenALaterGateIsHeld_ReservesNothingEvenForADescendantThatAlreadyHasAReservation()
	{
		var fixture = new TestHost();

		LogicalDocument first = fixture.Add("src", "a.txt");
		LogicalDocument second = fixture.Add("src", "b.txt");

		// No gate protects this reservation, so a driver that reserved the first descendant before it held every gate would fail on it.
		DeleteReservation foreign = fixture.Locked(tracker => tracker.ReserveDelete(first));

		Assert.IsTrue(second.DiskOperationGate.Wait(0));

		DocumentDirectoryDeleteResult result = await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.OperationInProgress, result.Outcome);
		Assert.IsTrue(fixture.Locked(tracker => tracker.IsDeleteActive(first)));
		Assert.IsFalse(foreign.Completion.Task.IsCompleted);
		Assert.AreEqual(1, first.DiskOperationGate.CurrentCount);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheLifetimeEndsBeforeTheOperationLinksToIt_ReportsCanceledWithoutSnapshots()
	{
		var fixture = new TestHost();

		LogicalDocument document = fixture.Add("src", "a.txt");

		fixture.Hooks.DirectoryOperationBeforeLifetimeLink = fixture.Lifetime.Dispose;

		DocumentDirectoryDeleteResult result = await DeleteAsync(fixture, "src").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(result.Snapshots);
		Assert.IsEmpty(fixture.FileSystem.Calls);

		fixture.AssertReleased(PathOf("src"), document);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task DeleteAsync_WhenTheStopBeginsWhileItWaitsForAnOpen_ReportsCanceledWithoutDeleting()
	{
		var fixture = new TestHost();

		LogicalDocument document = fixture.Add("src", "a.txt");
		OpenReservation open = fixture.Locked(tracker => tracker.ReserveOpen(TestDocumentUris.Of(PathOf("src", "new.txt"))));

		Task<DocumentDirectoryDeleteResult> delete = DeleteAsync(fixture, "src");

		fixture.Stop();

		fixture.Locked(tracker =>
			tracker.CompleteOpenReservation(
				TestDocumentUris.Of(PathOf("src", "new.txt")),
				open,
				new DocumentOpenResult(DocumentOpenOutcome.Canceled, null)
			)
		);

		DocumentDirectoryDeleteResult result = await delete.WaitAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(result.Snapshots);
		Assert.IsEmpty(fixture.FileSystem.Calls);
		Assert.IsTrue(fixture.Locked(tracker => tracker.TryGetDocument(document.DocumentUri, out _)));
		Assert.IsNull(fixture.Locked(tracker => tracker.FindDirectoryOperationUnder(PathOf("src"))));
	}

	[TestMethod]
	public async Task DeleteAsync_OfADirectoryWithoutTrackedDescendants_StillDeletesTheDirectory()
	{
		var fixture = new TestHost();

		DocumentDirectoryDeleteResult result = await DeleteAsync(fixture, "empty").ConfigureAwait(false);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, result.Outcome);
		Assert.IsEmpty(result.Snapshots);
		Assert.AreSequenceEqual([$"DeleteDirectory:{PathOf("empty")}"], fixture.FileSystem.Calls);
	}
}
