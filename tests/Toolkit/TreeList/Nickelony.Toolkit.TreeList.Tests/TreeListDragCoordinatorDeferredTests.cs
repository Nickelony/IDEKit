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
		new(controller: host.Controller, hub: new TreeListDragHub(), sourcePolicy: _policy, dropPolicy: _policy, reportFault: _faults.Add);

	private static TreeListDragPayload ExternalFiles() => new TreeListDragHub().ReadPayload(null, ["x"], null);

	private static TransferEffects Over(TreeListDragCoordinator<FakeNode, string> coordinator, int row)
	{
		return coordinator.HandleDragOver(
		payload: ExternalFiles(),
		hit: new TreeListHit(RowIndex: row, YFraction: 0.5, XOffset: 10.0, SegmentIndex: -1),
		modifiers: InputModifiers.None,
		allowedEffects: Both,
		pointerY: 100.0,
		viewportHeight: 400.0
	);
	}

	// The answer resumes on a pool thread when the test has no synchronization context, so the test waits for what it shows.
	private static void WaitFor(Func<bool> condition) =>
		Assert.IsTrue(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5.0)), "The expected state did not arrive.");

	private static Task SettleAsync() => Task.Delay(150);

	[TestMethod]
	public void ADeferredDecision_RefusesTheDropAtFirst_AndShowsTheAnswerOnceItArrives()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		TaskCompletionSource<DropDecision> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => answer.Task) with { Hint = "Reading the folder" };

		TransferEffects effect = Over(coordinator, row: 0);

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.IsFalse(coordinator.State.IsAccepted);
		Assert.AreEqual(DropIndicatorKind.None, coordinator.State.Indicator);
		Assert.AreEqual("Reading the folder", coordinator.State.Text);

		answer.SetResult(DropDecision.Accept(TransferEffects.Move) with { Hint = "Move into docs" });
		WaitFor(() => coordinator.State.IsAccepted);

		Assert.AreEqual(DropIndicatorKind.Row, coordinator.State.Indicator);
		Assert.AreEqual(0, coordinator.State.IndicatorRowIndex);
		Assert.AreEqual("Move into docs", coordinator.State.Text);
		Assert.AreEqual(TransferEffects.Move, Over(coordinator, row: 0));
	}

	[TestMethod]
	public void ThePolicy_IsAskedOnceForAPositionHoweverLongThePointerRestsOnIt()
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
		WaitFor(() => coordinator.State.IsAccepted);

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
			if ((string?)offer.TargetKey != "docs")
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
		Assert.AreEqual(1, coordinator.State.IndicatorRowIndex);
		Assert.IsNull(coordinator.State.Text);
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

		Assert.AreEqual(TreeListDragState.Idle, coordinator.State);
	}

	[TestMethod]
	public async Task ADropWhileTheAnswerIsPending_IsRefusedAndRunsNoWork()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => new TaskCompletionSource<DropDecision>().Task);

		TreeListDropResult result = coordinator.HandleDrop(
			payload: ExternalFiles(),
			hit: new TreeListHit(RowIndex: 0, YFraction: 0.5, XOffset: 10.0, SegmentIndex: -1),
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
		WaitFor(() => coordinator.State.IsAccepted);

		TreeListDropResult result = coordinator.HandleDrop(
			payload: ExternalFiles(),
			hit: new TreeListHit(RowIndex: 0, YFraction: 0.5, XOffset: 10.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both
		);

		Assert.AreEqual(TransferEffects.Copy, result.Effect);
		_ = await result.Completion;
		Assert.HasCount(1, _policy.Dropped);
	}

	[TestMethod]
	public void AnAnswerThatFails_IsShownAsARefusalAndReported()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		TaskCompletionSource<DropDecision> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => answer.Task);

		_ = Over(coordinator, row: 0);
		answer.SetException(new IOException("The file is gone."));
		WaitFor(() => coordinator.State.Text == "The file is gone.");

		Assert.IsFalse(coordinator.State.IsAccepted);
		Assert.HasCount(1, _faults);
	}

	[TestMethod]
	public void AnAnswerThatDefersAgain_IsRefused()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => Task.FromResult(DropDecision.Defer(_ => new TaskCompletionSource<DropDecision>().Task)));

		_ = Over(coordinator, row: 0);
		WaitFor(() => coordinator.State.Text is not null);

		Assert.IsFalse(coordinator.State.IsAccepted);
	}

	[TestMethod]
	public void AnAnswerWithAnEffectTheSourceDoesNotAllow_IsRefused()
	{
		using TreeListTestHost host = CreateHost();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => Task.FromResult(DropDecision.Accept(TransferEffects.Link)));

		_ = Over(coordinator, row: 0);
		WaitFor(() => coordinator.State.Text is not null);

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
		Assert.AreEqual("broken", coordinator.State.Text);
		Assert.HasCount(1, _faults);
	}

	[TestMethod]
	public void Defer_WithoutAResolver_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => DropDecision.Defer(null!));

	[TestMethod]
	public void ADeferredDecision_IsNeitherAcceptedNorFinal()
	{
		DropDecision decision = DropDecision.Defer(_ => Task.FromResult(DropDecision.Reject()));

		Assert.IsTrue(decision.IsPending);
		Assert.IsFalse(decision.IsAccepted);
		Assert.AreEqual(TransferEffects.None, decision.Effect);
		Assert.IsFalse(DropDecision.Accept(TransferEffects.Move).IsPending);
		Assert.IsFalse(DropDecision.Reject("No.").IsPending);
	}
}
