namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class DropTargetCoordinatorTests
{
	private const TransferEffects Both = TransferEffects.Move | TransferEffects.Copy;

	private readonly ScriptedDropPolicy _policy = new();
	private readonly RecordingLayout _layout = new();
	private readonly FakeTimeProvider _clock = new();
	private readonly List<Exception> _faults = [];
	private readonly List<TransferResult> _transferred = [];

	public DropTargetCoordinatorTests() => _layout.Keys.AddRange(["a", "b", "c"]);

	private DropTargetCoordinator CreateCoordinator(bool withPolicy = true, DragOptions? options = null)
	{
		return new(
			layout: _layout,
			policy: withPolicy ? _policy : null,
			handleTransferred: _transferred.Add,
			options,
			timeProvider: _clock,
			reportFault: _faults.Add
		);
	}

	private static DragPayload ExternalFiles() => new DragHub().ReadPayload(null, ["x"], null);

	private static DropTargetRequest Over(
		DragPayload payload,
		object? key,
		DropPlacementKind placement = DropPlacementKind.Inside,
		InputModifiers modifiers = InputModifiers.None,
		TransferEffects allowed = Both
	)
	{
		return new(payload, Position: new DropPosition(key, placement, Level: 1), modifiers, AllowedEffects: allowed);
	}

	private static (DragHub Hub, DragPayload Payload, DragSourceCoordinator Source, SystemDragRequest Request) StartDrag(
		TransferEffects allowed = Both,
		params object[] items
	)
	{
		DragHub hub = new();
		DragSourceCoordinator source = new(hub, new ScriptedSourcePolicy { AllowedEffects = allowed });
		SystemDragRequest request = source.StartDrag(source: "list", items, itemType: typeof(string), firstItemLabel: "first")!;

		return (hub, hub.ReadPayload(request.DescriptorText, [], null), source, request);
	}

	// A deferred answer resumes on a pool thread when the test has no synchronization context, so the test waits for what it shows.
	private static void WaitFor(Func<bool> condition) =>
		Assert.IsTrue(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5.0)), "The expected state did not arrive.");

	[TestMethod]
	public void HandleDragOver_AsksThePolicyOnceForEachPlace()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		DragPayload payload = ExternalFiles();

		_ = coordinator.HandleDragOver(Over(payload, "a"));
		_ = coordinator.HandleDragOver(Over(payload, "a"));

		Assert.HasCount(1, _policy.Decided);

		_ = coordinator.HandleDragOver(Over(payload, "a", DropPlacementKind.Before));
		_ = coordinator.HandleDragOver(Over(payload, key: "a", placement: DropPlacementKind.Before, modifiers: InputModifiers.Primary));

		Assert.HasCount(3, _policy.Decided);
	}

	[TestMethod]
	public void HandleDragOver_AsksThePolicyAgain_WhenTheListOrTheInsertIndexChanged()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		DragPayload payload = ExternalFiles();

		List<string> first = [];
		List<string> second = [];

		_ = coordinator.HandleDragOver(Over(payload, "a") with { TargetList = first, InsertIndex = 1 });
		_ = coordinator.HandleDragOver(Over(payload, "a") with { TargetList = first, InsertIndex = 1 });
		_ = coordinator.HandleDragOver(Over(payload, "a") with { TargetList = second, InsertIndex = 1 });
		_ = coordinator.HandleDragOver(Over(payload, "a") with { TargetList = second, InsertIndex = 2 });

		Assert.HasCount(3, _policy.Decided);
		Assert.AreSame(second, _policy.Decided[2].TargetList);
		Assert.AreEqual(2, _policy.Decided[2].InsertIndex);
	}

	[TestMethod]
	public void HandleDragOver_HandsThePolicyTheRequestOfTheControl()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();

		_ = coordinator.HandleDragOver(
			Over(ExternalFiles(), "b", DropPlacementKind.After) with
			{
				PointerX = 12.0,
				PointerY = 34.0,
				TargetItem = "item-b",
			}
		);

		DropRequest request = _policy.Decided[0];

		Assert.AreEqual(12.0, request.PointerX);
		Assert.AreEqual(34.0, request.PointerY);
		Assert.AreEqual("b", request.Position.TargetKey);
		Assert.IsTrue(request.TryGetTargetItem(out string? item));
		Assert.AreEqual("item-b", item);
		Assert.IsFalse(request.TryGetTargetItem(out int _));
	}

	[TestMethod]
	public async Task ThePolicy_ReadsTheOptionsOfTheControlFromTheRequest_OnTheDecisionAndOnTheDrop()
	{
		DragOptions options = DragOptions.Default with { CopyModifiers = InputModifiers.Shift };
		using DropTargetCoordinator coordinator = CreateCoordinator(options: options);

		DropTargetRequest over = Over(ExternalFiles(), "a");

		_ = coordinator.HandleDragOver(over);

		DropResult drop = coordinator.HandleDrop(over);

		_ = await drop.Completion;

		Assert.AreSame(options, _policy.Decided[0].Options);
		Assert.AreSame(options, _policy.Dropped[0].Options);
	}

	[TestMethod]
	public void ARequestOfACoordinatorWithoutOptions_CarriesTheDefaultOptions()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();

		_ = coordinator.HandleDragOver(Over(ExternalFiles(), "a"));

		Assert.AreSame(DragOptions.Default, _policy.Decided[0].Options);
	}

	[TestMethod]
	public void HandleDragOver_ReturnsTheEffectOfAnAcceptingPolicy_AndPublishesTheHint()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		_policy.DecideAnswer = _ => DropDecision.Accept(TransferEffects.Copy) with { Hint = "Copy here" };

		TransferEffects effect = coordinator.HandleDragOver(Over(ExternalFiles(), "a"));

		Assert.AreEqual(TransferEffects.Copy, effect);
		Assert.IsTrue(coordinator.State.IsAccepted);
		Assert.AreEqual(TransferEffects.Copy, coordinator.State.Effect);
		Assert.AreEqual("Copy here", coordinator.State.Hint);
	}

	[TestMethod]
	public void HandleDragOver_WhenThePolicyRejects_ShowsTheReasonAndNoIndicator()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		_policy.DecideAnswer = _ => DropDecision.Reject("Not here.");

		TransferEffects effect = coordinator.HandleDragOver(Over(ExternalFiles(), "a"));

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.AreEqual("Not here.", coordinator.State.Hint);
		Assert.AreEqual(DropIndicatorKind.None, coordinator.State.Indicator);
	}

	[TestMethod]
	public void HandleDragOver_OfATargetWithoutAPolicy_AcceptsNothing()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator(withPolicy: false);

		TransferEffects effect = coordinator.HandleDragOver(Over(ExternalFiles(), "a"));

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.IsFalse(coordinator.State.IsAccepted);
	}

	[TestMethod]
	public void HandleDragOver_WhenThePolicyThrows_RejectsAndReportsTheFault()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		_policy.DecideAnswer = _ => throw new InvalidOperationException("broken");

		TransferEffects effect = coordinator.HandleDragOver(Over(ExternalFiles(), "a"));

		Assert.AreEqual(TransferEffects.None, effect);

		Assert.AreEqual(
			DragOptions.Default.CheckFailedText,
			coordinator.State.Hint,
			"The message of an exception is for the fault report, not for the user."
		);

		Assert.HasCount(1, _faults);
		Assert.AreEqual("broken", _faults[0].Message);
	}

	[TestMethod]
	public void TheRefusalTexts_AreTheOptionsOfTheHost()
	{
		DragOptions options = DragOptions.Default with
		{
			NoDropsText = "Kein Ziel",
			CheckFailedText = "Nicht pruefbar",
			EffectNotAllowedText = "Nicht erlaubt",
		};

		using (DropTargetCoordinator none = CreateCoordinator(withPolicy: false, options))
		{
			_ = none.HandleDragOver(Over(ExternalFiles(), "a"));
			Assert.AreEqual("Kein Ziel", none.State.Hint);
		}

		using (DropTargetCoordinator throwing = CreateCoordinator(options: options))
		{
			_policy.DecideAnswer = _ => throw new InvalidOperationException("broken");

			_ = throwing.HandleDragOver(Over(ExternalFiles(), "a"));
			Assert.AreEqual("Nicht pruefbar", throwing.State.Hint);
		}

		(_, DragPayload payload, _, _) = StartDrag(allowed: TransferEffects.Move, "x");

		using DropTargetCoordinator disallowed = CreateCoordinator(options: options);
		_policy.DecideAnswer = _ => DropDecision.Accept(TransferEffects.Copy);

		_ = disallowed.HandleDragOver(Over(payload, "b"));

		Assert.AreEqual("Nicht erlaubt", disallowed.State.Hint);
	}

	[TestMethod]
	public void HandleDragOver_RefusesAnEffectThatTheSourceDoesNotAllow()
	{
		(_, DragPayload payload, _, _) = StartDrag(allowed: TransferEffects.Move, "x");
		using DropTargetCoordinator coordinator = CreateCoordinator();
		_policy.DecideAnswer = _ => DropDecision.Accept(TransferEffects.Copy);

		TransferEffects effect = coordinator.HandleDragOver(Over(payload, "a"));

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.AreEqual("The source does not allow that effect.", coordinator.State.Hint);
		Assert.AreEqual(TransferEffects.Move, _policy.Decided[0].AllowedEffects);
	}

	[TestMethod]
	public void HandleDragOver_OnADraggedItem_IsRefusedBeforeThePolicyIsAsked()
	{
		(_, DragPayload payload, DragSourceCoordinator source, _) = StartDrag(items: "b");
		using DropTargetCoordinator coordinator = CreateCoordinator();

		TransferEffects overItself = coordinator.HandleDragOver(Over(payload, "b") with { IsFromTarget = true });

		Assert.AreEqual(TransferEffects.None, overItself);
		Assert.AreEqual("An item cannot be dropped into itself.", coordinator.State.Hint);
		Assert.IsEmpty(_policy.Decided);

		_layout.InsideDragged.Add("c");
		TransferEffects overDescendant = coordinator.HandleDragOver(Over(payload, "c") with { IsFromTarget = true });

		Assert.AreEqual(TransferEffects.None, overDescendant);
		Assert.IsEmpty(_policy.Decided);
		Assert.IsNotNull(source.Hub.Active);
	}

	[TestMethod]
	public void HandleDragOver_OnADraggedItemOfAnotherTarget_AsksThePolicy()
	{
		(_, DragPayload payload, _, _) = StartDrag(items: "b");
		using DropTargetCoordinator coordinator = CreateCoordinator();

		TransferEffects effect = coordinator.HandleDragOver(Over(payload, "b") with { IsFromTarget = false });

		Assert.AreEqual(TransferEffects.Move, effect);
		Assert.HasCount(1, _policy.Decided);
	}

	[TestMethod]
	public void HandleDragOver_BeforeAnItem_DrawsALineAtItsStartEdge()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();

		_ = coordinator.HandleDragOver(Over(ExternalFiles(), "b", DropPlacementKind.Before));

		Assert.AreEqual(DropIndicatorKind.Line, coordinator.State.Indicator);
		Assert.AreEqual(1, coordinator.State.IndicatorIndex);
		Assert.IsFalse(coordinator.State.IsIndicatorBelow);
		Assert.AreEqual(1, coordinator.State.IndicatorLevel);
	}

	[TestMethod]
	public void HandleDragOver_AfterAnItem_DrawsTheLineBelowItsSubtree()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		_layout.SubtreeCounts["a"] = 3;

		_ = coordinator.HandleDragOver(Over(ExternalFiles(), "a", DropPlacementKind.After));

		Assert.AreEqual(DropIndicatorKind.Line, coordinator.State.Indicator);
		Assert.AreEqual(2, coordinator.State.IndicatorIndex);
		Assert.IsTrue(coordinator.State.IsIndicatorBelow);
	}

	[TestMethod]
	public void HandleDragOver_InsideAnItem_HighlightsTheItemOrItsSubtree()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();

		_ = coordinator.HandleDragOver(Over(ExternalFiles(), "b"));

		Assert.AreEqual(DropIndicatorKind.Item, coordinator.State.Indicator);
		Assert.AreEqual(1, coordinator.State.IndicatorIndex);

		_layout.SubtreeCounts["c"] = 4;
		_ = coordinator.HandleDragOver(Over(ExternalFiles(), "c"));

		Assert.AreEqual(DropIndicatorKind.Subtree, coordinator.State.Indicator);
		Assert.AreEqual(4, coordinator.State.IndicatorCount);
	}

	[TestMethod]
	public void HandleDragOver_OnTheTopLevel_HighlightsTheTarget()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();

		_ = coordinator.HandleDragOver(Over(ExternalFiles(), key: null));

		Assert.AreEqual(DropIndicatorKind.Target, coordinator.State.Indicator);
	}

	[TestMethod]
	public void HandleDragOver_ReportsTheAutoScrollStepOfTheRequest()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();

		_ = coordinator.HandleDragOver(Over(ExternalFiles(), "a") with { AutoScrollStep = -7.0 });

		Assert.AreEqual(-7.0, coordinator.State.AutoScrollStep);
	}

	[TestMethod]
	public void StateChanged_IsRaisedOnlyWhenTheStateChanges()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		int raised = 0;

		coordinator.StateChanged += (_, _) => raised++;
		DragPayload payload = ExternalFiles();

		_ = coordinator.HandleDragOver(Over(payload, "a"));
		_ = coordinator.HandleDragOver(Over(payload, "a"));

		Assert.AreEqual(1, raised);

		coordinator.HandleDragLeave();

		Assert.AreEqual(2, raised);
		Assert.AreSame(DropState.Idle, coordinator.State);
	}

	[TestMethod]
	public void ADeferredDecision_RefusesTheDropAtFirst_AndShowsTheAnswerOnceItArrives()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		TaskCompletionSource<DropDecision> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_policy.DecideAnswer = _ => DropDecision.Defer(_ => answer.Task) with { Hint = "Reading" };

		TransferEffects effect = coordinator.HandleDragOver(Over(ExternalFiles(), "a"));

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.AreEqual("Reading", coordinator.State.Hint);

		answer.SetResult(DropDecision.Accept(TransferEffects.Move) with { Hint = "Move into a" });
		WaitFor(() => coordinator.State.IsAccepted);

		Assert.AreEqual("Move into a", coordinator.State.Hint);
		Assert.AreEqual(DropIndicatorKind.Item, coordinator.State.Indicator);
	}

	[TestMethod]
	public void ADeferredDecision_IsCanceledWhenThePointerMovesToAnotherPlace()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();

		CancellationToken token = default;
		TaskCompletionSource<DropDecision> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_policy.DecideAnswer = request =>
			request.Position.TargetKey is "a"
				? DropDecision.Defer(cancellation =>
				{
					token = cancellation;
					return answer.Task;
				})
				: DropDecision.Reject("Nothing here.");

		DragPayload payload = ExternalFiles();

		_ = coordinator.HandleDragOver(Over(payload, "a"));
		_ = coordinator.HandleDragOver(Over(payload, "b"));

		Assert.IsTrue(token.IsCancellationRequested);

		answer.SetResult(DropDecision.Accept(TransferEffects.Move));
		Thread.Sleep(100);

		Assert.AreEqual("Nothing here.", coordinator.State.Hint);
	}

	[TestMethod]
	public void ADeferredDecision_IsCanceledWhenThePointerLeaves()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		CancellationToken token = default;

		_policy.DecideAnswer = _ =>
			DropDecision.Defer(cancellation =>
			{
				token = cancellation;
				return new TaskCompletionSource<DropDecision>().Task;
			});

		_ = coordinator.HandleDragOver(Over(ExternalFiles(), "a"));
		coordinator.HandleDragLeave();

		Assert.IsTrue(token.IsCancellationRequested);
	}

	[TestMethod]
	public void Tick_ExpandsAHoveredCollapsedContainerAfterTheDelay()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		_layout.Expandable.Add("b");
		_policy.DecideAnswer = _ => DropDecision.Accept(TransferEffects.Move) with { ExpandTarget = true };

		_ = coordinator.HandleDragOver(Over(ExternalFiles(), "b"));
		_clock.Advance(TimeSpan.FromMilliseconds(400.0));
		coordinator.Tick();

		Assert.IsEmpty(_layout.Expanded);

		_clock.Advance(TimeSpan.FromMilliseconds(200.0));

		coordinator.Tick();
		coordinator.Tick();

		Assert.AreSequenceEqual(["b"], _layout.Expanded);
	}

	[TestMethod]
	public void Tick_AfterThePointerMovedToAnotherContainer_RestartsTheDelay()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		_layout.Expandable.UnionWith(["a", "b"]);
		_policy.DecideAnswer = _ => DropDecision.Accept(TransferEffects.Move) with { ExpandTarget = true };
		DragPayload payload = ExternalFiles();

		_ = coordinator.HandleDragOver(Over(payload, "a"));
		_clock.Advance(TimeSpan.FromMilliseconds(400.0));
		_ = coordinator.HandleDragOver(Over(payload, "b"));
		_clock.Advance(TimeSpan.FromMilliseconds(400.0));
		coordinator.Tick();

		Assert.IsEmpty(_layout.Expanded);
	}

	[TestMethod]
	public void Tick_ExpandsWithTheLifetimeToken_SoDisposeCancelsTheExpansion()
	{
		DropTargetCoordinator coordinator = CreateCoordinator();
		_layout.Expandable.Add("b");
		_policy.DecideAnswer = _ => DropDecision.Accept(TransferEffects.Move) with { ExpandTarget = true };

		_ = coordinator.HandleDragOver(Over(ExternalFiles(), "b"));
		_clock.Advance(TimeSpan.FromSeconds(2.0));
		coordinator.Tick();

		CancellationToken token = Assert.ContainsSingle(_layout.ExpandTokens);

		Assert.IsTrue(token.CanBeCanceled);
		Assert.IsFalse(token.IsCancellationRequested);

		coordinator.Dispose();

		Assert.IsTrue(token.IsCancellationRequested);
	}

	[TestMethod]
	public void Tick_AfterTheDragLeft_ExpandsNothing()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		_layout.Expandable.Add("b");
		_policy.DecideAnswer = _ => DropDecision.Accept(TransferEffects.Move) with { ExpandTarget = true };

		_ = coordinator.HandleDragOver(Over(ExternalFiles(), "b"));
		coordinator.HandleDragLeave();
		_clock.Advance(TimeSpan.FromSeconds(2.0));
		coordinator.Tick();

		Assert.IsEmpty(_layout.Expanded);
	}

	[TestMethod]
	public async Task HandleDrop_ThenDisposeBeforeTheWorkStarts_EndsCanceled_WithoutAskingThePolicyOrReportingAFault()
	{
		QueueingSynchronizationContext context = new();
		DropTargetCoordinator coordinator = CreateCoordinator();
		DropResult drop;

		using (context.Install())
			drop = coordinator.HandleDrop(Over(ExternalFiles(), "a"));

		Assert.AreEqual(TransferEffects.Move, drop.Effect);
		Assert.IsFalse(drop.Completion.IsCompleted, "The work waits for the context after the callback.");

		coordinator.Dispose();
		context.RunQueued();

		TransferResult result = await drop.Completion;

		Assert.AreEqual(TransferOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(_policy.Dropped, "A drop whose work has not started never reaches the policy.");
		Assert.IsEmpty(_faults, "The disposal is no fault of the drop.");
		Assert.IsEmpty(_transferred);
	}

	[TestMethod]
	public async Task HandleDrop_ThenDisposeWhileThePolicyRuns_CancelsTheTokenThePolicyHolds()
	{
		DropTargetCoordinator coordinator = CreateCoordinator();
		TaskCompletionSource<TransferResult> work = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_policy.DropWork = _ => work.Task;

		DropResult drop = coordinator.HandleDrop(Over(ExternalFiles(), "a"));

		WaitFor(() => _policy.Dropped.Count == 1);

		CancellationToken token = _policy.Tokens[0];

		Assert.IsFalse(token.IsCancellationRequested);

		coordinator.Dispose();

		Assert.IsTrue(token.IsCancellationRequested);

		_ = work.TrySetCanceled(token);

		TransferResult result = await drop.Completion;

		Assert.AreEqual(TransferOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(_faults);
	}

	[TestMethod]
	public void TheMembers_AfterDispose_RefuseThePointerEvents_AndDisposeAgainChangesNothing()
	{
		DropTargetCoordinator coordinator = CreateCoordinator();

		coordinator.Dispose();
		coordinator.Dispose();

		Assert.ThrowsExactly<ObjectDisposedException>(() => coordinator.HandleDragOver(Over(ExternalFiles(), "a")));
		Assert.ThrowsExactly<ObjectDisposedException>(() => coordinator.HandleDrop(Over(ExternalFiles(), "a")));

		coordinator.HandleDragLeave();
		coordinator.Tick();
	}

	[TestMethod]
	public async Task HandleDrop_WhenThePolicyThrowsOperationCanceled_EndsCanceledWithoutAFault()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();

		_policy.DropWork = _ => throw new OperationCanceledException();

		TransferResult result = await coordinator.HandleDrop(Over(ExternalFiles(), "a")).Completion;

		Assert.AreEqual(TransferOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(_faults);
	}

	[TestMethod]
	public async Task HandleDrop_Accepted_StartsTheWorkAfterTheCallbackReturned_AndReportsTheKeys()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		TaskCompletionSource<TransferResult> work = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_policy.DropWork = _ => work.Task;

		DropResult drop = coordinator.HandleDrop(Over(ExternalFiles(), "a"));

		Assert.AreEqual(TransferEffects.Move, drop.Effect);
		Assert.IsFalse(drop.Completion.IsCompleted);

		work.SetResult(TransferResult.Completed(TransferEffects.Move, ["new"]));
		TransferResult result = await drop.Completion;

		Assert.HasCount(1, _policy.Dropped);
		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
		Assert.HasCount(1, _transferred);

		Assert.AreSequenceEqual(["new"], _transferred[0].NewKeys.ToArray());
		Assert.AreSame(DropState.Idle, coordinator.State);
	}

	[TestMethod]
	public async Task HandleDrop_ThatBroughtNoKeys_LeavesTheSelectionAlone()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();

		DropResult drop = coordinator.HandleDrop(Over(ExternalFiles(), "a"));
		_ = await drop.Completion;

		Assert.IsEmpty(_transferred);
	}

	[TestMethod]
	public async Task HandleDrop_OfASessionOfTheHub_CompletesTheSessionOnce()
	{
		(_, DragPayload payload, DragSourceCoordinator source, SystemDragRequest request) = StartDrag(items: "x");
		using DropTargetCoordinator coordinator = CreateCoordinator();

		DropResult drop = coordinator.HandleDrop(Over(payload, "a"));
		source.HandleDragFinished(drop.Effect);

		TransferResult result = await request.Session.Completion;

		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
		Assert.AreSame(drop.Completion.Result, result);
		Assert.IsNull(source.Hub.Active);
	}

	[TestMethod]
	public async Task HandleDrop_Refused_ReturnsNoEffectAndRunsNothing()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		_policy.DecideAnswer = _ => DropDecision.Reject("No.");

		DropResult drop = coordinator.HandleDrop(Over(ExternalFiles(), "a"));
		TransferResult result = await drop.Completion;

		Assert.AreEqual(TransferEffects.None, drop.Effect);
		Assert.AreEqual(TransferOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(_policy.Dropped);
	}

	[TestMethod]
	public async Task HandleDrop_WhenThePolicyThrows_CompletesWithAFailureAndReportsIt()
	{
		using DropTargetCoordinator coordinator = CreateCoordinator();
		_policy.DropWork = _ => throw new InvalidOperationException("disk full");

		DropResult drop = coordinator.HandleDrop(Over(ExternalFiles(), "a"));
		TransferResult result = await drop.Completion;

		Assert.AreEqual(TransferOutcome.Failed, result.Outcome);
		Assert.AreEqual("disk full", result.Message);
		Assert.IsInstanceOfType<InvalidOperationException>(result.Exception);
		Assert.HasCount(1, _faults);
	}

	// Holds the work that a Task.Yield posts, so a test decides when the continuation of a drop runs.
	private sealed class QueueingSynchronizationContext : SynchronizationContext
	{
		private readonly Queue<(SendOrPostCallback Callback, object? State)> _queue = new();

		public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d, state));

		public IDisposable Install()
		{
			SynchronizationContext? previous = Current;

			SetSynchronizationContext(this);

			return new Restore(previous);
		}

		public void RunQueued()
		{
			SynchronizationContext? previous = Current;

			SetSynchronizationContext(this);

			try
			{
				while (_queue.TryDequeue(out (SendOrPostCallback Callback, object? State) item))
					item.Callback(item.State);
			}
			finally
			{
				SetSynchronizationContext(previous);
			}
		}

		private sealed class Restore(SynchronizationContext? previous) : IDisposable
		{
			public void Dispose() => SetSynchronizationContext(previous);
		}
	}
}
