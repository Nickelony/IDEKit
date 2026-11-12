namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileTreePolicyMoveQuestionTests
{
	private const TransferEffects MoveOrCopy = TransferEffects.Move | TransferEffects.Copy;

	private readonly List<FileMoveRequest> _questions = [];

	private static TreeListHit Over(int row) => new(RowIndex: row, YFraction: 0.5, XOffset: 10.0, SegmentIndex: -1);

	private Func<FileMoveRequest, CancellationToken, Task<bool>> Answer(bool answer)
	{
		return (request, _) =>
		{
			_questions.Add(request);
			return Task.FromResult(answer);
		};
	}

	private static async Task<(FileTreeTestHost Host, TreeListDragPayload Payload)> StartDragOfAFileAsync(Func<FileMoveRequest, CancellationToken, Task<bool>>? confirmMove)
	{
		FileTreeTestHost host = new(confirmMove: confirmMove);

		_ = host.Tree.AddFolder("target");
		_ = host.Tree.AddFile("a.txt");

		host.Source.Refresh();

		await host.WaitForRowsAsync("target", "a.txt");

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Coordinator.HandlePress(1, InputModifiers.None);

		TreeListDragRequest request = host.Coordinator.StartDrag()!;
		return (host, host.Hub.ReadPayload(request.DescriptorText, [], null));
	}

	[TestMethod]
	public async Task AMove_AsksOnceWithTheItemsAndTheFolder_AndMovesWhenTheAnswerIsYes()
	{
		(FileTreeTestHost host, TreeListDragPayload payload) = await StartDragOfAFileAsync(Answer(true));

		using (host)
		{
			TreeListDropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);
			host.Coordinator.HandleDragFinished(drop.Effect);
			TransferResult result = await drop.Completion;

			Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
			CollectionAssert.AreEqual(new[] { "target", "target/a.txt" }, host.Tree.Paths().ToArray());

			FileMoveRequest question = _questions.Single();

			CollectionAssert.AreEqual(new[] { host.Tree.PathOf("a.txt") }, question.SourcePaths.ToArray());
			Assert.AreEqual(host.Tree.PathOf("target"), question.TargetFolder);
		}
	}

	[TestMethod]
	public async Task AMove_WhoseAnswerIsNo_IsACanceledDropThatChangesNothing()
	{
		(FileTreeTestHost host, TreeListDragPayload payload) = await StartDragOfAFileAsync(Answer(false));

		using (host)
		{
			TreeListDropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);
			host.Coordinator.HandleDragFinished(drop.Effect);
			TransferResult result = await drop.Completion;

			Assert.AreEqual(TransferOutcome.Canceled, result.Outcome);
			CollectionAssert.AreEqual(new[] { "a.txt", "target" }, host.Tree.Paths().ToArray());

			Assert.AreEqual(0, host.Service.History.UndoCount);
			Assert.HasCount(1, _questions);
		}
	}

	[TestMethod]
	public async Task ACopy_NeverAsks()
	{
		(FileTreeTestHost host, TreeListDragPayload payload) = await StartDragOfAFileAsync(Answer(false));

		using (host)
		{
			TreeListDropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.Control, allowedEffects: MoveOrCopy);
			host.Coordinator.HandleDragFinished(drop.Effect);
			TransferResult result = await drop.Completion;

			Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
			CollectionAssert.AreEqual(new[] { "a.txt", "target", "target/a.txt" }, host.Tree.Paths().ToArray());
			Assert.IsEmpty(_questions);
		}
	}

	[TestMethod]
	public async Task HoveringAFolder_NeverAsksBeforeTheDrop()
	{
		(FileTreeTestHost host, TreeListDragPayload payload) = await StartDragOfAFileAsync(Answer(false));

		using (host)
		{
			TransferEffects effect = host.Coordinator.HandleDragOver(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: MoveOrCopy, pointerY: 100.0, viewportHeight: 400.0);

			Assert.AreEqual(TransferEffects.Move, effect);
			Assert.IsEmpty(_questions);
		}
	}

	[TestMethod]
	public async Task AMoveFromAnotherApplication_IsNotAskedAbout_BecauseThatApplicationDeletesItsFilesOnTheReportedMove()
	{
		using FileTreeTestHost host = new(confirmMove: Answer(false));
		string outside = host.Tree.AddFile("elsewhere/x.txt");
		_ = host.Tree.AddFolder("target");
		host.Source.Refresh();

		TreeListDragPayload payload = new TreeListDragHub().ReadPayload(null, [outside], null);
		TreeListDropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(1), modifiers: InputModifiers.None, allowedEffects: TransferEffects.Move);
		TransferResult result = await drop.Completion;

		Assert.AreEqual(TransferEffects.Move, drop.Effect);
		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
		Assert.IsEmpty(_questions);
	}

	[TestMethod]
	public async Task ATreeWithNoQuestion_MovesWithoutAsking()
	{
		(FileTreeTestHost host, TreeListDragPayload payload) = await StartDragOfAFileAsync(confirmMove: null);

		using (host)
		{
			TreeListDropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);
			TransferResult result = await drop.Completion;

			Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
			CollectionAssert.AreEqual(new[] { "target", "target/a.txt" }, host.Tree.Paths().ToArray());
		}
	}

	[TestMethod]
	public async Task AQuestionThatThrows_FailsTheDropAndReportsTheFault()
	{
		(FileTreeTestHost host, TreeListDragPayload payload) = await StartDragOfAFileAsync((_, _) => throw new InvalidOperationException("no dialog"));

		using (host)
		{
			TreeListDropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);
			TransferResult result = await drop.Completion;

			Assert.AreEqual(TransferOutcome.Failed, result.Outcome);
			CollectionAssert.AreEqual(new[] { "a.txt", "target" }, host.Tree.Paths().ToArray());
			Assert.HasCount(1, host.Faults);
		}
	}
}
