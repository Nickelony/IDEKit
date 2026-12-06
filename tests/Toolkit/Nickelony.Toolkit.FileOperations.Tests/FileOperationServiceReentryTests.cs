namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>Covers that a call from inside a run of a service is refused and does not wait for that run.</summary>
[TestClass]
public sealed class FileOperationServiceReentryTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly ScriptedParticipant _participant = new();

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private FileOperationService CreateService() => new(fileSystem: _tree, namePolicy: FileNamePolicy.Windows, participants: [_participant]);

	private Task<FileOperationResult> CreateFileAsync(FileOperationService service, string name) =>
		service.CreateAsync(parentFolderPath: _tree.Root, rawInput: name, isFolder: false, cancellationToken: Token);

	// Starts an operation, an undo and a redo of the service the way a host that blocks on them from inside a run would.
	private async Task<List<string>> TryAllAsync(FileOperationService service)
	{
		List<string> outcomes = [];

		try
		{
			_ = await CreateFileAsync(service, "x.txt");
			outcomes.Add("operation: started");
		}
		catch (InvalidOperationException)
		{
			outcomes.Add("operation: InvalidOperationException");
		}

		outcomes.Add($"undo: {(await service.History.UndoAsync(Token)).Outcome}");
		outcomes.Add($"redo: {(await service.History.RedoAsync(Token)).Outcome}");

		return outcomes;
	}

	[TestMethod]
	public async Task AParticipantThatAwaitsAnOperationAnUndoOrARedoOfItsService_IsRefusedAtOnceAndTheRunEnds()
	{
		FileOperationService service = CreateService();

		_ = await CreateFileAsync(service, "a.txt");
		_ = await CreateFileAsync(service, "c.txt");
		_ = await service.History.UndoAsync(Token);

		List<string> outcomes = [];

		_participant.OnPrepare = async step =>
		{
			if (Path.GetFileName(step.TargetPath) == "b.txt")
				outcomes = await TryAllAsync(service);
		};

		FileOperationResult result = await CreateFileAsync(service, "b.txt").WaitAsync(TestPolling.DefaultTimeout, Token);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["operation: InvalidOperationException", "undo: Refused", "redo: Refused"], outcomes);
		Assert.AreSequenceEqual(["a.txt", "b.txt"], [.. _tree.Paths()]);
		Assert.AreSequenceEqual(["Create b.txt", "Create a.txt"], [.. service.History.UndoDescriptions]);

		FileOperationResult next = await CreateFileAsync(service, "d.txt").WaitAsync(TestPolling.DefaultTimeout, Token);

		Assert.IsTrue(next.Succeeded, "The refusals left the run free for the next operation.");
	}

	[TestMethod]
	public async Task EveryOperationOfTheService_IsRefusedFromInsideARun_BeforeItAsksTheResolver()
	{
		var resolver = new ScriptedConflictResolver(FileConflictPolicy.Skip);
		FileOperationService service = new(
			fileSystem: _tree,
			namePolicy: FileNamePolicy.Windows,
			participants: [_participant],
			conflictResolver: resolver
		);

		string file = _tree.AddFile("a.txt");
		string destinationFolderPath = _tree.AddFolder("folder");
		string[] sourcePaths = [file];

		_ = _tree.AddFile("folder/a.txt");

		List<string> refused = [];

		_participant.OnPrepare = async step =>
		{
			if (Path.GetFileName(step.TargetPath) != "b.txt")
				return;

			async Task TryAsync(string name, Func<Task> operation)
			{
				try
				{
					await operation();
				}
				catch (InvalidOperationException)
				{
					refused.Add(name);
				}
			}

			await TryAsync("create", () => CreateFileAsync(service, "x.txt"));
			await TryAsync("rename", () => service.RenameAsync(file, "y.txt", Token));
			await TryAsync("transfer", () => service.TransferAsync(sourcePaths, destinationFolderPath, FileTransferMode.Move, Token));
			await TryAsync("delete", () => service.DeleteAsync([file], Token));
			await TryAsync("deletePermanently", () => service.DeletePermanentlyAsync([file], Token));
		};

		FileOperationResult result = await CreateFileAsync(service, "b.txt").WaitAsync(TestPolling.DefaultTimeout, Token);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["create", "rename", "transfer", "delete", "deletePermanently"], refused);
		Assert.IsEmpty(resolver.Asked, "The transfer is refused before the conflict is put to the user.");
		Assert.Contains("a.txt", _tree.Paths());
	}

	[TestMethod]
	public async Task AParticipantOfAnUndo_ThatAwaitsAnOperationOfItsService_IsRefusedAtOnce()
	{
		FileOperationService service = CreateService();

		_ = await CreateFileAsync(service, "a.txt");

		string? failure = null;

		_participant.OnPrepare = async step =>
		{
			try
			{
				_ = await CreateFileAsync(service, "x.txt");
			}
			catch (InvalidOperationException exception)
			{
				failure = exception.Message;
			}
		};

		UndoResult undo = await service.History.UndoAsync(Token).AsTask().WaitAsync(TestPolling.DefaultTimeout, Token);

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.IsNotNull(failure);
		Assert.IsEmpty(_tree.Paths());
	}

	[TestMethod]
	public async Task AHandlerOfTheHistory_ThatBlocksOnAnOperationOrAnUndoOfTheService_IsRefusedAtOnceBecauseTheRecordIsInsideTheRun()
	{
		FileOperationService service = CreateService();

		_ = await CreateFileAsync(service, "a.txt");

		List<string> outcomes = [];
		int armed = 1;

		service.History.Changed += (_, _) =>
		{
			if (Interlocked.Exchange(ref armed, 0) == 0)
				return;

			try
			{
				_ = CreateFileAsync(service, "x.txt").GetAwaiter().GetResult();
				outcomes.Add("operation: started");
			}
			catch (InvalidOperationException)
			{
				outcomes.Add("operation: InvalidOperationException");
			}

			outcomes.Add($"undo: {service.History.UndoAsync(Token).AsTask().GetAwaiter().GetResult().Outcome}");

			// The record cleared the redo list, so the redo has nothing to run, but it must not wait for the run either.
			outcomes.Add($"redo: {service.History.RedoAsync(Token).AsTask().GetAwaiter().GetResult().Outcome}");
		};

		FileOperationResult result = await CreateFileAsync(service, "b.txt").WaitAsync(TestPolling.DefaultTimeout, Token);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual(["operation: InvalidOperationException", "undo: Refused", "redo: NothingToApply"], outcomes);
		Assert.AreSequenceEqual(["Create b.txt", "Create a.txt"], [.. service.History.UndoDescriptions]);
	}

	[TestMethod]
	public async Task AnOperationStartedWithoutTheExecutionContext_QueuesBehindTheRunInsteadOfWaitingForIt()
	{
		FileOperationService service = CreateService();
		Task<FileOperationResult>? later = null;

		_participant.OnPrepare = step =>
		{
			if (Path.GetFileName(step.TargetPath) == "b.txt")
			{
				using (ExecutionContext.SuppressFlow())
					later = Task.Run(() => CreateFileAsync(service, "later.txt"), Token);
			}

			return Task.CompletedTask;
		};

		FileOperationResult first = await CreateFileAsync(service, "b.txt").WaitAsync(TestPolling.DefaultTimeout, Token);

		Assert.IsNotNull(later);

		FileOperationResult second = await later.WaitAsync(TestPolling.DefaultTimeout, Token);

		Assert.IsTrue(first.Succeeded && second.Succeeded);
		Assert.AreSequenceEqual(["b.txt", "later.txt"], [.. _tree.Paths()]);
		Assert.AreSequenceEqual(["Create later.txt", "Create b.txt"], [.. service.History.UndoDescriptions]);
	}

	[TestMethod]
	public async Task AFlowThatOutlivesTheRun_MayStartAnOperationAgain()
	{
		FileOperationService service = CreateService();
		ExecutionContext? captured = null;

		_participant.OnPrepare = step =>
		{
			if (Path.GetFileName(step.TargetPath) == "b.txt")
				captured = ExecutionContext.Capture();

			return Task.CompletedTask;
		};

		_ = await CreateFileAsync(service, "b.txt").WaitAsync(TestPolling.DefaultTimeout, Token);

		Assert.IsNotNull(captured);

		Task<FileOperationResult>? late = null;

		ExecutionContext.Run(captured, _ => late = CreateFileAsync(service, "late.txt"), state: null);

		Assert.IsTrue((await late!.WaitAsync(TestPolling.DefaultTimeout, Token)).Succeeded);
		Assert.AreSequenceEqual(["b.txt", "late.txt"], [.. _tree.Paths()]);
	}

	private sealed class ScriptedParticipant : IFileOperationParticipant
	{
		public Func<FileOperationStep, Task>? OnPrepare { get; set; }

		public async ValueTask<string?> PrepareAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
		{
			if (OnPrepare is { } script)
				await script(operationStep).ConfigureAwait(false);

			return null;
		}

		public ValueTask CompleteAsync(FileOperationStep operationStep, CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RollbackAsync(FileOperationStep operationStep, Exception failure, CancellationToken cancellationToken) =>
			ValueTask.CompletedTask;
	}
}
