namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileOperationRunnerTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly List<string> _journal = [];

	private FileOperationPlan PlanCreate(string input) =>
		new FileOperationPlanner(_tree, FileNamePolicy.Windows).PlanCreate(_tree.Root, input, isFolder: false);

	[TestMethod]
	public async Task RunAsync_RunsEveryStepInOrderAndReportsTheChangedFolders()
	{
		FileOperationRunner executor = new(_tree);

		FileOperationResult result = await executor.RunAsync(PlanCreate("a/b/c.txt"), CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome);
		CollectionAssert.AreEqual(new[] { "create-folder a", "create-folder a/b", "create-file a/b/c.txt" }, _tree.Log);

		Assert.HasCount(3, result.CompletedSteps);
		Assert.IsTrue(result.ChangedFolders.Contains(_tree.Root, LocalPathComparisonPolicy.CaseInsensitive.Comparer));
		Assert.IsTrue(result.ChangedFolders.Contains(_tree.PathOf("a/b"), LocalPathComparisonPolicy.CaseInsensitive.Comparer));

		CollectionAssert.AreEqual(new[] { _tree.PathOf("a/b/c.txt") }, result.ResultPaths.ToArray());
	}

	[TestMethod]
	public async Task RunAsync_OfARefusedPlan_ChangesNothing()
	{
		FileOperationPlan plan = PlanCreate("/bad");

		FileOperationResult result = await new FileOperationRunner(_tree).RunAsync(plan, CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Refused, result.Outcome);
		Assert.IsEmpty(_tree.Log);
		Assert.IsNotNull(result.Message);
	}

	[TestMethod]
	public async Task RunAsync_StopsAtTheFirstFailureAndReportsAPartialOutcome()
	{
		_tree.FailWhen = (verb, path) => verb == "create-file";

		FileOperationResult result = await new FileOperationRunner(_tree).RunAsync(PlanCreate("a/b/c.txt"), CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Partial, result.Outcome);
		Assert.HasCount(2, result.CompletedSteps);

		StringAssert.Contains(result.Message, "create-file failed");
		Assert.IsEmpty(result.ResultPaths);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheFirstStepFails_ReportsFailed()
	{
		_tree.FailWhen = (verb, path) => true;

		FileOperationResult result = await new FileOperationRunner(_tree).RunAsync(PlanCreate("a.txt"), CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Failed, result.Outcome);
		Assert.IsEmpty(result.CompletedSteps);
	}

	[TestMethod]
	public async Task RunAsync_ShowsEachStepToTheParticipantsBeforeAndAfterInRegistrationOrder()
	{
		RecordingParticipant first = new("first", _journal);
		RecordingParticipant second = new("second", _journal);

		_ = await new FileOperationRunner(_tree, [first, second]).RunAsync(PlanCreate("a/b.txt"), CancellationToken.None);

		CollectionAssert.AreEqual(
			new[]
			{
				"first prepare CreateFolder a",
				"second prepare CreateFolder a",
				"first complete CreateFolder a",
				"second complete CreateFolder a",
				"first prepare CreateFile b.txt",
				"second prepare CreateFile b.txt",
				"first complete CreateFile b.txt",
				"second complete CreateFile b.txt",
			},

			_journal
		);
	}

	[TestMethod]
	public async Task RunAsync_WhenAParticipantRefusesTheFirstStep_ChangesNothing()
	{
		RecordingParticipant guard = new("guard", _journal) { Refusal = step => "The file has unsaved changes." };

		FileOperationResult result = await new FileOperationRunner(_tree, [guard]).RunAsync(PlanCreate("a.txt"), CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Refused, result.Outcome);
		Assert.AreEqual("The file has unsaved changes.", result.Message);
		Assert.IsEmpty(_tree.Log);
	}

	[TestMethod]
	public async Task RunAsync_WhenAParticipantRefusesALaterStep_StopsThereWithAPartialOutcome()
	{
		RecordingParticipant guard = new("guard", _journal) { Refusal = step => step.Kind == FileOperationKind.CreateFile ? "No files." : null };

		FileOperationResult result = await new FileOperationRunner(_tree, [guard]).RunAsync(PlanCreate("a/b.txt"), CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Partial, result.Outcome);
		CollectionAssert.AreEqual(new[] { "create-folder a" }, _tree.Log);
	}

	[TestMethod]
	public async Task RunAsync_WhenAStepFails_TellsTheParticipantsSoTheyRollBack()
	{
		_tree.FailWhen = (verb, path) => verb == "create-file";
		RecordingParticipant spy = new("spy", _journal);

		_ = await new FileOperationRunner(_tree, [spy]).RunAsync(PlanCreate("a.txt"), CancellationToken.None);

		CollectionAssert.AreEqual(new[] { "spy prepare CreateFile a.txt", "spy failed CreateFile a.txt" }, _journal);
	}

	[TestMethod]
	public async Task RunAsync_WhenALaterParticipantRefuses_TellsTheEarlierOnesThatAcceptedTheStep()
	{
		RecordingParticipant first = new("first", _journal);
		RecordingParticipant second = new("second", _journal) { Refusal = _ => "Vetoed." };

		FileOperationResult result = await new FileOperationRunner(_tree, [first, second]).RunAsync(PlanCreate("a.txt"), CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Refused, result.Outcome);
		Assert.AreEqual("Vetoed.", result.Message);

		CollectionAssert.AreEqual(new[] { "first prepare CreateFile a.txt", "second prepare CreateFile a.txt", "first failed CreateFile a.txt" }, _journal);
	}

	[TestMethod]
	public async Task RunAsync_WhenAParticipantThrowsAfterTheStepRan_TellsTheOthersAndReportsWhatRan()
	{
		RecordingParticipant faulty = new("faulty", _journal) { OnComplete = _ => throw new InvalidOperationException("store is closed") };
		RecordingParticipant other = new("other", _journal);

		FileOperationResult result = await new FileOperationRunner(_tree, [faulty, other]).RunAsync(PlanCreate("a/b.txt"), CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Partial, result.Outcome);
		Assert.AreEqual("store is closed", result.Message);
		Assert.HasCount(1, result.CompletedSteps);

		CollectionAssert.AreEqual(new[] { "create-folder a" }, _tree.Log);

		Assert.Contains("other complete CreateFolder a", _journal);
	}

	[TestMethod]
	public async Task RunAsync_WhenAParticipantThrowsBeforeTheStep_RefusesItAndTellsTheOthers()
	{
		RecordingParticipant first = new("first", _journal);
		RecordingParticipant faulty = new("faulty", _journal) { Refusal = _ => throw new InvalidOperationException("store is closed") };

		FileOperationResult result = await new FileOperationRunner(_tree, [first, faulty]).RunAsync(PlanCreate("a.txt"), CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Refused, result.Outcome);
		Assert.AreEqual("store is closed", result.Message);
		Assert.IsEmpty(_tree.Log);
		Assert.Contains("first failed CreateFile a.txt", _journal);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheTokenIsCanceledInsideAParticipant_ReportsCanceledInsteadOfThrowing()
	{
		using CancellationTokenSource source = new();
		RecordingParticipant first = new("first", _journal);

		RecordingParticipant canceling = new("canceling", _journal)
		{
			Refusal = _ =>
			{
				source.Cancel();
				throw new OperationCanceledException(source.Token);
			},
		};

		FileOperationResult result = await new FileOperationRunner(_tree, [first, canceling]).RunAsync(PlanCreate("a.txt"), source.Token);

		Assert.AreEqual(FileOperationOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(_tree.Log);
		Assert.Contains("first failed CreateFile a.txt", _journal);
	}

	[TestMethod]
	public async Task RunAsync_CallsTheParticipantsOnAPoolThreadWhateverThreadCalled()
	{
		List<int> participantThreads = [];
		bool allOnPoolThreads = true;

		RecordingParticipant spy = new("spy", _journal)
		{
			Refusal = _ =>
			{
				participantThreads.Add(Environment.CurrentManagedThreadId);
				allOnPoolThreads &= Thread.CurrentThread.IsThreadPoolThread;

				return null;
			},
		};

		TaskCompletionSource<int> caller = new(TaskCreationOptions.RunContinuationsAsynchronously);

		Thread thread = new(() =>
		{
			_ = new FileOperationRunner(_tree, [spy]).RunAsync(PlanCreate("a.txt"), CancellationToken.None).GetAwaiter().GetResult();
			caller.SetResult(Environment.CurrentManagedThreadId);
		});

		thread.Start();

		int callerThread = await caller.Task;

		Assert.HasCount(1, participantThreads);
		Assert.AreNotEqual(callerThread, participantThreads[0]);
		Assert.IsTrue(allOnPoolThreads);
	}

	[TestMethod]
	public async Task RunAsync_Canceled_StopsBetweenStepsWithoutRollingBack()
	{
		using CancellationTokenSource source = new();
		FileOperationRunner executor = new(_tree, [new CancelingParticipant(source)]);

		FileOperationResult result = await executor.RunAsync(PlanCreate("a/b/c.txt"), source.Token);

		Assert.AreEqual(FileOperationOutcome.Partial, result.Outcome);
		Assert.HasCount(1, result.CompletedSteps);
	}

	[TestMethod]
	public async Task RunAsync_CanceledBeforeTheFirstStep_ReportsCanceled()
	{
		using CancellationTokenSource source = new();
		await source.CancelAsync();

		FileOperationResult result = await new FileOperationRunner(_tree).RunAsync(PlanCreate("a.txt"), source.Token);

		Assert.AreEqual(FileOperationOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(_tree.Log);
	}

	[TestMethod]
	public async Task RunAsync_OfAMoveAndACopy_RunsThemOnTheFileSystem()
	{
		string file = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");

		FileOperationPlan plan = new FileOperationPlanner(_tree, FileNamePolicy.Windows).PlanTransfer([file], target, TransferEffects.Copy);

		FileOperationResult result = await new FileOperationRunner(_tree).RunAsync(plan, CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome);
		CollectionAssert.AreEqual(new[] { "a.txt", "target", "target/a.txt" }, _tree.Paths().ToArray());
	}

	private sealed class CancelingParticipant(CancellationTokenSource source) : IFileOperationParticipant
	{
		public ValueTask<string?> PrepareAsync(FileOperationStep operationStep, CancellationToken cancellationToken) => new((string?)null);

		public ValueTask CompleteAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
		{
			source.Cancel();
			return ValueTask.CompletedTask;
		}

		public ValueTask FailedAsync(FileOperationStep operationStep, Exception failure, CancellationToken cancellationToken) =>
			ValueTask.CompletedTask;
	}
}
