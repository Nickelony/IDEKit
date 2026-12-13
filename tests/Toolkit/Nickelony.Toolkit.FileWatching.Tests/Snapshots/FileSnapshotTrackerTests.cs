namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileSnapshotTrackerTests
{
	[TestMethod]
	public void ApplyChanges_WithNullChanges_ThrowsBeforeClaimingAnOrderingTicket()
	{
		using var folder = new TemporaryFolder("SnapshotNullChanges_");

		FileSnapshotTracker tracker = CreateTracker(folder.Path);

		Assert.ThrowsExactly<ArgumentNullException>(() => tracker.ApplyChanges(null!));

		// A later apply still commits: the rejected call left no ticket behind to hold the commit order back.
		string filePath = Path.Combine(folder.Path, "tracked.txt");

		File.WriteAllText(filePath, "return 1");
		tracker.ApplyChanges([new FileChange(LocalPath.Normalize(filePath), FileChangeKind.Created)]);

		Assert.IsTrue(tracker.CloneTrackedSnapshot().ContainsKey(LocalPath.Normalize(filePath)));
	}

	[TestMethod]
	public void CompareSnapshots_ReportsCreatedChangedAndDeletedPaths()
	{
		var folder = new TemporaryFolder("Snapshot_");

		string rootFolder = folder.Path;
		string scriptsDirectoryPath = Path.Combine(rootFolder, "Scripts");
		string changedFilePath = Path.Combine(scriptsDirectoryPath, "changed.txt");
		string deletedFilePath = Path.Combine(scriptsDirectoryPath, "deleted.txt");
		string createdFilePath = Path.Combine(scriptsDirectoryPath, "created.txt");

		try
		{
			Directory.CreateDirectory(scriptsDirectoryPath);

			File.WriteAllText(changedFilePath, "return 1");
			File.WriteAllText(deletedFilePath, "return 2");

			FileSnapshotTracker tracker = CreateTracker(rootFolder);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);
			IReadOnlyDictionary<string, FileSnapshotEntry> previousSnapshot = tracker.CloneTrackedSnapshot();

			File.WriteAllText(changedFilePath, "return 123456");
			File.Delete(deletedFilePath);
			File.WriteAllText(createdFilePath, "return 3");

			IReadOnlyDictionary<string, FileSnapshotEntry> currentSnapshot = tracker.ReplaceTrackedSnapshotWithCurrent(TestContext.CancellationToken);
			FileChangeBatch batch = tracker.CompareSnapshots(previousSnapshot, currentSnapshot);

			string normalizedChangedFilePath = LocalPath.Normalize(changedFilePath);
			string normalizedDeletedFilePath = LocalPath.Normalize(deletedFilePath);
			string normalizedCreatedFilePath = LocalPath.Normalize(createdFilePath);

			Assert.AreEqual(3, batch.Count);
			Assert.AreEqual(FileChangeKind.Changed, GetChange(batch, normalizedChangedFilePath).Kind);
			Assert.AreEqual(FileChangeKind.Deleted, GetChange(batch, normalizedDeletedFilePath).Kind);
			Assert.AreEqual(FileChangeKind.Created, GetChange(batch, normalizedCreatedFilePath).Kind);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void CompareSnapshots_DoesNotReportDeletionWhenTrackedPathStillExistsButCurrentSnapshotMissesIt()
	{
		var folder = new TemporaryFolder("SnapshotMissingCurrent_");

		string rootFolder = folder.Path;
		string scriptsDirectoryPath = Path.Combine(rootFolder, "Scripts");
		string existingFilePath = Path.Combine(scriptsDirectoryPath, "existing.txt");

		try
		{
			Directory.CreateDirectory(scriptsDirectoryPath);
			File.WriteAllText(existingFilePath, "return 1");

			FileSnapshotTracker tracker = CreateTracker(rootFolder);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);
			IReadOnlyDictionary<string, FileSnapshotEntry> previousSnapshot = tracker.CloneTrackedSnapshot();
			var currentSnapshot = new Dictionary<string, FileSnapshotEntry>(StringComparer.OrdinalIgnoreCase);

			FileChangeBatch batch = tracker.CompareSnapshots(previousSnapshot, currentSnapshot);

			Assert.AreEqual(0, batch.Count);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void CompareSnapshots_ReportsChangedPathWhenContentChangesWithoutLengthOrTimestampChange()
	{
		var folder = new TemporaryFolder("SnapshotFingerprint_");

		string rootFolder = folder.Path;
		string scriptsDirectoryPath = Path.Combine(rootFolder, "Scripts");
		string changedFilePath = Path.Combine(scriptsDirectoryPath, "changed.txt");

		try
		{
			Directory.CreateDirectory(scriptsDirectoryPath);
			File.WriteAllText(changedFilePath, "return 1");
			DateTime baselineWriteTime = File.GetLastWriteTimeUtc(changedFilePath);

			FileSnapshotTracker tracker = CreateTracker(rootFolder);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);
			IReadOnlyDictionary<string, FileSnapshotEntry> previousSnapshot = tracker.CloneTrackedSnapshot();

			File.WriteAllText(changedFilePath, "return 2");
			File.SetLastWriteTimeUtc(changedFilePath, baselineWriteTime);

			IReadOnlyDictionary<string, FileSnapshotEntry> currentSnapshot = tracker.ReplaceTrackedSnapshotWithCurrent(TestContext.CancellationToken);
			FileChangeBatch batch = tracker.CompareSnapshots(previousSnapshot, currentSnapshot);

			string normalizedChangedFilePath = LocalPath.Normalize(changedFilePath);

			Assert.AreEqual(1, batch.Count);
			Assert.AreEqual(FileChangeKind.Changed, GetChange(batch, normalizedChangedFilePath).Kind);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void CompareSnapshots_ReportsChangedPathWhenASampledEdgeOfALargeFileChanges(bool changeHead)
	{
		var folder = new TemporaryFolder("SnapshotLargeFingerprint_");

		string rootFolder = folder.Path;
		string scriptsDirectoryPath = Path.Combine(rootFolder, "Scripts");
		string changedFilePath = Path.Combine(scriptsDirectoryPath, "large.txt");

		try
		{
			Directory.CreateDirectory(scriptsDirectoryPath);

			// A file larger than the fingerprint sample window forces the bounded head-and-tail fingerprint path.
			// A same-length change to either sampled edge, with the timestamp reset, must still be reported.
			char[] baselineContent = new string('x', 64 * 1024).ToCharArray();
			char[] changedContent = (char[])baselineContent.Clone();

			changedContent[changeHead ? 0 : changedContent.Length - 1] = 'y';

			File.WriteAllText(changedFilePath, new string(baselineContent));
			DateTime baselineWriteTime = File.GetLastWriteTimeUtc(changedFilePath);

			FileSnapshotTracker tracker = CreateTracker(rootFolder);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);
			IReadOnlyDictionary<string, FileSnapshotEntry> previousSnapshot = tracker.CloneTrackedSnapshot();

			File.WriteAllText(changedFilePath, new string(changedContent));
			File.SetLastWriteTimeUtc(changedFilePath, baselineWriteTime);

			IReadOnlyDictionary<string, FileSnapshotEntry> currentSnapshot = tracker.ReplaceTrackedSnapshotWithCurrent(TestContext.CancellationToken);
			FileChangeBatch batch = tracker.CompareSnapshots(previousSnapshot, currentSnapshot);

			string normalizedChangedFilePath = LocalPath.Normalize(changedFilePath);

			Assert.AreEqual(1, batch.Count);
			Assert.AreEqual(FileChangeKind.Changed, GetChange(batch, normalizedChangedFilePath).Kind);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void ApplyChanges_UpdatesTrackedSnapshotForSubsequentRecoveryDiff()
	{
		var folder = new TemporaryFolder("SnapshotApply_");

		string rootFolder = folder.Path;
		string scriptsDirectoryPath = Path.Combine(rootFolder, "Scripts");
		string createdFilePath = Path.Combine(scriptsDirectoryPath, "created.txt");

		try
		{
			Directory.CreateDirectory(scriptsDirectoryPath);

			FileSnapshotTracker tracker = CreateTracker(rootFolder);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			File.WriteAllText(createdFilePath, "return 1");
			string normalizedCreatedFilePath = LocalPath.Normalize(createdFilePath);

			tracker.ApplyChanges([new FileChange(normalizedCreatedFilePath, FileChangeKind.Created)]);

			IReadOnlyDictionary<string, FileSnapshotEntry> previousSnapshot = tracker.CloneTrackedSnapshot();
			File.Delete(createdFilePath);

			IReadOnlyDictionary<string, FileSnapshotEntry> currentSnapshot = tracker.ReplaceTrackedSnapshotWithCurrent(TestContext.CancellationToken);
			FileChangeBatch batch = tracker.CompareSnapshots(previousSnapshot, currentSnapshot);

			Assert.AreEqual(1, batch.Count);
			Assert.AreEqual(FileChangeKind.Deleted, batch.Changes[0].Kind);
			Assert.AreEqual(normalizedCreatedFilePath, batch.Changes[0].FilePath);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void ApplyChanges_WhenAnOlderBatchCommitsAfterANewerOne_KeepsUnrelatedPathsAndSkipsSupersededOnes()
	{
		var folder = new TemporaryFolder("SnapshotTickets_");

		string rootFolder = folder.Path;
		string scriptsDirectoryPath = Path.Combine(rootFolder, "Scripts");
		string firstFilePath = Path.Combine(scriptsDirectoryPath, "first.txt");
		string secondFilePath = Path.Combine(scriptsDirectoryPath, "second.txt");

		try
		{
			Directory.CreateDirectory(scriptsDirectoryPath);

			File.WriteAllText(firstFilePath, "return 1");
			File.WriteAllText(secondFilePath, "return 1");

			string normalizedFirstFilePath = LocalPath.Normalize(firstFilePath);
			string normalizedSecondFilePath = LocalPath.Normalize(secondFilePath);

			// Hold the older batch between computing its updates and committing them, run the newer batch
			// completely, then let the older batch commit.
			using var olderBatchReachedCommit = new ManualResetEventSlim(false);
			using var releaseOlderBatch = new ManualResetEventSlim(false);

			bool holdOlderBatch = true;

			FileSnapshotTracker tracker = null!;

			tracker = CreateTracker(
				rootFolder,

				new FileSnapshotTrackerTestHooks
				{
					BeforeApplyCommit = () =>
					{
						if (!Volatile.Read(ref holdOlderBatch))
							return;

						olderBatchReachedCommit.Set();
						releaseOlderBatch.Wait(TestContext.CancellationToken);
					},
				}
			);

			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			File.WriteAllText(firstFilePath, "return 2");
			File.WriteAllText(secondFilePath, "return 2");

			var olderBatch = Task.Run(
				() =>
					tracker.ApplyChanges([
						new FileChange(normalizedFirstFilePath, FileChangeKind.Changed),
						new FileChange(normalizedSecondFilePath, FileChangeKind.Changed),
					]),

				TestContext.CancellationToken
			);

			Assert.IsTrue(olderBatchReachedCommit.Wait(TimeSpan.FromSeconds(10), TestContext.CancellationToken));

			// The newer batch commits first: it deletes the first path and leaves the second path untouched.
			Volatile.Write(ref holdOlderBatch, false);
			File.Delete(firstFilePath);

			tracker.ApplyChanges([new FileChange(normalizedFirstFilePath, FileChangeKind.Deleted)]);

			releaseOlderBatch.Set();
			olderBatch.Wait(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

			IReadOnlyDictionary<string, FileSnapshotEntry> trackedSnapshot = tracker.CloneTrackedSnapshot();

			// The older observation for the deleted path must not resurrect it from the newer one...
			Assert.IsFalse(trackedSnapshot.ContainsKey(normalizedFirstFilePath));

			// ...while the unrelated path from the same older batch is still applied.
			Assert.IsTrue(trackedSnapshot.ContainsKey(normalizedSecondFilePath));
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_PreservesCaseDistinctPathsOnCaseSensitiveHosts()
	{
		if (LocalPathComparisonPolicy.ForCurrentPlatform.IgnoreCase)
			Assert.Inconclusive("The test requires case-sensitive local-path identity on the current host.");

		var folder = new TemporaryFolder("SnapshotCase_");

		string rootFolder = folder.Path;
		string firstFilePath = Path.Combine(rootFolder, "Case.txt");
		string secondFilePath = Path.Combine(rootFolder, "case.txt");

		try
		{
			Directory.CreateDirectory(rootFolder);

			File.WriteAllText(firstFilePath, "return 1");
			File.WriteAllText(secondFilePath, "return 2");

			FileSnapshotTracker tracker = CreateTracker(rootFolder);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			IReadOnlyDictionary<string, FileSnapshotEntry> snapshot = tracker.CloneTrackedSnapshot();

			Assert.HasCount(2, snapshot);
			Assert.IsTrue(snapshot.ContainsKey(LocalPath.Normalize(firstFilePath)));
			Assert.IsTrue(snapshot.ContainsKey(LocalPath.Normalize(secondFilePath)));
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void CaptureTrackedSnapshot_IncludesHiddenFiles()
	{
		var folder = new TemporaryFolder("SnapshotHidden_");

		string rootFolder = folder.Path;
		string hiddenFilePath = Path.Combine(rootFolder, "hidden.txt");

		try
		{
			Directory.CreateDirectory(rootFolder);
			File.WriteAllText(hiddenFilePath, "return 1");
			File.SetAttributes(hiddenFilePath, File.GetAttributes(hiddenFilePath) | FileAttributes.Hidden);

			FileSnapshotTracker tracker = CreateTracker(rootFolder);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			// The file-system watcher observes hidden files, so capture must include them or recovery could never
			// reconcile a hidden watched file after an outage.
			Assert.IsTrue(tracker.CloneTrackedSnapshot().ContainsKey(LocalPath.Normalize(hiddenFilePath)));
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_ExcludesReparsePoints()
	{
		var folder = new TemporaryFolder("SnapshotReparse_");

		string rootFolder = folder.Path;
		string targetFilePath = Path.Combine(rootFolder, "target.txt");
		string linkFilePath = Path.Combine(rootFolder, "link.txt");

		try
		{
			Directory.CreateDirectory(rootFolder);
			File.WriteAllText(targetFilePath, "return 1");
			File.CreateSymbolicLink(linkFilePath, targetFilePath);

			FileSnapshotTracker tracker = CreateTracker(rootFolder);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			IReadOnlyDictionary<string, FileSnapshotEntry> snapshot = tracker.CloneTrackedSnapshot();

			Assert.IsTrue(snapshot.ContainsKey(LocalPath.Normalize(targetFilePath)));

			Assert.IsFalse(
				snapshot.ContainsKey(LocalPath.Normalize(linkFilePath)),
				"Reparse points are excluded because neither capture nor the watcher follows them consistently."
			);
		}
		catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or NotSupportedException)
		{
			Assert.Inconclusive("Symbolic link creation is not available on this host: " + exception.Message);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_WhenRootFolderIsMissing_ReturnsEmptySnapshot()
	{
		// The capture must observe a root that does not exist, so the path is deliberately not a
		// TemporaryFolder (which creates the directory); nothing is created, so nothing needs deleting.
		string rootFolder = Path.Combine(Path.GetTempPath(), "SnapshotMissingRoot_" + Guid.NewGuid().ToString("N"));

		FileSnapshotTracker tracker = CreateTracker(rootFolder);
		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		Assert.IsEmpty(tracker.CloneTrackedSnapshot());
	}

	[TestMethod]
	public void ApplyChanges_WhenSnapshotWasReplacedAfterTheTicketWasClaimed_KeepsTheNewerObservation()
	{
		var folder = new TemporaryFolder("SnapshotVersion_");

		string rootFolder = folder.Path;
		string changedFilePath = Path.Combine(rootFolder, "changed.txt");

		try
		{
			Directory.CreateDirectory(rootFolder);
			File.WriteAllText(changedFilePath, "return 1");

			string normalizedChangedFilePath = LocalPath.Normalize(changedFilePath);

			// Replace the tracked snapshot after the apply claimed its ticket but before it stamps its observation
			// version (simulating a preemption between the two), then change the file again. The capture read the
			// pre-modification file, while the apply's own observation is newer, so the newer observation must win.
			FileSnapshotTracker tracker = null!;

			tracker = CreateTracker(
				rootFolder,

				new FileSnapshotTrackerTestHooks
				{
					BeforeSnapshotVersionRead = () =>
					{
						tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);
						File.WriteAllText(changedFilePath, "return 22222");
					},
				}
			);

			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			tracker.ApplyChanges([new FileChange(normalizedChangedFilePath, FileChangeKind.Changed)]);

			// The intermediate capture recorded the pre-modification file ("return 1", 8 bytes); the apply observed
			// the 12-byte state afterwards, which is newer than the capture and must be committed.
			Assert.AreEqual(12, tracker.CloneTrackedSnapshot()[normalizedChangedFilePath].Length);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_WhenAnApplyCommitsDuringTheWalk_KeepsTheNewerObservation()
	{
		var folder = new TemporaryFolder("SnapshotCaptureRace_");

		string rootFolder = folder.Path;
		string changedFilePath = Path.Combine(rootFolder, "changed.txt");

		try
		{
			Directory.CreateDirectory(rootFolder);
			File.WriteAllText(changedFilePath, "return 1");

			string normalizedChangedFilePath = LocalPath.Normalize(changedFilePath);
			bool captureHookEnabled = false;

			FileSnapshotTracker tracker = null!;

			tracker = CreateTracker(
				rootFolder,

				new FileSnapshotTrackerTestHooks
				{
					BeforeCapturePublish = () =>
					{
						if (!Volatile.Read(ref captureHookEnabled))
							return;

						File.WriteAllText(changedFilePath, "return 22222");
						tracker.ApplyChanges([new FileChange(normalizedChangedFilePath, FileChangeKind.Changed)]);
					},
				}
			);

			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			// While the capture walks, the file changes and an apply commits the newer observation. The capture
			// read the older state; the apply's commit is newer by ticket order and must survive the replacement.
			Volatile.Write(ref captureHookEnabled, true);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			Assert.AreEqual(12, tracker.CloneTrackedSnapshot()[normalizedChangedFilePath].Length);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void ApplyChanges_ForAReparsePoint_RecordsNothing()
	{
		var folder = new TemporaryFolder("SnapshotApplyReparse_");

		string rootFolder = folder.Path;
		string targetFilePath = Path.Combine(rootFolder, "target.txt");
		string linkFilePath = Path.Combine(rootFolder, "link.txt");

		try
		{
			Directory.CreateDirectory(rootFolder);
			File.WriteAllText(targetFilePath, "return 1");
			File.CreateSymbolicLink(linkFilePath, targetFilePath);

			FileSnapshotTracker tracker = CreateTracker(rootFolder);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			string normalizedLinkPath = LocalPath.Normalize(linkFilePath);
			tracker.ApplyChanges([new FileChange(normalizedLinkPath, FileChangeKind.Changed)]);

			// The apply path enforces the same reparse-point exclusion as the capture walk, so a watcher event for
			// a symbolic link cannot create an entry that a later full capture would drop again.
			Assert.IsFalse(tracker.CloneTrackedSnapshot().ContainsKey(normalizedLinkPath));
		}
		catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or NotSupportedException)
		{
			Assert.Inconclusive("Symbolic link creation is not available on this host: " + exception.Message);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void ReplaceTrackedSnapshotWithCurrent_ReturnsACloneThatLaterChangesDoNotMutate()
	{
		var folder = new TemporaryFolder("SnapshotClone_");

		string rootFolder = folder.Path;
		string firstFilePath = Path.Combine(rootFolder, "first.txt");
		string secondFilePath = Path.Combine(rootFolder, "second.txt");

		try
		{
			Directory.CreateDirectory(rootFolder);
			File.WriteAllText(firstFilePath, "return 1");

			FileSnapshotTracker tracker = CreateTracker(rootFolder);

			IReadOnlyDictionary<string, FileSnapshotEntry> capturedSnapshot = tracker.ReplaceTrackedSnapshotWithCurrent(
				TestContext.CancellationToken
			);

			int capturedCount = capturedSnapshot.Count;

			File.WriteAllText(secondFilePath, "return 2");
			tracker.ApplyChanges([new FileChange(LocalPath.Normalize(secondFilePath), FileChangeKind.Created)]);

			Assert.HasCount(capturedCount, capturedSnapshot, "The returned snapshot must not be the live tracked dictionary.");
			Assert.HasCount(capturedCount + 1, tracker.CloneTrackedSnapshot());
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public async Task ReplaceTrackedSnapshotWithCurrent_ConcurrentWithApplyChanges_StaysConsistent()
	{
		var folder = new TemporaryFolder("SnapshotRace_");

		string rootFolder = folder.Path;
		string scriptsDirectoryPath = Path.Combine(rootFolder, "Scripts");

		try
		{
			Directory.CreateDirectory(scriptsDirectoryPath);

			for (int i = 0; i < 32; i++)
				File.WriteAllText(Path.Combine(scriptsDirectoryPath, "file" + i + ".txt"), "return " + i);

			FileSnapshotTracker tracker = CreateTracker(rootFolder);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			using var startGate = new ManualResetEventSlim(false);

			var replaceTask = Task.Run(
				() =>
				{
					startGate.Wait(TestContext.CancellationToken);

					for (int i = 0; i < 120; i++)
						tracker.ReplaceTrackedSnapshotWithCurrent(TestContext.CancellationToken);
				},

				TestContext.CancellationToken
			);

			var applyTask = Task.Run(
				() =>
				{
					startGate.Wait(TestContext.CancellationToken);

					for (int i = 0; i < 120; i++)
					{
						string path = Path.Combine(scriptsDirectoryPath, "new" + i + ".txt");
						File.WriteAllText(path, "return " + i);

						tracker.ApplyChanges([new FileChange(LocalPath.Normalize(path), FileChangeKind.Created)]);
					}
				},

				TestContext.CancellationToken
			);

			startGate.Set();

			// A clone that enumerates the live tracked dictionary outside the snapshot lock can collide with an
			// in-place apply commit and throw InvalidOperationException; the tracker must stay consistent instead.
			await Task.WhenAll(replaceTask, applyTask).WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsGreaterThanOrEqualTo(32, tracker.CloneTrackedSnapshot().Count);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void ApplyChanges_ManyDistinctPaths_DoesNotAccumulateCommitMarkers()
	{
		var folder = new TemporaryFolder("SnapshotTicketBound_");

		string rootFolder = folder.Path;
		string scriptsDirectoryPath = Path.Combine(rootFolder, "Scripts");

		try
		{
			Directory.CreateDirectory(scriptsDirectoryPath);

			FileSnapshotTracker tracker = CreateTracker(rootFolder);

			for (int i = 0; i < 32; i++)
			{
				string filePath = Path.Combine(scriptsDirectoryPath, "tracked" + i + ".txt");
				File.WriteAllText(filePath, "return " + i);

				tracker.ApplyChanges([new FileChange(LocalPath.Normalize(filePath), FileChangeKind.Created)]);
			}

			// A completed apply with no overlapping capture or apply releases its per-path markers, so the map cannot
			// grow with the number of distinct paths committed between captures.
			Assert.AreEqual(0, tracker.LastCommittedApplyTicketCount);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void ApplyChanges_WhenTheUpdateWalkThrows_DoesNotLeakTheInFlightTicket()
	{
		var folder = new TemporaryFolder("SnapshotTicketLeak_");

		string rootFolder = folder.Path;
		string scriptsDirectoryPath = Path.Combine(rootFolder, "Scripts");

		try
		{
			Directory.CreateDirectory(scriptsDirectoryPath);

			string filePath = Path.Combine(scriptsDirectoryPath, "tracked.txt");
			File.WriteAllText(filePath, "return 1");

			string normalizedFilePath = LocalPath.Normalize(filePath);
			int walkAttempts = 0;

			// A failure after the ticket is claimed must release it: a leaked low ticket keeps the in-flight floor
			// from ever draining, so the per-path commit markers would never be pruned.
			FileSnapshotTracker tracker = CreateTracker(
				rootFolder,

				new FileSnapshotTrackerTestHooks
				{
					BeforeSnapshotVersionRead = () =>
					{
						if (Interlocked.Increment(ref walkAttempts) == 1)
							throw new InvalidOperationException("update walk failed");
					},
				}
			);

			Assert.ThrowsExactly<InvalidOperationException>(() => tracker.ApplyChanges([new FileChange(normalizedFilePath, FileChangeKind.Created)]));

			File.WriteAllText(filePath, "return 2");
			tracker.ApplyChanges([new FileChange(normalizedFilePath, FileChangeKind.Created)]);

			Assert.AreEqual(0, tracker.LastCommittedApplyTicketCount);
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_WithACanceledToken_ThrowsAndKeepsTheTrackedSnapshot()
	{
		using var folder = new TemporaryFolder("SnapshotCanceledCapture_");
		using var source = new CancellationTokenSource();

		File.WriteAllText(Path.Combine(folder.Path, "first.txt"), "return 1");

		FileSnapshotTracker tracker = CreateTracker(folder.Path);

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		File.WriteAllText(Path.Combine(folder.Path, "second.txt"), "return 2");
		source.Cancel();

		Assert.ThrowsExactly<OperationCanceledException>(() => tracker.CaptureTrackedSnapshot(source.Token));

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(folder.Path, "first.txt")), Assert.ContainsSingle(tracker.CloneTrackedSnapshot().Keys));
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_WhenTheTokenIsCanceledAfterTheWalk_KeepsTheTrackedSnapshotAndReleasesTheTicket()
	{
		using var folder = new TemporaryFolder("SnapshotCanceledBeforePublish_");
		using var source = new CancellationTokenSource();

		string firstFilePath = Path.Combine(folder.Path, "first.txt");
		string secondFilePath = Path.Combine(folder.Path, "second.txt");

		File.WriteAllText(firstFilePath, "return 1");

		int captureAttempts = 0;

		FileSnapshotTracker tracker = CreateTracker(
			folder.Path,

			new FileSnapshotTrackerTestHooks
			{
				BeforeCapturePublish = () =>
				{
					if (Interlocked.Increment(ref captureAttempts) == 2)
						source.Cancel();
				},
			}
		);

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		File.WriteAllText(secondFilePath, "return 2");

		Assert.ThrowsExactly<OperationCanceledException>(() => tracker.CaptureTrackedSnapshot(source.Token));

		Assert.AreEqual(LocalPath.Normalize(firstFilePath), Assert.ContainsSingle(tracker.CloneTrackedSnapshot().Keys));
		Assert.AreEqual(0, tracker.LastCommittedApplyTicketCount);
	}

	[TestMethod]
	public void ReplaceTrackedSnapshotWithCurrent_WithACanceledToken_ThrowsAndKeepsTheTrackedSnapshot()
	{
		using var folder = new TemporaryFolder("SnapshotCanceledReplace_");
		using var source = new CancellationTokenSource();

		string firstFilePath = Path.Combine(folder.Path, "first.txt");

		File.WriteAllText(firstFilePath, "return 1");

		FileSnapshotTracker tracker = CreateTracker(folder.Path);

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		File.WriteAllText(Path.Combine(folder.Path, "second.txt"), "return 2");
		source.Cancel();

		Assert.ThrowsExactly<OperationCanceledException>(() => tracker.ReplaceTrackedSnapshotWithCurrent(source.Token));

		Assert.AreEqual(LocalPath.Normalize(firstFilePath), Assert.ContainsSingle(tracker.CloneTrackedSnapshot().Keys));
	}

	[TestMethod]
	public void ReplaceTrackedSnapshotWithCurrent_WhenTheTokenIsCanceledAfterTheWalk_KeepsTheTrackedSnapshot()
	{
		using var folder = new TemporaryFolder("SnapshotCanceledReplaceAfterWalk_");
		using var source = new CancellationTokenSource();

		string firstFilePath = Path.Combine(folder.Path, "first.txt");

		File.WriteAllText(firstFilePath, "return 1");

		int captureAttempts = 0;

		FileSnapshotTracker tracker = CreateTracker(
			folder.Path,

			new FileSnapshotTrackerTestHooks
			{
				BeforeCapturePublish = () =>
				{
					if (Interlocked.Increment(ref captureAttempts) == 2)
						source.Cancel();
				},
			}
		);

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		File.WriteAllText(Path.Combine(folder.Path, "second.txt"), "return 2");

		Assert.ThrowsExactly<OperationCanceledException>(() => tracker.ReplaceTrackedSnapshotWithCurrent(source.Token));

		Assert.AreEqual(LocalPath.Normalize(firstFilePath), Assert.ContainsSingle(tracker.CloneTrackedSnapshot().Keys));
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_WhenTheWalkIsCanceled_DoesNotLeakTheInFlightTicket()
	{
		using var folder = new TemporaryFolder("SnapshotCaptureTicketLeak_");

		string filePath = Path.Combine(folder.Path, "tracked.txt");
		File.WriteAllText(filePath, "return 1");

		string normalizedFilePath = LocalPath.Normalize(filePath);
		int captureAttempts = 0;

		// A capture that ends after it claimed its ticket must release it: a leaked low ticket keeps the in-flight floor
		// from ever draining, so the per-path commit markers would never be pruned.
		FileSnapshotTracker tracker = CreateTracker(
			folder.Path,

			new FileSnapshotTrackerTestHooks
			{
				BeforeCapturePublish = () =>
				{
					if (Interlocked.Increment(ref captureAttempts) == 1)
						throw new OperationCanceledException();
				},
			}
		);

		Assert.ThrowsExactly<OperationCanceledException>(() => tracker.CaptureTrackedSnapshot(TestContext.CancellationToken));

		File.WriteAllText(filePath, "return 2");
		tracker.ApplyChanges([new FileChange(normalizedFilePath, FileChangeKind.Created)]);

		Assert.AreEqual(0, tracker.LastCommittedApplyTicketCount);
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_WhenRootIsAbsent_KeepsThePreviousSnapshot()
	{
		var folder = new TemporaryFolder("SnapshotMissingRoot_");

		string rootFolder = folder.Path;
		string scriptsDirectoryPath = Path.Combine(rootFolder, "Scripts");
		string trackedFilePath = Path.Combine(scriptsDirectoryPath, "tracked.txt");

		try
		{
			Directory.CreateDirectory(scriptsDirectoryPath);
			File.WriteAllText(trackedFilePath, "return 1");

			FileSnapshotTracker tracker = CreateTracker(rootFolder);
			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			// A capture against a briefly-missing root must not install an empty snapshot; the previous capture
			// survives, so the later delta does not report every file as created.
			Directory.Delete(rootFolder, recursive: true);

			IReadOnlyDictionary<string, FileSnapshotEntry> snapshot = tracker.ReplaceTrackedSnapshotWithCurrent(TestContext.CancellationToken);

			Assert.HasCount(1, snapshot);
			Assert.IsTrue(snapshot.ContainsKey(LocalPath.Normalize(trackedFilePath)));
		}
		finally
		{
			folder.Dispose();
		}
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_ForARecursiveLiteralFilter_RecordsSubdirectoryCopies()
	{
		var folder = new TemporaryFolder("SnapshotLiteralRecursive_");

		string rootFolder = folder.Path;
		string rootFilePath = Path.Combine(rootFolder, "myconfig.json");
		string nestedDirectoryPath = Path.Combine(rootFolder, "Nested", "Deeper");
		string nestedFilePath = Path.Combine(nestedDirectoryPath, "myconfig.json");
		string unrelatedFilePath = Path.Combine(nestedDirectoryPath, "other.json");

		try
		{
			Directory.CreateDirectory(nestedDirectoryPath);

			File.WriteAllText(rootFilePath, "{}");
			File.WriteAllText(nestedFilePath, "{}");
			File.WriteAllText(unrelatedFilePath, "{}");

			// The watcher observes a literal filter's copies in any subdirectory when it recurses, so the capture
			// must record them too; a root-only capture would make a recovery delta report the nested copies as
			// deleted.
			var tracker = new FileSnapshotTracker(
				LocalPath.Normalize(rootFolder),
				[new FileWatchSpecification("myconfig.json", IncludeSubdirectories: true)]
			);

			tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

			IReadOnlyDictionary<string, FileSnapshotEntry> snapshot = tracker.CloneTrackedSnapshot();

			Assert.IsTrue(snapshot.ContainsKey(LocalPath.Normalize(rootFilePath)));
			Assert.IsTrue(snapshot.ContainsKey(LocalPath.Normalize(nestedFilePath)));
			Assert.IsFalse(snapshot.ContainsKey(LocalPath.Normalize(unrelatedFilePath)));
			Assert.HasCount(2, snapshot);
		}
		finally
		{
			folder.Dispose();
		}
	}

	private static FileSnapshotTracker CreateTracker(string rootFolderPath, FileSnapshotTrackerTestHooks? testHooks = null)
	{
		return new(
			LocalPath.Normalize(rootFolderPath),

			[
				new FileWatchSpecification("*.txt", IncludeSubdirectories: true),
				new FileWatchSpecification("Config", IncludeSubdirectories: false),
				new FileWatchSpecification(".settings.*", IncludeSubdirectories: false),
			]
		)
		{
			TestHooks = testHooks ?? FileSnapshotTrackerTestHooks.None,
		};
	}

	private static FileChange GetChange(FileChangeBatch batch, string filePath) =>
		batch.Changes.First(change => string.Equals(change.FilePath, filePath, StringComparison.OrdinalIgnoreCase));

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void ApplyChanges_WithARenamedChange_MovesTheTrackedEntryToTheNewPath()
	{
		using var folder = new TemporaryFolder("SnapshotApplyRenamed_");

		string oldPath = Path.Combine(folder.Path, "before.txt");
		string newPath = Path.Combine(folder.Path, "after.txt");

		File.WriteAllText(oldPath, "return 1");

		FileSnapshotTracker tracker = CreateTracker(folder.Path);
		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		File.Move(oldPath, newPath);
		tracker.ApplyChanges([new FileChange(LocalPath.Normalize(newPath), FileChangeKind.Renamed, LocalPath.Normalize(oldPath))]);

		IReadOnlyDictionary<string, FileSnapshotEntry> snapshot = tracker.CloneTrackedSnapshot();

		Assert.IsTrue(snapshot.ContainsKey(LocalPath.Normalize(newPath)));
		Assert.IsFalse(snapshot.ContainsKey(LocalPath.Normalize(oldPath)), "The old path no longer holds a tracked file.");
	}

	[TestMethod]
	public void ApplyChanges_WithARenamedChangeWhoseOldPathHoldsAFileAgain_KeepsTheTrackedEntryOfTheOldPath()
	{
		using var folder = new TemporaryFolder("SnapshotApplyRenamedBack_");

		string oldPath = Path.Combine(folder.Path, "before.txt");
		string newPath = Path.Combine(folder.Path, "after.txt");

		File.WriteAllText(oldPath, "return 1");

		FileSnapshotTracker tracker = CreateTracker(folder.Path);
		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		File.Move(oldPath, newPath);
		File.WriteAllText(oldPath, "return 2");
		tracker.ApplyChanges([new FileChange(LocalPath.Normalize(newPath), FileChangeKind.Renamed, LocalPath.Normalize(oldPath))]);

		IReadOnlyDictionary<string, FileSnapshotEntry> snapshot = tracker.CloneTrackedSnapshot();

		Assert.IsTrue(snapshot.ContainsKey(LocalPath.Normalize(newPath)));
		Assert.IsTrue(snapshot.ContainsKey(LocalPath.Normalize(oldPath)), "The old path holds a file, so the tracker follows the disk.");
	}
}
