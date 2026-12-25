namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>Covers that a service runs one operation at a time and makes its undo wait for it.</summary>
[TestClass]
public sealed class FileOperationServiceSerializationTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly GatedParticipant _participant = new();

	public required TestContext TestContext { get; set; }

	private FileOperationService CreateService(IWritableFileTreeFileSystem? fileSystem = null) =>
		new(fileSystem: fileSystem ?? _tree, namePolicy: FileNamePolicy.Windows, participants: [_participant]);

	private Task<FileOperationResult> CreateFileAsync(FileOperationService service, string name, CancellationToken cancellationToken) =>
		service.CreateAsync(parentFolderPath: _tree.Root, rawInput: name, isFolder: false, cancellationToken: cancellationToken);

	[TestMethod]
	public async Task TwoOperations_AreNeverInsideTheParticipantsAtOnce()
	{
		FileOperationService service = CreateService();

		_participant.Hold();

		Task<FileOperationResult> first = CreateFileAsync(service, "a.txt", TestContext.CancellationToken);

		await TestPolling.UntilAsync(() => _participant.Entered.Contains("CreateFile a.txt"), TestPolling.DefaultTimeout);

		Task<FileOperationResult> second = CreateFileAsync(service, "b.txt", TestContext.CancellationToken);

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		Assert.DoesNotContain("CreateFile b.txt", _participant.Entered, "The second operation waits for the first to end.");

		_participant.Release();

		FileOperationResult[] results = await Task.WhenAll(first, second);

		Assert.IsTrue(results.All(result => result.Succeeded));
		Assert.AreEqual(1, _participant.MaxActive);
		Assert.AreSequenceEqual(["a.txt", "b.txt"], [.. _tree.Paths()]);
		Assert.AreSequenceEqual(["Create b.txt", "Create a.txt"], [.. service.History.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task TheEntryOfAnOperation_IsRecordedBeforeTheNextOperationStarts()
	{
		FileOperationService service = CreateService();

		_participant.Hold();

		Task<FileOperationResult> first = CreateFileAsync(service, "a.txt", TestContext.CancellationToken);

		await TestPolling.UntilAsync(() => _participant.Entered.Contains("CreateFile a.txt"), TestPolling.DefaultTimeout);

		Task<FileOperationResult> second = CreateFileAsync(service, "b.txt", TestContext.CancellationToken);

		bool secondEnteredWhileTheFirstWasBeingRecorded = false;
		int armed = 1;

		// The history raises Changed on the thread that records the entry. While this handler sleeps, the run is still held when the
		// entry is recorded inside it, and the second operation, which waits for the run, has not reached the participants.
		service.History.Changed += (_, _) =>
		{
			if (Interlocked.Exchange(ref armed, 0) == 0)
				return;

			Thread.Sleep(TestPolling.AbsenceWindow);

			secondEnteredWhileTheFirstWasBeingRecorded = _participant.Entered.Contains("CreateFile b.txt");
		};

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		_participant.Release();

		_ = await Task.WhenAll(first, second);

		Assert.IsFalse(secondEnteredWhileTheFirstWasBeingRecorded, "The entry is recorded while the run is held.");
		Assert.AreSequenceEqual(["Create b.txt", "Create a.txt"], [.. service.History.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task TheRedoOfACopy_RefreshesItsSnapshotBeforeAHandlerOfTheEventCanChangeTheCopy()
	{
		FileOperationService service = CreateService();

		_ = _tree.AddFile("src/a.txt");

		FileOperationResult copy = await service.TransferAsync(
			sourcePaths: [_tree.PathOf("src")],
			destinationFolderPath: _tree.AddFolder("dst"),
			mode: FileTransferMode.Copy,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsTrue(copy.Succeeded);
		Assert.AreEqual(UndoOutcome.Applied, (await service.History.UndoAsync(TestContext.CancellationToken)).Outcome);

		int armed = 1;

		// A handler of the host reacts to the redone copy by adding a file to it, as an editor that reformats it would.
		service.FoldersChanged += (_, _) =>
		{
			if (Interlocked.Exchange(ref armed, 0) == 1)
				_ = _tree.AddFile("dst/src/added.txt");
		};

		Assert.AreEqual(UndoOutcome.Applied, (await service.History.RedoAsync(TestContext.CancellationToken)).Outcome);

		UndoResult undo = await service.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, "The snapshot of the redone copy was taken before the handler added a file.");
		Assert.Contains("dst/src/added.txt", _tree.Paths());
	}

	[TestMethod]
	public async Task AnUndo_WaitsForTheOperationInProgress()
	{
		FileOperationService service = CreateService();

		_ = await CreateFileAsync(service, "a.txt", TestContext.CancellationToken);

		_participant.ForgetEntered();
		_participant.Hold();

		Task<FileOperationResult> held = CreateFileAsync(service, "b.txt", TestContext.CancellationToken);

		await TestPolling.UntilAsync(() => _participant.Entered.Contains("CreateFile b.txt"), TestPolling.DefaultTimeout);

		Task<UndoResult> undo = service.History.UndoAsync(TestContext.CancellationToken).AsTask();

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		Assert.DoesNotContain("Delete a.txt", _participant.Entered, "The undo waits for the operation that runs.");
		Assert.IsFalse(undo.IsCompleted);

		_participant.Release();

		_ = await held;

		Assert.AreEqual(UndoOutcome.Applied, (await undo).Outcome);
		Assert.AreEqual(1, _participant.MaxActive);
		Assert.AreSequenceEqual(["b.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task AnUndoOfACopy_IsCheckedAgainWhenItsTurnComes_AndRefusesWhatTheOperationBeforeItPutIntoTheCopy()
	{
		FileOperationService service = CreateService();

		_ = _tree.AddFile("src/a.txt");

		string precious = _tree.AddFile("precious.txt");
		string copiedFolder = _tree.PathOf("dst/src");

		FileOperationResult copy = await service.TransferAsync(
			sourcePaths: [_tree.PathOf("src")],
			destinationFolderPath: _tree.AddFolder("dst"),
			mode: FileTransferMode.Copy,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsTrue(copy.Succeeded);

		_participant.ForgetEntered();
		_participant.Hold();

		// The move is held in its participant, so the undo of the copy finds the copy unchanged when the history checks it.
		Task<FileOperationResult> move = service.TransferAsync(
			sourcePaths: [precious],
			destinationFolderPath: copiedFolder,
			mode: FileTransferMode.Move,
			cancellationToken: TestContext.CancellationToken
		);

		await TestPolling.UntilAsync(() => _participant.Entered.Contains("Move precious.txt"), TestPolling.DefaultTimeout);

		Task<UndoResult> undo = service.History.UndoAsync(TestContext.CancellationToken).AsTask();

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		_participant.Release();

		Assert.IsTrue((await move).Succeeded);

		UndoResult undone = await undo;

		Assert.Contains("dst/src/precious.txt", _tree.Paths(), "The undo of the copy must not delete what the move put into it.");
		Assert.Contains("dst/src/a.txt", _tree.Paths());

		Assert.AreEqual(UndoOutcome.Refused, undone.Outcome, "The undo is checked again when its turn comes, and the copy has changed.");
		Assert.IsTrue(service.History.CanUndo, "A refused undo keeps its entry.");
	}

	// The undo of the running operation brings the file back, so the step of the other author must outlive its refusal.
	[TestMethod]
	[DataRow(false, DisplayName = "The operation has not moved the file yet")]
	[DataRow(true, DisplayName = "The operation has moved the file")]
	public async Task AnUndoOfAFileThatTheRunningOperationMovesAway_StaysInTheHistory(bool isMoved)
	{
		FileOperationService service = CreateService();

		string original = _tree.AddFile("a.txt");
		string folder = _tree.AddFolder("sub");

		_ = await service.RenameAsync(original, "b.txt", author: "ada", TestContext.CancellationToken);

		_participant.ForgetEntered();
		_participant.Hold(afterTheStep: isMoved);

		Task<FileOperationResult> move = service.TransferAsync(
			sourcePaths: [_tree.PathOf("b.txt")],
			destinationFolderPath: folder,
			mode: FileTransferMode.Move,
			author: "grace",
			cancellationToken: TestContext.CancellationToken
		);

		await TestPolling.UntilAsync(() => _participant.IsWaiting, TestPolling.DefaultTimeout);

		Task<UndoResult> undo = service.History.ForAuthor("ada").UndoAsync(TestContext.CancellationToken).AsTask();

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		_participant.Release();

		Assert.IsTrue((await move).Succeeded);
		Assert.AreEqual(UndoOutcome.Refused, (await undo).Outcome);

		Assert.AreEqual(UndoOutcome.Applied, (await service.History.ForAuthor("grace").UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await service.History.ForAuthor("ada").UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.Contains("a.txt", _tree.Paths());
	}

	[TestMethod]
	public async Task AnOperationThatWaits_EndsAsCanceledWhenItsTokenIsCanceledAndNeverReachesTheParticipants()
	{
		FileOperationService service = CreateService();

		_participant.Hold();

		Task<FileOperationResult> first = CreateFileAsync(service, "a.txt", TestContext.CancellationToken);

		await TestPolling.UntilAsync(() => _participant.Entered.Contains("CreateFile a.txt"), TestPolling.DefaultTimeout);

		using var source = new CancellationTokenSource();

		Task<FileOperationResult> second = CreateFileAsync(service, "b.txt", source.Token);

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);
		await source.CancelAsync();

		FileOperationResult canceled = await second.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken);

		Assert.AreEqual(FileOperationOutcome.Canceled, canceled.Outcome);
		Assert.IsEmpty(canceled.CompletedSteps);
		Assert.DoesNotContain("CreateFile b.txt", _participant.Entered, "A canceled wait never starts the operation.");
		Assert.IsFalse(first.IsCompleted);

		_participant.Release();

		Assert.IsTrue((await first).Succeeded);
		Assert.AreSequenceEqual(["a.txt"], [.. _tree.Paths()]);
		Assert.AreSequenceEqual(["Create a.txt"], [.. service.History.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task AnOperationThatFaults_ReleasesTheRunForTheNext()
	{
		var failing = new ThrowingFileSystem(_tree);
		FileOperationService service = CreateService(failing);

		FileOperationResult failed = await CreateFileAsync(service, "a.txt", TestContext.CancellationToken);

		Assert.AreEqual(FileOperationOutcome.Failed, failed.Outcome);

		failing.IsThrowing = false;

		FileOperationResult next = await CreateFileAsync(service, "b.txt", TestContext.CancellationToken)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken);

		Assert.IsTrue(next.Succeeded);
		Assert.AreSequenceEqual(["b.txt"], [.. _tree.Paths()]);
	}

	private sealed class GatedParticipant : IFileOperationParticipant
	{
		private readonly object _syncRoot = new();
		private readonly List<string> _entered = [];
		private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private volatile bool _isHeld;
		private volatile bool _isHeldAfterTheStep;
		private volatile bool _isWaiting;
		private int _active;
		private int _maxActive;

		public int MaxActive
		{
			get
			{
				lock (_syncRoot)
					return _maxActive;
			}
		}

		public IReadOnlyList<string> Entered
		{
			get
			{
				lock (_syncRoot)
					return [.. _entered];
			}
		}

		public bool IsWaiting => _isWaiting;

		public void Hold(bool afterTheStep = false)
		{
			_isHeld = !afterTheStep;
			_isHeldAfterTheStep = afterTheStep;
		}

		public void Release() => _ = _release.TrySetResult();

		public void ForgetEntered()
		{
			lock (_syncRoot)
				_entered.Clear();
		}

		public async ValueTask<string?> PrepareAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
		{
			lock (_syncRoot)
			{
				_active++;
				_entered.Add($"{operationStep.Kind} {Path.GetFileName(operationStep.TargetPath)}");

				_maxActive = Math.Max(_maxActive, _active);
			}

			if (_isHeld)
				await WaitAsync(cancellationToken).ConfigureAwait(false);

			return null;
		}

		public async ValueTask CompleteAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
		{
			if (_isHeldAfterTheStep)
				await WaitAsync(cancellationToken).ConfigureAwait(false);

			Leave();
		}

		public ValueTask RollbackAsync(FileOperationStep operationStep, Exception failure, CancellationToken cancellationToken)
		{
			Leave();
			return ValueTask.CompletedTask;
		}

		private async Task WaitAsync(CancellationToken cancellationToken)
		{
			_isWaiting = true;
			await _release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		private void Leave()
		{
			lock (_syncRoot)
				_active--;
		}
	}

	private sealed class ThrowingFileSystem(IWritableFileTreeFileSystem inner) : WritableFileTreeFileSystemDecorator(inner)
	{
		public bool IsThrowing { get; set; } = true;

		public override void CreateFile(string path)
		{
			if (IsThrowing)
				throw new InvalidOperationException("The file system broke.");

			base.CreateFile(path);
		}
	}
}
