namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileTreePolicyMoveQuestionTests
{
	private const TransferEffects MoveOrCopy = TransferEffects.Move | TransferEffects.Copy;

	private readonly List<FileMoveRequest> _questions = [];

	private static DropHit Over(int row) => new(ItemIndex: row, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1);

	private Func<FileMoveRequest, CancellationToken, Task<bool>> Answer(bool answer)
	{
		return (request, _) =>
		{
			_questions.Add(request);
			return Task.FromResult(answer);
		};
	}

	private static async Task<(FileTreeTestHost Host, DragPayload Payload)> StartDragOfAFileAsync(
		Func<FileMoveRequest, CancellationToken, Task<bool>>? confirmMoveAsync
	)
	{
		FileTreeTestHost host = new(confirmMoveAsync: confirmMoveAsync);

		_ = host.Tree.AddFolder("target");
		_ = host.Tree.AddFile("a.txt");

		host.Source.Refresh();

		await host.WaitForRowsAsync("target", "a.txt");

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Coordinator.HandlePress(1, InputModifiers.None);

		SystemDragRequest request = host.Coordinator.StartDrag()!;
		return (host, host.Hub.ReadPayload(request.DescriptorText, [], null));
	}

	[TestMethod]
	public async Task AMove_AsksOnceWithTheItemsAndTheFolder_AndMovesWhenTheAnswerIsYes()
	{
		(FileTreeTestHost host, DragPayload payload) = await StartDragOfAFileAsync(Answer(true));

		using (host)
		{
			DropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);
			host.Coordinator.HandleDragFinished(drop.Effect);
			TransferResult result = await drop.Completion;

			Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
			Assert.AreSequenceEqual(["target", "target/a.txt"], [.. host.Tree.Paths()]);

			FileMoveRequest question = _questions.Single();

			Assert.AreSequenceEqual([host.Tree.PathOf("a.txt")], [.. question.SourcePaths]);
			Assert.AreEqual(host.Tree.PathOf("target"), question.DestinationFolderPath);
		}
	}

	[TestMethod]
	public async Task AMove_AsksTheConflictQuestionOnTheContextOfTheDrop_EvenWhenTheMoveQuestionIsAnsweredOnAnotherThread()
	{
		RecordingConflictResolver resolver = new();

		using FileTreeTestHost host = new(
			resolver: resolver,

			confirmMoveAsync: async (_, _) =>
			{
				await Task.Delay(10, CancellationToken.None).ConfigureAwait(false);

				return true;
			}
		);

		_ = host.Tree.AddFolder("target");
		_ = host.Tree.AddFile("a.txt", length: 4);
		_ = host.Tree.AddFile("target/a.txt", length: 1);

		host.Source.Refresh();

		await host.WaitForRowsAsync("target", "a.txt");

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Coordinator.HandlePress(1, InputModifiers.None);

		SystemDragRequest request = host.Coordinator.StartDrag()!;
		DragPayload payload = host.Hub.ReadPayload(request.DescriptorText, [], null);

		FakeSynchronizationContext caller = new();

		TransferResult result = caller.Run(async () =>
		{
			DropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);

			host.Coordinator.HandleDragFinished(drop.Effect);

			return await drop.Completion;
		});

		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);

		(SynchronizationContext? context, int thread) = Assert.ContainsSingle(resolver.Asked);

		Assert.AreSame(caller, context, "A resolver that opens a window needs the context that the drop runs on.");
		Assert.AreEqual(Environment.CurrentManagedThreadId, thread);
	}

	[TestMethod]
	public async Task AMove_WhoseAnswerIsNo_IsACanceledDropThatChangesNothing()
	{
		(FileTreeTestHost host, DragPayload payload) = await StartDragOfAFileAsync(Answer(false));

		using (host)
		{
			DropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);
			host.Coordinator.HandleDragFinished(drop.Effect);
			TransferResult result = await drop.Completion;

			Assert.AreEqual(TransferOutcome.Canceled, result.Outcome);
			Assert.AreSequenceEqual(["a.txt", "target"], [.. host.Tree.Paths()]);

			Assert.AreEqual(0, host.Service.History.UndoDescriptions.Count);
			Assert.HasCount(1, _questions);
		}
	}

	[TestMethod]
	public async Task ACopy_NeverAsks()
	{
		(FileTreeTestHost host, DragPayload payload) = await StartDragOfAFileAsync(Answer(false));

		using (host)
		{
			DropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.Primary, allowedEffects: MoveOrCopy);
			host.Coordinator.HandleDragFinished(drop.Effect);
			TransferResult result = await drop.Completion;

			Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
			Assert.AreSequenceEqual(["a.txt", "target", "target/a.txt"], [.. host.Tree.Paths()]);
			Assert.IsEmpty(_questions);
		}
	}

	[TestMethod]
	public async Task HoveringAFolder_NeverAsksBeforeTheDrop()
	{
		(FileTreeTestHost host, DragPayload payload) = await StartDragOfAFileAsync(Answer(false));

		using (host)
		{
			TransferEffects effect = host.Coordinator.HandleDragOver(
				payload,
				hit: Over(0),
				modifiers: InputModifiers.None,
				allowedEffects: MoveOrCopy,
				pointerY: 100.0,
				viewportHeight: 400.0
			);

			Assert.AreEqual(TransferEffects.Move, effect);
			Assert.IsEmpty(_questions);
		}
	}

	[TestMethod]
	public async Task AMoveFromAnotherApplication_IsNotAskedAbout_BecauseThatApplicationDeletesItsFilesOnTheReportedMove()
	{
		using FileTreeTestHost host = new(confirmMoveAsync: Answer(false));
		string outside = host.Tree.AddFile("elsewhere/x.txt");
		_ = host.Tree.AddFolder("target");
		host.Source.Refresh();

		DragPayload payload = new DragHub().ReadPayload(null, [outside], null);
		DropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(1), modifiers: InputModifiers.None, allowedEffects: TransferEffects.Move);
		TransferResult result = await drop.Completion;

		Assert.AreEqual(TransferEffects.Move, drop.Effect);
		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
		Assert.IsEmpty(_questions);
	}

	[TestMethod]
	public async Task ATreeWithNoQuestion_MovesWithoutAsking()
	{
		(FileTreeTestHost host, DragPayload payload) = await StartDragOfAFileAsync(confirmMoveAsync: null);

		using (host)
		{
			DropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);
			TransferResult result = await drop.Completion;

			Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
			Assert.AreSequenceEqual(["target", "target/a.txt"], [.. host.Tree.Paths()]);
		}
	}

	[TestMethod]
	public async Task AQuestionThatThrows_FailsTheDropAndReportsTheFault()
	{
		(FileTreeTestHost host, DragPayload payload) = await StartDragOfAFileAsync((_, _) => throw new InvalidOperationException("no dialog"));

		using (host)
		{
			DropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);
			TransferResult result = await drop.Completion;

			Assert.AreEqual(TransferOutcome.Failed, result.Outcome);
			Assert.AreSequenceEqual(["a.txt", "target"], [.. host.Tree.Paths()]);
			Assert.HasCount(1, host.Faults);
		}
	}
}
