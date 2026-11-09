using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileSnapshotFingerprintReuseTests
{
	private const ulong HeldFingerprint = 0xFEED_FACE_CAFE_BEEF;

	private static readonly DateTimeOffset s_captureStart = DateTimeOffset.FromUnixTimeSeconds(1_717_243_200);

	[TestMethod]
	public void Walk_ForAnUnchangedOldFile_ReusesTheHeldFingerprintWithoutOpeningTheFile()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		string path = CreateFile(folder, name: "old.txt", content: "return 1", writtenAt: s_captureStart.AddHours(-1));
		FileSnapshotEntry held = HeldEntry(path, HeldFingerprint);

		Dictionary<string, FileSnapshotEntry> snapshot = Walk(folder, held, path);

		Assert.AreEqual(HeldFingerprint, snapshot[path].ContentFingerprint);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Walk_ForAnUnchangedOldFileOpenedExclusively_KeepsTheEntry()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		string path = CreateFile(folder, name: "locked.txt", content: "return 1", writtenAt: s_captureStart.AddHours(-1));
		FileSnapshotEntry held = HeldEntry(path, HeldFingerprint);

		using var exclusive = new FileStream(path, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.None);

		Dictionary<string, FileSnapshotEntry> snapshot = Walk(folder, held, path);

		Assert.AreEqual(HeldFingerprint, snapshot[path].ContentFingerprint, "The held fingerprint stands in for the read the lock would refuse.");
	}

	[TestMethod]
	public void Walk_ForAFileWhoseLengthChanged_FingerprintsItAgain()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		string path = CreateFile(folder, name: "longer.txt", content: "return 1", writtenAt: s_captureStart.AddHours(-1));
		FileSnapshotEntry held = HeldEntry(path, HeldFingerprint) with { Length = 3 };

		Dictionary<string, FileSnapshotEntry> snapshot = Walk(folder, held, path);

		Assert.AreEqual(8, snapshot[path].Length);
		Assert.AreNotEqual(HeldFingerprint, snapshot[path].ContentFingerprint);
	}

	[TestMethod]
	public void Walk_ForAFileWhoseLastWriteTimeChanged_FingerprintsItAgain()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		string path = CreateFile(folder, name: "touched.txt", content: "return 1", writtenAt: s_captureStart.AddHours(-1));
		FileSnapshotEntry held = HeldEntry(path, HeldFingerprint) with { LastWriteUtcTicks = s_captureStart.AddHours(-2).UtcTicks };

		Dictionary<string, FileSnapshotEntry> snapshot = Walk(folder, held, path);

		Assert.AreNotEqual(HeldFingerprint, snapshot[path].ContentFingerprint);
	}

	[TestMethod]
	public void Walk_ForAFileWrittenInsideTheSafetyMargin_FingerprintsItAgain()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		string path = CreateFile(folder, name: "recent.txt", content: "return 1", writtenAt: s_captureStart.AddSeconds(-1));
		FileSnapshotEntry held = HeldEntry(path, HeldFingerprint);

		Dictionary<string, FileSnapshotEntry> snapshot = Walk(folder, held, path);

		Assert.AreNotEqual(HeldFingerprint, snapshot[path].ContentFingerprint);
	}

	[TestMethod]
	public void Walk_ForAFileWrittenExactlyTheSafetyMarginBeforeTheCapture_ReusesTheHeldFingerprint()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		string path = CreateFile(folder, name: "edge.txt", content: "return 1", writtenAt: s_captureStart - FingerprintCache.SafetyMargin);
		FileSnapshotEntry held = HeldEntry(path, HeldFingerprint);

		Dictionary<string, FileSnapshotEntry> snapshot = Walk(folder, held, path);

		Assert.AreEqual(HeldFingerprint, snapshot[path].ContentFingerprint);
	}

	[TestMethod]
	public void Walk_ForAFileTheHeldSnapshotLacks_FingerprintsIt()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		string path = CreateFile(folder, name: "new.txt", content: "return 1", writtenAt: s_captureStart.AddHours(-1));
		string other = LocalPath.Normalize(Path.Combine(folder.Path, "other.txt"));

		Dictionary<string, FileSnapshotEntry> snapshot = Walk(folder, HeldEntry(path, HeldFingerprint), other);

		Assert.AreNotEqual(HeldFingerprint, snapshot[path].ContentFingerprint);
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_ForAnUnchangedOldFile_KeepsTheFingerprintItReadBefore()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		DateTimeOffset now = DateTimeOffset.UtcNow;
		string path = CreateFile(folder, name: "stable.txt", content: "return 1", writtenAt: now.AddHours(-1));

		FileSnapshotTracker tracker = CreateTracker(folder.Path, new FakeTimeProvider { UtcNow = now });

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);
		ulong firstFingerprint = tracker.CloneTrackedSnapshot()[path].ContentFingerprint;

		// A same-length rewrite that restores the write time is invisible to the length and time test, which is the
		// trade-off of the reuse: the second capture reports the stored fingerprint, not the new content.
		File.WriteAllText(path, "return 2");
		File.SetLastWriteTimeUtc(path, now.AddHours(-1).UtcDateTime);

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		Assert.AreEqual(firstFingerprint, tracker.CloneTrackedSnapshot()[path].ContentFingerprint);
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_ForAFileRewrittenInsideTheSafetyMargin_ReadsTheNewContent()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		DateTimeOffset now = DateTimeOffset.UtcNow;
		DateTimeOffset recent = now.AddSeconds(-1);

		string path = CreateFile(folder, name: "recent.txt", content: "return 1", writtenAt: recent);

		FileSnapshotTracker tracker = CreateTracker(folder.Path, new FakeTimeProvider { UtcNow = now });

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);
		ulong firstFingerprint = tracker.CloneTrackedSnapshot()[path].ContentFingerprint;

		File.WriteAllText(path, "return 2");
		File.SetLastWriteTimeUtc(path, recent.UtcDateTime);

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		Assert.AreNotEqual(firstFingerprint, tracker.CloneTrackedSnapshot()[path].ContentFingerprint);
	}

	[TestMethod]
	public void ReplaceTrackedSnapshotWithCurrent_ForAFileChangedInLengthOrTime_ReadsTheNewContent()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		DateTimeOffset now = DateTimeOffset.UtcNow;
		string longer = CreateFile(folder, name: "longer.txt", content: "return 1", writtenAt: now.AddHours(-1));

		string touched = CreateFile(folder, name: "touched.txt", content: "return 1", writtenAt: now.AddHours(-1));

		FileSnapshotTracker tracker = CreateTracker(folder.Path, new FakeTimeProvider { UtcNow = now });

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		IReadOnlyDictionary<string, FileSnapshotEntry> before = tracker.CloneTrackedSnapshot();

		File.WriteAllText(longer, "return 12");
		File.SetLastWriteTimeUtc(longer, now.AddHours(-1).UtcDateTime);

		File.WriteAllText(touched, "return 2");
		File.SetLastWriteTimeUtc(touched, now.AddHours(-2).UtcDateTime);

		IReadOnlyDictionary<string, FileSnapshotEntry> after = tracker.ReplaceTrackedSnapshotWithCurrent(TestContext.CancellationToken);

		Assert.AreNotEqual(before[longer].ContentFingerprint, after[longer].ContentFingerprint);
		Assert.AreNotEqual(before[touched].ContentFingerprint, after[touched].ContentFingerprint);
	}

	[TestMethod]
	public void CaptureTrackedSnapshot_ForAnEntryAnApplyCommitted_ReusesItsFingerprintToo()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		DateTimeOffset now = DateTimeOffset.UtcNow;
		string path = CreateFile(folder, name: "applied.txt", content: "return 1", writtenAt: now.AddHours(-1));

		FileSnapshotTracker tracker = CreateTracker(folder.Path, new FakeTimeProvider { UtcNow = now });

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		File.WriteAllText(path, "return 2");
		File.SetLastWriteTimeUtc(path, now.AddHours(-2).UtcDateTime);

		tracker.ApplyChanges([new FileChange(path, FileChangeKind.Changed)]);

		ulong appliedFingerprint = tracker.CloneTrackedSnapshot()[path].ContentFingerprint;

		// A same-length rewrite that restores the write time is invisible to the length and time test, so a capture that
		// reuses the applied fingerprint reports it, not the new content.
		File.WriteAllText(path, "return 3");
		File.SetLastWriteTimeUtc(path, now.AddHours(-2).UtcDateTime);

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		Assert.AreEqual(appliedFingerprint, tracker.CloneTrackedSnapshot()[path].ContentFingerprint);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void CaptureTrackedSnapshot_ForAFileWrittenThroughAnOpenHandle_SeesTheChange()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		DateTimeOffset now = DateTimeOffset.UtcNow;
		string path = CreateFile(folder, name: "open.txt", content: "return 1", writtenAt: now.AddHours(-1));

		FileSnapshotTracker tracker = CreateTracker(folder.Path, new FakeTimeProvider { UtcNow = now });

		// The writer stays open and unflushed: the directory enumeration keeps the old length and write time of such a
		// file while a stat of the file reports the current ones.
		using var writer = new FileStream(
			path,
			mode: FileMode.Open,
			access: FileAccess.ReadWrite,
			share: FileShare.ReadWrite | FileShare.Delete,
			bufferSize: 0
		);

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);
		FileSnapshotEntry before = tracker.CloneTrackedSnapshot()[path];

		writer.Seek(0, SeekOrigin.End);
		writer.Write(new byte[1000]);

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);
		FileSnapshotEntry after = tracker.CloneTrackedSnapshot()[path];

		Assert.AreEqual(before.Length + 1000, after.Length);
		Assert.AreNotEqual(before.ContentFingerprint, after.ContentFingerprint);

		// The writer is still open and unflushed, so the directory index is still stale: a third capture must agree with
		// the second and report no further change.
		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		Assert.AreEqual(after, tracker.CloneTrackedSnapshot()[path]);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void CaptureTrackedSnapshot_ForAFileWrittenThroughAnOpenHandleBeforeTheFirstCapture_RecordsTheCurrentMetadata()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		DateTimeOffset now = DateTimeOffset.UtcNow;
		string path = CreateFile(folder, name: "open.txt", content: "return 1", writtenAt: now.AddHours(-1));
		long writtenLength = new FileInfo(path).Length + 1000;

		FileSnapshotTracker tracker = CreateTracker(folder.Path, new FakeTimeProvider { UtcNow = now });

		// The directory index still holds the length of the file before this unflushed write.
		using var writer = new FileStream(
			path,
			mode: FileMode.Open,
			access: FileAccess.ReadWrite,
			share: FileShare.ReadWrite | FileShare.Delete,
			bufferSize: 0
		);

		writer.Seek(0, SeekOrigin.End);
		writer.Write(new byte[1000]);

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);
		FileSnapshotEntry first = tracker.CloneTrackedSnapshot()[path];

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);
		FileSnapshotEntry second = tracker.CloneTrackedSnapshot()[path];

		Assert.AreEqual(writtenLength, first.Length);
		Assert.AreEqual(first, second, "A capture with no change records the same entry as the capture before it.");
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void ReplaceTrackedSnapshotWithCurrent_ForAnUnchangedOldFileOpenedExclusively_KeepsTheEntry()
	{
		using var folder = new TemporaryDirectory("FingerprintReuse_");

		DateTimeOffset now = DateTimeOffset.UtcNow;
		string path = CreateFile(folder, name: "locked.txt", content: "return 1", writtenAt: now.AddHours(-1));

		FileSnapshotTracker tracker = CreateTracker(folder.Path, new FakeTimeProvider { UtcNow = now });

		tracker.CaptureTrackedSnapshot(TestContext.CancellationToken);

		using var exclusive = new FileStream(path, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.None);

		IReadOnlyDictionary<string, FileSnapshotEntry> snapshot = tracker.ReplaceTrackedSnapshotWithCurrent(TestContext.CancellationToken);

		Assert.IsTrue(snapshot.ContainsKey(path), "A reused entry needs no read, so the lock does not drop it.");
	}

	private static string CreateFile(TemporaryDirectory folder, string name, string content, DateTimeOffset writtenAt)
	{
		string path = Path.Combine(folder.Path, name);

		File.WriteAllText(path, content);
		File.SetLastWriteTimeUtc(path, writtenAt.UtcDateTime);

		return LocalPath.Normalize(path);
	}

	private static FileSnapshotEntry HeldEntry(string path, ulong fingerprint)
	{
		var fileInfo = new FileInfo(path);

		return new FileSnapshotEntry(
			IsDirectory: false,
			LastWriteUtcTicks: fileInfo.LastWriteTimeUtc.Ticks,
			Length: fileInfo.Length,
			ContentFingerprint: fingerprint
		);
	}

	private static Dictionary<string, FileSnapshotEntry> Walk(TemporaryDirectory folder, FileSnapshotEntry held, string heldPath)
	{
		var walker = new FileSnapshotWalker(
			rootFolderPath: LocalPath.Normalize(folder.Path),
			watchSpecifications: [new FileWatchSpecification("*.txt", IncludeSubdirectories: true)],
			pathComparison: TestPaths.PathComparison,
			logger: NullLogger.Instance
		);

		var heldSnapshot = new Dictionary<string, FileSnapshotEntry>(TestPaths.PathComparison.Comparer) { [heldPath] = held };

		return walker.Walk(CancellationToken.None, new FingerprintCache(heldSnapshot, s_captureStart));
	}

	private static FileSnapshotTracker CreateTracker(string rootFolderPath, TimeProvider clock) =>
		new(LocalPath.Normalize(rootFolderPath), [new FileWatchSpecification("*.txt", IncludeSubdirectories: true)]) { Clock = clock };

	public required TestContext TestContext { get; set; }
}
