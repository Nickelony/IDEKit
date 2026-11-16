namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListDragCoordinatorDeferredTests
{
	private const TransferEffects Both = TransferEffects.Move | TransferEffects.Copy;

	private readonly ScriptedDragPolicy _policy = new();
	private readonly List<Exception> _faults = [];

	// Rows: docs(0), notes(1), c(2). A drop over a folder targets the folder, and a drop over a file targets the top level.
	private static TreeListTestHost CreateHost() =>
		new([TreeListTestHost.Folder("docs"), TreeListTestHost.Folder("notes"), TreeListTestHost.File("c")]);

	private TreeListDragCoordinator<FakeNode, string> CreateCoordinator(TreeListTestHost host) =>
		new(controller: host.Controller, hub: new DragHub(), sourcePolicy: _policy, dropPolicy: _policy, reportFault: _faults.Add);

	private static DragPayload ExternalFiles() => new DragHub().ReadPayload(null, ["x"], null);

	private static TransferEffects Over(TreeListDragCoordinator<FakeNode, string> coordinator, int row)
	{
		return coordinator.HandleDragOver(
			payload: ExternalFiles(),
			hit: new DropHit(ItemIndex: row, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);
	}

	// The answer returns to the thread of the test through its synchronization context, so the wait yields that thread instead of blocking it.
	private static Task WaitForAsync(Func<bool> condition) =>
		TestPolling.UntilOnCallerContextAsync(condition, TestPolling.DefaultTimeout, "The expected state did not arrive.");

	private static Task SettleAsync() => Task.Delay(150);

	[TestMethod]
	public async Task ADeferredDecision_RefusesTheDropAtFirst_AndShowsTheAnswerOnceItArrives()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		TaskCompletionSource<DropDecision> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => answer.Task) with { Hint = "Reading the folder" };

		TransferEffects effect = Over(coordinator, row: 0);

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.IsFalse(coordinator.State.IsAccepted);
		Assert.AreEqual(DropIndicatorKind.None, coordinator.State.Indicator);
		Assert.AreEqual("Reading the folder", coordinator.State.Hint);

		answer.SetResult(DropDecision.Accept(TransferEffects.Move) with { Hint = "Move into docs" });
		await WaitForAsync(() => coordinator.State.IsAccepted);

		Assert.AreEqual(DropIndicatorKind.Item, coordinator.State.Indicator);
		Assert.AreEqual(0, coordinator.State.IndicatorIndex);
		Assert.AreEqual("Move into docs", coordinator.State.Hint);
		Assert.AreEqual(TransferEffects.Move, Over(coordinator, row: 0));
	}

	[TestMethod]
	public async Task ThePolicy_IsAskedOnceForAPositionHoweverLongThePointerRestsOnIt()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		TaskCompletionSource<DropDecision> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int asked = 0;

		_policy.DecideAnswer = _ =>
		{
			asked++;
			return DropDecision.Defer(_ => answer.Task);
		};

		_ = Over(coordinator, row: 0);
		_ = Over(coordinator, row: 0);

		answer.SetResult(DropDecision.Accept(TransferEffects.Move));
		await WaitForAsync(() => coordinator.State.IsAccepted);

		_ = Over(coordinator, row: 0);

		Assert.AreEqual(1, asked);
	}

	[TestMethod]
	public async Task AnAnswerThatArrivesAfterThePointerMovedOn_ShowsNothingAndItsWorkWasCanceled()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		TaskCompletionSource<DropDecision> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		CancellationToken seen = default;

		_policy.DecideAnswer = offer =>
		{
			if ((string?)offer.Position.TargetKey != "docs")
				return DropDecision.Accept(TransferEffects.Copy);

			return DropDecision.Defer(token =>
			{
				seen = token;
				return answer.Task;
			});
		};

		_ = Over(coordinator, row: 0);
		_ = Over(coordinator, row: 1);

		Assert.IsTrue(seen.IsCancellationRequested);
		Assert.AreEqual(TransferEffects.Copy, coordinator.State.Effect);

		answer.SetResult(DropDecision.Reject("Too late."));
		await SettleAsync();

		Assert.IsTrue(coordinator.State.IsAccepted);
		Assert.AreEqual(1, coordinator.State.IndicatorIndex);
		Assert.IsNull(coordinator.State.Hint);
	}

	[TestMethod]
	public async Task AnAnswerThatArrivesAfterThePointerLeft_LeavesTheIndicatorIdle()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		TaskCompletionSource<DropDecision> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => answer.Task);

		_ = Over(coordinator, row: 0);
		coordinator.HandleDragLeave();

		answer.SetResult(DropDecision.Accept(TransferEffects.Move));
		await SettleAsync();

		Assert.AreEqual(DropState.Idle, coordinator.State);
	}

	[TestMethod]
	public async Task ADropWhileTheAnswerIsPending_IsRefusedAndRunsNoWork()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => new TaskCompletionSource<DropDecision>().Task);

		DropResult result = coordinator.HandleDrop(
			payload: ExternalFiles(),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both
		);

		Assert.AreEqual(TransferEffects.None, result.Effect);
		Assert.AreEqual(TransferOutcome.Canceled, (await result.Completion).Outcome);
		Assert.IsEmpty(_policy.Dropped);
	}

	[TestMethod]
	public async Task ADropAfterTheAnswerArrived_RunsTheWorkWithTheAnswer()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => Task.FromResult(DropDecision.Accept(TransferEffects.Copy)));

		_ = Over(coordinator, row: 0);
		await WaitForAsync(() => coordinator.State.IsAccepted);

		DropResult result = coordinator.HandleDrop(
			payload: ExternalFiles(),
			hit: new DropHit(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both
		);

		Assert.AreEqual(TransferEffects.Copy, result.Effect);
		_ = await result.Completion;
		Assert.HasCount(1, _policy.Dropped);
	}

	[TestMethod]
	public async Task AnAnswerThatFails_IsShownAsARefusalAndReported()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		TaskCompletionSource<DropDecision> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => answer.Task);

		_ = Over(coordinator, row: 0);
		answer.SetException(new IOException("The file is gone."));
		await WaitForAsync(() => coordinator.State.Hint == DragOptions.Default.CheckFailedText);

		Assert.IsFalse(coordinator.State.IsAccepted);
		Assert.HasCount(1, _faults);

		Assert.AreEqual(
			"The file is gone.",
			_faults[0].Message,
			"The message of the exception goes to the fault report, and the refusal shows a fixed text."
		);
	}

	[TestMethod]
	public async Task AnAnswerThatDefersAgain_IsRefused()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => Task.FromResult(DropDecision.Defer(_ => new TaskCompletionSource<DropDecision>().Task)));

		_ = Over(coordinator, row: 0);
		await WaitForAsync(() => coordinator.State.Hint is not null);

		Assert.IsFalse(coordinator.State.IsAccepted);
	}

	[TestMethod]
	public async Task AnAnswerWithAnEffectTheSourceDoesNotAllow_IsRefused()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => Task.FromResult(DropDecision.Accept(TransferEffects.Link)));

		_ = Over(coordinator, row: 0);
		await WaitForAsync(() => coordinator.State.Hint is not null);

		Assert.IsFalse(coordinator.State.IsAccepted);
	}

	[TestMethod]
	public void APolicyWhoseWorkThrowsAtOnce_IsRefusedAndReported()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => throw new InvalidOperationException("broken"));

		TransferEffects effect = Over(coordinator, row: 0);

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.AreEqual(DragOptions.Default.CheckFailedText, coordinator.State.Hint);
		Assert.HasCount(1, _faults);
	}

	[TestMethod]
	public void Defer_WithoutAResolver_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => DropDecision.Defer(null!));

	[TestMethod]
	public void ADeferredDecision_IsNeitherAcceptedNorFinal()
	{
		var decision = DropDecision.Defer(_ => Task.FromResult(DropDecision.Reject()));

		Assert.IsTrue(decision.IsPending);
		Assert.IsFalse(decision.IsAccepted);
		Assert.AreEqual(TransferEffects.None, decision.Effect);
		Assert.IsFalse(DropDecision.Accept(TransferEffects.Move).IsPending);
		Assert.IsFalse(DropDecision.Reject("No.").IsPending);
	}
}
