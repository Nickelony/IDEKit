namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class LockedFileGateTests
{
	private static readonly TimeSpan s_maxWait = TimeSpan.FromSeconds(2);

	private static readonly string s_first = Path.Combine(Path.GetTempPath(), "gate-tests", "first.ext");
	private static readonly string s_second = Path.Combine(Path.GetTempPath(), "gate-tests", "second.ext");
	private static readonly string s_third = Path.Combine(Path.GetTempPath(), "gate-tests", "third.ext");

	private sealed class GateTestHost
	{
		internal GateTestHost() => Gate = new LockedFileGate(s_maxWait, timeProvider: Time, isLocked: path => LockedPaths.Contains(path));

		internal FakeTimeProvider Time { get; } = new();

		internal HashSet<string> LockedPaths { get; } = [];

		internal LockedFileGate Gate { get; }

		internal (FileChangeBatch Ready, FileChangeBatch Held) Split(params FileChange[] changes) => Gate.Split(new FileChangeBatch(changes));
	}

	private static FileChange Changed(string path) => new(path, FileChangeKind.Changed);

	[TestMethod]
	public void Split_WhenNoFileIsLocked_ReadiesEveryChange()
	{
		var host = new GateTestHost();

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(Changed(s_first), new FileChange(s_second, FileChangeKind.Created));

		Assert.AreEqual(2, ready.Count);
		Assert.IsEmpty(ready.LockedChanges);
		Assert.AreEqual(0, held.Count);
	}

	[TestMethod]
	public void Split_WhenAFileIsLocked_HoldsItAndReadiesTheOthers()
	{
		var host = new GateTestHost();
		host.LockedPaths.Add(s_first);

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(Changed(s_first), Changed(s_second));

		Assert.AreEqual(Changed(s_second), Assert.ContainsSingle(ready.Changes));
		Assert.IsEmpty(ready.LockedChanges);
		Assert.AreEqual(Changed(s_first), Assert.ContainsSingle(held.Changes));
	}

	[TestMethod]
	public void Split_WhenTheFileOpensBeforeTheWaitRunsOut_ReadiesIt()
	{
		var host = new GateTestHost();
		host.LockedPaths.Add(s_first);

		host.Split(Changed(s_first));
		host.Time.Advance(s_maxWait / 2);
		host.LockedPaths.Clear();

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(Changed(s_first));

		Assert.AreEqual(Changed(s_first), Assert.ContainsSingle(ready.Changes));
		Assert.IsEmpty(ready.LockedChanges);
		Assert.AreEqual(0, held.Count);
	}

	[TestMethod]
	public void Split_WhenTheFileStaysLockedForTheWholeWait_DeliversItInChangesAndNamesItLockedOnce()
	{
		var host = new GateTestHost();
		host.LockedPaths.Add(s_first);

		host.Split(Changed(s_first));
		host.Time.Advance(s_maxWait - TimeSpan.FromMilliseconds(1));

		Assert.AreEqual(Changed(s_first), Assert.ContainsSingle(host.Split(Changed(s_first)).Held.Changes));

		host.Time.Advance(TimeSpan.FromMilliseconds(1));

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(Changed(s_first));

		Assert.AreEqual(Changed(s_first), Assert.ContainsSingle(ready.Changes));
		Assert.AreEqual(Changed(s_first), Assert.ContainsSingle(ready.LockedChanges));
		Assert.AreEqual(0, held.Count);
	}

	[TestMethod]
	public void Split_WithAnExpiredFileAmongReadyOnes_DeliversEveryChangeInTheOrderOfTheBatchAndNamesOnlyTheExpiredOneLocked()
	{
		var host = new GateTestHost();
		host.LockedPaths.Add(s_first);

		FileChange created = new(s_second, FileChangeKind.Created);

		host.Split(Changed(s_first));
		host.Time.Advance(s_maxWait);

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(created, Changed(s_first), new FileChange(s_third, FileChangeKind.Deleted));

		Assert.AreSequenceEqual([created, Changed(s_first), new FileChange(s_third, FileChangeKind.Deleted)], [.. ready.Changes]);
		Assert.AreEqual(Changed(s_first), Assert.ContainsSingle(ready.LockedChanges));
		Assert.AreEqual(0, held.Count);
	}

	[TestMethod]
	public void Split_AfterAFileExpired_StartsANewWaitForItsNextChange()
	{
		var host = new GateTestHost();
		host.LockedPaths.Add(s_first);

		host.Split(Changed(s_first));
		host.Time.Advance(s_maxWait);

		Assert.ContainsSingle(host.Split(Changed(s_first)).Ready.LockedChanges);

		Assert.AreEqual(Changed(s_first), Assert.ContainsSingle(host.Split(Changed(s_first)).Held.Changes));
	}

	[TestMethod]
	public void Split_ForAChangeThatArrivesWhileTheFileIsHeld_DoesNotRestartTheWait()
	{
		var host = new GateTestHost();
		host.LockedPaths.Add(s_first);

		host.Split(Changed(s_first));
		host.Time.Advance(s_maxWait - TimeSpan.FromMilliseconds(100));
		host.Split(Changed(s_first));
		host.Time.Advance(TimeSpan.FromMilliseconds(100));

		Assert.ContainsSingle(host.Split(Changed(s_first)).Ready.LockedChanges);
	}

	[TestMethod]
	public void Split_ForTheSamePathTwice_ProbesItOnceAndTreatsBothChangesAlike()
	{
		int probes = 0;

		var gate = new LockedFileGate(
			s_maxWait,

			isLocked: _ =>
			{
				probes++;
				return true;
			}
		);

		(FileChangeBatch ready, FileChangeBatch held) = gate.Split(
			new FileChangeBatch([new FileChange(s_first, FileChangeKind.Deleted), Changed(s_first), Changed(s_first)])
		);

		Assert.AreEqual(1, probes);
		Assert.AreEqual(new FileChange(s_first, FileChangeKind.Deleted), Assert.ContainsSingle(ready.Changes));
		Assert.AreEqual(2, held.Count);
	}

	[TestMethod]
	public void Split_ForADeletedFile_NeverProbesItAndForgetsItsWait()
	{
		var host = new GateTestHost();
		host.LockedPaths.Add(s_first);

		host.Split(Changed(s_first));
		host.Time.Advance(s_maxWait);

		(FileChangeBatch ready, _) = host.Split(new FileChange(s_first, FileChangeKind.Deleted));

		Assert.AreEqual(new FileChange(s_first, FileChangeKind.Deleted), Assert.ContainsSingle(ready.Changes));

		// The deletion cleared the wait, so a later change of a file that is locked again starts a new one.
		Assert.AreEqual(Changed(s_first), Assert.ContainsSingle(host.Split(Changed(s_first)).Held.Changes));
	}

	[TestMethod]
	public void Split_ForALockedChangeFollowedByADeletionOfTheSamePath_DropsTheChange()
	{
		var host = new GateTestHost();
		host.LockedPaths.Add(s_first);

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(Changed(s_first), new FileChange(s_first, FileChangeKind.Deleted));

		Assert.AreEqual(new FileChange(s_first, FileChangeKind.Deleted), Assert.ContainsSingle(ready.Changes));
		Assert.IsEmpty(ready.LockedChanges);
		Assert.AreEqual(0, held.Count);
	}

	[TestMethod]
	public void Split_ForADeletionFollowedByALockedCreation_DeliversTheDeletionAndHoldsTheCreation()
	{
		var host = new GateTestHost();
		host.LockedPaths.Add(s_first);

		FileChange creation = new(s_first, FileChangeKind.Created);

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(new FileChange(s_first, FileChangeKind.Deleted), creation);

		Assert.AreEqual(new FileChange(s_first, FileChangeKind.Deleted), Assert.ContainsSingle(ready.Changes));
		Assert.AreEqual(creation, Assert.ContainsSingle(held.Changes));
	}

	[TestMethod]
	public void Split_UnderACaseInsensitivePolicy_TreatsPathsThatDifferInCaseAsOneFile()
	{
		var time = new FakeTimeProvider();

		var gate = new LockedFileGate(
			maxWait: s_maxWait,
			pathComparison: LocalPathComparisonPolicy.CaseInsensitive,
			timeProvider: time,
			isLocked: _ => true
		);

		gate.Split(new FileChangeBatch([Changed(s_first)]));
		time.Advance(s_maxWait);

		Assert.ContainsSingle(gate.Split(new FileChangeBatch([Changed(s_first.ToUpperInvariant())])).Ready.LockedChanges);
	}

	[TestMethod]
	public void Split_UnderACaseSensitivePolicy_TreatsPathsThatDifferInCaseAsTwoFiles()
	{
		var time = new FakeTimeProvider();

		var gate = new LockedFileGate(
			maxWait: s_maxWait,
			pathComparison: LocalPathComparisonPolicy.CaseSensitive,
			timeProvider: time,
			isLocked: _ => true
		);

		gate.Split(new FileChangeBatch([Changed(s_first)]));
		time.Advance(s_maxWait);

		Assert.ContainsSingle(gate.Split(new FileChangeBatch([Changed(s_first.ToUpperInvariant())])).Held.Changes);
	}

	[TestMethod]
	public void Split_WhenTheNewFileOfARenameIsLocked_DeliversTheDeleteOfTheOldPathAndHoldsTheCreateOfTheNewPath()
	{
		var host = new GateTestHost();

		host.LockedPaths.Add(s_second);

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(new FileChange(s_second, FileChangeKind.Renamed, s_first));

		Assert.AreEqual(new FileChange(s_first, FileChangeKind.Deleted), Assert.ContainsSingle(ready.Changes));
		Assert.AreEqual(new FileChange(s_second, FileChangeKind.Created), Assert.ContainsSingle(held.Changes));
	}

	[TestMethod]
	public void Split_WhenTheNewFileOfARenameOpens_DeliversTheRename()
	{
		var host = new GateTestHost();
		var renamed = new FileChange(s_second, FileChangeKind.Renamed, s_first);

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(renamed);

		Assert.AreEqual(renamed, Assert.ContainsSingle(ready.Changes));
		Assert.AreEqual(0, held.Count);
	}

	[TestMethod]
	public void Split_ForARenameThatADeleteAndACreateOfTheNewPathFollow_DoesNotLoseTheDeleteOfTheOldPath()
	{
		var host = new GateTestHost();

		host.LockedPaths.Add(s_second);

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(
			new FileChange(s_second, FileChangeKind.Renamed, s_first),
			new FileChange(s_second, FileChangeKind.Deleted),
			new FileChange(s_second, FileChangeKind.Created)
		);

		Assert.AreSequenceEqual([new FileChange(s_first, FileChangeKind.Deleted), new FileChange(s_second, FileChangeKind.Deleted)], [.. ready.Changes]);
		Assert.AreEqual(new FileChange(s_second, FileChangeKind.Created), Assert.ContainsSingle(held.Changes));
	}

	[TestMethod]
	public void Split_ForARenameThatACreateOfTheOldPathFollows_KeepsTheOrderOfTheOldPath()
	{
		var host = new GateTestHost();

		host.LockedPaths.Add(s_second);

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(
			new FileChange(s_second, FileChangeKind.Renamed, s_first),
			new FileChange(s_first, FileChangeKind.Created)
		);

		Assert.AreSequenceEqual([new FileChange(s_first, FileChangeKind.Deleted), new FileChange(s_first, FileChangeKind.Created)], [.. ready.Changes]);
		Assert.AreEqual(new FileChange(s_second, FileChangeKind.Created), Assert.ContainsSingle(held.Changes));
	}

	[TestMethod]
	public void Split_ForARenameWhoseOldPathWasHeld_SplitsItAndForgetsTheWait()
	{
		var host = new GateTestHost();

		host.LockedPaths.Add(s_first);
		host.Split(Changed(s_first));
		host.LockedPaths.Clear();

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(new FileChange(s_second, FileChangeKind.Renamed, s_first));

		Assert.AreSequenceEqual([new FileChange(s_first, FileChangeKind.Deleted), new FileChange(s_second, FileChangeKind.Created)], [.. ready.Changes]);
		Assert.AreEqual(0, held.Count);
	}

	[TestMethod]
	public void Split_WhenAFileMovesAway_ForgetsTheWaitOfItsOldPath()
	{
		var host = new GateTestHost();

		host.LockedPaths.Add(s_first);
		host.Split(Changed(s_first));
		host.Time.Advance(s_maxWait * 3 / 4);

		// The held file moves away, and a new file takes its name and is locked as well.
		host.LockedPaths.Clear();
		host.Split(new FileChange(s_second, FileChangeKind.Renamed, s_first));
		host.LockedPaths.Add(s_first);
		host.Time.Advance(s_maxWait / 2);

		(FileChangeBatch ready, FileChangeBatch held) = host.Split(Changed(s_first));

		Assert.AreEqual(0, ready.Count);
		Assert.AreEqual(Changed(s_first), Assert.ContainsSingle(held.Changes));
	}
}
