namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>
/// Verifies that a folder is replaced whole, and that a failed replacement leaves the old folder working.
/// </summary>
[TestClass]
public sealed class AtomicFolderReplacerTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static string MakeFolder(string path, string content)
	{
		Directory.CreateDirectory(path);
		File.WriteAllText(Path.Combine(path, "engine.dll"), content);

		return path;
	}

	private static string ReadEngine(string folder) => File.ReadAllText(Path.Combine(folder, "engine.dll"));

	private static AtomicFolderReplaceRequest Request(string staged, string destination, string? backup = null, bool keepBackup = false)
	{
		return new()
		{
			StagedFolderPath = staged,
			DestinationFolderPath = destination,
			BackupFolderPath = backup,
			KeepBackup = keepBackup,
		};
	}

	// A primitive set whose move fails with the exception for the calls the predicate selects, counted from one.
	private static FolderPrimitives FailingMoves(Func<int, bool> fails, Exception exception)
	{
		int calls = 0;

		return new FolderPrimitives
		{
			MoveDirectory = (source, destination) =>
			{
				if (fails(Interlocked.Increment(ref calls)))
					throw exception;

				Directory.Move(source, destination);
			},
		};
	}

	[TestMethod]
	public async Task ReplaceAsync_OfAnExistingFolder_LeavesTheNewContentAndRemovesTheOldFolder()
	{
		using var temp = new TemporaryFolder();

		string destination = MakeFolder(Path.Combine(temp.Path, "engine"), "old");
		string staged = MakeFolder(Path.Combine(temp.Path, "staged"), "new");

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer().ReplaceAsync(Request(staged, destination), Token);

		Assert.AreEqual(AtomicFolderReplaceOutcome.Replaced, result.Outcome);
		Assert.IsNull(result.BackupFolderPath);
		Assert.AreEqual("new", ReadEngine(destination));
		Assert.IsFalse(Directory.Exists(staged));
		Assert.AreEqual(1, Directory.GetFileSystemEntries(temp.Path).Length, "Only the destination is left beside it.");
	}

	[TestMethod]
	public async Task ReplaceAsync_OfAFolderThatDoesNotExist_MovesTheStagedFolderToIt()
	{
		using var temp = new TemporaryFolder();

		string destination = Path.Combine(temp.Path, "engine");
		string staged = MakeFolder(Path.Combine(temp.Path, "staged"), "new");

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer().ReplaceAsync(Request(staged, destination), Token);

		Assert.AreEqual(AtomicFolderReplaceOutcome.Replaced, result.Outcome);
		Assert.AreEqual("new", ReadEngine(destination));
	}

	[TestMethod]
	public async Task ReplaceAsync_WithKeepBackup_LeavesTheOldFolderAtTheBackupPath()
	{
		using var temp = new TemporaryFolder();

		string destination = MakeFolder(Path.Combine(temp.Path, "engine"), "old");
		string staged = MakeFolder(Path.Combine(temp.Path, "staged"), "new");
		string backup = Path.Combine(temp.Path, "engine.previous");

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer().ReplaceAsync(
			Request(staged, destination, backup, keepBackup: true),
			Token
		);

		Assert.AreEqual(AtomicFolderReplaceOutcome.Replaced, result.Outcome);
		Assert.AreEqual(backup, result.BackupFolderPath);
		Assert.AreEqual("old", ReadEngine(backup));
		Assert.AreEqual("new", ReadEngine(destination));
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenTheStagedFolderIsMissing_FailsAndLeavesTheDestination()
	{
		using var temp = new TemporaryFolder();
		string destination = MakeFolder(Path.Combine(temp.Path, "engine"), "old");

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer().ReplaceAsync(
			Request(Path.Combine(temp.Path, "missing"), destination),
			Token
		);

		Assert.AreEqual(AtomicFolderReplaceOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<DirectoryNotFoundException>(result.Exception);
		Assert.AreEqual("old", ReadEngine(destination));
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenTheStagedFolderCannotBeMovedIn_PutsTheOldFolderBack()
	{
		using var temp = new TemporaryFolder();

		string destination = MakeFolder(Path.Combine(temp.Path, "engine"), "old");
		string staged = MakeFolder(Path.Combine(temp.Path, "staged"), "new");

		var refusal = new IOException("The staged folder is held.");

		// The first move sets the old folder aside, the second refuses the staged folder, and the third puts the old folder back.
		FolderPrimitives primitives = FailingMoves(call => call == 2, refusal);

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer(primitives).ReplaceAsync(Request(staged, destination), Token);

		Assert.AreEqual(AtomicFolderReplaceOutcome.RolledBack, result.Outcome);
		Assert.AreSame(refusal, result.Exception);
		Assert.AreEqual("old", ReadEngine(destination), "The old folder works as it did.");
		Assert.AreEqual("new", ReadEngine(staged), "The staged folder is where the caller left it.");
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenTheOldFolderCannotBePutBack_NamesTheFolderThatHoldsIt()
	{
		using var temp = new TemporaryFolder();

		string destination = MakeFolder(Path.Combine(temp.Path, "engine"), "old");
		string staged = MakeFolder(Path.Combine(temp.Path, "staged"), "new");
		string backup = Path.Combine(temp.Path, "engine.previous");

		FolderPrimitives primitives = FailingMoves(call => call >= 2, new IOException("held"));

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer(primitives).ReplaceAsync(Request(staged, destination, backup), Token);

		Assert.AreEqual(AtomicFolderReplaceOutcome.RollbackFailed, result.Outcome);
		Assert.AreEqual(backup, result.BackupFolderPath);
		Assert.AreEqual("old", ReadEngine(backup));
		Assert.IsInstanceOfType<AggregateException>(result.Exception);
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenTheOldFolderCannotBeMovedAside_FailsAndLeavesBothFolders()
	{
		using var temp = new TemporaryFolder();

		string destination = MakeFolder(Path.Combine(temp.Path, "engine"), "old");
		string staged = MakeFolder(Path.Combine(temp.Path, "staged"), "new");

		FolderPrimitives primitives = FailingMoves(_ => true, new UnauthorizedAccessException("A process works in the folder."));

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer(primitives).ReplaceAsync(Request(staged, destination), Token);

		Assert.AreEqual(AtomicFolderReplaceOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<UnauthorizedAccessException>(result.Exception);
		Assert.AreEqual("old", ReadEngine(destination));
		Assert.AreEqual("new", ReadEngine(staged));
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenAMoveHitsASharingViolationOnce_RunsItAgain()
	{
		using var temp = new TemporaryFolder();

		string destination = MakeFolder(Path.Combine(temp.Path, "engine"), "old");
		string staged = MakeFolder(Path.Combine(temp.Path, "staged"), "new");

		var sharing = new IOException("A scanner holds the folder.") { HResult = unchecked((int)0x80070020) };

		FolderPrimitives primitives = FailingMoves(call => call == 1, sharing);

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer(primitives).ReplaceAsync(Request(staged, destination), Token);

		Assert.AreEqual(AtomicFolderReplaceOutcome.Replaced, result.Outcome);
		Assert.AreEqual("new", ReadEngine(destination));
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenTheOldFolderCannotBeDeleted_StillReplacesAndNamesTheLeftover()
	{
		using var temp = new TemporaryFolder();

		string destination = MakeFolder(Path.Combine(temp.Path, "engine"), "old");
		string staged = MakeFolder(Path.Combine(temp.Path, "staged"), "new");
		string backup = Path.Combine(temp.Path, "engine.previous");

		var refusal = new IOException("held");

		var primitives = new FolderPrimitives { DeleteDirectory = _ => throw refusal };

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer(primitives).ReplaceAsync(Request(staged, destination, backup), Token);

		Assert.AreEqual(AtomicFolderReplaceOutcome.Replaced, result.Outcome);
		Assert.AreSame(refusal, result.Exception);
		Assert.AreEqual(backup, result.BackupFolderPath);
		Assert.AreEqual("new", ReadEngine(destination));
	}

	[TestMethod]
	public async Task ReplaceAsync_WithATokenCanceledBeforeTheCall_ChangesNothing()
	{
		using var temp = new TemporaryFolder();

		string destination = MakeFolder(Path.Combine(temp.Path, "engine"), "old");
		string staged = MakeFolder(Path.Combine(temp.Path, "staged"), "new");

		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer().ReplaceAsync(Request(staged, destination), canceled.Token);

		Assert.AreEqual(AtomicFolderReplaceOutcome.Canceled, result.Outcome);
		Assert.AreEqual("old", ReadEngine(destination));
		Assert.AreEqual("new", ReadEngine(staged));
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenAProcessHoldsAFileOfTheDestination_FailsLeavesTheOldFolderAndTheHolderIsNamed()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows refuses to move a folder that holds an open file.");

		using var temp = new TemporaryFolder();

		string destination = MakeFolder(Path.Combine(temp.Path, "engine"), "old");
		string staged = MakeFolder(Path.Combine(temp.Path, "staged"), "new");

		using var held = new FileStream(
			path: Path.Combine(destination, "engine.dll"),
			mode: FileMode.Open,
			access: FileAccess.Read,
			share: FileShare.Read
		);

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer().ReplaceAsync(Request(staged, destination), Token);

		Assert.AreEqual(AtomicFolderReplaceOutcome.Failed, result.Outcome);
		Assert.AreEqual("old", ReadEngine(destination));
		Assert.AreEqual("new", ReadEngine(staged));
		Assert.IsTrue(FileHolderLocator.Find(destination).Any(holder => holder.ProcessId == Environment.ProcessId));
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenTheStagedFolderIsTheDestination_Throws()
	{
		using var temp = new TemporaryFolder();
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => new AtomicFolderReplacer().ReplaceAsync(Request(temp.Path, temp.Path), Token));
	}

	[TestMethod]
	public async Task ReplaceAsync_PathsThatDifferOnlyInCase_AreTheSameFolderUnderAComparisonThatIgnoresCase()
	{
		using var temp = new TemporaryFolder();
		var primitives = new FolderPrimitives { PathComparison = StringComparison.OrdinalIgnoreCase };

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			new AtomicFolderReplacer(primitives).ReplaceAsync(Request(Path.Combine(temp.Path, "Engine"), Path.Combine(temp.Path, "engine")), Token)
		);
	}

	[TestMethod]
	public async Task ReplaceAsync_PathsThatDifferOnlyInCase_AreTwoFoldersUnderAnOrdinalComparison()
	{
		using var temp = new TemporaryFolder();
		List<string> moved = [];

		var primitives = new FolderPrimitives
		{
			PathComparison = StringComparison.Ordinal,
			DirectoryExists = static _ => true,
			MoveDirectory = (source, destination) => moved.Add($"{Path.GetFileName(source)}>{Path.GetFileName(destination)}"),
			DeleteDirectory = static _ => { },
		};

		AtomicFolderReplaceResult result = await new AtomicFolderReplacer(primitives).ReplaceAsync(
			Request(Path.Combine(temp.Path, "Engine"), Path.Combine(temp.Path, "engine"), backup: Path.Combine(temp.Path, "backup")),
			Token
		);

		Assert.AreEqual(AtomicFolderReplaceOutcome.Replaced, result.Outcome);
		Assert.AreSequenceEqual(["engine>backup", "Engine>engine"], [.. moved]);
	}

	[TestMethod]
	public void FolderPrimitives_Default_IgnoresCaseOnlyWhereTheFileSystemDoes() =>
		Assert.AreEqual(
			OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal,
			FolderPrimitives.Default.PathComparison
		);

	[TestMethod]
	public void GetStagedFolderPath_NamesAHiddenUniqueSiblingOfTheDestination()
	{
		using var temp = new TemporaryFolder();
		string destination = Path.Combine(temp.Path, "engine");

		string first = AtomicFolderReplacer.GetStagedFolderPath(destination);
		string second = AtomicFolderReplacer.GetStagedFolderPath(destination + Path.DirectorySeparatorChar);

		Assert.AreEqual(temp.Path, Path.GetDirectoryName(first));
		Assert.StartsWith(".engine.", Path.GetFileName(first));

		Assert.EndsWith(".staged", first);
		Assert.AreNotEqual(first, second);
	}

	[TestMethod]
	public void GetStagedFolderPath_OfAVolumeRootOrABlankPath_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => AtomicFolderReplacer.GetStagedFolderPath(Path.GetPathRoot(Path.GetTempPath())!));
		Assert.ThrowsExactly<ArgumentException>(() => AtomicFolderReplacer.GetStagedFolderPath(" "));
	}
}
